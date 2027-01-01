using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
using System.ComponentModel;
using System.Linq;
using System.ServiceProcess;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace Aven {
class Program {
    [STAThread] public static int Main(string[] args){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        try{
            if(args.Length>0&&args[0]=="--service"){ServiceBase.Run(new ZapretService());return 0;}
            if(args.Length==2&&args[0]=="--setup-ui")return Launch.Setup(args[1]);
            if(args.Length>=4&&args[0]=="--admin"){
                Launch.SelectProfile();
                return Manager.Admin(args[1],args[2],int.Parse(args[3]),args.Length>=5?args[4]:"");
            }
            if(args.Length!=1||args[0]!="--ui")return Launch.Open(args.Contains("--tray"));
            Launch.SelectProfile();
            bool first;
            using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\AVEN.Zapret.UI.2."+Launch.Sid,out first)){
                if(!first)return 0;
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var window=new Main(false);
                app.DispatcherUnhandledException+=(o,e)=>{e.Handled=true;window.Notify(e.Exception.Message,true);};
                Launch.MarkStarted(Launch.Elevated);
                Launch.CheckRequest(window.Reveal);
                app.Run();return 0;
            }
        }catch(Exception e){if(!args.Contains("--service"))MessageBox.Show(e.Message,Data.Product,MessageBoxButton.OK,MessageBoxImage.Warning);return 1;}
    }
}
partial class Main:Window {
    Options c;
    Package pack;
    State status=new State();
    Forms.NotifyIcon tray;
    System.Drawing.Icon graphic;
    DateTime nextCheck=DateTime.Now.AddSeconds(3),expire=DateTime.MinValue;
    DispatcherTimer poll;
    DateTime nextHiddenPoll=DateTime.MinValue;
    int stateRevision;
    bool readingState,readAgain;
    string trayLabel;
    bool external,busy,checking,quitting,dirty,sim;
    EventWaitHandle cancel;
    Process worker;
    string lastCheck="Проверка обновлений ещё не выполнялась.";
    string activeId="";
    bool Running{get{return status.Phase=="on";}}
    bool Scanning{get{return status.Phase=="scan"||status.Phase=="start";}}
    public Main(bool preview){
        sim=preview;Directory.CreateDirectory(Data.User);
        string error="";
        try{
            c=File.Exists(Data.Config)?Data.Parse<Options>(Data.Read(Data.Config)):new Options();c.Validate();
        }catch(Exception ex){
            if(File.Exists(Data.Config))File.Copy(Data.Config,Data.Config+".bak",true);
            c=new Options();error="Не удалось прочитать параметры. Сохранена копия settings.json.bak. "+ex.Message;
        }
        try{pack=new Package(Data.GetZip(c.Core,false),c.Core);}catch{c.Core=Data.BaseVersion;pack=new Package(Data.GetZip(c.Core,false),c.Core);error="Не удалось открыть обновление. Восстановлена встроенная сборка.";}
        c.Strategy=pack.Coerce(c.Strategy);if(c.Targets.Length==0)c.Targets=pack.Targets;
        var savedWhen=File.Exists(Data.Config)?File.GetLastWriteTimeUtc(Data.Config):DateTime.MinValue;
        if(!sim){
            if(!Manager.Installed)c.Boot=0;
            Save();
            status=Data.Current();external=!Running&&!Scanning&&Data.Legacy();
        }
        prefs=Preferences.Load(c);checks=Checkpoint.Read();ReloadRounds();MarkConnection();
        if(Running){
            activeId=status.Id;ClearPause();
            if(savedWhen<connected&&status.Report!=""&&status.Automatic==c.Automatic&&c.Id==status.Id&&pack.Strategies.Contains(status.Name)&&c.Strategy!=status.Name){
                c.Strategy=status.Name;if(!sim)Save();
            }
        }
        LoadVpn();Layout();Navigate(0);
        if(sim)return;
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Открыть AVEN ZAPRET",null,(o,e)=>Reveal());
        menu.Items.Add("Включить / выключить",null,(o,e)=>Safe(Power));
        TrayExtras(menu);
        menu.Items.Add("Найти лучший обход",null,(o,e)=>Safe(()=>StartTask("scan")));
        menu.Items.Add("Обновления AVEN",null,(o,e)=>Safe(()=>{Reveal();Navigate(4);CheckAppUpdate(true);}));
        menu.Items.Add("Обновить Flowseal",null,(o,e)=>UpdateNow(false));
        menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("Выйти",null,(o,e)=>Quit());
        using(var m=new MemoryStream(Data.Resource("app.ico")))graphic=new System.Drawing.Icon(m,32,32);
        using(var m=new MemoryStream(Data.Resource("active.ico")))enabledIcon=new System.Drawing.Icon(m,32,32);
        tray=new Forms.NotifyIcon{Icon=Running?enabledIcon:graphic,Text=Data.Product,ContextMenuStrip=menu,Visible=true};
        Motion();WatchProxy();
        StartShortcuts();
        tray.MouseClick+=(o,e)=>{if(e.Button==Forms.MouseButtons.Left)Reveal();};
        tray.BalloonTipClicked+=delegate{if(releaseBalloon){releaseBalloon=false;Safe(()=>{Reveal();Navigate(4);});}};
        Closing+=(o,e)=>{if(!quitting){e.Cancel=true;Hide();}};
        Application.Current.SessionEnding+=(o,e)=>{quitting=true;Shutdown();};
        poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};poll.Tick+=(o,e)=>Safe(Pulse);poll.Start();
        if(error!="")Notify(error,true);
    }
    void Startup(bool on) {
        Launch.Register(on);
    }
    public void Reveal(){if(mini)Compact(false);Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();Focus();}
    void Shutdown(){
        if(shortcuts!=null){shortcuts.Dispose();shortcuts=null;}
        quitting=true;if(poll!=null)poll.Stop();SyncFrames();StopWatchingProxy();EndVpn();
        if(enabledIcon!=null)enabledIcon.Dispose();
        if(cancel!=null)cancel.Set();
        FlushHistory();
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}if(graphic!=null)graphic.Dispose();
    }
    void Quit(){
        if(Paused&&!Confirm("Пока приложение закрыто, таймер не сможет включить Zapret. Выйти?"))return;
        if((Running||Scanning)&&!status.Service&&!Confirm("Закрыть AVEN ZAPRET и остановить запущенное им ядро?"))return;
        quitting=true;Shutdown();Application.Current.Shutdown();
    }
    bool Confirm(string msg){Reveal();return MessageBox.Show(this,msg,Data.Product,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}
    void Save(){Data.Save(c);}
    void Changed(bool showNotice=true){
        Save();dirty=true;
        if(!showNotice)return;
        Notify(Running||Manager.Installed?"Сохранено. Примените настройки, чтобы обновить работающую конфигурацию.":"Настройки сохранены.");
    }
    void Safe(Action a){try{a();}catch(Exception e){Notify(e.Message,true);}}
    public void Notify(string msg,bool error=false) {
        if(string.IsNullOrWhiteSpace(msg))return;
        if(msg.Length>370)msg=msg.Substring(0,367)+"…";
        notice.Text=msg;notice.Foreground=B(error?"#FFB6A9":"#E1DAFF");toast.Visibility=Visibility.Visible;expire=DateTime.Now.AddSeconds(error?14:7);
        if(error&&mascot!=null&&prefs.Motion)mascot.React("think");
        if(prefs.Motion&&WindowShown&&!mini)Appear(toast);
        if(tray!=null&&(!IsVisible||WindowState==WindowState.Minimized||mini)&&(!prefs.Quiet||error)){
            releaseBalloon=false;tray.ShowBalloonTip(5000,Data.Product,msg,error?Forms.ToolTipIcon.Warning:Forms.ToolTipIcon.Info);
        }
    }
    void Pulse(){
        Launch.CheckRequest(Reveal);CheckProxyPopup();VpnPulse();
        if(prefs.AppChecks&&DateTime.UtcNow>=nextAppCheck)CheckAppUpdate(false);
        // Keep the launch request and pause timer responsive, even when the window is hidden.
        if(!WindowShown&&!Paused&&!Scanning&&!busy&&(worker==null||!worker.HasExited)){
            if(DateTime.UtcNow<nextHiddenPoll)return;
            nextHiddenPoll=DateTime.UtcNow.AddSeconds(4);
        }
        Tick();
    }
    void BeginOperation(){busy=true;stateRevision++;}
    sealed class Snapshot {
        public State State;
        public bool External;
        public static Snapshot Read(){
            var state=Data.Current();
            var legacy=state.Phase!="on"&&state.Phase!="scan"&&state.Phase!="start"&&Data.Legacy();
            return new Snapshot{State=state,External=legacy};
        }
    }
    async void Tick(){
        if(quitting||busy)return;
        if(readingState){readAgain=true;return;}
        readingState=true;
        int revision=stateRevision;
        try{
            var snapshot=await Task.Run(()=>Snapshot.Read());
            if(!quitting&&!busy&&revision==stateRevision)ApplySnapshot(snapshot);
        }catch(Exception e){
            if(!quitting)Notify(e.Message,true);
        }finally{
            readingState=false;
            if(readAgain){readAgain=false;Tick();}
        }
    }
    void ApplySnapshot(Snapshot snapshot){
        if(DateTime.Now>expire)toast.Visibility=Visibility.Collapsed;
        if(!busy&&worker!=null&&worker.HasExited){
            if(worker.ExitCode!=0)Notify(ActionError(activeId),true);worker.Dispose();worker=null;
            if(cancel!=null){cancel.Dispose();cancel=null;}
        }
        var previous=status;status=snapshot.State;
        if(previous.Phase!=status.Phase||previous.Id!=status.Id||previous.ConnectedAt!=status.ConnectedAt){
            if(previous.Phase=="scan"||status.Phase=="on"||status.Phase=="off")ReloadRounds();
            if(previous.Phase!=status.Phase){UpdateCheck();nextMeasure=DateTime.UtcNow.AddSeconds(1);}
        }
        if(status.Phase=="on"&&(previous.Phase!="on"||previous.Id!=status.Id||previous.Name!=status.Name||previous.ConnectedAt!=status.ConnectedAt||activeId=="")){
            MarkConnection();ClearPause();
            bool restoredOld=status.Automatic&&status.LastCheck==null&&status.AutoNote!="";
            if(!restoredOld)Celebrate();else if(prefs.Motion)mascot.React("think");
            warned=new bool[2];
            if(pack.Strategies.Contains(status.Name)&&!dirty&&status.Automatic==c.Automatic){
                c.Strategy=status.Name;Save();
                if(strategy!=null)ShowStrategy();
            }
            activeId=status.Id;
            if(status.Report!="")Notify(status.Report);
            if(page==0||page==8)NavigateIfFull(page);
            if(orbit!=null&&prefs.Motion&&!restoredOld)orbit.Burst();
        }
        if(status.Phase=="off"&&previous.Phase!="off"&&previous.Phase=="scan"&&status.Report!="")Notify(status.Report);
        if(status.Phase=="error"&&previous.Phase!="error")Notify(status.Message,true);
        bool was=external;external=snapshot.External;
        if(was!=external&&(page==0||page==3))NavigateIfFull(page);
        ResumeDue();CheckIfDue();Display();
        if(c.AutoUpdate&&!checking&&DateTime.Now>=nextCheck&&!busy&&!Scanning)UpdateNow(true);
    }
    void Display(){
        if(refresh==null)return;
        ShowStateIcon();
        if(tray!=null){
            string labelText=Data.Product+"  ·  "+(Running?(status.Automatic?"Авто · "+Package.Label(status.Name):"Включён"):Scanning?"Проверка":Paused?"Пауза":"Выключен");
            if(VpnOn)labelText="VPN  ·  "+(vpn.Tunnel?"TUN":"Прокси")+"    "+labelText;
            if(labelText.Length>63)labelText=labelText.Substring(0,62)+"…";
            if(labelText!=trayLabel){tray.Text=labelText;trayLabel=labelText;}
        }
        if(!sim&&!WindowShown)return;
        MiniState();
        if(!prefs.Motion){SetupPet(mascot);SetupPet(previewPet);SetupPet(tiny);}
        if(refresh.IsEnabled==checking){refresh.IsEnabled=!checking;refresh.Content=Caption(checking?"Проверяю…":"Обновить","Обновления",Fg);}
        if(mini)return;
        if(updateInfo!=null)updateInfo.Text=checking?"Проверяю стабильные выпуски…":lastCheck;
        if(manualCheck!=null)manualCheck.IsEnabled=!measuring&&!Scanning&&!busy;
        if(page!=0||title==null)return;
        bool pending=Running&&PendingSettings||dirty&&!Running&&!Scanning&&!Paused&&Manager.Installed;
        small.Text=Scanning?"Идёт проверка":Running?"В сети    ·    "+Watch():Paused?"До включения    ·    "+Watch():external?"Запущен вне AVEN":"Подключение";
        title.Text=Scanning?(status.Phase=="start"?"Запуск…":"Подбор обхода"):Running?"Zapret включён":external?"Работает другой Zapret":"Zapret выключен";
        if(Paused)title.Text="На паузе";
        var dotColor=Running?Mint:Scanning?Accent:external||Paused?"#FFCA85":"#9A99A4";
        if(!dotColor.Equals(statusDot.Tag)){statusDot.Tag=dotColor;statusDot.Background=B(dotColor);}
        if(sim||!prefs.Motion)orbit.Next(0,Running?1:0,Scanning);
        string label=busy?"Подождите…":Scanning?"Остановить":Running?"Выключить":external?"Перейти в AVEN":"Включить";
        if(Paused&&!busy)label="Продолжить";
        if(!label.Equals(power.Tag)){power.Tag=label;power.Background=B(Running?"#324043":Accent);power.Content=Caption(label,Scanning?"stop":"power",Running?Fg:"#211B31",15);}
        pauseButton.Visibility=(Running&&!pending||Paused)&&!busy?Visibility.Visible:Visibility.Collapsed;
        if(!object.Equals(pauseButton.Tag,Paused)){pauseButton.Tag=Paused;pauseButton.Content=Caption(Paused?"Отмена таймера":"Пауза",Paused?"close":"pause",Fg);}
        apply.Visibility=pending?Visibility.Visible:Visibility.Collapsed;
        apply.IsEnabled=!busy;
        power.IsEnabled=!busy;
        progress.Visibility=Scanning?Visibility.Visible:Visibility.Collapsed;
        progress.IsIndeterminate=Scanning&&status.Total==0&&WindowShown;
        if(status.Total>0)progress.Value=100*(double)status.Done/status.Total;
        hint.Text=Scanning?status.Message:Paused?"Оставьте AVEN в трее. Запуск в "+new DateTime(prefs.ResumeAt,DateTimeKind.Utc).ToLocalTime().ToString("HH:mm")+".":external?"Нажмите «Перейти в AVEN», чтобы закрыть прежний winws2.exe и включить выбранную стратегию.":pending?(Running?"Сейчас работает "+Package.Label(status.Name)+". Примените изменения для перезапуска.":"Примените изменения, чтобы обновить параметры службы Windows."):Running?"Активна "+Package.Label(status.Name)+"   ·   "+(status.Service?"Служба Windows":"До выхода из AVEN"):"Автоподбор сравнит доступность YouTube и Discord, затем время ответа.";
        if(!Scanning&&!external&&!Paused&&c.Automatic){
            hint.Text=pending?(Running?"Сейчас работает "+Package.Label(status.Name)+". ":"")+"Нажмите «Применить» для автоподбора и проверки связи в фоне.":
                Running?"Активна "+Package.Label(status.Name)+"   ·   Фоновая проверка"+(status.AutoNote==""?"":"   ·   "+status.AutoNote):
                "Подберу обход и проверю его ещё раз. При сбоях или долгих ответах поищу замену.";
        }
        fastButton.IsEnabled=search.IsEnabled=star.IsEnabled=strategy.IsEnabled=!busy&&!Scanning;
    }
    bool PendingSettings{get{return dirty||status.Automatic!=c.Automatic||status.Name!=c.Strategy||status.Version!=c.Core;}}
    void Power(){
        if(busy)return;
        if(Scanning||Running)StopTask();
        else StartTask("start",Paused);
    }
    void SwitchLegacy(string action){
        var old=Process.GetProcessesByName("winws2");
        if(old.Length!=1){Reveal();Navigate(3);Notify("Закройте другую копию Zapret перед запуском.",true);return;}
        int pid=old[0].Id;
        if(Confirm("Уже работает winws2.exe (PID "+pid+"). Закрыть его и запустить Zapret через AVEN? Исходная папка останется без изменений.")){
            Navigate(0);
            Admin(action,()=>{external=false;dirty=false;Navigate(0);Tick();},pid.ToString());
        }
    }
    async Task HaltWorker(){
        if(cancel==null||worker==null)return;
        cancel.Set();var old=worker;
        bool ok=await Task.Run(()=>old.WaitForExit(17000));
        Data.Check(ok,"Запущенная стратегия не остановилась. Повторите попытку.");
        old.Dispose();worker=null;cancel.Dispose();cancel=null;
    }
    async void StopTask(){
        if(busy)return;
        if(status.Service){Admin("stop",()=>{Tick();Notify("Служба остановлена.");});return;}
        BeginOperation();
        try{await HaltWorker();dirty=false;}catch(Exception e){Notify(e.Message,true);}
        finally{busy=false;Tick();}
    }
    void StartTask(string mode,bool resumePause=false) {
        if(busy||Scanning)return;
        ClearPause();
        if(mode=="start"&&c.Automatic&&!resumePause){
            var choices=AutoPolicy.Initial(pack.Strategies,c.Strategy,rounds);
            if(choices.Length<pack.Strategies.Length){c.Fast=choices;mode="fast";}else mode="scan";
        }else{
            if(mode=="fast"||mode=="scan")Remember();
            if(mode=="fast")c.Fast=PickFast();
        }
        if(external){SwitchLegacy(mode);return;}
        if(mode!="start")NavigateIfFull(0);
        Admin(mode,()=>{dirty=false;Tick();});
    }
    void ChangeMode(int mode){
        int old=c.Boot;
        if(busy||Scanning){Navigate(page);Notify("Дождитесь окончания операции.");return;}
        c.Boot=mode;
        Admin(mode==0?"remove":"install",()=>{
            Save();dirty=false;Navigate(page);
            Notify(mode==0?"Автоматическое включение Zapret отключено.":mode==1?"Служба будет запускать выбранную стратегию при старте Windows.":"При старте Windows служба сравнит все стратегии.");
        },"",()=>{c.Boot=old;Save();Navigate(page);});
    }
    string ActionError(string id){
        try{var s=Data.Parse<State>(Data.Read(Manager.Result));if(s.Id==id&&s.Phase=="error")return s.Message;}catch{}
        return "Не удалось выполнить операцию. Проверьте права администратора.";
    }
    async void Admin(string action,Action finished,string extra="",Action rollback=null){
        if(busy){if(rollback!=null)rollback();return;}
        bool launch=new[]{"start","scan","fast","test","dpi"}.Contains(action);
        BeginOperation();Display();
        try{
            bool resume=Running;
            if(launch||action=="install")await HaltWorker();
            string id=Guid.NewGuid().ToString("N");c.Id=id;c.Resume=resume;Save();
            bool temporary=launch&&!Manager.Installed;
            if(temporary)cancel=new EventWaitHandle(false,EventResetMode.ManualReset,Manager.StopName(id));
            string args="--admin "+action+" "+id+" "+Process.GetCurrentProcess().Id+" "+extra;
            var p=Process.Start(new ProcessStartInfo(Data.FileName,args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Data.SystemDir,WindowStyle=ProcessWindowStyle.Hidden});
            if(temporary){
                worker=p;activeId=id;
                for(int i=0;i<120&&!p.HasExited;i++){if(await Task.Run(()=>Data.Current().Id==id))break;await Task.Delay(150);}
                if(p.HasExited&&p.ExitCode!=0){p.Dispose();worker=null;throw new Exception(ActionError(id));}
            }else{
                await Task.Run(()=>p.WaitForExit());int code=p.ExitCode;p.Dispose();
                if(code!=0)throw new Exception(ActionError(id));
            }
            if(action=="stop"){status=await Task.Run(()=>Data.Current());UpdateCheck();}
            busy=false;finished();
        }catch(Exception e){
            busy=false;if(rollback!=null)rollback();
            Notify(e is Win32Exception&&((Win32Exception)e).NativeErrorCode==1223?"Windows не получила подтверждения. Операция отменена.":e.Message,true);
        }finally{busy=false;Display();}
    }
    void SetAuto(bool on){
        Action save=()=>{c.AutoUpdate=on;Save();if(on)UpdateNow(true);else Notify("Автообновление отключено.");};
        if(Manager.Installed)Admin("auto",save,on?"on":"off",()=>Navigate(page));
        else save();
    }
    async void UpdateNow(bool auto){
        if(checking)return;
        nextCheck=DateTime.Now.AddHours(6);checking=true;Display();
        try{
            var release=await Task.Run(()=>Data.Latest());var asset=Data.Zip(release);
            if(new Version(release.tag_name)<=new Version(c.Core)){
                lastCheck="Установлена актуальная версия. Проверено в "+DateTime.Now.ToString("HH:mm")+".";
                if(!auto){Notify("Zapret "+c.Core+" — установлена актуальная версия.");mascot.React("wink");}
            }else{
                if(auto&&!c.AutoUpdate)return;
                string v=release.tag_name;
                var next=await Task.Run(()=>Download(release,asset,Data.User));
                if(auto&&!c.AutoUpdate)return;
                c.Core=v;c.Strategy=next.Coerce(c.Strategy);
                if(c.Targets.SequenceEqual(pack.Targets))c.Targets=next.Targets;
                pack=next;Save();dirty=true;
                lastCheck="Скачана версия "+v+". Контрольная сумма совпала.";
                if(page==0||page==4)NavigateIfFull(page);Celebrate();
                if(!auto&&Manager.Installed)Apply();
                else Notify(lastCheck+(Running?" Новое ядро включится при следующем запуске.":""));
            }
        }catch(Exception e){lastCheck="Не удалось обновить сборку. "+e.Message;if(!auto)Notify(lastCheck,true);}
        finally{checking=false;Display();}
    }
    internal static Package Download(Release r,Asset asset,string destination) {
        byte[] zip=Data.Fetch(asset.browser_download_url,40000000);
        string hash=Data.Hash(zip);
        Data.Check(zip.LongLength==asset.size&&"sha256:"+hash==asset.digest,"Контрольная сумма не совпала. Текущая версия сохранена.");
        var pkg=new Package(zip,r.tag_name);
        string path=Path.Combine(destination,"core-"+r.tag_name+".zip");Data.Write(path,zip);Data.Write(path+".sha256",hash);return pkg;
    }
    async void UpdateIP(){
        try{
            Notify("Загружаю список подсетей…");
            string list=await Task.Run(()=>Manager.ValidateIP(Data.Utf.GetString(Data.Fetch(Data.Raw+"ipset-service.txt",12000000))));
            Data.Write(Manager.IpPath,list);Remember();c.IPSet=2;Changed();Notify("IPSet обновлён. Подсетей в списке — "+Data.Lines(list).Length+".");
        }catch(Exception e){Notify(e.Message,true);}
    }
    async void Preview(StackPanel target){
        try{
            target.Children.Clear();target.Children.Add(Below(T("Загружаю список…",13,Mute),8));
            string s=await Task.Run(()=>Manager.HostBlock(Data.Utf.GetString(Data.Fetch(Data.Raw+"hosts"))));
            target.Children.Clear();var box=Input(s,188);box.IsReadOnly=true;target.Children.Add(Below(box,14));
            bool same=File.Exists(Manager.HostsPath)&&Data.Read(Manager.HostsPath).Contains(s);
            if(same)target.Children.Add(Below(T("Блок AVEN уже актуален.",13,Mint),8));
            else target.Children.Add(Below(Btn("Применить с резервной копией",()=>{
                if(Confirm("Записать показанные записи в системный hosts? Они зададут IP-адреса перечисленных сайтов для всех программ в Windows. Прежняя версия сохранится в Program Files\\AVEN ZAPRET."))Admin("hosts",()=>Notify("Блок AVEN в hosts обновлён."),Data.Hash(Data.Utf.GetBytes(s)));
            }),10));
        }catch(Exception e){target.Children.Clear();Notify(e.Message,true);}
    }
}
}


