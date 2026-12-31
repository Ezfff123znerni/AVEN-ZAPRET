using System;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Net;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.ServiceProcess;
using System.Security.Principal;
using System.Collections.Generic;
using Microsoft.Win32;

namespace Aven {
static class Manager {
    public static string ServiceConfig{get{return Path.Combine(Data.SystemDir,"service.json");}}
    static string Pending{get{return Path.Combine(Data.SystemDir,"pending.txt");}}
    public static void UsePending(Options c){
        if(!c.AutoUpdate||!File.Exists(Pending))return;
        try{
            var version=Data.Read(Pending).Trim();
            if(!Regex.IsMatch(version,@"^2\.\d{1,5}\.\d{1,5}(\.\d{1,5})?$")||new Version(version)<=new Version(c.Core))return;
            var zip=Data.GetZip(version,true);
            var package=new Package(zip,version);
            c.Core=version;c.Strategy=package.Coerce(c.Strategy);
        }catch{}
    }
    public static void PrepareUpgrade(){
        var c=Data.Parse<Options>(Data.Read(ServiceConfig));c.Validate();
        if(!c.AutoUpdate)return;
        UsePending(c);
        var r=Data.Latest();var a=Data.Zip(r);
        if(new Version(r.tag_name)<=new Version(c.Core))return;
        Main.Download(r,a,Data.SystemDir);
        Data.Write(Pending,r.tag_name);
    }
    public static string Result{get{return Path.Combine(Data.SystemDir,"action.json");}}
    public static string IpPath{get{return Path.Combine(Data.User,"ipset.txt");}}
    public static string HostsPath{get{return Data.Sys(@"drivers\etc\hosts");}}
    public static bool Installed {get{return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\"+Data.ServiceName,"ImagePath",null)!=null;}}
    public static string StopName(string id){return @"Local\AVEN.Stop."+id;}
    public static string StatusOf(string name){
        try{using(var sc=new ServiceController(name)){switch(sc.Status){case ServiceControllerStatus.Running:return "работает";case ServiceControllerStatus.Stopped:return "остановлена";default:return sc.Status.ToString();}}}catch{return "не найдена";}
    }
    static void StopService(string name) {
        using(var sc=new ServiceController(name)){
            if(sc.Status==ServiceControllerStatus.Stopped)return;
            if(sc.Status!=ServiceControllerStatus.StopPending)sc.Stop();
            sc.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(24));
        }
    }
    public static string ValidateIP(string data) {
        var lines=Data.Lines(data);
        Data.Check(lines.Length>100&&lines.All(Data.IsIP),"Получен неверный список IPSet.");
        return string.Join("\r\n",lines)+"\r\n";
    }
    public static string HostBlock(string input){
        var items=Data.Lines(input);
        Data.Check(items.Length>0&&items.All(x=>{
            var parts=Regex.Split(x,@"\s+");
            return parts.Length>=2&&Data.IsIP(parts[0])&&!parts[0].Contains("/")&&parts.Skip(1).All(Data.Host);
        }),"Некорректный формат hosts. Системный файл не изменён.");
        return "# AVEN ZAPRET BEGIN\r\n"+string.Join("\r\n",items)+"\r\n# AVEN ZAPRET END";
    }
    public static string MergeHosts(string orig,string block) {
        var re=new Regex(@"(?ms)^# AVEN ZAPRET BEGIN\r?\n.*?^# AVEN ZAPRET END(?=\r?$)");
        if(re.IsMatch(orig))return re.Replace(orig,block);
        return orig+(orig.Length>0&&!orig.EndsWith("\n")?"\r\n":"")+block+"\r\n";
    }
    static void Hosts(string expected) {
        string content=HostBlock(Data.Utf.GetString(Data.Fetch(Data.Raw+"hosts")));
        Data.Check(Data.Hash(Data.Utf.GetBytes(content))==expected,"Список изменился. Откройте предпросмотр заново.");
        var file=HostsPath;var latin=Encoding.GetEncoding(28591);
        string old=File.Exists(file)?latin.GetString(File.ReadAllBytes(file)):"";
        Data.Check(!old.Contains("\0"),"Проверьте кодировку hosts.");
        string next=MergeHosts(old,content);
        if(next==old)return;
        Data.Write(Path.Combine(Data.SystemDir,"hosts-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".bak"),latin.GetBytes(old));
        Data.Write(file,latin.GetBytes(next));
    }
    static void SecureRoot(){
        Directory.CreateDirectory(Data.SystemDir);
        Data.Check((File.GetAttributes(Data.SystemDir)&FileAttributes.ReparsePoint)==0,"Недопустимый путь установки.");
    }
    static void Stage(Options c){
        byte[] zip=Data.GetZip(c.Core,true);
        var pkg=new Package(zip,c.Core);c.Strategy=pkg.Coerce(c.Strategy);
        if(c.IPSet==2){
            string ip=ValidateIP(File.Exists(IpPath)?Data.Read(IpPath):pkg.NetworkList());
            Data.Write(Path.Combine(Data.SystemDir,"ipset.txt"),ip);
        }
    }
    static void CheckServicePath(){
        var path=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\"+Data.ServiceName,"ImagePath","") as string;
        Data.Check(string.Equals(path,Data.Quote(Data.Installed)+" --service",StringComparison.OrdinalIgnoreCase),"Имя службы занято другой программой.");
    }
    // Upgrade the worker too. Otherwise Fast Startup can keep the previous version
    // in memory indefinitely, even across several interface updates.
    public static void RefreshInstalledService(){
        if(!Installed||!File.Exists(Data.Installed)||!File.Exists(ServiceConfig))return;
        CheckServicePath();
        var previous=File.ReadAllBytes(Data.Installed);
        var current=File.ReadAllBytes(Data.AppPath);
        if(Data.Hash(previous)==Data.Hash(current))return;
        using(var sc=new ServiceController(Data.ServiceName)){
            bool running=sc.Status==ServiceControllerStatus.Running;
            var state=Data.Current();
            Data.Check(running?state.Service&&state.Phase=="on":sc.Status==ServiceControllerStatus.Stopped,
                "Дождитесь завершения операции службы и повторите обновление.");
            var config=Data.Parse<Options>(Data.Read(ServiceConfig));config.Validate();
            string mode=BootCycle.UpgradeMode(config.Boot,state.ConnectedAt,BootCycle.LastFastStart());
            if(running)StopService(Data.ServiceName);
            try{
                Data.Write(Data.Installed,current);
                if(running)sc.Start(new[]{mode});
            }catch{
                sc.Refresh();
                if(sc.Status==ServiceControllerStatus.Stopped){
                    if(!File.Exists(Data.Installed)||Data.Hash(File.ReadAllBytes(Data.Installed))!=Data.Hash(previous))
                        Data.Write(Data.Installed,previous);
                    if(running)sc.Start(new[]{"start"});
                }
                throw;
            }
        }
    }
    static void Configure(Options c,bool launch,string mode) {
        if(Installed) {
            CheckServicePath();
            StopService(Data.ServiceName);
        }
        byte[] exe=File.ReadAllBytes(Data.FileName);
        if(!File.Exists(Data.Installed)||Data.Hash(File.ReadAllBytes(Data.Installed))!=Data.Hash(exe))Data.Write(Data.Installed,exe);
        Data.Write(ServiceConfig,Data.Json(c));
        if(!Installed)Data.Run("sc.exe","create "+Data.ServiceName+" binPath= "+Data.Quote(Data.Quote(Data.Installed)+" --service")+" start= auto DisplayName= \"AVEN ZAPRET\"");
        else Data.Run("sc.exe","config "+Data.ServiceName+" start= auto");
        if(launch)using(var sc=new ServiceController(Data.ServiceName)){sc.Start(new[]{mode});sc.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(14));}
    }
    public static string[] Conflicts={"GoodbyeDPI","discordfix_zapret","winws1","winws2"};
    static void Preflight(){
        var opt=new Options();opt.Apps.Add(Data.FileName);
        var pkg=new Package(Data.GetZip(Data.BaseVersion,true),Data.BaseVersion);
        string dir=Path.Combine(Data.SystemDir,"preflight"),bin=Path.Combine(dir,"bin");
        pkg.Expand(dir,opt,pkg.NetworkList());
        var log=new StringBuilder();string report=Path.Combine(Data.SystemDir,"preflight.txt");
        using(var udp=new System.Net.Sockets.UdpClient(0))
        using(var lookup=new OwnerLookup(opt.Apps)){
            lookup.Start(bin);
            int port=((IPEndPoint)udp.Client.LocalEndPoint).Port;
            Data.Write(Path.Combine(bin,"lua","selftest.lua"),"fake(nil,{dis={udp={uh_sport="+port+"}},outgoing=true,track={lua_state={}}})");
            int n=0;
            foreach(var name in pkg.Strategies.Concat(new[]{"general"})){
                bool last=n++==pkg.Strategies.Length;
                string args=(last?"--intercept=0 ":"--dry-run --intercept=0 ")+pkg.Args(name,opt);
                if(last)args=args.Replace("--template=i ","--lua-init=@lua/selftest.lua --template=i ");
                using(var p=Process.Start(new ProcessStartInfo(Path.Combine(bin,"winws2.exe"),args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bin,RedirectStandardOutput=true,RedirectStandardError=true})){
                    var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                    if(!p.WaitForExit(12000)){p.Kill();throw new Exception("Превышено время проверки.");}
                    string message=stderr.Result+" "+stdout.Result;
                    bool ok=p.ExitCode==0&&(!last||lookup.Skipped>0);
                    log.AppendLine((last?"Lua + UDP":name)+"  "+(ok?"OK":message));
                    Data.Write(report,log.ToString());
                    Data.Check(ok,"Ошибка проверки "+name+". "+message);
                }
            }
            Data.Check(lookup.Skipped>0,"Не получен ответ от модуля исключений.");
        }
    }
    static void CloseLegacy(string value){
        int pid;Data.Check(int.TryParse(value,out pid)&&pid>0,"Не найден процесс.");
        using(var p=Process.GetProcessById(pid)){
            string path=OwnerLookup.Image(pid);
            Data.Check(path!=null&&Path.GetFileName(path).Equals("winws2.exe",StringComparison.OrdinalIgnoreCase)&&Data.Hash(File.ReadAllBytes(path))=="9f25492575ff7c3f9e0d6211daac85704c309a0ca695423f0276d9ebde3156aa"&&pid!=Data.Current().WinPid,"Можно закрыть только исходный winws2.exe версии 2.0.0.");
            p.Kill();p.WaitForExit(5000);
        }
    }
    public static int Admin(string action,string id,int parent,string digest){
        try{
            Data.Check(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator),"Потребуются права администратора.");
            Data.Check(Regex.IsMatch(id,"^[a-f0-9]{32}$"),"Неверный идентификатор.");
            SecureRoot();
            if(action=="verify")Preflight();
            else if(action=="auto"){
                var existing=Data.Parse<Options>(Data.Read(ServiceConfig));
                existing.AutoUpdate=digest=="on";Data.Write(ServiceConfig,Data.Json(existing));
            }
            else if(action=="hosts")Hosts(digest);
            else if(action=="tcp")Data.Run("netsh.exe","interface tcp set global timestamps=enabled");
            else if(action=="remove"||action=="stop"){
                if(Installed){StopService(Data.ServiceName);if(action=="remove")Data.Run("sc.exe","delete "+Data.ServiceName);}
            }else if(action=="legacy"||action=="conflict"||action=="driver"){
                var list=action=="legacy"?new[]{"zapret"}:action=="driver"?new[]{"WinDivert","WinDivert14"}:Conflicts;
                if(action=="driver")Data.Check(!Data.Legacy(),"Сначала закройте Zapret.");
                foreach(var name in list)if(StatusOf(name)!="не найдена" && (action!="conflict"||digest.Split(',').Contains(name))){
                    StopService(name);Data.Run("sc.exe","delete "+name);
                }
            }else if(action=="closeold"){
                CloseLegacy(digest);
            }else {
                Data.Check(new[]{"install","start","scan","fast","test","dpi"}.Contains(action),"Запрос не поддерживается.");
                var c=Data.Parse<Options>(Data.Read(Data.Config));c.Validate();Data.Check(c.Id==id,"Параметры изменились. Повторите запуск.");
                Stage(c);
                if(digest!=""&&action!="install")CloseLegacy(digest);
                if(action=="install"||Installed){
                    bool was=Installed&&StatusOf(Data.ServiceName)=="работает";
                    Configure(c,action!="install"||was||c.Resume,action=="install"?"start":action);
                }else{
                    using(var stop=EventWaitHandle.OpenExisting(StopName(id)))
                    using(var e=new Engine(c,false,()=>stop.WaitOne(0)||!Data.Active(parent,Data.Product)))e.Run(action);
                }
            }
            Data.Write(Result,Data.Json(new State{Id=id,Message="Готово"}));return 0;
        }catch(Exception e){
            try{Data.Write(Result,Data.Json(new State{Id=id,Message=e.Message,Phase="error"}));}catch{}
            return 1;
        }
    }
    static bool Reparse(string s){return (File.GetAttributes(s)&FileAttributes.ReparsePoint)!=0;}
    static void ClearFolder(string folder) {
        if(Reparse(folder))return;
        foreach(string file in Directory.GetFiles(folder))if(!Reparse(file))File.Delete(file);
        foreach(string sub in Directory.GetDirectories(folder))ClearFolder(sub);
        if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);
    }
    public static int ClearDiscord(){
        int n=0;
        foreach(string app in new[]{"Discord","DiscordPTB","DiscordCanary","DiscordDevelopment"}){
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),app);
            if(!Directory.Exists(dir)||Reparse(dir))continue;
            Data.Check(Process.GetProcessesByName(app).Length==0,"Сначала полностью закройте "+app+" в трее.");
            foreach(string sub in new[]{"Cache","Code Cache","GPUCache"}){
                string target=Path.Combine(dir,sub);
                if(Directory.Exists(target)){ClearFolder(target);n++;}
            }
        }return n;
    }
    static bool Doh(RegistryKey key,int depth) {
        if(key==null||depth>5)return false;
        if(Convert.ToInt64(key.GetValue("DohFlags",0))>0)return true;
        foreach(string k in key.GetSubKeyNames())using(var sub=key.OpenSubKey(k))if(Doh(sub,depth+1))return true;
        return false;
    }
    public static string Diagnose(Options c){
        var r=new StringBuilder();
        Action<string,string> row=(k,v)=>r.AppendLine(k+"    ·    "+v);
        row("Сборка Flowseal",c.Core);
        row("AVEN ZAPRET",StatusOf(Data.ServiceName));row("Служба zapret",StatusOf("zapret"));
        row("WinDivert",StatusOf("WinDivert"));row("WinDivert14",StatusOf("WinDivert14"));row("Базовая фильтрация Windows (BFE)",StatusOf("BFE"));
        row("Ядро winws2",Data.Legacy()?"запущено":"остановлено");
        row("Файл драйвера",File.Exists(Path.Combine(Data.RunDir,@"bin\WinDivert64.sys"))?"распакован":"встроен в AVEN");
        var st=Data.Current();row("Исключено соединений",st.Skipped.ToString());row("Владелец порта не определён",st.Unknown.ToString());
        var proxy=new WindowsProxy().Enabled();
        row("Ручной прокси Windows",proxy==true?"включён":WindowsProxy.VpnEndpoint!=null?"VPN AVEN":proxy==false?"выключен":"состояние неизвестно");
        row("AdGuard",Process.GetProcessesByName("AdguardSvc").Length==0?"не обнаружен":"возможен конфликт");
        var names=ServiceController.GetServices().Where(x=>Regex.IsMatch(x.ServiceName+" "+x.DisplayName,@"Killer|Intel.*Connectivity.*Network|TracSrvWrapper|EPWD|SmartByte|VPN|HappService|GoodbyeDPI|discordfix_zapret|winws[12]",RegexOptions.IgnoreCase)).Select(x=>x.ServiceName).Distinct().ToArray();
        row("VPN и возможные конфликты",names.Length==0?"не обнаружены":string.Join(", ",names));
        row("Рабочий каталог",Data.RunDir);
        row("Путь к ядру",Regex.IsMatch(Data.RunDir,@"[а-яё]|OneDrive",RegexOptions.IgnoreCase)?"проверьте расположение":"без кириллицы и OneDrive");
        try{using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Dnscache\InterfaceSpecificParameters"))row("DNS over HTTPS в Windows",Doh(k,0)?"настроен":"настройки не найдены");}catch{row("DNS over HTTPS","нет данных");}
        try{row("YouTube в hosts",File.Exists(HostsPath)&&Data.Lines(Data.Read(HostsPath)).Any(s=>Regex.IsMatch(s,@"youtu(be\.com|\.be)",RegexOptions.IgnoreCase))?"есть записи":"нет записей");}catch{row("hosts","нет доступа");}
        try{var s=Data.Run("netsh.exe","interface tcp show global");row("TCP timestamps",s.Split('\n').FirstOrDefault(x=>Regex.IsMatch(x,"timestamp|метк.*врем",RegexOptions.IgnoreCase))??s);}catch(Exception e){row("TCP",e.Message);}
        return r.ToString();
    }
}
}

