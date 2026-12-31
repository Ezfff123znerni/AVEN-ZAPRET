using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Aven {
static class Art {
    public static double Clamp(double x,double min=0,double max=1){return Math.Max(min,Math.Min(max,x));}
    public static Color Mix(Color a,Color b,double t) {
        t=Clamp(t);return Color.FromArgb((byte)(a.A+(b.A-a.A)*t),(byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));
    }
    public static Color Rgb(int n){return Color.FromRgb((byte)(n>>16),(byte)(n>>8),(byte)n);}
    public static Color Mix(int a,int b,double t){return Mix(Rgb(a),Rgb(b),t);}
    public static Color Fade(Color c,double a){c.A=(byte)(Clamp(a)*255);return c;}
    // Small bounded palette for particles, eyes and trails, independent on the sticker thread.
    [ThreadStatic] static System.Collections.Generic.Dictionary<int,Brush> solids;
    public static Brush Solid(Color c){
        if(solids==null)solids=new System.Collections.Generic.Dictionary<int,Brush>();
        int key=c.A<<24|c.R<<16|c.G<<8|c.B;
        Brush brush;
        if(solids.TryGetValue(key,out brush))return brush;
        brush=new SolidColorBrush(c);brush.Freeze();
        if(solids.Count>=1024)solids.Clear();
        solids[key]=brush;return brush;
    }
    public static Brush Gradient(int a,int b,double angle){
        var brush=new LinearGradientBrush(Rgb(a),Rgb(b),angle);brush.Freeze();return brush;
    }
    public static Pen Stroke(Color c,double width) {
        var p=new Pen(Solid(c),width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};p.Freeze();return p;
    }
    public static Geometry Shape(string s){var g=Geometry.Parse(s);g.Freeze();return g;}
}
partial class Flame:FrameworkElement {
    // Smooth cubic outline in a 256-unit view box, matching the three tips of the supplied mark.
    static readonly Geometry Silhouette=Art.Shape("M17 56 C20 47 28 46 35 52 L60 75 Q69 83 73 71 L93 14 Q100 -4 116 9 L156 49 Q165 57 165 44 L165 17 Q168 2 181 13 C211 42 247 92 249 137 C254 200 203 249 130 252 C58 255 8 207 7 140 Q5 96 17 56 Z");
    static readonly Geometry Eye=Art.Shape("M0 -46 C15 -46 25 -25 25 0 C25 25 15 46 0 46 C-12 46 -20 33 -23 16 Q-24 11 -19 8 L-11 3 Q-4 -1 -12 -6 L-21 -10 Q-26 -12 -24 -20 C-21 -36 -11 -46 0 -46 Z");
    static readonly Geometry HappyEye=Art.Shape("M-21 7 Q0 -25 21 7");
    static readonly Geometry Heart=Art.Shape("M0 13 C-37 -8 -11 -25 0 -11 C11 -25 37 -8 0 13 Z");
    static readonly Geometry Smile=Art.Shape("M-20 0 C-13 17 13 17 20 0");
    static readonly Geometry Cat=Art.Shape("M-24 0 C-22 13 -7 14 0 1 C7 14 22 13 24 0");
    static readonly Color Ink=Art.Rgb(0x191725);
    public double Time,GazeX,GazeY,Happy,Pet,Lean,Hop,Blink;
    double green;
    public double Green {
        get{return green;}
        set{if(green!=value){green=value;UpdateCoat();}}
    }
    double rub,held,prevX,prevY,clock,blinkAt=3.1,joyUntil;
    bool last,inside;
    public void Step(double dt,bool on,bool hover,double x,double y){
        Time+=dt;clock+=dt;
        if(last!=on){if(on)joyUntil=Time+1.4;last=on;}
        double move=Math.Min(20,Math.Sqrt((prevX-x)*(prevX-x)+(prevY-y)*(prevY-y)));
        // Slow pointer movements must still wake the pet on high refresh displays.
        StillFor=move>Math.Min(2,dt*60)?0:StillFor+dt;
        if(hover){
            if(inside&&move>.6){rub=Math.Min(1,rub+move*.043);held=Time+.66;}
            else if(!inside){rub=Math.Max(.38,rub);held=Time+.48;}
        }
        if(Time>held)rub*=Math.Exp(-dt*3.1);
        prevX=x;prevY=y;inside=hover;
        double distance=Math.Sqrt(x*x+y*y+8900);
        GazeX+=(x/distance-GazeX)*(1-Math.Exp(-dt*11));
        GazeY+=(y/distance-GazeY)*(1-Math.Exp(-dt*11));
        Green+=((on?1:0)-Green)*(1-Math.Exp(-dt*4));
        Pet+=(rub-Pet)*(1-Math.Exp(-dt*8));
        Lean+=((hover?Art.Clamp(x/35,-1,1):0)-Lean)*(1-Math.Exp(-dt*7));
        double t=Art.Clamp((joyUntil-Time)/1.4);
        Hop=t*Math.Abs(Math.Sin(Math.PI*(1-t)*2.1));
        Happy+=(Math.Max(on?1:0,Pet)-Happy)*(1-Math.Exp(-dt*6));
        if(clock>blinkAt+.19){clock=0;blinkAt=3.6+1.1*Math.Sin(Time*2.7);}
        Blink=Math.Max(0,1-Math.Abs(clock-blinkAt-.09)/.09);
        Drift(dt);
        InvalidateVisual();
    }
    static void DrawEye(DrawingContext dc,double x,double y,double size,double eyelid,double nuzzle){
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new ScaleTransform(size,size));
        if(nuzzle>.55)dc.DrawGeometry(null,Art.Stroke(Ink,11),HappyEye);
        else {
            dc.PushTransform(new RotateTransform(-7));
            dc.PushTransform(new ScaleTransform(1,Math.Max(.085,1-.94*eyelid-.3*nuzzle)));
            dc.DrawGeometry(Art.Solid(Ink),null,Eye);dc.Pop();dc.Pop();
        }
        dc.Pop();dc.Pop();
    }
    // The sidebar wordmark and mascot share this brush throughout the transition.
    readonly LinearGradientBrush fill=new LinearGradientBrush{StartPoint=new Point(.18,0),EndPoint=new Point(.82,1)};
    public Brush CoatBrush{get{return fill;}}
    public Flame(){
        for(int i=0;i<3;i++)fill.GradientStops.Add(new GradientStop(Coat(i),i*.5));
    }
    void UpdateCoat(){
        for(int i=0;i<3;i++){
            var stop=fill.GradientStops[i];
            var color=Coat(i);
            if(stop.Color!=color)stop.Color=color;
        }
    }
    public void Paint(DrawingContext dc,double width,double height,bool icon=false,bool sticker=false){
        double t=Time,pet=Pet,h=Happy,smile=Art.Clamp(h+pet),l=Lean;
        string mood=icon?"":Face;
        if(mood=="party"||mood=="love"||mood=="wink"||mood=="star"||mood=="win"||mood=="cool")smile=1;
        double swing=pet*Math.Sin(t*7.7),d=icon?Math.Min(width,height)/256:Math.Min(width*.66,height*(Hat==0?.79:.69))/256;
        double rest=icon?0:Rest,stretch=icon?0:wakePulse;
        double breath=Math.Sin(t*2.15);
        l=l*(1-rest)-1.12*rest+.31*stretch;
        swing+=.13*rest*Math.Sin(t*1.3);
        smile=Art.Clamp(smile*(1-rest)+stretch*.95);
        if(mood=="party")swing+=.78*Math.Sin(t*14);
        if(mood=="shock")swing+=.17*Math.Sin(t*38);
        double squash=icon?0:.011*Math.Sin(t*2.1)+.04*swing-.055*Hop+rest*(.045+.015*breath)-.069*stretch;
        double x=width*.5+(icon?0:(l*15+swing*5)*d);
        double y=height*.5+(icon?0:((Hat==0?0:Hat==2||Hat==5?7:31)-11*Hop-6*pet+Math.Sin(t*2.1)*2.5+rest*(11+2*breath)-9*stretch)*d);
        if(!icon&&!sticker){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,width,height));
            Color light=Coat(1);
            dc.DrawEllipse(new RadialGradientBrush(Art.Fade(light,.11+.07*pet),Art.Fade(light,0)),null,new Point(x,y),width*.53,height*.57);
        }
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new RotateTransform(icon?0:8*l+8.8*swing+1.25*Math.Sin(t*1.35)));
        dc.PushTransform(new ScaleTransform(d*(1+squash),d*(1-squash)));
        dc.PushTransform(new TranslateTransform(-128,-128));
        dc.DrawGeometry(fill,null,Silhouette);
        double gx=GazeX*(1-rest),gy=GazeY*(1-rest)+rest*.38-stretch*.26;
        double fx=icon?157:146+19*gx,fy=(icon?155:149+14*gy)-11*smile;
        dc.PushTransform(new TranslateTransform(fx,fy));
        dc.PushTransform(new RotateTransform(-8+4*gx));
        double faceScale=1-.15*smile;
        if(!icon)Expression(dc,faceScale,pet,smile);else{
        DrawEye(dc,-37,0,faceScale*1.06,Blink,pet);
        DrawEye(dc,38,-1,faceScale*.92,Blink,pet);
        if(smile>.03) {
            var blush=Art.Solid(Art.Fade(Art.Rgb(0xff91b7),(.56+.36*pet)*smile));
            dc.DrawEllipse(blush,null,new Point(-70,35),14,7);
            dc.DrawEllipse(blush,null,new Point(56,31),12,6.5);
            dc.PushTransform(new TranslateTransform(0,48-9*pet));
            dc.PushTransform(new ScaleTransform(.76+.24*smile,smile));
            dc.DrawGeometry(null,Art.Stroke(Art.Fade(Ink,smile),icon?12:9),pet>.54?Cat:Smile);
            dc.Pop();dc.Pop();
        }
        }
        dc.Pop();dc.Pop();
        if(!icon)HatArt(dc);
        dc.Pop();dc.Pop();dc.Pop();dc.Pop();
        if(!icon&&(pet>.25||Hop>.04)){
            for(int i=0;i<3;i++){
                double p=(t*.82+i*.328)%1, a=Art.Clamp((pet-.22)*1.6+Hop)*Math.Sin(p*Math.PI);
                double sz=d*(.65+.35*p)*Math.Sqrt(a);
                dc.PushTransform(new TranslateTransform(x+(i==1?-1:1)*d*(130+25*p+12*Math.Sin(i+t*2)),y+d*(4-136*p)));
                dc.PushTransform(new RotateTransform(i==1?-18:16));
                dc.PushTransform(new ScaleTransform(sz,sz));
                dc.DrawGeometry(Art.Solid(Art.Fade(Art.Rgb(i==2?0xe0caff:0xff9fbe),a)),null,Heart);
                dc.Pop();dc.Pop();dc.Pop();
            }
        }
    }
    protected override void OnRender(DrawingContext dc){Paint(dc,ActualWidth,ActualHeight);}
}
#if ICON_BUILD
class IconBuilder {
    [STAThread] public static void Main(){
        foreach(bool on in new[]{false,true}){
            int[] sizes={16,20,24,32,40,48,64,96,128,256};
            using(var output=new BinaryWriter(File.Create(on?"active.ico":"app.ico"))){
                output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)sizes.Length);
                int offset=6+sizes.Length*16;
                var arrays=new System.Collections.Generic.List<byte[]>();
                foreach(int n in sizes){
                    var flame=new Flame{Happy=on?1:0,Green=on?1:0};var v=new DrawingVisual();
                    using(var dc=v.RenderOpen())flame.Paint(dc,256,256,true);
                    var image=new RenderTargetBitmap(256,256,96,96,PixelFormats.Pbgra32);image.Render(v);
                    BitmapSource frame=n==256?(BitmapSource)image:new TransformedBitmap(image,new ScaleTransform(n/256.0,n/256.0));
                    var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(frame));
                    using(var mem=new MemoryStream()){
                        png.Save(mem);byte[] bytes=mem.ToArray();arrays.Add(bytes);
                        output.Write((byte)n);output.Write((byte)n);output.Write((ushort)0);output.Write((ushort)1);output.Write((ushort)32);
                        output.Write(bytes.Length);output.Write(offset);offset+=bytes.Length;
                    }
                }
                foreach(var arr in arrays)output.Write(arr);
            }
        }
    }
}
#endif
}

