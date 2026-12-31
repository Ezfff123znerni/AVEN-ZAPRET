using System;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Aven {
sealed class VpnDelay {
    // Ms is the selected metric. A server may block ICMP while the VPN still works.
    public readonly int Ms,FirstMs;
    public bool Verified{get{return FirstMs>0;}}
    public readonly string Info;
    public readonly DateTime When=DateTime.UtcNow;
    public VpnDelay(int value,string info):this(value,info,value){}
    VpnDelay(int value,string info,int first){Ms=value;Info=info;FirstMs=first;}
    internal VpnDelay(int value,int first,DateTime when):this(value,"Сохранённый замер",first){When=when;}
    public static bool ValidUrl(string text){
        Uri uri;
        return text!=null&&text.Length<=2048&&Uri.TryCreate(text,UriKind.Absolute,out uri)&&
            (uri.Scheme=="http"||uri.Scheme=="https")&&uri.UserInfo==""&&!uri.IsLoopback&&uri.Fragment==""&&!text.Any(char.IsWhiteSpace);
    }
    static int Time(Stopwatch sw){return Math.Max(1,(int)sw.ElapsedMilliseconds);}
    internal static bool Accepted(string url,int status){
        return String.Equals(url,VpnBook.DefaultTestUrl,StringComparison.OrdinalIgnoreCase)
            ?status==204:status>=200&&status<300;
    }
    static VpnDelay Http(VpnProbe probe,string url,string verb,bool repeat,CancellationToken cancel){
        if(!ValidUrl(url))throw new FormatException();
        var uri=new Uri(url);
        var proxy=probe.Proxy();
        if(proxy.IsBypassed(uri))throw new InvalidOperationException();
        // Share connections within one profile test only, even when a local port is reused.
        string group=Guid.NewGuid().ToString("N");
        ServicePoint point=null;
        var total=Stopwatch.StartNew();
        int first=0;
        string info="";
        var warm=new List<int>(3);
        try{
            for(int i=0;i<=(repeat?3:0);i++){
                cancel.ThrowIfCancellationRequested();
                int remaining=7500-(int)total.ElapsedMilliseconds;
                if(remaining<=0)throw new WebException("Timeout",WebExceptionStatus.Timeout);
                var request=(HttpWebRequest)WebRequest.Create(uri);
                request.Method=verb;request.Proxy=proxy;request.ConnectionGroupName=group;
                request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                request.Headers["Cache-Control"]="no-cache, no-store";
                request.Timeout=remaining;request.ReadWriteTimeout=remaining;
                request.KeepAlive=repeat&&i<3;request.AllowAutoRedirect=false;
                request.UserAgent="AVEN-ZAPRET/"+AppRelease.Display(AppRelease.Installed);
                if(point==null)point=request.ServicePoint;
                using(cancel.Register(request.Abort)){
                    var sw=Stopwatch.StartNew();
                    using(var reply=(HttpWebResponse)request.GetResponse()){
                        int elapsed=Time(sw),code=(int)reply.StatusCode;
                        if(!Accepted(url,code))return new VpnDelay(-1,"Неожиданный ответ через VPN  ·  HTTP "+code);
                        if(i==0){
                            first=elapsed;
                            info="Первый ответ через VPN  ·  "+first+" мс  ·  "+verb+" "+code;
                        }else warm.Add(elapsed);
                        // Do not repeatedly download a custom test page, or time a known reconnect.
                        if(!repeat||reply.ProtocolVersion<HttpVersion.Version11||
                           (reply.Headers["Connection"]??"").IndexOf("close",StringComparison.OrdinalIgnoreCase)>=0||
                           (verb=="GET"&&code!=204&&reply.ContentLength!=0))break;
                    }
                }
            }
        }finally{if(point!=null)point.CloseConnectionGroup(group);}
        cancel.ThrowIfCancellationRequested();
        if(warm.Count==0)return new VpnDelay(first,info+(repeat?"\nСайт не подходит для повторного замера.":""));
        int median=warm.Count==2?(warm[0]+warm[1]+1)/2:warm.OrderBy(n=>n).ElementAt(warm.Count/2);
        return new VpnDelay(median,"Через VPN  ·  "+median+" мс\n"+info+
            "\nПовторные запросы  ·  "+string.Join(" / ",warm)+" мс",first);
    }
    internal static VpnDelay WithDirect(VpnDelay check,int method,int time){
        if(!check.Verified)return check;
        string name=method==0?"ICMP":"TCP";
        return new VpnDelay(time,"До сервера  ·  "+name+(time>0?" "+time+" мс":" без ответа")+"\n"+check.Info,check.FirstMs);
    }
    public static VpnDelay Measure(string raw,int method,string url,VpnProbe probe,CancellationToken cancel,bool firstOnly=false){
        cancel.ThrowIfCancellationRequested();
        VpnDelay sample;
        try{
            sample=Http(probe,url,method==3?"HEAD":"GET",method>=2&&!firstOnly,cancel);
            cancel.ThrowIfCancellationRequested();
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                cancel.ThrowIfCancellationRequested();
                return new VpnDelay(-1,response!=null?"Ответ HTTP "+(int)response.StatusCode:
                    ex.Status==WebExceptionStatus.Timeout?"Истекло время проверки":"Нет ответа сайта через VPN");
            }
        }catch{cancel.ThrowIfCancellationRequested();return new VpnDelay(-1,"Не удалось проверить VPN");}
        if(sample.Ms<0||method>=2)return sample;
        // A raw TCP/ICMP reply alone never gives a server a positive score.
        int direct=-1;
        try{direct=Direct(VpnNode.Parse(raw),method,cancel).Ms;}
        catch{cancel.ThrowIfCancellationRequested();}
        cancel.ThrowIfCancellationRequested();
        return WithDirect(sample,method,direct);
    }
    internal static VpnDelay Direct(VpnNode node,int method,CancellationToken cancel){
        IPAddress ip;
        if(!IPAddress.TryParse(node.Host,out ip)){
            var dns=Dns.GetHostAddressesAsync(node.Host);
            if(!dns.Wait(3200,cancel))throw new TimeoutException();
            ip=dns.Result.OrderByDescending(x=>x.AddressFamily==AddressFamily.InterNetwork).First();
        }
        cancel.ThrowIfCancellationRequested();
        if(method==0){
            using(var ping=new Ping()){
                var result=ping.Send(ip,3000);
                if(result.Status!=IPStatus.Success)throw new TimeoutException();
                return new VpnDelay(Math.Max(1,(int)result.RoundtripTime),"ICMP");
            }
        }
        using(var tcp=new TcpClient(ip.AddressFamily)){
            var sw=Stopwatch.StartNew();
            var task=tcp.ConnectAsync(ip,node.Port);
            if(!task.Wait(3200,cancel))throw new TimeoutException();
            return new VpnDelay(Time(sw),"TCP");
        }
    }
}
partial class Main {
    readonly Dictionary<string,VpnDelay> pingValues=new Dictionary<string,VpnDelay>();
    readonly Dictionary<string,List<Border>> pingWidgets=new Dictionary<string,List<Border>>();
    readonly HashSet<string> pendingPing=new HashSet<string>();
    CancellationTokenSource pingJob,vpnStartup;
    Action afterPings;
    Button pingAction;
    bool startedVpnChecks;
    DateTime nextPing;
    string pingProgress="";
    void ResetPingGroup(VpnBook copy){
        CancelPings();nextPing=DateTime.MinValue;
        var saved=new HashSet<string>(copy.Groups.SelectMany(g=>g.Links));
        foreach(string key in labelsByKey.Keys.Where(k=>!saved.Contains(k)).ToArray())labelsByKey.Remove(key);
        bool removed=false;
        foreach(string key in pingValues.Keys.Where(k=>!saved.Contains(k)).ToArray())removed|=pingValues.Remove(key);
        if(removed)SavePingHistory();
    }
    int PingRank(string key,bool descending){
        VpnDelay sample;
        if(!pingValues.TryGetValue(key,out sample)||sample.Ms<0)return int.MaxValue;
        return descending?-sample.Ms:sample.Ms;
    }
    string ServerTitle(string raw){
        return ServerRow(raw).Name;
    }
    void SavePingSetting(Action<VpnBook> edit){
        Data.Check(VpnReady,"Дождитесь завершения операции.");
        var copy=vpn.Clone();edit(copy);if(!sim)copy.Save();
        bool reset=copy.PingMethod!=vpn.PingMethod||copy.PingFirst!=vpn.PingFirst||copy.TestUrl!=vpn.TestUrl;
        if(reset)CancelPings();
        if(copy.PingMinutes!=vpn.PingMinutes){CancelPings();nextPing=DateTime.MinValue;}
        vpn=copy;
        if(reset)ClearPingHistory();
    }
    void UpdatePingAction(){
        if(pingAction==null)return;
        pingAction.Content=pingJob==null?Caption("Пинг · "+PingMethods[vpn.PingMethod],"Мониторинг",Fg):Caption(pingProgress,"close",Accent,13);
        pingAction.IsEnabled=VpnReady||pingJob!=null;
        pingAction.ToolTip=pingJob==null?"Проверить ответ сайта через серверы в списке":"Остановить проверку";
    }
    void UpdateCell(string key){
        List<Border> cells;if(!pingWidgets.TryGetValue(key,out cells))return;
        VpnDelay value;bool has=pingValues.TryGetValue(key,out value);
        bool busy=!has&&pendingPing.Contains(key);
        string tip=has?(value.Verified?"Сайт ответил":"Нет ответа")+"   ·   "+value.When.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss")+"\n"+value.Info:
            busy?"Идёт проверка через VPN":"Проверить через VPN";
        foreach(var widget in cells){
            if(busy||!has||value.Ms<0){
                string text=busy?"Проверка":!has?"—":value.Verified?"Нет "+PingMethods[vpn.PingMethod]:"Нет ответа";
                var label=VpnText(text,12,busy?Accent:has&&!value.Verified?"#FF939E":Mute,true);
                label.HorizontalAlignment=HorizontalAlignment.Center;widget.Child=label;
            }else widget.Child=Signal(value.Ms,vpn.PingStyle,value.Ms+"ms");
            widget.ToolTip=tip;System.Windows.Automation.AutomationProperties.SetName(widget,tip);
        }
    }
    Border PingCell(string key){
        var widget=new Border{Width=82,Height=38,Background=System.Windows.Media.Brushes.Transparent,Cursor=System.Windows.Input.Cursors.Hand};
        List<Border> cells;
        if(!pingWidgets.TryGetValue(key,out cells))pingWidgets[key]=cells=new List<Border>();
        cells.Add(widget);UpdateCell(key);
        widget.MouseLeftButtonUp+=(o,e)=>{e.Handled=true;if(pingJob==null&&VpnReady)BeginPings(new[]{key},true);};
        return widget;
    }
    static FrameworkElement Signal(int ms,int style,string label){
        var panel=H();panel.HorizontalAlignment=HorizontalAlignment.Center;
        int n=ms<0?0:ms<=90?4:ms<=160?3:ms<=280?2:1;
        string color=n==4?"#42E58B":n==3?"#9ADA77":n==2?"#FFBF62":"#F57E89";
        if(style!=0){
            bool dots=style==3;
            var bars=H();bars.Height=dots?6:15;
            for(int i=0;i<4;i++)bars.Children.Add(new Border{Width=dots?5:3,Height=dots?5:6+3*i,
                VerticalAlignment=VerticalAlignment.Bottom,Background=B(i<n?color:"#50515D"),
                CornerRadius=new CornerRadius(dots?3:1),Margin=new Thickness(0,0,dots?3:1,0)});
            panel.Children.Add(bars);
        }
        if(style==0||style==2){
            var txt=VpnText(label,12.5,style==0&&ms>=0?color:"#B5B6C7",true);
            if(style==2)txt.Margin=new Thickness(5,0,0,0);panel.Children.Add(txt);
        }
        return panel;
    }
    void CancelPings(){
        var job=pingJob;if(job==null)return;
        pingJob=null;job.Cancel();pendingPing.Clear();
        SavePingHistory();
        foreach(string key in pingWidgets.Keys)UpdateCell(key);
        nextPing=DateTime.UtcNow.AddMinutes(vpn.PingMinutes);UpdatePingAction();ShowVpnHealth();
    }
    async void BeginPings(IEnumerable<string> source,bool single=false){
        if(sim||!VpnReady||pingJob!=null)return;
        var keys=source.Distinct().OrderByDescending(k=>k==vpn.Current().Selected).ToArray();
        if(keys.Length==0)return;
        var job=pingJob=new CancellationTokenSource();var token=job.Token;
        int method=vpn.PingMethod,protocol=vpn.XhttpMode;string url=vpn.TestUrl;
        bool firstOnly=vpn.PingFirst;
        var active=VpnOn?vpn.Current().Selected:null;
        var live=vpnProbe;
        StartPingRows(keys);
        pingProgress="0/"+keys.Length;UpdatePingAction();ShowVpnHealth();
        int done=0;
        Action<string,VpnDelay> update=(key,sample)=>{
            if(pingJob!=job||quitting)return;
            pendingPing.Remove(key);pingValues[key]=sample;UpdateCell(key);
            if(DateTime.UtcNow>=nextPingSave)SavePingHistory();
            if(key==active)ShowVpnHealth();
            pingProgress=(++done)+"/"+keys.Length;UpdatePingAction();
        };
        try{
            if(active!=null&&pendingPing.Contains(active)){
                var result=await Task.Run(()=>VpnDelay.Measure(active,method,url,live,token,firstOnly),token);
                update(active,result);
            }
            token.ThrowIfCancellationRequested();
            var remaining=keys.Where(k=>k!=active).ToArray();
            if(remaining.Length!=0){
                var progress=new Progress<int>(n=>{if(pingJob==job){pingProgress=n+" %";UpdatePingAction();}});
                var exe=await Task.Run(()=>VpnAssets.Prepare(false,n=>((IProgress<int>)progress).Report(n),token),token);
                string xray=null;
                bool needsXray=await Task.Run(()=>remaining.Any(k=>VpnNode.Parse(k).Xray!=null),token);
                if(needsXray){
                    try{xray=await Task.Run(()=>XrayCore.Prepare(n=>((IProgress<int>)progress).Report(n),token),token);}
                    catch{
                        token.ThrowIfCancellationRequested();
                        foreach(var key in remaining.Where(k=>ServerRow(k).Xhttp))update(key,new VpnDelay(-1,"Не удалось загрузить Xray"));
                        remaining=remaining.Where(k=>!ServerRow(k).Xhttp).ToArray();
                        Notify("Не удалось подготовить Xray. Повторите проверку XHTTP позже.",true);
                    }
                }
                for(int i=0;i<remaining.Length;i+=16){
                    token.ThrowIfCancellationRequested();
                    var batch=remaining.Skip(i).Take(16).ToArray();
                    await Task.Run(()=>VpnProbe.Batch(batch,exe,method,url,token,(key,sample)=>
                        Dispatcher.Invoke(new Action(()=>update(key,sample))),xray,protocol,firstOnly),token);
                }
            }
        }catch(Exception e){if(pingJob==job&&!quitting)VpnFailure(e);}
        finally{
            if(pingJob==job){
                pingJob=null;pendingPing.Clear();SavePingHistory();UpdatePingAction();if(!single)nextPing=DateTime.UtcNow.AddMinutes(vpn.PingMinutes);
                if(!quitting){ShowVpnHealth();foreach(string k in pingWidgets.Keys)UpdateCell(k);if(afterPings!=null)afterPings();}
            }
            job.Dispose();
        }
    }
    void PulsePings(){
        if(sim||!VpnReady)return;
        if(!startedVpnChecks){startedVpnChecks=true;StartupChecks();return;}
        if(vpnStartup!=null||pingJob!=null||vpn.PingMinutes<=0||vpn.Current()==null||DateTime.UtcNow<nextPing)return;
        if(WindowShown&&!mini&&page==VpnTab&&vpnTabPart==0&&modal==null)BeginPings(vpn.Groups.SelectMany(g=>g.Links));
    }
    async void StartupChecks(){
        if(vpn.Groups.Count==0)return;
        var job=vpnStartup=new CancellationTokenSource();
        var original=vpn;
        int failed=0;
        try{
            if(original.RefreshOnStart&&!VpnOn){
                var feeds=original.Groups.Where(g=>g.Url!="").ToArray();
                var fresh=new List<VpnGroup>();
                foreach(var feed in feeds){
                    if(job.IsCancellationRequested||vpn!=original||!VpnEditable)return;
                    try{fresh.Add(await Task.Run(()=>VpnFeed.Import(feed.Url,"",job.Token,original.FeedMode),job.Token));}
                    catch(OperationCanceledException){return;}
                    catch{failed++;}
                }
                if(job.IsCancellationRequested||vpn!=original||!VpnEditable)return;
                if(fresh.Count>0){
                    var copy=original.Clone();
                    foreach(var g in fresh)copy.Import(g,false);
                    copy.Save();ResetPingGroup(copy);vpn=copy;DrawVpn();
                }
                if(failed!=0)Notify("Не удалось обновить подписки VPN  ·  "+failed+". Сохранены предыдущие серверы.",true);
            }
            if(vpn.PingOnStart&&!job.IsCancellationRequested)BeginPings(vpn.Groups.SelectMany(g=>g.Links));
        }catch(Exception e){if(!quitting&&!job.IsCancellationRequested)VpnFailure(e);}
        finally{vpnStartup=null;job.Dispose();}
    }
}
}
