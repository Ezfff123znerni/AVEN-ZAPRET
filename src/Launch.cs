using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Threading;
using Microsoft.Win32;

namespace Aven {
static class Launch {
    internal static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
    internal static readonly string Name="AVEN ZAPRET - "+Sid;
    static readonly string Request=@"Local\AVEN.Zapret.Show.2."+Sid;
    static readonly string Profile=Path.Combine(Data.SystemDir,"Profiles",Sid);
    public static bool Elevated{get{return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}}
    static dynamic Scheduler(){
        dynamic svc=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));svc.Connect();return svc;
    }
    static void SecureFolder(string path){
        Directory.CreateDirectory(path);
        Data.Check((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Недопустимый путь установки AVEN.");
    }
    public static void Register(bool logon) {
        Data.Check(Elevated,"Нужны права администратора.");
        dynamic svc=Scheduler(),root=svc.GetFolder(@"\"),def=svc.NewTask(0);
        def.RegistrationInfo.Description="Открывает AVEN ZAPRET с правами администратора только в интерактивном сеансе владельца.";
        def.Principal.UserId=Sid;def.Principal.LogonType=3;def.Principal.RunLevel=1;
        def.Settings.AllowDemandStart=true;def.Settings.Enabled=true;
        def.Settings.ExecutionTimeLimit="PT0S";def.Settings.MultipleInstances=2;
        def.Settings.DisallowStartIfOnBatteries=false;def.Settings.StopIfGoingOnBatteries=false;
        if(logon){dynamic trigger=def.Triggers.Create(9);trigger.UserId=Sid;trigger.Enabled=true;}
        dynamic action=def.Actions.Create(0);
        action.Path=Data.AppPath;action.WorkingDirectory=Data.SystemDir;action.Arguments="--ui";
        // Interactive user can read/run this fixed action. Only administrators or SYSTEM can change it.
        string acl="O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;"+Sid+")";
        root.RegisterTaskDefinition(Name,def,6|16,Sid,null,3,acl);
        using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true)){
            if(key!=null)key.DeleteValue(Data.Product,false);
        }
    }
    static void Import(){
        if(File.Exists(Path.Combine(Profile,"settings.json")))return;
        Options c=new Options();
        if(File.Exists(Data.Config)){
            c=Data.Parse<Options>(Data.Read(Data.Config));c.Validate();
            if(c.Core!=Data.BaseVersion){
                var zip=Data.GetZip(c.Core,true);
                Data.Write(Path.Combine(Profile,"core-"+c.Core+".zip"),zip);
                Data.Write(Path.Combine(Profile,"core-"+c.Core+".zip.sha256"),Data.Hash(zip));
            }
        }
        if(File.Exists(Manager.IpPath))Data.Write(Path.Combine(Profile,"ipset.txt"),Manager.ValidateIP(Data.Read(Manager.IpPath)));
        Data.Write(Path.Combine(Profile,"settings.json"),Data.Json(c));
    }
    static void ReplaceInterface(byte[] buf) {
        if(!File.Exists(Data.AppPath)){Data.Write(Data.AppPath,buf);return;}
        var current=File.ReadAllBytes(Data.AppPath);
        if(Data.Hash(buf)==Data.Hash(current))return;
        var state=Data.Current();
        Data.Check(state.Phase!="scan"&&state.Phase!="start","Дождитесь окончания подбора и откройте новый файл ещё раз.");
        Data.Check(state.Phase!="on"||state.Service,"Остановите Zapret в старом окне AVEN перед обновлением. При работе через службу это не требуется.");
        var cfg=Path.Combine(Profile,"settings.json");
        if(File.Exists(cfg))Data.Write(Path.Combine(Profile,"settings.previous.json"),File.ReadAllBytes(cfg));
        Data.Write(Path.Combine(Data.SystemDir,"AVEN.previous"),current);
        dynamic task=null;
        try{task=Scheduler().GetFolder(@"\").GetTask(Name);}catch(System.IO.FileNotFoundException){}
        bool reopen=task!=null&&(int)task.State==4;
        if(reopen){
            var action=task.Definition.Actions.Item(1);
            Data.Check(string.Equals((string)action.Path,Data.AppPath,StringComparison.OrdinalIgnoreCase)&&(string)action.Arguments=="--ui","Закройте старое окно AVEN через меню значка в трее.");
            task.Stop(0);
            for(int i=0;i<80&&(int)task.State==4;i++)Thread.Sleep(100);
            Data.Check((int)task.State!=4,"Закройте AVEN через меню значка в трее и повторите обновление.");
        }
        try{
            Data.Write(Data.AppPath,buf);
            Data.Check(Data.Hash(File.ReadAllBytes(Data.AppPath))==Data.Hash(buf),"Установленный файл повреждён.");
        }catch{
            if(!File.Exists(Data.AppPath)||Data.Hash(File.ReadAllBytes(Data.AppPath))!=Data.Hash(current))Data.Write(Data.AppPath,current);
            if(reopen)task.Run(null);
            throw;
        }
        // Running service keeps its executable and connection. Configure upgrades it on the next start.
    }
    public static int Setup(string user) {
        Data.Check(Elevated&&user==Sid,"Подтвердите установку с текущей учётной записью администратора.");
        SecureFolder(Data.SystemDir);SecureFolder(Path.Combine(Data.SystemDir,"Profiles"));SecureFolder(Profile);
        Import();
        if(!string.Equals(Data.FileName,Data.AppPath,StringComparison.OrdinalIgnoreCase)){
            ReplaceInterface(File.ReadAllBytes(Data.FileName));
        }
        Data.User=Profile;
        var opt=Data.Parse<Options>(Data.Read(Data.Config));opt.Validate();Register(opt.Tray);
        return 0;
    }
    public static void SelectProfile(){
        Data.Check(Elevated&&Data.FileName.Equals(Data.AppPath,StringComparison.OrdinalIgnoreCase),"Запускайте приложение через ярлык AVEN ZAPRET.");
        Data.User=Profile;
    }
    public static void CheckRequest(Action show){
        EventWaitHandle ev;
        if(EventWaitHandle.TryOpenExisting(Request,EventWaitHandleRights.Synchronize|EventWaitHandleRights.Modify,out ev)){
            using(ev){if(!ev.WaitOne(0)){show();ev.Set();}}
        }
    }
    public static int Open(bool tray){
        bool match=File.Exists(Data.AppPath)&&(string.Equals(Data.FileName,Data.AppPath,StringComparison.OrdinalIgnoreCase)||Data.Hash(File.ReadAllBytes(Data.AppPath))==Data.Hash(File.ReadAllBytes(Data.FileName)));
        dynamic task=null;
        if(match)try{task=Scheduler().GetFolder(@"\").GetTask(Name);}catch{}
        if(task==null){
            if(Elevated)Setup(Sid);
            else using(var p=Process.Start(new ProcessStartInfo(Data.FileName,"--setup-ui "+Sid){UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory,WindowStyle=ProcessWindowStyle.Hidden})){
                p.WaitForExit();if(p.ExitCode!=0)return p.ExitCode;
            }
            task=Scheduler().GetFolder(@"\").GetTask(Name);
        }
        if(tray){if((int)task.State!=4)task.Run(null);return 0;}
        using(var request=new EventWaitHandle(false,EventResetMode.ManualReset,Request)){
            if((int)task.State!=4)task.Run(null);
            Data.Check(request.WaitOne(16000),"Окно AVEN не ответило. Проверьте задачу «"+Name+"» в Планировщике Windows.");
        }
        return 0;
    }
    public static void MarkStarted(bool asAdmin){
        Data.Write(Path.Combine(Profile,"session.json"),Data.Json(new {pid=Process.GetCurrentProcess().Id, elevated=asAdmin,version=typeof(Launch).Assembly.GetName().Version.ToString(3),started=DateTime.UtcNow.ToString("o")}));
    }
}
}

