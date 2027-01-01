using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Net;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("AVEN ZAPRET")]
[assembly: AssemblyDescription("AVEN ZAPRET — управление подключением")]
[assembly: AssemblyProduct("AVEN ZAPRET")]
[assembly: AssemblyVersion("1.8.1.0")]
namespace Aven {
public class Options {
    public const int MaxApps=256;
    public string Strategy="general", TCP="1024-65535", UDP="1024-65535", Discord="", Game="", Domains="", Ignore="", IgnoreIP="";
    public int Games=0, IPSet=0, Youtube=2, Boot=0;
    public bool AutoUpdate=true, Tray=true, Resume=false, Automatic=false;
    public List<string> Apps=new List<string>();
    public string Core="2.0.0";
    public string[] Targets=new string[0], Subset=new string[0];
    public string[] Fast=new string[0];
    public string DpiHost="";
    public string Id="";
    public void Validate() {
        if(Games<0||Games>3||IPSet<0||IPSet>2||Youtube<0||Youtube>3||Boot<0||Boot>2) throw new Exception("Проверьте режим фильтра.");
        foreach(string value in new[]{TCP,UDP}) {
            if(value.Length>450)throw new Exception("Список портов слишком длинный.");
            foreach(string pair in value.Split(',')) {
                if(!Regex.IsMatch(pair,@"^[1-9]\d{0,4}(-[1-9]\d{0,4})?$")) throw new Exception("Пример диапазона портов — 1024-1934,1936-65535.");
                int[] n=pair.Split('-').Select(x=>int.Parse(x)).ToArray();
                if(n.Last()>65535||n.First()>n.Last())throw new Exception("Порты должны идти по возрастанию от 1 до 65535.");
            }
        }
        foreach(string s in new[]{Domains,Ignore}) foreach(string v in Data.Lines(s))
            if(!Regex.IsMatch(v,@"^\^?[a-zA-Z0-9_\-\.]{1,253}$"))throw new Exception("Проверьте домен «"+v+"». Укажите только имя без https://.");
        foreach(string v in Data.Lines(IgnoreIP)) if(!Data.IsIP(v))throw new Exception("Проверьте адрес «"+v+"».");
        if(!Regex.IsMatch(Core,@"^2\.\d{1,5}\.\d{1,5}(\.\d{1,5})?$"))throw new Exception("Неподдерживаемая версия ядра.");
        if(Apps.Count>MaxApps)throw new Exception("В списке исключений может быть до "+MaxApps+" приложений.");
        if(Apps.Any(x=>!Regex.IsMatch(x,@"^[a-zA-Z]:\\[^""\r\n]+\.exe$",RegexOptions.IgnoreCase))) throw new Exception("Выберите локальный файл .exe.");
        if(!string.IsNullOrEmpty(DpiHost)&&!Data.Host(DpiHost)) throw new Exception("Введите домен для теста без https://.");
        if(Targets.Length>64||Targets.Any(x=>!(Data.Host(x)||x.StartsWith("PING:")&&Data.IsIP(x.Substring(5)))))throw new Exception("Проверьте адреса для тестирования.");
    }
}
public class State {
    public string Id="", Phase="", Name="", Message="", Version="", Report="", Stamp="";
    public int Pid, WinPid, Done, Total, Skipped, Unknown;
    public long ConnectedAt;
    public bool Service,Automatic;
    public string AutoNote="";
    public Checkpoint LastCheck;
}
class Asset {public string name{get;set;} public string digest{get;set;} public string browser_download_url{get;set;} public long size{get;set;} }
class Release { public string tag_name{get;set;} public Asset[] assets{get;set;} public bool draft{get;set;} public bool prerelease{get;set;} }
static class Data {
    public const string Product="AVEN ZAPRET", BaseVersion="2.0.0", ServiceName="AvenZapret", API="https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/", Raw="https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/";
    public const string BuiltHash="d684dd566ff286a4c4fc5615e06455058859f01e98142e2853468a9509ac3d70";
    public static string User=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Product);
    public static string SystemDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Product);
    public static string FileName=Assembly.GetExecutingAssembly().Location;
    public static string AppPath {get{return Path.Combine(SystemDir,Product+".exe");}}
    public static string Config {get{return Path.Combine(User,"settings.json");}}
    public static string Status {get{return Path.Combine(SystemDir,"status.json");}}
    public static string Installed {get{return Path.Combine(SystemDir,"service.exe");}}
    public static string RunDir {get{return Path.Combine(SystemDir,"runtime");}}
    public static string Sys(string s){return Path.Combine(Environment.SystemDirectory,s);}
    public static string Json(object o){return new JavaScriptSerializer().Serialize(o);}
    public static T Parse<T>(string text){return new JavaScriptSerializer().Deserialize<T>(text);}
    public static void Check(bool ok,string msg){if(!ok) throw new Exception(msg);}
    public static string[] Lines(string s){return s.Split('\r','\n').Select(x=>x.Trim()).Where(x=>x!=""&&!x.StartsWith("#")).ToArray();}
    public static bool Host(string s){return s.Length<254 && Regex.IsMatch(s,@"^(?:[a-zA-Z0-9][a-zA-Z0-9\-]*\.)+[a-zA-Z]{2,63}$");}
    public static bool IsIP(string s) {
        string[] x=s.Split('/'); IPAddress ip;int n;
        return x.Length<=2 && (x[0].Contains(":")||x[0].Count(c=>c=='.')==3) && IPAddress.TryParse(x[0],out ip) &&
           (x.Length==1||int.TryParse(x[1],out n)&&n>=0&&n<=ip.GetAddressBytes().Length*8);
    }
    public static UTF8Encoding Utf=new UTF8Encoding(false);
    public static void Write(string file,string contents){Write(file,Utf.GetBytes(contents));}
    public static void Write(string file,byte[] buf) {
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllBytes(tmp,buf);
            for(int i=0;;i++)try{if(File.Exists(file)) File.Replace(tmp,file,null);else File.Move(tmp,file);return;}catch(IOException){if(i>6)throw;Thread.Sleep(30);}
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static string Read(string path) {
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var r=new StreamReader(f,Encoding.UTF8))return r.ReadToEnd();
    }
    public static byte[] Resource(string name) {
        using(var f=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var m=new MemoryStream()){f.CopyTo(m);return m.ToArray();}
    }
    public static string Text(string name){return Utf.GetString(Resource(name));}
    public static string Hash(byte[] buf){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(buf)).Replace("-","").ToLowerInvariant();}
    public static string Quote(string s){return "\""+s.Replace("\"","\\\"")+"\"";}
    public static byte[] Fetch(string url,int max=4000000) {
        for(int i=0;i<5;i++){
            var uri=new Uri(url);
            Check(uri.Scheme=="https"&&new[]{"api.github.com","github.com","objects.githubusercontent.com","release-assets.githubusercontent.com","raw.githubusercontent.com","hyperion-cs.github.io"}.Contains(uri.Host),"Недопустимый адрес обновления.");
            var q=(HttpWebRequest)WebRequest.Create(uri);
            q.AllowAutoRedirect=false;q.Timeout=15000;q.ReadWriteTimeout=25000;q.UserAgent="AVEN-ZAPRET/1.0";q.Headers["Cache-Control"]="no-cache";
            using(var res=(HttpWebResponse)q.GetResponse()) {
                if((int)res.StatusCode>=300&&(int)res.StatusCode<400){url=new Uri(uri,res.Headers["Location"]).AbsoluteUri;continue;}
                Check(res.StatusCode==HttpStatusCode.OK,"Сервер обновлений не ответил.");
                using(var stream=res.GetResponseStream()) using(var mem=new MemoryStream()){
                    byte[] buf=new byte[32768]; int n;
                    while((n=stream.Read(buf,0,buf.Length))>0){Check(mem.Length+n<=max,"Слишком большой файл.");mem.Write(buf,0,n);}return mem.ToArray();
                }
            }
        }throw new Exception("Слишком много перенаправлений.");
    }
    public static Release Latest(string path="latest"){return Parse<Release>(Utf.GetString(Fetch(API+path)));}
    public static Asset Zip(Release r) {
        string v=r.tag_name;
        Check(Regex.IsMatch(v,@"^2\.\d{1,5}\.\d{1,5}(\.\d{1,5})?$"),"Новый формат релиза требует обновления AVEN.");
        string file="zapret-discord-youtube-"+v+".zip";
        var a=r.assets.FirstOrDefault(x=>x.name==file);
        Check(a!=null&&a.size>0&&a.size<=40000000&&a.browser_download_url=="https://github.com/Flowseal/zapret-discord-youtube/releases/download/"+v+"/"+file&&Regex.IsMatch(a.digest??"","^sha256:[a-f0-9]{64}$"),"В релизе нет подходящего ZIP с контрольной суммой.");
        return a;
    }
    public static byte[] GetZip(string v,bool privileged) {
        if(v==BaseVersion){var b=Resource("core.zip"); Check(Hash(b)==BuiltHash,"Повреждён встроенный архив.");return b;}
        string path=Path.Combine(User,"core-"+v+".zip");
        string secure=Path.Combine(SystemDir,"core-"+v+".zip");
        if(privileged && File.Exists(secure)) {
            var b=File.ReadAllBytes(secure);
            if(Hash(b)==Read(secure+".sha256")) return b;
        }
        var buf=File.ReadAllBytes(path);
        string digest=privileged?Zip(Latest("tags/"+v)).digest.Substring(7):Read(path+".sha256");
        Check(Hash(buf)==digest,"Проверка SHA-256 не пройдена. Нажмите «Обновить» ещё раз.");
        if(privileged){Write(secure,buf);Write(secure+".sha256",digest);}
        return buf;
    }
    public static string[] DefaultTargets(string s){return Regex.Matches(s,@"(?m)^\w+\s*=\s*""(?:https://)?([^""]+)""").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();}
    public static void Save(Options c){c.Validate();Write(Config,Json(c));}
    public static bool Active(int pid,string name) {
        if(pid<=0)return false;try{using(var p=Process.GetProcessById(pid))return p.ProcessName.Equals(name,StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    public static State Current(){
        try{
            var s=Parse<State>(Read(Status));
            if(s.Phase=="error"||s.Phase=="off"||Active(s.Pid,s.Service?"service":Product))return s;
        }catch{}
        return new State();
    }
    public static bool Legacy(){return new[]{"winws2","winws"}.Any(n=>Process.GetProcessesByName(n).Length>0);}
    public static string Run(string program,string args,int timeout=15000) {
        using(var p=new Process()){
            p.StartInfo=new ProcessStartInfo(Sys(program),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage)};
            p.Start();var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(timeout)){try{p.Kill();}catch{}throw new Exception("Истекло время ожидания "+program);}
            Check(p.ExitCode==0,program+" · "+p.ExitCode+" "+output.Result.Trim()+" "+err.Result.Trim());
            var raw=output.Result.Trim();
            try{return new UTF8Encoding(false,true).GetString(p.StartInfo.StandardOutputEncoding.GetBytes(raw));}catch(DecoderFallbackException){return raw;}
        }
    }
}
class Package {
    public Dictionary<string,byte[]> Files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    public string[] Strategies, Blobs, Targets;
    public Package(byte[] bytes,string version) {
        using(var z=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read)) {
            long expanded=0;string root="zapret-discord-youtube-"+version+"/";
            Data.Check(z.Entries.Count<800,"Слишком много файлов.");
            foreach(var e in z.Entries){
                string s=e.FullName.Replace('\\','/');
                Data.Check(s.StartsWith(root,StringComparison.Ordinal)&&s.IndexOf("..",StringComparison.Ordinal)<0,"Неверная структура архива.");
                s=s.Substring(root.Length);if(s==""||s.EndsWith("/"))continue;
                if(!Regex.IsMatch(s,@"^(?:general(?: \([A-Za-z0-9 _\-]+\))?\.bat|service\.bat|bin/(?:winws2\.exe|cygwin1\.dll|WinDivert\.dll|WinDivert64\.sys|[\w\-]+\.bin)|lists/[\w\-]+\.txt(?:\.backup)?|lua/[\w\-]+\.lua|utils/targets\.txt)$",RegexOptions.IgnoreCase))continue;
                expanded+=e.Length; Data.Check(expanded<80000000 && e.Length<=30000000,"Превышен размер пакета.");
                using(var f=e.Open())using(var m=new MemoryStream()){f.CopyTo(m);Data.Check(m.Length==e.Length,"Неполный файл.");Files.Add(s,m.ToArray());}
            }
        }
        foreach(var f in new[]{"bin/winws2.exe","bin/WinDivert.dll","bin/WinDivert64.sys","bin/cygwin1.dll","lua/zapret-antidpi.lua","lua/zapret-lib.lua","lua/blobs.lua","lua/wssize-compensate.lua","lua/wssize-retry.lua","lists/list-general.txt","lists/list-google.txt","lists/ipset-all.txt","general.bat","service.bat","utils/targets.txt"})
            Data.Check(Files.ContainsKey(f),"В сборке отсутствует "+f);
        Data.Check(Get("service.bat").Contains("LOCAL_VERSION="+version+"\""),"Версия архива расходится с релизом.");
        Strategies=Files.Keys.Where(x=>x.StartsWith("general")&&x.EndsWith(".bat")).Select(x=>Path.GetFileNameWithoutExtension(x)).OrderBy(x=>Regex.Replace(x,@"\d+",m=>m.Value.PadLeft(5,'0')),StringComparer.Ordinal).ToArray();
        Blobs=Files.Keys.Where(x=>x.EndsWith(".bin")&&!x.StartsWith("bin/ACTIVE_")).Select(x=>Path.GetFileName(x)).OrderBy(x=>x).ToArray();
        Targets=Data.DefaultTargets(Get("utils/targets.txt"));
        foreach(var s in Strategies) Args(s,new Options());
    }
    public string Get(string path){return Data.Utf.GetString(Files[path]);}
    public string Active(string group){return Blobs.FirstOrDefault(x=>Files["bin/"+x].SequenceEqual(Files["bin/ACTIVE_"+group+"_UDP.bin"]))??"";}
    public string Coerce(string name){return Strategies.Contains(name)?name:Strategies[0];}
    public static string Label(string s){return s=="general"?"General":s.Replace("general (","").TrimEnd(')');}
    public string Args(string name,Options c) {
        Data.Check(Strategies.Contains(name),"Стратегия не найдена.");
        string src=Get(name+".bat");int i=src.IndexOf("winws2.exe\"",StringComparison.OrdinalIgnoreCase);
        Data.Check(i>=0,"Неизвестный формат стратегии "+name);
        string a=Regex.Replace(src.Substring(i+11),@"\^[ \t]*\r?\n\s*"," ").Trim();
        Data.Check(!Regex.IsMatch(a,@"[\r\n&|<>]")&&a.StartsWith("--wf-"),"Неподдерживаемый формат "+name);
        string tcp=c.Games==1||c.Games==2?c.TCP:"12",udp=c.Games==1||c.Games==3?c.UDP:"12";
        string opt="",profile="";
        if(c.Youtube!=0){
            string[] actions={"","--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero","--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero","--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero"};
            opt="--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@../lua/wssize-compensate.lua --lua-init=@../lua/wssize-retry.lua"+(c.Youtube==1?" --blob=gz:0x00000000":"");
            profile="--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello "+actions[c.Youtube]+" --new";
        }
        a=a.Replace("%BIN%","./").Replace("%LISTS%","../lists/").Replace("%LUA%","../lua/").Replace("%GameFilterTCP%",tcp).Replace("%GameFilterUDP%",udp).Replace("%GameFilter%",tcp).Replace("%YoutubeWSOptions%",opt).Replace("%YoutubeWSProfile%",profile);
        Data.Check(!a.Contains("%")&&a.Contains("--lua-desync=")&&a.Length<30000,"Неизвестные параметры стратегии "+name);
        if(c.Apps.Count>0){
            int pos=a.IndexOf("--template=",StringComparison.Ordinal);
            Data.Check(pos>0&&a.LastIndexOf("--lua-init=",StringComparison.Ordinal)<pos,"Стратегия несовместима с исключениями.");
            a=a.Insert(pos,"--writable=../ipc --lua-init=@../lua/aven.lua ");
        }
        return "--chdir "+a.Replace("../lists/","lists/").Replace("../lua/","lua/").Replace("../ipc","ipc");
    }
    public string Guard(Options c) {
        var names=new SortedSet<string>();
        foreach(var s in Strategies)foreach(Match m in Regex.Matches(Args(s,c),@"--lua-desync=([a-zA-Z0-9_]+)"))names.Add("\""+m.Groups[1].Value+"\"");
        return Data.Text("guard.lua").Replace("AVEN_HANDLERS",string.Join(",",names));
    }
    public void Expand(string dir,Options c,string ipData) {
        foreach(string folder in new[]{"bin","bin/lists","bin/lua"})Directory.CreateDirectory(Path.Combine(dir,folder));
        dir=Path.Combine(dir,"bin");
        foreach(var pair in Files)if(pair.Key.Contains("/")&&!pair.Key.StartsWith("utils/"))Data.Write(Path.Combine(dir,pair.Key.StartsWith("bin/")?pair.Key.Substring(4):pair.Key),pair.Value);
        Action<string,string> put=(f,s)=>Data.Write(Path.Combine(dir,f),s);
        put("lists/list-general-user.txt",c.Domains.Trim().Length==0?"domain.example.abc\n":c.Domains.Trim()+"\n");
        put("lists/list-exclude-user.txt",c.Ignore.Trim().Length==0?"domain.example.abc\n":c.Ignore.Trim()+"\n");
        put("lists/ipset-exclude-user.txt",c.IgnoreIP.Trim().Length==0?"203.0.113.113/32\n":c.IgnoreIP.Trim()+"\n");
        put("lists/ipset-all.txt",c.IPSet==0?"203.0.113.113/32\n":c.IPSet==1?"":ipData);
        foreach(var item in new[]{new[]{"DISCORD",c.Discord},new[]{"GAME",c.Game}})if(Blobs.Contains(item[1]))
            Data.Write(Path.Combine(dir,"ACTIVE_"+item[0]+"_UDP.bin"),Files["bin/"+item[1]]);
        if(c.Apps.Count!=0)put("lua/aven.lua",Guard(c));
    }
    public string NetworkList(){
        return Get(Files.ContainsKey("lists/ipset-all.txt.backup")?"lists/ipset-all.txt.backup":"lists/ipset-all.txt");
    }
}
}

