using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Forms=System.Windows.Forms;
namespace Aven {
partial class Main {
    void NavigateIfFull(int i){if(!mini&&modal==null)Navigate(i);}
    bool Paused{get{return prefs!=null&&prefs.ResumeAt>0&&!Running&&!Scanning;}}
    DateTime connected=DateTime.UtcNow;
    string Watch(){
        var t=Paused?new DateTime(prefs.ResumeAt,DateTimeKind.Utc)-DateTime.UtcNow:DateTime.UtcNow-connected;
        if(t.Ticks<0)t=TimeSpan.Zero;
        return ((int)t.TotalHours).ToString("00")+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00");
    }
    void MarkConnection(){
        connected=DateTime.UtcNow;
        if(!Running)return;
        if(status.ConnectedAt>0&&status.ConnectedAt<DateTime.MaxValue.Ticks)connected=new DateTime(status.ConnectedAt,DateTimeKind.Utc);
        else if(status.WinPid>0)try{using(var p=Process.GetProcessById(status.WinPid))connected=p.StartTime.ToUniversalTime();}catch{}
    }
    void ClearPause(){
        if(prefs.ResumeAt==0)return;
        prefs.ResumeAt=0;prefs.PauseSession="";prefs.Save();
    }
    void AfterPause(int minutes){
        prefs.ResumeAt=DateTime.UtcNow.AddMinutes(minutes).Ticks;
        prefs.PauseSession=status.Id;prefs.Save();if(prefs.Motion)mascot.React("sleep");UpdateCheck();Display();
        Notify("Пауза до "+DateTime.Now.AddMinutes(minutes).ToString("HH:mm")+". Оставьте AVEN в трее для автоматического включения.");
    }
    async void PauseFor(int minutes){
        if(!Running||busy||Scanning)return;
        if(PendingSettings){Notify("Сначала примените изменения. Тогда таймер вернёт текущее подключение.");return;}
        if(status.Service){Admin("stop",()=>AfterPause(minutes));return;}
        BeginOperation();
        try{await HaltWorker();status=await System.Threading.Tasks.Task.Run(()=>Data.Current());AfterPause(minutes);}catch(Exception e){Notify(e.Message,true);}
        finally{busy=false;Display();}
    }
    void ResumeDue(){
        if(prefs.ResumeAt<=0||busy)return;
        if(Running||Scanning||external||!string.IsNullOrEmpty(status.Id)&&prefs.PauseSession!=status.Id){ClearPause();return;}
        if(DateTime.UtcNow.Ticks>=prefs.ResumeAt){ClearPause();StartTask("start",true);}
    }
    static readonly int[] Durations={5,15,30,60};
    void PauseMenu(){
        if(Paused){ClearPause();Display();Notify("Автоматическое включение отменено.");return;}
        Popup("Поставить на паузу",Durations.Select(n=>new Command("На "+n+" мин","pause",()=>PauseFor(n))).ToList(),false);
    }
    void TrayExtras(Forms.ContextMenuStrip menu){
        menu.Items.Add("Открыть VPN",null,(o,e)=>Safe(()=>{Reveal();Navigate(VpnTab);}));
        var vpnStop=menu.Items.Add("Отключить VPN",null,(o,e)=>Safe(PowerVpn));
        menu.Opening+=delegate{vpnStop.Visible=VpnOn||vpnWork!=null;vpnStop.Text=vpnWork==null?"Отключить VPN":"Отменить действие VPN";};
        menu.Items.Add("Открыть мини-окно",null,(o,e)=>Safe(()=>Compact(true)));
        menu.Items.Add("Проверить Discord и YouTube",null,(o,e)=>MeasureNow(true));
        proxyMenu=new Forms.ToolStripMenuItem("Отключить прокси Windows"){Visible=false};
        proxyMenu.Click+=delegate{Safe(DisableWindowsProxy);};menu.Items.Add(proxyMenu);
        var pauseMenu=new Forms.ToolStripMenuItem("Пауза");
        foreach(var n in Durations){int m=n;pauseMenu.DropDownItems.Add(m+" мин",null,(o,e)=>PauseFor(m));}
        menu.Items.Add(pauseMenu);
        var profiles=new Forms.ToolStripMenuItem("Профили");
        menu.Items.Add(profiles);
        var cancelPause=menu.Items.Add("Отменить таймер",null,(o,e)=>Safe(()=>{ClearPause();Display();}));
        menu.Opening+=delegate{
            pauseMenu.Enabled=Running&&!busy;cancelPause.Visible=Paused;
            profiles.Enabled=!Scanning&&!busy&&prefs.Profiles.Count>0;
            var oldItems=profiles.DropDownItems.Cast<Forms.ToolStripItem>().ToArray();profiles.DropDownItems.Clear();foreach(var old in oldItems)old.Dispose();
            foreach(var x in prefs.Profiles){
                var preset=x;
                profiles.DropDownItems.Add(preset.Name,null,(o,e)=>Safe(()=>LoadPreset(preset)));
            }
        };
        menu.Items.Add("Экспресс-подбор",null,(o,e)=>Safe(()=>StartTask("fast")));
    }

    class Command {
        public string Name,Icon,FlagCode;
        public Action Run;
        public Command(string title,string icon,Action run){Name=title;Icon=icon;Run=run;}
    }
    Grid modal;
    Action closeModal;
    void ShowOverlay(Border box){
        modal=new Grid{Background=B("#AC080910")};Grid.SetColumnSpan(modal,3);modal.Children.Add(box);shell.Children.Add(modal);
        modal.MouseLeftButtonDown+=(o,e)=>{if(e.OriginalSource==modal)closeModal();};
        var last=Keyboard.FocusedElement;
        closeModal=()=>{shell.Children.Remove(modal);modal=null;closeModal=null;if(last!=null)Keyboard.Focus(last);};
    }
    void Popup(string label,List<Command> entries,bool searchBox){
        if(mini)Compact(false);
        if(closeModal!=null)closeModal();
        if(!sim&&!IsVisible)Reveal();
        var list=Stack();
        var filter=Input("");filter.Visibility=searchBox?Visibility.Visible:Visibility.Collapsed;
        filter.Tag="Команда, профиль или стратегия";filter.ToolTip="Введите название команды или профиля";
        if(entries.Any(item=>item.FlagCode!=null))filter.Tag=filter.ToolTip="Название страны";
        var pane=Stack(Pair(T(label,19,Fg,true),Btn("",()=>closeModal(),"close",false,true)),Below(filter,searchBox?10:0));
        var viewport=new ScrollViewer{MaxHeight=Math.Min(345,Math.Max(200,ActualHeight-260)),Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        pane.Children.Add(Below(viewport,11));
        var box=Card(pane,18,16);box.Width=480;box.VerticalAlignment=VerticalAlignment.Center;box.HorizontalAlignment=HorizontalAlignment.Center;box.BorderBrush=B("#50505E");
        ShowOverlay(box);
        List<Button> matches=new List<Button>();List<Command> visible=new List<Command>();int pos=0;
        Action highlight=()=>{for(int j=0;j<matches.Count;j++)matches[j].Background=j==pos?B("#414150"):Brushes.Transparent;if(matches.Count>0)matches[pos].BringIntoView();};
        Action<Command> execute=item=>{closeModal();Safe(item.Run);};
        Action render=()=>{
            matches.Clear();list.Children.Clear();pos=0;
            visible=entries.Where(x=>x.Name.IndexOf(filter.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            foreach(var item in visible){
                var capture=item;
                var b=Btn(item.Name,()=>execute(capture),item.Icon,false,true);
                if(item.FlagCode!=null)b.Content=Pair(Flag(item.FlagCode),T(item.Name),12,true);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Padding=Pad(11,10);
                matches.Add(b);list.Children.Add(b);
            }
            if(matches.Count==0)list.Children.Add(T("Команд не найдено",14,Mute));
            highlight();
        };
        modal.PreviewKeyDown+=(o,e)=>{
            if(e.Key==Key.Tab){e.Handled=true;return;}
            if(visible.Count==0)return;
            if(e.Key==Key.Up||e.Key==Key.Down){pos=(pos+visible.Count+(e.Key==Key.Up?-1:1))%visible.Count;highlight();e.Handled=true;}
            if(e.Key==Key.Enter){var pick=visible[pos];e.Handled=true;execute(pick);}
        };
        filter.TextChanged+=delegate{render();};
        render();if(searchBox)filter.Focus();else matches[0].Focus();Appear(box);
    }
    void Commands(){
        var actions=new List<Command>{
            new Command("Проверить YouTube и Discord","Диагностика",()=>MeasureNow(true)),
            new Command("Мини-окно поверх других окон","mini",()=>Compact(true)),
            new Command("Включить автоматический режим","scan",()=>{
                Data.Check(!busy&&!Scanning,"Дождитесь окончания операции.");
                if(!c.Automatic){Remember();c.Automatic=true;Save();}
                Navigate(0);StartTask("start");
            }),
            new Command("Экспресс-подбор   ·   "+PickFast().Length,"bolt",()=>StartTask("fast")),
            new Command("Найти лучший обход","scan",()=>StartTask("scan")),
            new Command("Обновить Zapret","Обновления",()=>UpdateNow(false))};
        if(proxyOn==true)actions.Add(new Command("Отключить ручной прокси Windows","warning",DisableWindowsProxy));
        if(vpnWork==null)actions.Add(new Command(VpnOn?"Отключить VPN":"Подключить VPN","VPN",()=>{Navigate(VpnTab);PowerVpn();}));
        if(Running)foreach(int n in Durations){int duration=n;actions.Add(new Command("Пауза на "+n+" мин","pause",()=>PauseFor(duration)));}
        for(int i=0;i<Pages.Length;i++){int j=i;actions.Add(new Command(Pages[j],Pages[j],()=>Navigate(j)));}
        foreach(var item in prefs.Profiles){var preset=item;actions.Add(new Command("Профиль · "+item.Name,"Профили",()=>LoadPreset(preset)));}
        foreach(var name in pack.Strategies){string s=name;actions.Add(new Command("Включить "+Package.Label(s),"play",()=>ChooseStrategy(s)));}
        Popup("Быстрые команды",actions,true);
    }
    void Hotkeys(object sender,KeyEventArgs e){
        if(recordShortcut!=null){CaptureShortcut(e);return;}
        if(e.Key==Key.Escape){
            if(closeModal!=null){closeModal();e.Handled=true;}
            else if(mini){Compact(false);e.Handled=true;}
            return;
        }
        if(Keyboard.Modifiers!=ModifierKeys.Control)return;
        if(e.Key==Key.K){if(closeModal!=null)closeModal();else Commands();e.Handled=true;}
        if(e.Key==Key.M&&modal==null){Compact(!mini);e.Handled=true;}
        if(e.Key==Key.R&&modal==null){MeasureNow(true);e.Handled=true;}
    }
    bool mini;
    Flame tiny,previewPet;
    TextBlock miniTitle,miniLine;
    Button miniSwitch;
    Rect oldRect;
    bool wasMax;
    void Compact(bool on){
        if(mini==on){if(!sim){Show();Activate();}return;}
        if(!IsVisible&&!sim)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        if(on){
            wasMax=WindowState==WindowState.Maximized;WindowState=WindowState.Normal;
            oldRect=new Rect(double.IsNaN(Left)?0:Left,double.IsNaN(Top)?0:Top,Width,Height);
            mini=true;MinWidth=0;MinHeight=0;ResizeMode=ResizeMode.NoResize;
            Topmost=true;Width=358;Height=112;
            var bounds=SystemParameters.WorkArea;Left=bounds.Right-Width-18;Top=bounds.Bottom-Height-18;
            tiny=new Flame{Width=94,Height=92,Cursor=Cursors.Hand};LinkPet(tiny);
            miniTitle=T("",15,Fg,true);miniLine=T("",12,Mute);
            var expand=TinyButton("expand","Развернуть  ·  Esc",()=>Compact(false));
            var hide=TinyButton("minus","Свернуть в трей",()=>{Compact(false);Hide();});
            miniSwitch=Btn("",Power,"power",false,true);miniSwitch.Padding=Pad(10,8);
            var right=Stack(H(expand,hide),miniSwitch);
            var center=Stack(miniTitle,Below(miniLine,6));center.VerticalAlignment=VerticalAlignment.Center;
            var baseCard=Card(Pair(tiny,Pair(center,right,5),4,true),8,4);
            baseCard.Background=B("#191B24");baseCard.CornerRadius=new CornerRadius(14);
            baseCard.MouseLeftButtonDown+=(o,e)=>{if(!tiny.IsMouseOver&&!right.IsMouseOver&&e.LeftButton==MouseButtonState.Pressed){if(e.ClickCount==2)Compact(false);else DragMove();}};
            Content=baseCard;SetupPet(tiny);tiny.Green=tiny.Happy=Running?1:0;MiniState();Appear(baseCard);
        }else{
            mini=false;Topmost=false;ResizeMode=ResizeMode.CanResize;
            MinWidth=895;MinHeight=625;Width=oldRect.Width;Height=oldRect.Height;Left=oldRect.Left;Top=oldRect.Top;
            Content=shell;tiny=null;if(wasMax)WindowState=WindowState.Maximized;
            UpdateCheck();Display();
        }
        if(!sim)Activate();
    }
    void MiniState(){
        if(!mini)return;
        miniTitle.Text=Scanning?"Идёт подбор":Running?(status.Automatic?"Авто · ":"")+Package.Label(status.Name):Paused?"Пауза":"Zapret выключен";
        miniLine.Text=Scanning?status.Done+" из "+status.Total:Running?"В сети   ·   "+Watch():Paused?"Осталось   "+Watch():"AVEN ZAPRET";
        miniSwitch.IsEnabled=!busy;
        var tag=Scanning?"Стоп":Running?"Выкл.":"Вкл.";
        if(!tag.Equals(miniSwitch.Tag)){miniSwitch.Tag=tag;miniSwitch.Content=Caption(tag,"power",Running?Mint:Accent,12);}
    }
    Button TinyButton(string icon,string tip,Action handler){
        var b=Btn("",handler,icon,false,true);b.ToolTip=tip;b.Padding=Pad(9,8);return b;
    }
    void Appear(FrameworkElement el){
        if(sim||!prefs.Motion||!WindowShown)return;
        var motion=new TranslateTransform(0,0);el.RenderTransform=motion;
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        motion.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(10,0,TimeSpan.FromMilliseconds(225)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        el.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(165)){FillBehavior=FillBehavior.Stop});
    }
}
}


