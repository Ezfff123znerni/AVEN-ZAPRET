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
    public static Probe CheckSite(string host,int method,bool dpi,Func<bool> cancel,bool quick=false) {
        var item=new Probe{Text=host+"   "};
        if(cancel())return item;
        try{
            if(host.StartsWith("PING:")){
                using(var p=new Ping()){var r=p.Send(host.Substring(5),1600);item.Ok=r.Status==IPStatus.Success;item.Ms=r.RoundtripTime;item.Text+=item.Ok?r.RoundtripTime+" мс":r.Status.ToString();return item;}
            }
            Data.Check(Data.Host(host),"Неверный адрес");
            item.Text+=Labels[method]+"   ";
            string args="-q --noproxy \"*\" -s --connect-timeout 3 -m "+(dpi?"5":"4")+" -o NUL -w \"%{http_code} %{time_total} %{size_upload} %{size_download}\" "+Variants[method]+(dpi?" --range 0-65535 -X POST --data-binary @-":" -I")+" https://"+host+"/";
            if(quick){
                if(host=="i.ytimg.com")args+="generate_204";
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
                if(quick||host=="www.youtube.com"||host=="discord.com")item.Ok=item.Ok&&code<400;
                string status=p.ExitCode!=0?"curl "+p.ExitCode:code.ToString();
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
        return new Sample{Name=name,Good=good.Count,Count=jobs.Length,Ms=good.Count==0?double.MaxValue:good.Average(x=>x.Ms),Details=string.Join("\r\n",rows.Select(x=>"    "+x.Text))};
    }
    public static Sample Top(IEnumerable<Sample> samples){return samples.Where(x=>x.Good>0).OrderByDescending(x=>x.Good).ThenBy(x=>x.Ms).FirstOrDefault();}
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
                if(S.Service&&mode=="scan"){
                    for(int i=0;i<60&&!stopping()&&!NetworkInterface.GetIsNetworkAvailable();i++)Thread.Sleep(500);
                    if(!stopping())Thread.Sleep(1800);
                }
                var choices=mode=="scan"||c.Subset.Length==0?pkg.Strategies:pkg.Strategies.Intersect(c.Subset).ToArray();
                if(fast)choices=c.Fast.Intersect(pkg.Strategies).ToArray();
                var hosts=Bench.Sites(c,mode);
                Data.Check(hosts.Length>0&&choices.Length>0,"Нет доступных адресов или стратегий для проверки.");
                var scores=new List<Sample>();var report=new StringBuilder();
                S.Total=choices.Length;
                foreach(string s in choices) {
                    if(stopping())break;
                    S.Name=s;Publish("scan","Проверяю "+Package.Label(s)+"  ·  "+(S.Done+1)+" из "+S.Total);
                    try {
                        Start(s,S.Done==0);
                        var r=Bench.Run(s,mode,hosts,stopping);
                        if(stopping())break;
                        if(proc.HasExited)throw new Exception(Tail(errors.ToString()));
                        scores.Add(r);report.AppendLine(r.Summary()).AppendLine(r.Details).AppendLine();
                    }catch(Exception ex){
                        report.AppendLine(Package.Label(s)+" · "+ex.Message);
                        if(Data.Legacy()&&(proc==null||proc.HasExited))throw;
                    }finally{StopCore();}
                    S.Done++;
                    Data.Write(Path.Combine(Data.SystemDir,"results.txt"),report.ToString());
                }
                if(stopping())return;
                var top=Bench.Top(scores);
                if(mode=="scan")try{Round.Push(scores,fast);}catch(IOException){}catch(UnauthorizedAccessException){}
                string summary=top!=null?"Лучшая по результатам теста — "+top.Summary():"Успешных ответов нет. Сохранена прежняя стратегия.";
                if(scores.Count==0)summary="Не удалось запустить стратегии. Подробности в результатах.";
                S.Report=summary;
                Data.Write(Path.Combine(Data.SystemDir,"results.txt"),DateTime.Now.ToString("dd.MM.yyyy HH:mm")+"    ·    "+summary+"\r\n\r\n"+string.Join("\r\n",scores.OrderByDescending(x=>x.Good).ThenBy(x=>x.Ms).Select(x=>x.Summary()))+"\r\n\r\n"+report);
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
    public ZapretService(){ServiceName=Data.ServiceName;CanStop=true;CanShutdown=true;AutoLog=false;}
    protected override void OnStart(string[] args){
        var c=Data.Parse<Options>(Data.Read(Manager.ServiceConfig));c.Validate();
        string fallback=c.Core;
        if(args.Length==0)Manager.UsePending(c);
        string mode=args.Length>0&&new[]{"start","scan","fast","test","dpi"}.Contains(args[0])?args[0]:c.Boot==2?"scan":"start";
        job=new Thread(()=>{
            try{
                try{using(var e=new Engine(c,true,()=>halt.WaitOne(0)))e.Run(mode);}
                catch{
                    if(c.Core==fallback||halt.WaitOne(0))throw;
                    c.Core=fallback;
                    using(var e=new Engine(c,true,()=>halt.WaitOne(0)))e.Run("start");
                }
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

