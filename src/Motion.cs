using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Runtime.InteropServices;
namespace Aven {
partial class Orbit:FrameworkElement {
    public double Phase,Green;
    public void Next(double dt,double green,bool scanning) {
        seconds+=dt;Phase+=dt*(scanning?1.12:.17+.12*green);
        Green=green;InvalidateVisual();
    }
    const double R=68;
    static Point Project(double lon,double lat,double tilt,out double depth){
        double x=Math.Sin(lon)*Math.Cos(lat),y=Math.Sin(lat),z=Math.Cos(lon)*Math.Cos(lat);
        depth=z*Math.Cos(tilt)-y*Math.Sin(tilt);
        return new Point(R*x,R*(y*Math.Cos(tilt)+z*Math.Sin(tilt)));
    }
    // Each frame changes the camera tilt and 36 longitudes. All sample angles are fixed.
    static readonly Point[] Circle=Angles(64,Math.PI);
    static readonly Point[] Meridian=Angles(32,Math.PI/2);
    static readonly Point[] Parallels=Angles(18,9*Math.PI/20);
    static Point[] Angles(int count,double extent){
        var points=new Point[count+1];
        for(int i=0;i<=count;i++){
            double a=extent*(2.0*i/count-1);
            points[i]=new Point(Math.Sin(a),Math.Cos(a));
        }
        return points;
    }
    static void Curve(StreamGeometryContext g,Point fixedAngle,bool latRing,double cosTilt,double sinTilt) {
        double oldDepth=0;
        var previous=new Point();
        var table=latRing?Circle:Meridian;
        for(int i=0;i<table.Length;i++){
            Point lon=latRing?table[i]:fixedAngle,lat=latRing?fixedAngle:table[i];
            double z=lon.Y*lat.Y,depth=z*cosTilt-lat.X*sinTilt;
            var point=new Point(R*lon.X*lat.Y,R*(lat.X*cosTilt+z*sinTilt));
            if(i==0){
                if(depth>=0)g.BeginFigure(point,false,false);
            }else{
                // Clip at the horizon, so a line never pops in one segment at a time.
                if((depth>=0)!=(oldDepth>=0)){
                    double u=oldDepth/(oldDepth-depth);
                    var edge=previous+(point-previous)*u;
                    if(depth>=0)g.BeginFigure(edge,false,false);else g.LineTo(edge,true,false);
                }
                if(depth>=0)g.LineTo(point,true,false);
            }
            previous=point;oldDepth=depth;
        }
    }
    RectangleGeometry clip;
    Color cachedTone;
    Pen meshPen;
    Brush planetGlow,glint;
    void Palette(Color tone){
        if(meshPen!=null&&tone==cachedTone)return;
        cachedTone=tone;
        var light=Art.Mix(tone,Colors.White,.12);
        var mesh=new LinearGradientBrush(Art.Fade(Art.Mix(tone,Colors.White,.83),.72),Art.Fade(light,.23),75);
        meshPen=new Pen(mesh,.86);meshPen.Freeze();
        planetGlow=new RadialGradientBrush(Art.Fade(light,.33),Art.Fade(light,0));planetGlow.Freeze();
        glint=new RadialGradientBrush(Art.Fade(Colors.White,.86),Art.Fade(light,0));glint.Freeze();
    }
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        if(w<1||h<1)return;
        double t=Phase,k=Green;
        var center=new Point(w-155,h*.515+2.7*Math.Sin(t*2.7));
        if(clip==null||clip.Rect.Width!=w||clip.Rect.Height!=h){
            clip=new RectangleGeometry(new Rect(0,0,w,h),16,16);clip.Freeze();
            BuildHills(w,h);
        }
        Palette(Tone);
        dc.PushClip(clip);
        Sky(dc,w,h,center);
        var highlight=Art.Mix(Tone,Colors.White,.12);
        dc.PushTransform(new TranslateTransform(center.X,center.Y));
        dc.DrawEllipse(planetGlow,null,new Point(),90,90);
        Rings(dc,false);
        var body=new RadialGradientBrush(Art.Mix(Tone,Art.Rgb(0x1E2737),.32+.16*k),Art.Mix(0x29233F,0x152436,k)){GradientOrigin=new Point(.25+.1*Math.Sin(t),.11),RadiusX=.90,RadiusY=.88};
        dc.DrawEllipse(body,Art.Stroke(Art.Fade(highlight,.8),1),new Point(),R,R);
        dc.PushTransform(new RotateTransform(-32+4*Math.Sin(t*1.05)));
        double tilt=.24+.075*Math.Sin(t*1.3);
        var lines=new StreamGeometry();
        using(var g=lines.Open()){
            double ct=Math.Cos(tilt),st=Math.Sin(tilt);
            foreach(var lat in Parallels)Curve(g,lat,true,ct,st);
            for(int i=0;i<36;i++){
                double a=t+i*Math.PI/18;
                Curve(g,new Point(Math.Sin(a),Math.Cos(a)),false,ct,st);
            }
        }
        dc.DrawGeometry(null,meshPen,lines);
        for(int i=0;i<7;i++){
            double depth;
            Point p=Project(t+Math.PI*(i*2/7.0-.27),Math.PI*((i*7)%13-6)/20,tilt,out depth);
            if(depth<0)continue;
            double size=(2.7+.44*Math.Sin(7*t+i))*Math.Min(1,depth*8);
            dc.DrawEllipse(glint,null,p,size*4.25,size*4.25);
            dc.DrawEllipse(Brushes.White,null,p,size,size);
        }
        dc.Pop();Rings(dc,true);dc.Pop();dc.Pop();
    }
}
partial class Main {
    Flame mascot;
    bool rendering;
    TimeSpan lastFrame=TimeSpan.MinValue;
    bool WindowShown{get{return IsVisible&&WindowState!=WindowState.Minimized;}}
    System.Drawing.Icon enabledIcon;
    bool lastIcon;
    [StructLayout(LayoutKind.Sequential)] struct Position {public int x,y;}
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Position p);
    void Motion(){
        IsVisibleChanged+=delegate{VisibilityChanged();};
        StateChanged+=delegate{VisibilityChanged();};
        SyncFrames();
    }
    void VisibilityChanged(){
        SyncFrames();
        if(quitting)return;
        if(!WindowShown){
            if(progress!=null)progress.IsIndeterminate=false;
            return;
        }
        nextHiddenPoll=DateTime.MinValue;
        if(DateTime.Now>expire)toast.Visibility=Visibility.Collapsed;
        if(!mini)UpdateCheck();
        Display();
    }
    void SyncFrames(){
        bool enabled=!quitting&&prefs.Motion&&WindowShown;
        if(enabled==rendering)return;
        rendering=enabled;
        lastFrame=TimeSpan.MinValue;
        if(enabled)CompositionTarget.Rendering+=DrawFrame;
        else CompositionTarget.Rendering-=DrawFrame;
    }
    void DrawFrame(object sender,EventArgs args){
        if(!rendering)return;
        // The compositor can request several layout passes for a single presentation.
        var time=((RenderingEventArgs)args).RenderingTime;
        if(time==lastFrame)return;
        double dt=lastFrame==TimeSpan.MinValue||time<lastFrame?0:Math.Min(.05,(time-lastFrame).TotalSeconds);
        lastFrame=time;
        Position p;
        if(GetCursorPos(out p)){
            if(mini)AnimatePet(tiny,p,dt);
            else{AnimatePet(mascot,p,dt);AnimatePet(previewPet,p,dt);}
        }
        if(!mini&&page==0&&orbit!=null)orbit.Next(dt,mascot.Green,Scanning);
        if(!mini&&page==VpnTab&&orbit!=null)orbit.Next(dt,VpnOn?1:0,vpnWork!=null);
    }
    void ShowStateIcon(){
        if(mascot==null||lastIcon==Running)return;
        lastIcon=Running;
        Icon=Logo(Running);
        if(tray!=null)tray.Icon=Running?enabledIcon:graphic;
    }
}
}

