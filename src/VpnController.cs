using System;
using System.IO;
using System.Net;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aven {
partial class Main {
    const int VpnTab=10;
    VpnBook vpn=new VpnBook();
    readonly IVpnProxy vpnProxy=new WinVpnProxy();
    CancellationTokenSource vpnWork;
    VpnSession vpnRun;
    VpnProbe vpnProbe;
    bool verifyAfterStart;
    bool vpnHasProxy,vpnDamaged;
    bool VpnOn{get{return vpnRun!=null;}}
    bool VpnReady{get{return vpnWork==null&&!vpnDamaged&&!quitting;}}
    string vpnAction="",vpnActiveName="",vpnError="";
    DateTime vpnStarted,vpnNext=DateTime.UtcNow.AddSeconds(35);
    int vpnTabPart;
    TextBlock vpnLive;
    string vpnLatency="";
    bool vpnStopping;
    Task<string> vpnCleanup;
    Task vpnApplying;
    DateTime vpnClickAfter,lastVpnNotice;
    string lastVpnMessage="";
    void LoadVpn(){
        if(sim)return;
        try{VpnProxy.Restore(vpnProxy);}catch{vpnError="Не удалось восстановить старый прокси. Проверьте параметры Windows.";}
        try{
            var b=VpnVault.Read<VpnBook>("vpn");
            if(b!=null){
                if(b.Groups==null||b.Groups.Count>24||b.Groups.Any(g=>g==null||g.Links==null||g.Links.Count==0)||
                   (b.Groups.Count>0&&b.Current()==null)||b.PingMethod<0||b.PingMethod>3||b.PingStyle<0||b.PingStyle>3||
                   b.ServerSort<0||b.ServerSort>5||b.AppMode<0||b.AppMode>2||b.Apps==null||b.Flags==null||
                   b.PingMinutes<0||b.PingMinutes>60||!VpnDelay.ValidUrl(b.TestUrl)||
                   b.FeedMode<0||b.FeedMode>2||b.XhttpMode<0||b.XhttpMode>2)throw new FormatException();
                foreach(var group in b.Groups){
                    if(group.Stars==null)group.Stars=new System.Collections.Generic.List<string>();
                    else group.Stars=group.Stars.Intersect(group.Links).ToList();
                }
                vpn=b;
                PingHistory.Restore(vpn,pingValues);
            }
        }catch{vpnDamaged=true;vpnError="Windows не смогла прочитать профили VPN. Файл vpn.dat сохранён без изменений.";}
    }
    void DrawVpn(){
        if(page==VpnTab&&!mini&&modal==null&&!quitting)Navigate(VpnTab);
        if(!quitting)RefreshProxy();
    }
    void SaveVpn(Action<VpnBook> change,bool redraw=true){
        Data.Check(VpnReady&&!VpnOn,"Сначала отключите VPN и дождитесь завершения операции.");
        var copy=vpn.Clone();change(copy);
        if(!sim)copy.Save();
        if(copy.Groups.Count!=vpn.Groups.Count||copy.Groups.Where((g,i)=>g.Links.Count!=vpn.Groups[i].Links.Count).Any())ResetPingGroup(copy);
        vpn=copy;vpnError="";vpnLatency="";
        if(redraw)DrawVpn();
    }
    // Favorites are display preferences. Keep the current session, checks and selection intact.
    bool ToggleVpnFavorite(int index,string key){
        Data.Check(VpnReady,"Дождитесь завершения операции.");
        Data.Check(index>=0&&index<vpn.Groups.Count&&vpn.Groups[index].Links.Contains(key),
            "Список обновился. Выберите сервер ещё раз.");
        var group=vpn.Groups[index];
        var previous=group.Stars;
        var next=previous.ToList();
        bool added=next.RemoveAll(s=>s==key)==0;
        if(added)next.Add(key);
        group.Stars=next;
        try{if(!sim)vpn.Save();}
        catch{
            group.Stars=previous;
            throw new Exception("Не удалось сохранить избранное. Повторите попытку.");
        }
        return added;
    }
    void VpnFailure(Exception error){
        // Keep private links, server addresses and diagnostic output out of notifications.
        string message=error.GetType()==typeof(Exception)&&error.TargetSite!=null&&error.TargetSite.DeclaringType.Assembly==typeof(Main).Assembly
            ?error.Message:"Проверьте доступ к сети, место на диске и параметры VPN.";
        if(message.Contains("://")||message.Length>220)message="Не удалось обработать параметры VPN.";
        vpnError=message;
        if(!quitting&&(message!=lastVpnMessage||DateTime.UtcNow>=lastVpnNotice)){
            lastVpnMessage=message;lastVpnNotice=DateTime.UtcNow.AddSeconds(12);Notify(message,true);
        }
    }
    async void VpnTask(string name,Func<CancellationToken,Task> run){
        if(!VpnReady||sim)return;
        var job=new CancellationTokenSource();
        vpnWork=job;vpnAction=name;vpnError="";DrawVpn();
        try{await run(job.Token);}
        catch(Exception ex){if(!quitting&&!job.IsCancellationRequested)VpnFailure(ex);}
        finally{
            vpnWork=null;vpnAction="";job.Dispose();DrawVpn();
            if(verifyAfterStart){verifyAfterStart=false;CheckVpn();}
        }
    }
    void VpnPulse(){
        if(VpnOn&&!vpnRun.Active&&VpnReady){DisconnectVpn(true);return;}
        PulsePings();
        if(page==VpnTab&&vpnLive!=null&&WindowShown)vpnLive.Text=VpnLine();
        if(!vpn.Auto||!VpnReady||VpnOn||vpnStartup!=null||modal!=null||page==VpnTab&&WindowShown||DateTime.UtcNow<vpnNext)return;
        vpnNext=DateTime.UtcNow.AddMinutes(30);
        var due=vpn.Groups.FirstOrDefault(g=>g.Url!=""&&g.Updated<DateTime.UtcNow.AddHours(-12).Ticks);
        if(due!=null)ImportVpn(due.Url,"",false);
    }
    void RefreshAllFeeds(){
        if(!VpnEditable)return;
        var addresses=vpn.Groups.Select(g=>g.Url).Where(s=>s!="").ToArray();
        if(addresses.Length==0){ImportDialog();return;}
        ImportVpn(string.Join("\n",addresses),"",true,true);
    }
    void ImportVpn(string text,string name,bool select=true,bool refreshAll=false){
        if(VpnOn)return;
        if(vpnStartup!=null)vpnStartup.Cancel();
        CancelPings();
        VpnTask("Загружаю серверы",async cancel=>{
            var sources=VpnFeed.Sources(text);
            var copy=vpn.Clone();
            int count=0,loaded=0,skipped=0;
            var failed=new System.Collections.Generic.List<int>();
            for(int i=0;i<sources.Length;i++){
                cancel.ThrowIfCancellationRequested();
                string source=sources[i];
                if(sources.Length>1)vpnAction="Загрузка подписок  ·  "+(i+1)+" / "+sources.Length;
                string title=sources.Length==1||name==""?name:name+" "+(i+1);
                VpnGroup group;
                try{group=await Task.Run(()=>VpnFeed.Import(source,title,cancel,copy.FeedMode),cancel);}
                catch{
                    cancel.ThrowIfCancellationRequested();
                    if(sources.Length==1)throw;
                    failed.Add(i+1);continue;
                }
                copy.Import(group,select&&!refreshAll&&loaded==0);loaded++;
                count+=group.Links.Count;skipped+=group.Skipped;
            }
            cancel.ThrowIfCancellationRequested();
            Data.Check(loaded>0,"Не удалось загрузить подписки. Проверьте ссылки и доступ к сети.");
            await Task.Run(()=>copy.Save());
            if(quitting)return;
            ResetPingGroup(copy);vpn=copy;vpnLatency="";
            if(select){
                vpnTabPart=0;
                string note=(sources.Length>1?"Подписок загружено  ·  "+loaded+" из "+sources.Length+"      ":"")+"Серверов  ·  "+count;
                if(failed.Count>0)vpnError="Не загружены ссылки № "+string.Join(", ",failed)+". Остальные подписки сохранены.";
                Notify(note+(skipped>0?"      Пропущено  ·  "+skipped:""),failed.Count>0);
            }else vpnNext=DateTime.UtcNow.AddMinutes(1);
        });
    }
    async Task<string> GetVpnComponent(bool full,CancellationToken cancel,bool xray=false){
        string name=xray?"Xray":full?"v2rayN":"sing-box";
        var job=vpnWork;
        var progress=new Progress<int>(n=>{
            if(job==vpnWork&&!cancel.IsCancellationRequested){
                vpnAction="Загрузка "+name+"  ·  "+n+" %";
                if(page==VpnTab&&vpnLive!=null)vpnLive.Text=vpnAction;
            }
        });
        Action<int> report=n=>((IProgress<int>)progress).Report(n);
        var path=await Task.Run(()=>xray?XrayCore.Prepare(report,cancel):VpnAssets.Prepare(full,report,cancel),cancel);
        cancel.ThrowIfCancellationRequested();
        vpnAction=full?"Открываю v2rayN":"Запуск VPN";
        return path;
    }
    string ReleaseVpn(VpnSession run,bool restore){
        string error="";
        try{
            if(restore)VpnProxy.Restore(vpnProxy);
        }catch{error="Проверьте ручной прокси Windows. Восстановление не удалось.";}
        finally{
            try{run.Dispose();}catch{error="Не удалось подтвердить остановку VPN.";}
        }
        return error;
    }
    void DisconnectVpn(bool crashed){
        CancelPings();vpnProbe=null;
        var run=vpnRun;bool restore=vpnHasProxy;
        vpnRun=null;vpnHasProxy=false;vpnLatency="";vpnStopping=true;
        VpnTask("Отключаю VPN",async cancel=>{
            try{
                vpnCleanup=Task.Run(()=>ReleaseVpn(run,restore));
                string problem=await vpnCleanup;
                if(problem!="")throw new Exception(problem);
                if(crashed)throw new Exception("Ядро VPN остановилось. Проверьте настройки и подключитесь снова.");
            }finally{vpnStopping=false;vpnCleanup=null;}
        });
    }
    void EndVpn(){
        if(vpnWork!=null)vpnWork.Cancel();if(vpnStartup!=null)vpnStartup.Cancel();CancelPings();
        FlushPingHistory();
        if(vpnApplying!=null)try{vpnApplying.Wait();VpnProxy.Restore(vpnProxy);}catch{}
        if(vpnCleanup!=null)try{vpnCleanup.Wait();}catch{}
        if(vpnRun!=null){ReleaseVpn(vpnRun,vpnHasProxy);vpnRun=null;}
    }
    void PowerVpn(){
        if(sim||quitting||vpnStopping||DateTime.UtcNow<vpnClickAfter)return;
        vpnClickAfter=DateTime.UtcNow.AddMilliseconds(350);
        if(vpnWork!=null){vpnWork.Cancel();vpnAction="Отмена…";return;}
        if(VpnOn){DisconnectVpn(false);return;}
        if(!VpnReady)return;
        if(vpn.Current()==null){ImportDialog();return;}
        if(vpn.Tunnel&&vpn.AppMode!=0&&vpn.Apps.Count==0){
            vpnTabPart=4;DrawVpn();Notify("Выберите хотя бы одно приложение или включите режим «Все».",true);return;
        }
        if(vpn.Tunnel&&proxyOn==true){
            Notify("Ручной прокси Windows уже включён. Сначала отключите его, чтобы приложения использовали туннель.",true);return;
        }
        if(vpnStartup!=null)vpnStartup.Cancel();
        CancelPings();
        VpnTask("Проверяю ядро VPN",async cancel=>{
            var cfg=vpn.Clone();var node=VpnNode.Parse(cfg.Current().Selected);
            bool enableProxy=!cfg.Tunnel&&cfg.Windows;
            if(enableProxy)await Task.Run(()=>VpnProxy.Check(vpnProxy),cancel);
            var file=await GetVpnComponent(false,cancel);
            string xray=null;
            if(node.Xray!=null)xray=await GetVpnComponent(false,cancel,true);
            var probe=cfg.Tunnel?new VpnProbe():null;
            var bridge=XrayCore.Configure(new[]{node},cfg.XhttpMode);
            var config=VpnNode.Config(cfg,node,probe);
            VpnSession pending=null;
            try{
                pending=await Task.Run(()=>{
                    using(VpnSession.Start(file,config,cancel,true)){}
                    return VpnSession.Linked(XrayCore.Launch(xray,bridge,cancel),()=>
                        cfg.Tunnel?VpnSession.Start(file,config,cancel):VpnSession.StartProxy(file,cfg,node,cancel));
                },cancel);
                cancel.ThrowIfCancellationRequested();
                Data.Check(pending.Active,"VPN остановился при запуске.");
                if(!cfg.Tunnel)probe=new VpnProbe(pending.ProxyPort);
                string displayName=ServerTitle(cfg.Current().Selected);
                if(enableProxy){
                    vpnApplying=Task.Run(()=>VpnProxy.Start(vpnProxy,pending.ProxyPort),cancel);
                    try{await vpnApplying;}finally{vpnApplying=null;}
                    if(cancel.IsCancellationRequested||!pending.Active){
                        vpnCleanup=Task.Run(()=>ReleaseVpn(pending,true));
                        string error=await vpnCleanup;pending=null;vpnCleanup=null;
                        if(error!="")throw new Exception(error);
                        cancel.ThrowIfCancellationRequested();
                        throw new Exception("Прокси остановился при запуске.");
                    }
                }
                vpnHasProxy=enableProxy;vpnStarted=DateTime.UtcNow;vpnActiveName=displayName;
                vpnRun=pending;pending=null;vpnLatency="";vpnProbe=probe;
                verifyAfterStart=true;
                if(!cfg.Tunnel&&!enableProxy&&vpnRun.ProxyPort!=cfg.Port)
                    Notify("Для этого подключения укажите в приложении прокси 127.0.0.1:"+vpnRun.ProxyPort+".");
            }finally{if(pending!=null)pending.Dispose();}
        });
    }
    void FullVpn(){
        if(sim||!VpnReady||VpnOn)return;
        if(VpnAssets.ShowExisting())return;
        var offer=VpnAssets.Installed(true)?"Открыть v2rayN?":"Скачать официальный v2rayN 7.25.6 с GitHub (169 МБ), проверить SHA-256 и открыть его?";
        if(!Confirm(offer+"\n\nЭто отдельное окно с собственными профилями и настройками. Программа получит права AVEN. Подписки автоматически не передаются."))return;
        VpnTask("Проверяю v2rayN",async cancel=>{
            string path=await GetVpnComponent(true,cancel);
            cancel.ThrowIfCancellationRequested();
            if(VpnAssets.ShowExisting())return;
            using(Process.Start(new ProcessStartInfo(path){WorkingDirectory=Path.GetDirectoryName(path),UseShellExecute=false})){}
        });
    }
    void CheckVpn(){
        if(!VpnReady||!VpnOn||sim)return;
        CancelPings();
        BeginPings(new[]{vpn.Current().Selected},true);
    }
    void ShowVpnHealth(){
        if(!VpnOn)return;
        string key=vpn.Current().Selected;
        VpnDelay value;
        bool has=pingValues.TryGetValue(key,out value),busy=!has&&pendingPing.Contains(key);
        bool current=has&&value.When>=vpnStarted;
        bool works=current&&value.Verified;
        vpnLatency=busy?"Проверка…":!has?"Не проверен":!value.Verified?"Нет ответа":
            value.Ms<0?"Нет "+PingMethods[vpn.PingMethod]:PingMethods[vpn.PingMethod]+" "+value.Ms+" мс";
        if(page!=VpnTab||vpnLive==null)return;
        string tone=works?Mint:!current?Accent:Amber;
        vpnTitle.Text=busy?"Проверка VPN":!has?"VPN не проверен":!current?(vpn.Tunnel?"Туннель запущен":"Прокси запущен"):
            works?"VPN подключён":"Сайт не ответил";
        vpnLive.Text=VpnLine();vpnLive.Foreground=B(tone);vpnLed.Background=B(tone);
        vpnLive.ToolTip=has?value.When.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss")+"\n"+value.Info:"Проверка сайта через текущий сервер";
        if(orbit!=null){orbit.Green=works?1:0;orbit.InvalidateVisual();}
    }
}
}
