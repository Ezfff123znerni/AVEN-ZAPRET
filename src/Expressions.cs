using System;
using System.Windows;
using System.Windows.Media;

namespace Aven {
partial class Flame {
    public int Hat=0;
    int hue;
    public int Hue {
        get{return hue;}
        set{if(hue!=value){hue=value;UpdateCoat();}}
    }
    public bool Searching, Snooze, Worried;
    public double StillFor,Rest;
    double sleepPhase,wakePulse;
    static double Ease(double x){x=Art.Clamp(x);return x*x*(3-2*x);}
    static double Bell(double x){return Math.Pow(Math.Sin(Math.PI*Art.Clamp(x)),2);}
    void Drift(double dt){
        // Reverse from the current pose when the mouse moves halfway through a nap.
        bool falling=Face=="sleep";
        sleepPhase=Art.Clamp(sleepPhase+dt*(falling?1/2.65:-1/1.12));
        Rest=Ease(sleepPhase);
        double stretch=falling?0:Bell((.65-sleepPhase)/.65);
        wakePulse+=(stretch-wakePulse)*(1-Math.Exp(-dt*12));
        double blink=falling?.48*Bell((sleepPhase-.08)/.25)+.38*Bell((sleepPhase-.39)/.27):0;
        Blink=Math.Max(Blink*(1-Ease(sleepPhase*3)),blink);
    }
    public void ResetNap(){Rest=sleepPhase=wakePulse=StillFor=0;}
    void RestingFace(DrawingContext dc,double rest){
        double closed=Ease((rest-.59)/.32);
        if(closed>0){
            dc.PushOpacity(closed);
            foreach(int x in new[]{-37,38})EmoteEye(dc,x,0,Sleeping,true,Ink);
            dc.Pop();
        }
        double yawn=Bell((rest-.10)/.78);
        double r=6+Math.Sin(Time*2)*1.6;
        dc.PushOpacity(Ease((rest-.30)/.20));
        dc.DrawEllipse(Art.Solid(Ink),null,new Point(0,49),r+yawn*4,r*1.14+yawn*10);
        dc.Pop();
    }
    double reactionEnd,reactStart;
    public string Reaction="";
    int clicks;
    double tapTime;
    public void Tap(){
        if(Time-tapTime>1.3)clicks=0;
        clicks++;tapTime=Time;
        React(clicks>=4?"party":clicks==2?"love":clicks==3?"shock":"wink");
        if(clicks>=4)clicks=0;
    }
    public void React(string mood){
        Reaction=mood;reactStart=Time;reactionEnd=Time+(mood=="wink"?1.1:mood=="party"?3.2:mood=="sleep"?5.4:2.4);
        StillFor=0;
        if(mood=="party"||mood=="win"||mood=="love")joyUntil=Time+1.5;
        InvalidateVisual();
    }
    public string Face {
        get{
            if(Pet>.55)return "pet";
            if(Time<reactionEnd)return Reaction;
            if(Searching)return "scan";
            if(Snooze||StillFor>32)return "sleep";
            if(Worried)return "think";
            return "";
        }
    }
    static readonly Geometry Star=Art.Shape("M0 -31 L9 -10 L30 -8 L14 7 L18 29 L0 18 L-18 29 L-14 7 L-30 -8 L-9 -10 Z");
    static readonly Geometry Kiss=Art.Shape("M0 22 C-53 -9 -20 -41 0 -18 C20 -41 53 -9 0 22Z");
    static readonly Geometry Sleeping=Art.Shape("M-18 0 Q0 15 18 0");
    static readonly Geometry Wink=Art.Shape("M-16 -12 L13 1 -16 11");
    static readonly Geometry Zed=Art.Shape("M-10 -10 H10 L-10 10 H10");
    static readonly Geometry Hm=Art.Shape("M-13 9 Q0 -7 13 9");
    static readonly Geometry Spark=Art.Shape("M0 -16 Q1 -1 13 0 Q1 1 0 16 Q-1 1 -13 0 Q-1 -1 0 -16Z");
    static readonly Geometry Cap=Art.Shape("M41 54 C42 -18 102 -70 162 -68 Q208 -63 239 -3 L208 2 Q182 -17 173 -12 L204 48 Z");
    static readonly Geometry Brim=Art.Shape("M43 40 Q122 23 209 39 Q227 44 221 66 Q218 77 207 77 Q128 63 42 79 Q26 80 25 64 Q22 44 43 40Z");
    static readonly Geometry Crown=Art.Shape("M52 11 L43 -46 L91 -18 L127 -65 L163 -18 L211 -46 L201 11 Q126 26 52 11Z");
    static readonly Geometry Band=Art.Shape("M10 151 C-2 -31 254 -31 246 151");
    static readonly Brush hatRed=Art.Gradient(0xFF8A96,0xDB365D,120);
    static readonly Brush hatSnow=Art.Gradient(0xFFFFFF,0xE2E0FF,90);
    static readonly Brush gold=Art.Gradient(0xFFF3AC,0xE39731,75);
    static readonly Brush smoke=Art.Gradient(0x51436F,0x191725,80);
    static readonly Geometry HelmetLight=Art.Shape("M10 66 Q26 20 82 0");
    static readonly Geometry Visor=Art.Shape("M-80 -12 Q-35 -22 -3 -12 L4 -12 Q37 -21 77 -12 L67 21 Q48 41 13 25 L2 2 L-5 2 L-16 25 Q-50 39 -71 19Z");
    static readonly int[] high={0xC0FFE7,0xF5D7FF,0xC6EFFF,0xFFF0AD};
    static readonly int[] mid={0x89EAC9,0xF6A4D9,0x78CDFF,0xFFC17A};
    static readonly int[] low={0x57CFAE,0xB181FF,0x777CFF,0xF37F66};
    Color Coat(int level){
        int[] colors=level==0?high:level==1?mid:low;
        int off=level==0?0xe4dbff:level==1?0xbea6ff:0x9176fa;
        return Art.Mix(Hue==0?off:colors[Hue],colors[Hue],Green);
    }
    static void EmoteEye(DrawingContext dc,double x,double y,Geometry g,bool outline,Color color){
        dc.PushTransform(new TranslateTransform(x,y));
        dc.DrawGeometry(outline?null:Art.Solid(color),outline?Art.Stroke(color,9):null,g);dc.Pop();
    }
    void Expression(DrawingContext dc,double size,double pet,double smile){
        double closed=Ease((Rest-.59)/.32);
        double lids=Ease(Rest*1.33)*.96;
        string mood=Face;
        if(Rest>0)RestingFace(dc,Rest);
        if(closed>=1)return;
        if(closed>0)dc.PushOpacity(1-closed);
        if(mood=="sleep")mood="";
        if(mood=="star"||mood=="win"||mood=="party"){
            foreach(int x in new[]{-37,38}){
                EmoteEye(dc,x,0,Star,false,Ink);EmoteEye(dc,x,0,Spark,false,Art.Rgb(0xffde81));
            }
        }else if(mood=="love"){
            foreach(int x in new[]{-37,38})EmoteEye(dc,x,0,Kiss,false,Art.Rgb(0xe44c85));
        }else if(mood=="cool"){
            dc.DrawGeometry(smoke,Art.Stroke(Ink,5),Visor);
            for(int i=0;i<2;i++)dc.DrawLine(Art.Stroke(Art.Rgb(0xC9D7FF),5),new Point(-51+85*i,6),new Point(-41+85*i,-4));
        }else if(mood=="scan"){
            for(int i=0;i<2;i++){
                double dx=i==0?-37:38;
                dc.DrawEllipse(Art.Solid(Ink),null,new Point(dx,0),25,34);
                dc.DrawEllipse(Art.Solid(Art.Rgb(0xffffff)),null,new Point(dx+10*Math.Sin(Time*5),-7),8,12);
            }
        }else{
            double shut=lids+(1-lids)*Blink;
            DrawEye(dc,-37,0,size*1.06,shut,pet);
            if(mood=="wink")EmoteEye(dc,38,-1,Wink,true,Ink);else DrawEye(dc,38,-1,size*.92,shut,pet);
        }
        if(closed>0)dc.Pop();
        if(Rest>.6)return;
        smile*=1-Ease((Rest-.09)/.21);
        if(mood=="shock"||mood=="scan"){
            double n=mood=="shock"?15:9;
            dc.DrawEllipse(Art.Solid(Ink),null,new Point(0,49),n,n*1.17);return;
        }
        if(mood=="think"){EmoteEye(dc,0,46,Hm,true,Ink);return;}
        if(smile>.03){
            var blush=Art.Solid(Art.Fade(Art.Rgb(0xff91b7),(.56+.36*pet)*smile));
            dc.DrawEllipse(blush,null,new Point(-70,35),14,7);
            dc.DrawEllipse(blush,null,new Point(56,31),12,6.5);
            dc.PushTransform(new TranslateTransform(0,48-9*pet));
            dc.PushTransform(new ScaleTransform(.76+.24*smile,smile));
            dc.DrawGeometry(null,Art.Stroke(Art.Fade(Ink,smile),9),pet>.54||mood=="love"?Cat:Smile);
            dc.Pop();dc.Pop();
        }
    }
    void HatArt(DrawingContext dc){
        if(Hat==1){
            dc.PushTransform(new RotateTransform(-10,120,54));
            dc.DrawGeometry(hatRed,null,Cap);
            dc.DrawGeometry(hatSnow,null,Brim);
            dc.DrawEllipse(Brushes.White,null,new Point(231,4+4*Math.Sin(Time*3)),23,23);
            dc.Pop();
        }else if(Hat==2){
            dc.DrawGeometry(null,Art.Stroke(Art.Rgb(0x282442),17),Band);
            dc.DrawGeometry(null,Art.Stroke(Art.Rgb(0xBCA7FF),7),Band);
            foreach(int x in new[]{5,250}){
                dc.DrawRoundedRectangle(Art.Solid(Art.Rgb(0x312846)),null,new Rect(x-22,110,44,79),17,17);
                dc.DrawRoundedRectangle(Art.Solid(Art.Rgb(0xBDA3FF)),null,new Rect(x-12,121,24,57),10,10);
                for(int j=0;j<3;j++){double h=7+5*Math.Sin(Time*8+j);dc.DrawLine(Art.Stroke(Ink,3),new Point(x-6+j*6,150-h),new Point(x-6+j*6,150+h));}
            }
        }else if(Hat==3){
            dc.PushTransform(new RotateTransform(8,128,15));
            dc.DrawGeometry(gold,Art.Stroke(Art.Rgb(0xFFC45E),4),Crown);
            foreach(int x in new[]{43,127,211})dc.DrawEllipse(Art.Solid(Art.Rgb(0xFFF1AA)),null,new Point(x,x==127?-64:-46),9,9);
            dc.DrawEllipse(Art.Solid(Art.Rgb(0xDC497B)),null,new Point(127,-14),11,14);dc.Pop();
        }else if(Hat==4){
            dc.PushTransform(new RotateTransform(-13,121,-32));
            var spot=new Point(121,-33+Math.Cos(Time*2)*7);
            dc.DrawEllipse(null,Art.Stroke(Art.Fade(Art.Rgb(0xffc267),.19),21),spot,91,21);
            dc.DrawEllipse(null,Art.Stroke(Art.Rgb(0xFFEAB1),9),spot,91,21);dc.Pop();
        }else if(Hat==5){
            dc.DrawEllipse(Art.Solid(Art.Fade(Art.Rgb(0xdef2ff),.12)),Art.Stroke(Art.Rgb(0xBDD7FF),7),new Point(128,122),149,149);
            dc.DrawGeometry(null,Art.Stroke(Art.Fade(Art.Rgb(0xffffff),.72),10),HelmetLight);
            dc.DrawRoundedRectangle(Art.Solid(Art.Rgb(0x6C6DA9)),Art.Stroke(Art.Rgb(0xBCDFFF),5),new Rect(45,241,165,27),11,11);
        }
        if(Rest>.53||Face=="star"||Face=="party"){
            bool sleep=Rest>.53;
            for(int i=0;i<3;i++){
                double p=(Time*.46+i*.33)%1,alpha=Math.Sin(p*Math.PI);
                dc.PushTransform(new TranslateTransform((sleep?288:260)+18*Math.Sin(Time+4*p),79-135*p));
                dc.PushTransform(new ScaleTransform(.7+p*.6,.7+p*.6));
                Color tint=Art.Fade(Art.Rgb(sleep?0xb7d8ff:0xffe98a),alpha*(sleep?Ease((Rest-.53)/.47):1));
                dc.DrawGeometry(sleep?null:Art.Solid(tint),sleep?Art.Stroke(tint,5):null,sleep?Zed:Spark);
                dc.Pop();dc.Pop();
            }
        }
        if(Face=="party"||Face=="win"){
            for(int i=0;i<21;i++){
                double k=(Time-reactStart)*.85-i%4*.04;
                if(k<0||k>1)continue;
                double a=i*2.39996;var p=new Point(127+Math.Cos(a)*215*k,88+Math.Sin(a)*165*k-94*k+174*k*k);
                dc.DrawEllipse(Art.Solid(Art.Fade(Art.Rgb(i%2==0?0xFFDC87:0xFFA8E6),1-k)),null,p,5,7);
            }
        }
    }
}
}

