using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aven {
partial class Orbit {
    public bool Snow;
    public int Hue;
    double seconds,blast=-10;
    public void Burst(){blast=seconds;InvalidateVisual();}
    static readonly int[] Tints={0x80F3D0,0xF5A7E9,0x8FCFFF,0xFFD096};
    public Color Tint {get{return Art.Rgb(Tints[Hue]);}}
    public Color Tone{get{return Art.Mix(Art.Rgb(0xbca6ff),Tint,Green);}}
    static readonly double[] seeds=MakeSeeds();
    static double[] MakeSeeds(){
        var values=new double[1028];
        for(int i=0;i<values.Length;i++){double n=Math.Sin(i*12.98+2.55)*43758.54;values[i]=n-Math.Floor(n);}
        return values;
    }
    static double Seed(int i){return seeds[i];}
    DrawingGroup hills;
    void BuildHills(double w,double h){
        hills=new DrawingGroup();
        using(var dc=hills.Open()){
            for(int j=0;j<2;j++){
                var hill=new StreamGeometry();
                using(var g=hill.Open()){
                    g.BeginFigure(new Point(.3*w,h+2),true,true);
                    for(int i=0;i<=105;i++){
                        double f=i/105.0,u=w*(.3+.71*f);
                        double rise=(.34+.4*Seed(j+9+i/13))*(j==0?63:36)*Math.Min(1,4*f);
                        double a=Math.Abs(i%13-6.5)/6.5;
                        g.LineTo(new Point(u,h-rise*(1-.53*a)+5*Seed(i+j*75)),true,false);
                    }
                    g.LineTo(new Point(w+5,h+2),true,false);
                }
                dc.DrawGeometry(Art.Solid(Art.Fade(Art.Rgb(j==0?0x171C30:0x101626),j==0?.42:.57)),null,hill);
            }
        }
        hills.Freeze();
    }
    static readonly StreamGeometry[,] arcs=MakeArcs();
    static StreamGeometry[,] MakeArcs(){
        var output=new StreamGeometry[2,2];
        for(int side=0;side<2;side++)for(int i=0;i<2;i++){
            bool front=side==1;
            double major=i==0?108:119,minor=i==0?27:33;
            var arc=new StreamGeometry();
            using(var g=arc.Open()){
                g.BeginFigure(new Point(-major,0),false,false);
                g.ArcTo(new Point(major,0),new Size(major,minor),0,false,front?SweepDirection.Counterclockwise:SweepDirection.Clockwise,true,false);
            }
            arc.Freeze();output[side,i]=arc;
        }
        return output;
    }
    void Sky(DrawingContext dc,double w,double h,Point center){
        double t=seconds;
        var baseSky=new LinearGradientBrush{StartPoint=new Point(.05,.4),EndPoint=new Point(.97,.7)};
        var tone=Tone;
        baseSky.GradientStops.Add(new GradientStop(Art.Mix(0x232136,0x1D2831,Green),0));
        baseSky.GradientStops.Add(new GradientStop(Art.Rgb(0x1B2034),.48));
        baseSky.GradientStops.Add(new GradientStop(Art.Mix(Art.Rgb(0x0C101A),tone,.20),1));
        dc.DrawRectangle(baseSky,null,new Rect(0,0,w,h));
        var haze=new RadialGradientBrush(Art.Fade(tone,.25),Art.Fade(tone,0));
        dc.DrawEllipse(haze,null,center,310,210);
        for(int i=0;i<70;i++){
            double x=w*(.34+.67*Seed(i)),y=h*Seed(i+71);
            double amp=.18+.49*(.5+.5*Math.Sin(t*1.6+i*7.39)),r=Seed(i+170)*1.02+.27;
            dc.DrawEllipse(Art.Solid(Art.Fade(i%4==0?tone:Art.Rgb(0xFFFFFF),amp)),null,new Point(x,y),r,r);
        }
        // Two independent curtains of light drifting over a dark horizon.
        for(int j=0;j<2;j++){
            var hue=j==1?tone:Art.Mix(tone,Colors.White,.22);
            var brush=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            brush.GradientStops.Add(new GradientStop(Art.Fade(hue,0),0));
            brush.GradientStops.Add(new GradientStop(Art.Fade(hue,.47),.54));
            brush.GradientStops.Add(new GradientStop(Art.Fade(hue,j==1?.51:.23),1));
            var curtain=new StreamGeometry();
            using(var g=curtain.Open()){
                for(int n=0;n<28;n++){
                    double f=n/27.0,dy=Math.Sin(t*.9+j*2+f*.9)*15;
                    g.BeginFigure(new Point(w*.2,h*.95+23*f),false,false);
                    g.BezierTo(new Point(.48*w,h+dy-125*f+90*j),new Point(w*.58,h*(.12+j*.2)+dy-45*f),new Point(w*.7,h*(.48+j*.18)+dy-f*22),true,false);
                    g.BezierTo(new Point(.85*w,h+dy-95*f),new Point(.9*w,-17+dy+f*148),new Point(w+10,h*(.18+f*.53+j*.17)),true,false);
                }
            }
            dc.DrawGeometry(null,new Pen(brush,.72),curtain);
        }
        dc.DrawDrawing(hills);
        if(Snow)for(int i=0;i<33;i++){
            double x=w*(.41+.6*Seed(i+223))+Math.Sin(i*3+t*.75)*12;
            double y=((h*Seed(i+672)+t*(6+13*Seed(i+994)))%(h+6))-3;
            double r=.6+1.05*Seed(i+441);
            dc.DrawEllipse(Art.Solid(Art.Fade(Art.Rgb(0xffffff),.57)),null,new Point(x,y),r,r);
        }
    }
    void Rings(DrawingContext dc,bool front){
        double t=seconds;
        dc.PushTransform(new RotateTransform(-18+3*Math.Sin(.4*t)));
        for(int i=0;i<2;i++){
            double major=i==0?108:119,minor=i==0?27:33;
            var arc=arcs[front?1:0,i];
            var tint=i==0?Tone:Art.Mix(Tone,Colors.White,.38);
            dc.DrawGeometry(null,Art.Stroke(Art.Fade(tint,i==0?.49:.19),i==0?1.15:.8),arc);
            double a=Phase*(i==0?2.45:-1.85)+i*2.7+.3;
            if((Math.Sin(a)>0)!=front)continue;
            for(int j=0;j<19;j++){
                double q=a-j*.016*(i==0?1:-1);
                var pt=new Point(major*Math.Cos(q),minor*Math.Sin(q));double k=1-j/19.0;
                dc.DrawEllipse(Art.Solid(Art.Fade(tint,k*.74)),null,pt,k*1.9,k*1.9);
                if(j==0){dc.DrawEllipse(new RadialGradientBrush(Art.Fade(tint,.88),Art.Fade(tint,0)),null,pt,12,12);dc.DrawEllipse(Brushes.White,null,pt,2.8,2.8);}
            }
        }
        dc.Pop();
        double v=(seconds-blast)/1.45;
        if(!front||v<0||v>=1)return;
        for(int j=0;j<36;j++){
            double phi=j*2.4,r=43+v*(92+Seed(j)*86);
            var at=new Point(r*Math.Cos(phi),r*Math.Sin(phi)+30*v*v);
            dc.DrawLine(Art.Stroke(Art.Fade(j%2==0?Tone:Colors.White,1-v),2),at,new Point(at.X+6*Math.Cos(phi),at.Y+6*Math.Sin(phi)));
        }
        dc.DrawEllipse(null,Art.Stroke(Art.Fade(Tone,.7*(1-v)),2),new Point(),72+95*v,72+95*v);
    }
}
partial class Main {
    void LinkPet(Flame f){
        f.Hat=prefs.Hat;f.Hue=prefs.Hue;
        f.MouseLeftButtonDown+=(o,e)=>{if(prefs.Motion){f.Tap();if(orbit!=null)orbit.Burst();}e.Handled=true;};
        f.MouseRightButtonUp+=(o,e)=>{Navigate(9);e.Handled=true;};
    }
    void Celebrate(){
        if(!prefs.Motion)return;
        mascot.React("win");if(tiny!=null)tiny.React("win");if(previewPet!=null)previewPet.React("win");if(orbit!=null)orbit.Burst();
    }
    void SetupPet(Flame f){
        if(f==null)return;
        f.Hat=prefs.Hat;f.Hue=prefs.Hue;
        f.Searching=Scanning||measuring||checking;
        f.Worried=status.Phase=="error"||warned[0]||warned[1];
        f.Snooze=Paused;
        if(!prefs.Motion){f.Happy=f.Green=Running?1:0;f.Pet=f.Lean=f.GazeX=f.GazeY=0;f.Blink=0;f.Hop=0;f.Reaction="";f.ResetNap();f.InvalidateVisual();}
    }
    void AnimatePet(Flame f,Position p,double dt){
        if(f==null||!f.IsVisible||PresentationSource.FromVisual(f)==null)return;
        var pt=f.PointFromScreen(new Point(p.x,p.y));
        SetupPet(f);
        f.Step(dt,Running,f.IsMouseOver,pt.X-f.ActualWidth*.5,pt.Y-f.ActualHeight*.55);
    }
    void PetPage(){
        Intro("Дайте огоньку имя, выберите образ и попробуйте разные реакции.");
        previewPet=new Flame{Height=210,Width=242,Cursor=Cursors.Hand};LinkPet(previewPet);SetupPet(previewPet);
        var petName=Input(prefs.PetName);petName.MaxLength=16;
        var saveName=Btn("Сохранить",()=>{
            string v=petName.Text.Trim();Data.Check(v!=""&&v.Length<=16,"Введите имя до 16 символов.");prefs.PetName=v;prefs.Save();Navigate(9);Notify("Теперь меня зовут "+v+"!");
        });
        var accessories=Combo(new[]{"Без аксессуаров","Новогодняя шапка","Наушники","Корона","Нимб","Скафандр"},prefs.Hat);
        var color=Combo(new[]{"Лаванда и мята","Сакура","Северный лёд","Мандарин"},prefs.Hue);
        Action style=()=>{prefs.Hat=accessories.SelectedIndex;prefs.Hue=color.SelectedIndex;prefs.Save();SetupPet(mascot);SetupPet(previewPet);previewPet.React("wink");};
        accessories.SelectionChanged+=delegate{if(!initial)Safe(style);};
        color.SelectionChanged+=delegate{if(!initial)Safe(style);};
        var props=Stack(Captioned("Имя",Pair(petName,saveName,8)),Below(Captioned("Аксессуар",accessories),11),Below(Captioned("Палитра огонька и шара",color),11));
        var stage=Stack(previewPet);stage.VerticalAlignment=VerticalAlignment.Center;
        Add(Card(Pair(stage,props,17,true)),17);
        var export=Btn("Сохранить стикеры",ExportStickers,"save",false,true);export.Padding=Pad(10,6);
        export.ToolTip="ZIP с восемью PNG и восемью анимациями APNG в вашем оформлении";
        Add(Pair(T("Настроение",17,Fg,true),export),14);
        var set=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};
        foreach(string value in new[]{"Подмигнуть|wink","Влюбиться|love","Удивиться|shock","Заснуть|sleep","Праздновать|party","В очках|cool","Задуматься|think","Звёздочки|star"}){
            string[] a=value.Split('|');string type=a[1];
            var b=Btn(a[0],()=>{
                if(!prefs.Motion){Notify("Включите анимации ниже, чтобы смотреть реакции.");return;}
                previewPet.React(type);mascot.React(type);
            });
            b.Margin=new Thickness(3);b.Padding=Pad(6,10);set.Children.Add(b);
        }
        Add(set,9);
        Add(T("Погладьте огонёк или нажмите на него четыре раза подряд. Правая кнопка открывает этот раздел. Нажатие на шар запускает фейерверк.",13,Mute),10);
        Add(Card(Stack(Row("Снег на главной","Можно оставить круглый год.",Switch(prefs.Snow,v=>{prefs.Snow=v;prefs.Save();})),Rule(),
          Row("Анимации","Огонёк, вращение шара и плавные переходы.",Switch(prefs.Motion,v=>{prefs.Motion=v;prefs.Save();SetupPet(previewPet);SetupPet(mascot);SyncFrames();})),
          Rule(),Row("Мини-окно",prefs.PetName+" и статус подключения поверх других окон.",Btn("Открыть",()=>Compact(true),"mini")))),15);
    }
}
}

