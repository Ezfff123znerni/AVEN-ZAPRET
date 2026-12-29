using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Windows.Shell;
namespace Aven {
partial class Main:Window {
    public const string Fg="#F4F5FA",Mute="#A8AABA",Accent="#C2B2FF",PanelBg="#20212A",Line="#333541",Soft="#313136",Mint="#8CEACB";
    public static Color ColorOf(string s){return (Color)ColorConverter.ConvertFromString(s);}
    public static SolidColorBrush B(string s){return new SolidColorBrush(ColorOf(s));}
    static Thickness Pad(double x,double y){return new Thickness(x,y,x,y);}
    static Thickness Gap(double n){return new Thickness(0,n,0,0);}
    static T Below<T>(T el,double y) where T:FrameworkElement{el.Margin=Gap(y);return el;}
    static StackPanel Stack(params UIElement[] things){var s=new StackPanel();foreach(var el in things)if(el!=null)s.Children.Add(el);return s;}
    static StackPanel H(params UIElement[] things){var s=Stack(things);s.Orientation=Orientation.Horizontal;s.VerticalAlignment=VerticalAlignment.Center;return s;}
    static Grid Pair(FrameworkElement left,FrameworkElement right,double space=14,bool fixedLeft=false){
        var row=new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=fixedLeft?GridLength.Auto:new GridLength(1,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(space)});
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=fixedLeft?new GridLength(1,GridUnitType.Star):GridLength.Auto});
        Grid.SetColumn(right,2);row.Children.Add(left);row.Children.Add(right);return row;
    }
    static TextBlock T(string s,double size=14,string color=Fg,bool bold=false) {
        return new TextBlock{Text=s,FontSize=size,Foreground=B(color),TextWrapping=TextWrapping.Wrap,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center};
    }
    static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{
        {"Профили","M3 7 L12 2 L21 7 L12 12 Z M3 12 L12 17 L21 12 M3 17 L12 22 L21 17"},
        {"Мониторинг","M3 16 L7 10 L12 14 L18 5 L21 8 M3 3 V20 H21"},
        {"Рейтинг","M7 3 H17 V9 C17 16 7 16 7 9 Z M7 5 H3 V7 Q3 11 7 11 M17 5 H21 V7 Q21 11 17 11 M12 14 V20 M7 21 H17"},
        {"Огонёк","M12 2 Q11 9 6 10 L5 7 Q0 16 8 21 Q16 24 20 17 Q23 10 12 2 Z M9 15 V16 M15 15 V16"},
        {"warning","M10.4 4 Q12 1 13.6 4 L22 19 Q23 21 20.6 21 H3.4 Q1 21 2 19 Z M12 9 V14 M12 17 V17.25"},
        {"bolt","M14 2 L4 14 H11 L10 22 L20 9 H13 Z"},
        {"pause","M7 5 H9 V19 H7 Z M15 5 H17 V19 H15 Z"},
        {"star","M12 2 L15 8.5 L22 9.5 L17 14.5 L18 21 L12 18 L6 21 L7 14.5 L2 9.5 L9 8.5 Z"},
        {"undo","M9 5 L3 11 L9 17 M4 11 H15 Q21 11 21 18"},
        {"mini","M3 4 H21 V20 H3 Z M12 12 H21 V20 H12 Z"},
        {"expand","M4 10 V4 H10 M14 4 H20 V10 M4 14 V20 H10 M14 20 H20 V14"},
        {"save","M12 3 V15 M7 10 L12 15 L17 10 M4 15 V20 H20 V15"},
        {"copy","M8 8 H20 V21 H8 Z M4 16 H3 V3 H15 V4"},
        {"video","M5 5 H19 Q22 5 22 8 V16 Q22 19 19 19 H5 Q2 19 2 16 V8 Q2 5 5 5 M10 9 L15 12 10 15 Z"},
        {"voice","M4 11 V13 M8 7 V17 M12 3 V21 M16 6 V18 M20 10 V14"},
        {"command","M9 9 H15 V6 A3 3 0 1 1 18 9 H15 V15 H18 A3 3 0 1 1 15 18 V15 H9 V18 A3 3 0 1 1 6 15 H9 V9 H6 A3 3 0 1 1 9 6 Z"},
        {"Главная","M3 10 L12 2.8 21 10 V19 Q21 21 19 21 H15 V14 H9 V21 H5 Q3 21 3 19 Z"},
        {"Исключения","M12 2 L20 5 V11 Q20 18 12 22 Q4 18 4 11 V5 Z M9 12 H15"},
        {"Фильтры","M3 6 H8 M12 6 H21 M3 12 H14 M18 12 H21 M3 18 H6 M10 18 H21 M8 6 A2 2 0 1 1 12 6 A2 2 0 1 1 8 6 M14 12 A2 2 0 1 1 18 12 A2 2 0 1 1 14 12 M6 18 A2 2 0 1 1 10 18 A2 2 0 1 1 6 18"},
        {"Диагностика","M2 12 H7 L10 3 L14 21 L17 12 H22"},
        {"Настройки","M9 4 L10 2 H14 L15 4 17 5 19 5 21 8 20 10 20 14 21 16 19 19 16 19 15 20 14 22 10 22 9 20 7 19 5 19 3 16 4 14 4 10 3 8 5 5 7 5 Z M8.7 12 A3.3 3.3 0 1 1 15.3 12 A3.3 3.3 0 1 1 8.7 12"},
        {"Обновления","M3 10 A9 9 0 0 1 18 5 L21 8 M21 3 V8 H16 M21 14 A9 9 0 0 1 6 19 L3 16 M3 21 V16 H8"},
        {"power","M12 2 V12 M6 5.5 A9 9 0 1 0 18 5.5"},
        {"scan","M10 3 C10 9 8 11 2 11 C8 11 10 13 10 20 C10 13 12 11 18 11 C12 11 10 9 10 3 Z M19 2 V7 M16.5 4.5 H21.5 M19 16 V21 M16.5 18.5 H21.5"},
        {"add","M4 12 H20 M12 4 V20"},{"check","M4 12 L9 17 L20 6"},{"close","M5 5 L19 19 M19 5 L5 19"},{"minus","M4 12 H20"},
        {"max","M5 5 H19 V19 H5 Z"},{"arrow","M9 5 L16 12 L9 19"},
        {"play","M6 4 L20 12 6 20 Z"},{"stop","M5 5 H19 V19 H5 Z"},
        {"down","M12 2 V15 M7 10 L12 15 17 10 M3 15 V20 H21 V15"}
    };
    static FrameworkElement IconShape(string key,string color,double side=19){
        var p=new System.Windows.Shapes.Path{Data=Geometry.Parse(Paths[key]),Stroke=B(color),StrokeThickness=1.8,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
        var c=new Canvas{Width=24,Height=24};c.Children.Add(p);
        return new Viewbox{Child=c,Width=side,Height=side,VerticalAlignment=VerticalAlignment.Center};
    }
    static object Caption(string label,string icon,string color,double size=14){
        if(icon=="")return label;
        var sym=IconShape(icon,color,size+4);
        if(label=="")return sym;
        sym.Margin=new Thickness(0,0,10,0);
        return H(sym,T(label,size,color,true));
    }
    Button Btn(string label,Action action,string icon="",bool primary=false,bool bare=false,bool animateScale=true) {
        string fg=primary?"#1E1A2A":Fg;
        var b=new Button{Content=Caption(label,icon,fg),VerticalAlignment=VerticalAlignment.Center,Foreground=B(fg)};
        if(primary||bare){b.Background=primary?B(Accent):Brushes.Transparent;b.BorderThickness=new Thickness(0);}
        if(!sim&&animateScale){
            var scale=new ScaleTransform(1,1);b.RenderTransform=scale;b.RenderTransformOrigin=new Point(.5,.5);
            Action<double> pulse=n=>{
                if(!prefs.Motion)return;
                var zoom=new System.Windows.Media.Animation.DoubleAnimation(n,TimeSpan.FromMilliseconds(125));
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);scale.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
            };
            b.MouseEnter+=delegate{pulse(1.025);};b.MouseLeave+=delegate{pulse(1);};
            b.PreviewMouseDown+=delegate{pulse(.96);};b.PreviewMouseUp+=delegate{pulse(1);};
        }
        b.Click+=(o,e)=>Safe(action);return b;
    }
    static Border Card(UIElement child,double px=21,double py=18){
        return new Border{Child=child,Background=B(PanelBg),BorderBrush=B(Line),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=Pad(px,py)};
    }
    static Border Rule(){return new Border{Height=1,Background=B(Line),Margin=Pad(0,15)};}
    static FrameworkElement Row(string title,string hint,FrameworkElement control){
        var label=Stack(T(title,15,Fg,true),hint.Length==0?null:Below(T(hint,13,Mute),4));label.VerticalAlignment=VerticalAlignment.Center;
        return Pair(label,control,22);
    }
    static ComboBox Combo(string[] names,int index=0,double width=0){
        var b=new ComboBox{ItemsSource=names,SelectedIndex=Math.Max(0,index),VerticalAlignment=VerticalAlignment.Center};
        if(width>0)b.Width=width;return b;
    }
    static TextBox Input(string s,double height=0){
        var box=new TextBox{Text=s,VerticalContentAlignment=height>0?VerticalAlignment.Top:VerticalAlignment.Center,AcceptsReturn=height>0,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=height>0?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled};
        if(height>0)box.Height=height;return box;
    }
    CheckBox Switch(bool yes,Action<bool> changed){
        var b=new CheckBox{IsChecked=yes};b.Click+=delegate{Safe(()=>changed(b.IsChecked==true));};return b;
    }
    static Border Dot(string color,double side=8){return new Border{Width=side,Height=side,CornerRadius=new CornerRadius(side),Background=B(color),Margin=new Thickness(0,2,9,0)};}
    static FrameworkElement Captioned(string title,FrameworkElement control){return Stack(T(title,13,Mute,true),Below(control,8));}
    new static Border Tag(string title,string color=Accent){return new Border{Child=T(title,12,color,true),CornerRadius=new CornerRadius(7),Padding=Pad(10,4),Background=B("#34323F"),VerticalAlignment=VerticalAlignment.Center};}
    void Section(string title){body.Children.Add(Below(T(title,17,Fg,true),20));}
    void Add(FrameworkElement el,double gap=12){body.Children.Add(Below(el,gap));}
    void Intro(string title){Add(T(title,14,Mute),0);}
    static ImageSource Logo(bool on=false){
        using(var m=new MemoryStream(Data.Resource(on?"active.ico":"app.ico"))){var icon=new IconBitmapDecoder(m,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);return icon.Frames.OrderByDescending(x=>x.Width).First();}
    }
    void Layout(){
        Title=Data.Product;MinWidth=895;MinHeight=625;Width=Math.Min(1110,SystemParameters.WorkArea.Width-36);Height=Math.Min(800,SystemParameters.WorkArea.Height-30);
        Foreground=B(Fg);Background=B("#14151D");FontFamily=new FontFamily("Segoe UI");FontSize=14;Icon=Logo();
        PreviewKeyDown+=Hotkeys;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;WindowStyle=WindowStyle.None;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        Resources=(ResourceDictionary)XamlReader.Parse(Data.Text("style.xaml"));
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(6),GlassFrameThickness=new Thickness(1),CornerRadius=new CornerRadius(14),UseAeroCaptionButtons=false});
        var left=new DockPanel{Background=B("#101118"),LastChildFill=true};
        mascot=new Flame{Width=146,Height=113,HorizontalAlignment=HorizontalAlignment.Center,Cursor=Cursors.Hand};LinkPet(mascot);
        var word=T("AVEN ZAPRET",16,Fg,true);word.HorizontalAlignment=HorizontalAlignment.Center;
        var brand=Stack(mascot,Below(word,2));brand.Margin=new Thickness(0,10,0,18);DockPanel.SetDock(brand,Dock.Top);
        word.MouseLeftButtonDown+=(o,e)=>DragMove();left.Children.Add(brand);
        var bot=Stack();bot.Margin=new Thickness(13,0,13,22);DockPanel.SetDock(bot,Dock.Bottom);left.Children.Add(bot);
        var nav=Stack();nav.Margin=new Thickness(13,0,4,0);left.Children.Add(new ScrollViewer{Content=nav,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        for(int i=0;i<Pages.Length;i++){
            int idx=i;var b=Btn("",()=>Navigate(idx),"",false,true);b.Height=41;b.Margin=Gap(3);b.Padding=Pad(13,0);b.HorizontalContentAlignment=HorizontalAlignment.Left;
            tabs.Add(b);
        }
        foreach(int i in new[]{0,6,7,8,1,2,3})nav.Children.Add(tabs[i]);
        foreach(int i in new[]{9,4,5})bot.Children.Add(tabs[i]);
        var right=new DockPanel();
        var bar=new Grid{Height=40,Background=Brushes.Transparent};
        bar.MouseLeftButtonDown+=(o,e)=>{if(e.ClickCount==2)Maximize();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();};
        var commands=H();commands.HorizontalAlignment=HorizontalAlignment.Right;commands.Margin=new Thickness(0,3,8,0);
        foreach(var name in new[]{"minus","max","close"}){
            string key=name;var cmd=Btn("",()=>{if(key=="minus")WindowState=WindowState.Minimized;else if(key=="max")Maximize();else Close();},key,false,true);
            cmd.Padding=Pad(11,7);cmd.ToolTip=key=="minus"?"Свернуть":key=="max"?"Развернуть":"Свернуть в трей";commands.Children.Add(cmd);
        }
        bar.Children.Add(commands);DockPanel.SetDock(bar,Dock.Top);right.Children.Add(bar);
        heading=T("",27,Fg,true);
        refresh=Btn("Обновить",()=>UpdateNow(false),"Обновления",false,true);refresh.Padding=Pad(12,9);
        var palette=Btn("Ctrl + K",Commands,"command",false,true);palette.ToolTip="Быстрые команды";palette.Padding=Pad(10,9);
        var compact=TinyButton("mini","Мини-окно  ·  Ctrl + M",()=>Compact(true));
        var head=Pair(heading,H(palette,compact,new Border{Height=18,Width=1,Background=B(Line),Margin=Pad(7,0)},refresh));head.Margin=new Thickness(32,0,23,15);DockPanel.SetDock(head,Dock.Top);right.Children.Add(head);
        proxyBanner=BuildProxyBanner(false);proxyBanner.Visibility=Visibility.Collapsed;
        proxyBanner.Margin=new Thickness(32,0,41,14);DockPanel.SetDock(proxyBanner,Dock.Top);right.Children.Add(proxyBanner);
        notice=T("",13,Fg,true);var closer=Btn("",()=>toast.Visibility=Visibility.Collapsed,"close",false,true);closer.Padding=Pad(4,3);
        toast=Card(Pair(notice,closer),14,9);toast.Visibility=Visibility.Collapsed;toast.Margin=new Thickness(26,0,30,18);toast.VerticalAlignment=VerticalAlignment.Bottom;toast.BorderBrush=B("#575269");toast.Background=B("#312F41");
        body=Stack();body.Margin=new Thickness(32,0,24,23);scroll=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Visible,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        right.Children.Add(scroll);left.Width=218;
        shell=Pair(left,right,0,true);Grid.SetColumn(toast,2);shell.Children.Add(toast);Content=shell;
        StateChanged+=delegate{shell.Margin=WindowState==WindowState.Maximized?new Thickness(7):new Thickness(0);};
    }
    void Maximize(){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
}
}



