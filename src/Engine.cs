using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.ServiceProcess;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace Aven {
class Sample {
    public string Name,Details;
    public int Good,Count;
    public int[] Times;
    public bool Confirmed;
    public bool Both{get{return Times!=null&&(Times[0]>=0||Times[1]>=0)&&(Times[2]>=0||Times[3]>=0);}}
    public double Ms;
    public string Summary(){return Package.Label(Name)+"    ·    "+Good+" из "+Count+"    ·    "+(Good>0?Math.Round(Ms)+" мс":"нет ответа");}
}
class Probe {
    public string Text;
    public bool Ok;
    public double Ms;
}
class Bench {
    class Site {public string host{get;set;}}
    static readonly string[] Quick={"www.youtube.com","i.ytimg.com","discord.com","cdn.discordapp.com"};
    static readonly string[] Variants={"--http1.1","--tlsv1.2 --tls-max 1.2","--tlsv1.3 --tls-max 1.3"};
    static readonly string[] Labels={"HTTP","TLS 1.2","TLS 1.3"};
    public static string[] Sites(Options c,string action) {
        if(action=="scan")return Quick;
        if(action!="dpi")return c.Targets;
        if(Data.Host(c.DpiHost))return new[]{c.DpiHost};
        return Data.Parse<Site[]>(Data.Utf.GetString(Data.Fetch("https://hyperion-cs.github.io/dpi-checkers/ru/tcp-16-20/suite.v2.json"))).Select(x=>x.host).Where(Data.Host).Distinct().Take(72).ToArray();
    }
    internal static bool QuickOk(string host,int code,string bytes,string contentType){
        if(host==Quick[0]||host==Quick[1])return code==204;
        int count;
        if(code!=200||!int.TryParse(bytes,out count)||count<=0)return false;
        var mime=contentType.Split(';')[0].Trim().ToLowerInvariant();
        return host==Quick[2]&&mime=="application/json"||host==Quick[3]&&mime=="image/png";
    }
    public static Probe CheckSite(string host,int method,bool dpi,Func<bool> cancel,bool quick=false) {
        var item=new Probe{Text=host+"   "};
        if(cancel())return item;
        try{
            if(host.StartsWith("PING:")){
                using(var p=new Ping()){var r=p.Send(host.Substring(5),1600);item.Ok=r.Status==IPStatus.Success;item.Ms=r.RoundtripTime;item.Text+=item.Ok?r.RoundtripTime+" мс":r.Status.ToString();return item;}
            }
            Data.Check(Data.Host(host),"Неверный адрес");
            item.Text+=Labels[method]+"   ";
            string args="-q --noproxy \"*\" -s --connect-timeout 3 -m "+(dpi?"5":"4")+" -o NUL -w \"%{http_code} %{time_total} %{size_upload} %{size_download} %{content_type}\" "+Variants[method]+(dpi?" --range 0-65535 -X POST --data-binary @-":quick?" --max-filesize 65536":" -I")+" https://"+host+"/";
            if(quick){
                if(host=="www.youtube.com"||host=="i.ytimg.com")args+="generate_204";
                if(host=="discord.com")args+="api/v10/gateway";
                if(host=="cdn.discordapp.com")args+="embed/avatars/0.png";
            }
            using(var p=new Process()){
                p.StartInfo=new ProcessStartInfo(Data.Sys("curl.exe"),args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=dpi,RedirectStandardOutput=true,RedirectStandardError=true};
                p.Start();
                var result=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
                if(dpi){
                    var payload=new byte[65536];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(payload);
                    try{p.StandardInput.BaseStream.Write(payload,0,payload.Length);p.StandardInput.Close();}catch(IOException){}
                }
                var sw=Stopwatch.StartNew();
                while(!p.WaitForExit(90)) if(cancel()||sw.ElapsedMilliseconds>7000){try{p.Kill();}catch{}item.Text+="прервано";return item;}
                var s=result.Result.Trim().Split(' ');int code;double seconds;
                if(s.Length<4||!int.TryParse(s[0],out code)||!double.TryParse(s[1],NumberStyles.Float,CultureInfo.InvariantCulture,out seconds)){item.Text+="нет ответа";return item;}
                item.Ms=seconds*1000;
                item.Ok=p.ExitCode==0&&code>=200&&code<500&&code!=451&&code!=407;
                if(quick)item.Ok=p.ExitCode==0&&QuickOk(host,code,s[3],s.Length>4?s[4]:"");
                else if(host=="www.youtube.com"||host=="discord.com")item.Ok=item.Ok&&code<400;
                string status=p.ExitCode!=0?"curl "+p.ExitCode:code.ToString();
                if(quick&&p.ExitCode==0&&!item.Ok)status+=" (неожиданный ответ)";
                if(dpi&&p.ExitCode!=0&&s[2]!="0"&&s[3]=="0"&&seconds>=4.9)status="тайм-аут после отправки";
                item.Text+=status+"   "+Math.Round(item.Ms)+" мс"+(dpi?"   ↑"+s[2]+"  ↓"+s[3]:"");
                GC.KeepAlive(stderr);
            }
        }catch(Exception e){item.Text+=e.Message;}
        return item;
    }
    public static Sample Run(string name,string action,string[] hosts,Func<bool> cancel) {
        var jobs=hosts.SelectMany(h=>Enumerable.Range(0,h.StartsWith("PING:")||action=="scan"?1:3).Select(m=>new{h,m})).ToArray();
        var rows=new Probe[jobs.Length];
        Parallel.For(0,jobs.Length,new ParallelOptions{MaxDegreeOfParallelism=8},i=>{rows[i]=CheckSite(jobs[i].h,jobs[i].m,action=="dpi",cancel,action=="scan");});
        var good=rows.Where(x=>x.Ok).ToList();
        return new Sample{Name=name,Good=good.Count,Count=jobs.Length,Ms=good.Count==0?double.MaxValue:good.Average(x=>x.Ms),
            Times=action=="scan"?rows.Select(x=>x.Ok?Math.Max(1,(int)Math.Round(x.Ms)):-1).ToArray():null,
            Details=string.Join("\r\n",rows.Select(x=>"    "+x.Text))};
    }
    public static IEnumerable<Sample> Ranked(IEnumerable<Sample> samples){
        return samples.OrderByDescending(x=>x.Confirmed&&x.Both).ThenByDescending(x=>x.Good).ThenBy(x=>x.Ms);
    }
    public static Sample Top(IEnumerable<Sample> samples){return Ranked(samples).FirstOrDefault(x=>x.Good>0);}
}
partial class Engine:IDisposable {
    Options c;
    Package pkg;
    OwnerLookup owners;
    Process proc;
    readonly string bin=Path.Combine(Data.RunDir,"bin");
    readonly Func<bool> stopping;
    public State S;
    StringBuilder errors;
    public Engine(Options config,bool service,Func<bool> cancel){
        c=config;stopping=cancel;
        S=new State{Automatic=c.Automatic,Id=c.Id,Pid=Process.GetCurrentProcess().Id,Service=service,Version=c.Core};
    }
    public void Publish(string phase,string msg) {
        S.Phase=phase;S.Message=msg;S.Stamp=DateTime.UtcNow.ToString("o");S.WinPid=proc!=null&&!proc.HasExited?proc.Id:0;
        if(owners!=null){S.Skipped=owners.Skipped;S.Unknown=owners.Unknown;}
        Data.Write(Data.Status,Data.Json(S));
    }
    void StopCore(){
        if(proc==null)return;
        try{if(!proc.HasExited){proc.Kill();proc.WaitForExit(4000);}}catch(InvalidOperationException){}finally{proc.Dispose();proc=null;}
    }
    void Start(string strategy,bool validate) {
        StopCore();
        if(Data.Legacy())throw new Exception("Уже работает другая копия Zapret. Закройте её и попробуйте снова.");
        string args=pkg.Args(strategy,c);
        S.Name=strategy;
        if(validate){
            using(var p=Process.Start(new ProcessStartInfo(Path.Combine(bin,"winws2.exe"),"--intercept=0 "+args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bin,RedirectStandardOutput=true,RedirectStandardError=true})){
                var o=p.StandardOutput.ReadToEndAsync();var e=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(12000)){p.Kill();throw new Exception("Ядро не завершило проверку.");}
                Data.Check(p.ExitCode==0,"Ядро отклонило параметры. "+Tail(e.Result+" "+o.Result));
            }
        }
        errors=new StringBuilder();proc=new Process();
        proc.StartInfo=new ProcessStartInfo(Path.Combine(bin,"winws2.exe"),args){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=bin,RedirectStandardOutput=true,RedirectStandardError=true};
        var output=errors;
        DataReceivedEventHandler receive=(x,y)=>{if(!string.IsNullOrEmpty(y.Data))lock(output){if(output.Length>5000)output.Remove(0,2500);output.AppendLine(y.Data);}};
        proc.ErrorDataReceived+=receive;proc.OutputDataReceived+=receive;proc.Start();proc.BeginErrorReadLine();proc.BeginOutputReadLine();
        if(proc.WaitForExit(680))throw new Exception("Ядро завершило работу. "+Tail(errors.ToString()));
    }
    static string Tail(string s){return s.Length<650?s.Trim():s.Substring(s.Length-650).Trim();}
    void AwaitNetwork(){
        Publish("start","Жду подключения к сети…");
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<45&&!stopping()){
            if(Online()){
                var lookups=new[]{"www.youtube.com","discord.com"}.Select(host=>Task.Run(()=>{
                    try{return Dns.GetHostAddresses(host).Length>0;}catch{return false;}
                })).ToArray();
                while(!stopping()&&clock.Elapsed.TotalSeconds<45){
                    if(lookups.Any(x=>x.IsCompleted&&x.Result))return;
                    if(lookups.All(x=>x.IsCompleted))break;
                    Thread.Sleep(150);
                }
            }
            Thread.Sleep(500);
        }
    }
    Sample MeasureStrategy(string name,string mode,string[] hosts,StringBuilder report,bool validate){
        try {
            Start(name,validate);
            var r=Bench.Run(name,mode,hosts,stopping);
            if(stopping())return null;
            if(proc.HasExited)throw new Exception(Tail(errors.ToString()));
            report.AppendLine(r.Summary()).AppendLine(r.Details).AppendLine();
            return r;
        }catch(Exception ex){
            report.AppendLine(Package.Label(name)+" · "+ex.Message);
            if(Data.Legacy()&&(proc==null||proc.HasExited))throw;
            return null;
        }finally{StopCore();}
    }
    public void Run(string mode) {
        try{
            bool fast=mode=="fast";
            if(fast)mode="scan";
            Publish("start","Подготовка ядра…");
            c.Validate();
            pkg=new Package(Data.GetZip(c.Core,true),c.Core);
            c.Strategy=pkg.Coerce(c.Strategy);
            if(c.Targets.Length==0)c.Targets=pkg.Targets;
            string ipFile=Path.Combine(Data.SystemDir,"ipset.txt");
            string ips=File.Exists(ipFile)?Data.Read(ipFile):pkg.NetworkList();
            pkg.Expand(Data.RunDir,c,ips);
            if(c.Apps.Count>0){owners=new OwnerLookup(c.Apps);owners.Start(bin);}
            if(stopping())return;
            if(mode=="scan"||mode=="test"||mode=="dpi"){
                if(S.Service&&mode=="scan")AwaitNetwork();
                var choices=mode=="scan"||c.Subset.Length==0?pkg.Strategies:pkg.Strategies.Intersect(c.Subset).ToArray();
                if(fast)choices=c.Fast.Intersect(pkg.Strategies).ToArray();
                var hosts=Bench.Sites(c,mode);
                Data.Check(hosts.Length>0&&choices.Length>0,"Нет доступных адресов или стратегий для проверки.");
                var scores=new List<Sample>();var report=new StringBuilder();
                Sample top;
                while(true){
                    S.Total=S.Done+choices.Length;
                    foreach(string s in choices) {
                        if(stopping())return;
                        S.Name=s;Publish("scan","Проверяю "+Package.Label(s)+"  ·  "+(S.Done+1)+" из "+S.Total);
                        var r=MeasureStrategy(s,mode,hosts,report,S.Done==0);
                        if(stopping())return;
                        if(r!=null)scores.Add(r);
                        S.Done++;
                        Data.Write(Path.Combine(Data.SystemDir,"results.txt"),report.ToString());
                    }
                    if(mode!="scan"){top=Bench.Top(scores);break;}
                    top=AutoPolicy.Confirm(scores,name=>{
                        S.Name=name;Publish("scan","Перепроверяю "+Package.Label(name)+"…");
                        report.AppendLine("Повторная проверка");
                        return MeasureStrategy(name,mode,hosts,report,false);
                    },stopping);
                    if(stopping())return;
                    if(!fast)break;
                    choices=AutoPolicy.Remaining(pkg.Strategies,choices,c.Automatic,top);
                    if(choices.Length==0)break;
                    fast=false;
                    report.AppendLine("Расширенный подбор");
                }
                if(stopping())return;
                if(mode=="scan")try{Round.Push(scores,fast);}catch(IOException){}catch(UnauthorizedAccessException){}
                string summary=top!=null?"Лучшая по результатам теста — "+top.Summary():
                    mode=="scan"?"Нет подтверждённого обхода для обоих сервисов. Сохранена прежняя стратегия.":"Успешных ответов нет. Сохранена прежняя стратегия.";
                if(scores.Count==0)summary="Не удалось запустить стратегии. Подробности в результатах.";
                S.Report=summary;
                Data.Write(Path.Combine(Data.SystemDir,"results.txt"),DateTime.Now.ToString("dd.MM.yyyy HH:mm")+"    ·    "+summary+"\r\n\r\n"+string.Join("\r\n",Bench.Ranked(scores).Select(x=>x.Summary()))+"\r\n\r\n"+report);
                if(mode=="scan"&&top!=null)c.Strategy=top.Name;
                if(mode!="scan"&&!c.Resume || mode=="scan"&&top==null&&!S.Service&&!c.Resume&&!c.Automatic){S.Name="";Publish("off",summary);return;}
            }
            if(stopping())return;
            Publish("start","Включаю "+Package.Label(c.Strategy)+"…");Start(c.Strategy,true);
            if(mode=="scan")SaveWinner();
            S.ConnectedAt=DateTime.UtcNow.Ticks;
            Publish("on",S.Report!=""?S.Report:"Zapret включён");
            var automatic=c.Automatic?new AutoPolicy(DateTime.UtcNow):null;
            int ticks=0;
            while(!stopping()){
                if(proc.WaitForExit(200))throw new Exception("Ядро остановлено. "+Tail(errors.ToString()));
                if(automatic!=null&&DateTime.UtcNow>=automatic.Next){
                    AutoCheck(automatic);if(stopping())break;
                }
                if(++ticks%10==0&&owners!=null&&(owners.Skipped!=S.Skipped||owners.Unknown!=S.Unknown))Publish("on",S.Message);
            }
        }catch(Exception e){StopCore();Publish("error",e.Message);throw;}
        finally{
            StopCore();
            if(S.Phase!="error"&&S.Phase!="off")Publish("off","Zapret выключен");
        }
    }
    public void Dispose(){StopCore();if(owners!=null)owners.Dispose();}
}
class ZapretService:ServiceBase {
    ManualResetEvent halt=new ManualResetEvent(false);
    Thread job;
    BootCycle cycle;
    volatile bool newBoot;
    public ZapretService(){
        ServiceName=Data.ServiceName;CanStop=true;CanShutdown=true;AutoLog=false;
        CanHandlePowerEvent=true;CanHandleSessionChangeEvent=true;
    }
    protected override bool OnPowerEvent(PowerBroadcastStatus power){
        if(cycle!=null&&(power==PowerBroadcastStatus.ResumeAutomatic||power==PowerBroadcastStatus.ResumeSuspend||
            power==PowerBroadcastStatus.ResumeCritical))cycle.Signal();
        return true;
    }
    protected override void OnSessionChange(SessionChangeDescription change){
        if(cycle!=null&&change.Reason==SessionChangeReason.SessionLogon)cycle.Signal();
    }
    bool Stopping(){
        if(halt.WaitOne(0)||newBoot)return true;
        // Only the owning worker reads the journal, never a parallel network probe.
        if(Thread.CurrentThread==job&&cycle.Poll(DateTime.UtcNow))newBoot=true;
        return newBoot;
    }
    protected override void OnStart(string[] args){
        var c=Data.Parse<Options>(Data.Read(Manager.ServiceConfig));c.Validate();
        cycle=new BootCycle(DateTime.UtcNow,BootCycle.LastFastStart);
        string mode=args.Length>0&&new[]{"start","scan","fast","test","dpi"}.Contains(args[0])?args[0]:BootCycle.Mode(c.Boot);
        job=new Thread(()=>{
            try{
                bool startup=args.Length==0;
                do{
                    newBoot=false;
                    string fallback=c.Core;
                    if(startup)Manager.UsePending(c);
                    try{using(var e=new Engine(c,true,Stopping))e.Run(mode);}
                    catch{
                        if(halt.WaitOne(0))break;
                        if(!newBoot){
                            if(c.Core==fallback)throw;
                            c.Core=fallback;
                            using(var e=new Engine(c,true,Stopping))e.Run(mode);
                        }
                    }
                    if(!newBoot||halt.WaitOne(0))break;
                    c=Data.Parse<Options>(Data.Read(Manager.ServiceConfig));c.Validate();
                    if(c.Boot==0)break;
                    startup=true;mode=BootCycle.Mode(c.Boot);
                }while(!halt.WaitOne(0));
            }catch{ExitCode=1;}
            if(!halt.WaitOne(0))ThreadPool.QueueUserWorkItem(x=>{try{Stop();}catch{}});
        }){IsBackground=true};job.Start();
        var update=new Thread(()=>{
            if(halt.WaitOne(30000))return;
            do{
                try{Manager.PrepareUpgrade();}catch{}
            }while(!halt.WaitOne(TimeSpan.FromHours(6)));
        }){IsBackground=true};
        update.Start();
    }
    protected override void OnStop(){halt.Set();if(job!=null)job.Join(17000);}
    protected override void OnShutdown(){OnStop();}
}
}

