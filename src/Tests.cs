using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;
namespace Aven {
partial class Main {
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr id,IntPtr data);

    public void TestShortcuts(){
        Data.Check(sim,"Use isolated preferences");
        var saved=Data.Json(prefs);
        var toggle=ShortcutAction.ToggleZapret;
        var tunnel=ShortcutAction.ToggleVpn;
        int two=ShortcutKey.Encode(ModifierKeys.Control,Key.F21);
        int three=ShortcutKey.Encode(ModifierKeys.Alt|ModifierKeys.Shift,Key.F22);
        Data.Check(ShortcutKey.Error(two)==null&&ShortcutKey.Error(three)==null,"2 or 3 keys");
        Data.Check(ShortcutKey.Error(ShortcutKey.Encode(ModifierKeys.None,Key.V))!=null&&
            ShortcutKey.Error(ShortcutKey.Encode(ModifierKeys.Control,Key.K))!=null&&
            ShortcutKey.Error(ShortcutKey.Encode(ModifierKeys.Control|ModifierKeys.Shift|ModifierKeys.Alt,Key.V))!=null,"reserved or invalid");
        int calls=0;
        try{
            prefs.Shortcuts.Clear();
            using(shortcuts=new GlobalShortcuts(prefs,(action,code)=>{if(action==toggle&&code==two)calls++;})){
                Data.Check(shortcuts.Assign(toggle,two)==null,"register global shortcut");
                Data.Check(shortcuts.Assign(tunnel,two)!=null,"reject duplicate");
                using(var other=new GlobalShortcuts(new Preferences(),(action,code)=>{})){
                    Data.Check(other.Assign(tunnel,three)==null,"second registration");
                    Data.Check(shortcuts.Assign(toggle,three)!=null&&shortcuts.Active(toggle)&&shortcuts.Saved(toggle)==two,"retain previous binding");
                }
                var source=(System.Windows.Interop.HwndSource)typeof(GlobalShortcuts).GetField("source",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(shortcuts);
                SendMessage(source.Handle,0x0312,new IntPtr(1),new IntPtr(two));
                Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{}));
                Data.Check(calls==1,"dispatch on a hidden window");
                Data.Check(shortcuts.Assign(tunnel,three)==null,"release on dispose");
                Data.Check(shortcuts.Assign(toggle,ShortcutKey.Encode(ModifierKeys.Control,Key.F20))==null,"replace binding");
            }
            prefs=Preferences.Load(c);
            using(shortcuts=new GlobalShortcuts(prefs,(action,code)=>{})){
                shortcuts.Restore();
                Data.Check(shortcuts.Active(toggle)&&shortcuts.Active(tunnel),"restore both after restart");
                Data.Check(shortcuts.Assign(toggle,0)==null&&!shortcuts.Active(toggle),"remove shortcut");
                Data.Check(!Preferences.Load(c).Shortcuts.ContainsKey(toggle.ToString()),"persist removal");
                Navigate(5);CaptureVpn("shortcuts");
                var assign=TestControls<Button>(body).First(b=>AutomationProperties.GetName(b).StartsWith(ShortcutKey.Title(toggle)));
                assign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                recordShortcut(three);confirmShortcut();
                Data.Check(modal!=null,"duplicate remains in editor");
                recordShortcut(ShortcutKey.Encode(ModifierKeys.Control|ModifierKeys.Shift,Key.Z));
                CaptureVpn("shortcut-editor",895,625);
                recordShortcut(two);confirmShortcut();
                Data.Check(modal==null&&shortcuts.Saved(toggle)==two,"save from editor");
                shortcutDetails=true;Navigate(5);CaptureVpn("shortcuts-expanded",1110,1120);
            }
        }finally{
            shortcuts=null;prefs=Data.Parse<Preferences>(saved);prefs.Save();
        }
        Console.WriteLine("Global shortcuts: hidden window dispatch, collisions, rebinding, saving, restart and removal OK");
    }
    internal sealed class SampleProxy:IVpnProxy {
        public bool Locked; public int Values=9,Writes;
        public string Address="old.invalid:8080";
        public bool Managed(){return Locked;}
        public int Flags(){return Values;}
        public string Endpoint(){return Address;}
        public void Apply(string address,int flags){Address=address;Values=flags;Writes++;}
    }
    void CaptureVpn(string name,int w=1110,int h=800){
        shell.Measure(new Size(w,h));shell.Arrange(new Rect(0,0,w,h));shell.UpdateLayout();
        var img=new System.Windows.Media.Imaging.RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();
        using(var dc=bg.RenderOpen())dc.DrawRectangle(Background,null,new Rect(0,0,w,h));
        img.Render(bg);img.Render(shell);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
        using(var file=File.Create("vpn-"+name+".png"))png.Save(file);
    }
    static void CheckFeedNames(string raw,string url){
        const string title="Север · VPN 🌐";
        var metadata=new WebHeaderCollection{{"profile-title","base64:"+Convert.ToBase64String(Encoding.UTF8.GetBytes(title))},
            {"Content-Disposition","attachment; filename=\"fallback.txt\""}};
        var primary=VpnFeed.Parse(raw,url,"   ",metadata);
        Data.Check(primary.Name==title&&primary.CustomName()=="","automatic UTF-8 name");
        var utf8=Encoding.GetEncoding(28591).GetString(Encoding.UTF8.GetBytes("Мой VPN"));
        Data.Check(VpnFeed.Parse(raw,url,"",new WebHeaderCollection{{"Profile-Title",utf8}}).Name=="Мой VPN","raw UTF-8 header bytes");
        Data.Check(VpnFeed.Parse(raw,url,"",new WebHeaderCollection{{"Profile-Title","Café"}}).Name=="Café","plain Latin-1 title");
        var file=new WebHeaderCollection{{"Profile-Title","base64:invalid!"},{"Content-Disposition",
            "attachment; filename=\"fallback.txt\"; filename*=UTF-8''%D0%9C%D0%B8%D1%80%20VPN.json"}};
        var other=VpnFeed.Parse(raw,url,"",file);
        Data.Check(other.Name=="Мир VPN","encoded filename and invalid profile title");
        Data.Check(VpnFeed.Merge(primary,other).Name==title,"profile title preferred across both responses");
        var basic=new WebHeaderCollection{{"Content-Disposition","attachment; filename=\"Blue VPN.txt\""}};
        Data.Check(VpnFeed.Parse(raw,url,"",basic).Name=="Blue VPN","attachment filename");
        Data.Check(VpnFeed.Parse(raw).Name=="Мои ключи","local keys without a title");
        var comment=Convert.ToBase64String(Encoding.UTF8.GetBytes("//profile-title: Полюс\n"+raw));
        Data.Check(VpnFeed.Parse(comment,url).Name=="Полюс"&&VpnFeed.Parse("#profile-title: Север\n"+raw,url).Name=="Север","plain and base64 comments");
        var book=new VpnBook();
        var old=VpnFeed.Parse(raw,url);old.AutoName=null;
        book.Import(old,true);
        book.Import(VpnFeed.Parse(raw,url,"",metadata),false);
        Data.Check(book.Current().Name==title,"migrate previous host default");
        string second="https://other.invalid/private-id";
        book.Import(VpnFeed.Parse(raw,second,"",basic),false);
        book=book.Clone();
        book.Import(VpnFeed.Parse(raw,url,"",new WebHeaderCollection{{"Profile-Title","New VPN"}}),false);
        book.Import(VpnFeed.Parse(raw,url),false);
        Data.Check(book.Current().Name=="New VPN"&&book.Groups[1].Name=="Blue VPN","refresh provider title, preserve if absent, independent names");
        book.Current().Rename("Рабочая");book=book.Clone();
        book.Import(VpnFeed.Parse(raw,url,"",metadata),false);
        Data.Check(book.Current().Name=="Рабочая"&&book.Current().ProviderName==title,"custom name stays, metadata refreshes");
        book.Current().Rename(" ");
        Data.Check(book.Current().Name==title,"clear alias restores newest title");
        var legacy=VpnFeed.Parse(raw,url,"Дома");legacy.AutoName=null;
        book.Groups[0]=legacy;book.Import(VpnFeed.Parse(raw,url,"",metadata),false);
        Data.Check(book.Current().Name=="Дома","keep pre-upgrade custom name");
        var privateName=new WebHeaderCollection{{"Profile-Title",url}};
        Data.Check(VpnFeed.Parse(raw,url,"",privateName).Name=="subscription.invalid","never use subscription URL as display title");
        Console.WriteLine("Automatic subscription names, metadata variants, migration, refresh and manual override OK");
    }
    static void CheckFeedPlan(string raw,string url){
        var basic=VpnFeed.Parse(raw,url);
        Data.Check(!basic.Plan.Visible()&&!basic.Plan.HasBalance(),"no synthetic traffic or links");
        var limited=VpnFeed.Parse("#subscription-userinfo: upload=30; download=65; total=100; expire=3000\n"+
            "//support-url: https://support.example.org/chat\n"+raw,url);
        var extra=VpnFeed.Parse(raw,url,"",new WebHeaderCollection{{"Profile-Web-Page-URL","https://example.org/account"}});
        var plan=VpnFeed.Merge(limited,extra).Plan;
        Data.Check(plan.Remaining()==5&&plan.HasBalance()&&plan.TimeLeft(3000)=="Срок истёк"&&
            plan.Support=="https://support.example.org/chat"&&plan.Website=="https://example.org/account","merged quota, expiry, provider links");
        plan.Download=120;
        Data.Check(plan.Remaining()==0&&plan.Traffic().StartsWith("Осталось 0 "),"do not show negative traffic");
        var unlimited=VpnFeed.Parse("#subscription-userinfo: total=0; download=100; expire=0\n"+raw,url).Plan;
        Data.Check(unlimited.Traffic()=="Безлимит"&&!unlimited.HasBalance()&&unlimited.TimeLeft(1000)=="","unlimited plan");
        var unknown=VpnFeed.Parse("#subscription-userinfo: total=1024; upload=-1; download=bad; expire=9223372036854775807\n"+raw,url).Plan;
        Data.Check(!unknown.HasBalance()&&unknown.Traffic().StartsWith("Лимит ")&&unknown.TimeLeft(0)=="","partial provider data");
        foreach(var link in new[]{url,url+"#anchor",url+"?action=copy","http://example.org","https://127.0.0.1/","https://key@demo.invalid",
            "file:///C:/test","javascript:alert(0)","https://demo.invalid/\r\nbad","https://demo.invalid/\"","not-a-link"})
            Data.Check(VpnPlan.Link(link,url)=="","reject private, invalid and non-HTTPS destinations");
        Data.Check(VpnPlan.Link("tg://resolve?domain=example_help",url)=="https://t.me/example_help","Telegram support via HTTPS");
        Console.WriteLine("Subscription quota, expiry, no data, unlimited traffic and provider URLs OK");
    }
    void TestPingHistory(string a,string b,string d){
        var saved=pingValues.ToArray();
        PingHistory.Write(PingHistory.Fingerprint(vpn),saved);
        var contents=Data.Json(VpnVault.Read<PingHistory>(PingHistory.Storage));
        Data.Check(!contents.Contains("fake-credential")&&!contents.Contains("://")&&!contents.Contains("example.org"),"opaque ping ids");
        pingValues.Clear();PingHistory.Restore(vpn,pingValues);
        Data.Check(saved.All(x=>pingValues[x.Key].Ms==x.Value.Ms&&pingValues[x.Key].When==x.Value.When&&
            pingValues[x.Key].Verified==x.Value.Verified),"cached times and failures survive restart");
        var changed=vpn.Clone();changed.PingMethod=1;
        var results=new Dictionary<string,VpnDelay>();
        PingHistory.Restore(changed,results);
        Data.Check(results.Count==0,"ignore wrong metric");
        changed=vpn.Clone();changed.Groups.Clear();PingHistory.Restore(changed,results);
        Data.Check(results.Count==0,"discard removed servers");
        changed=vpn.Clone();changed.PingStyle=3;PingHistory.Restore(changed,results);
        Data.Check(results.Count==3,"format does not drop readings");
        var group=pingWidgets[a];var prior=group.First().Child;
        pingValues.Remove(b);StartPingRows(new[]{a,b,d});
        Data.Check(group.First().Child==prior&&PingRank(a,false)==153,"keep live signal");
        Data.Check(((TextBlock)pingWidgets[b].First().Child).Text=="Проверка"&&
            ((TextBlock)pingWidgets[d].First().Child).Text=="Нет ответа","only first check shows progress");
        pingJob=new CancellationTokenSource();
        using(var job=pingJob)CancelPings();
        Data.Check(pingValues[a].Ms==153&&pendingPing.Count==0,"cancel retains previous latency");
        pingValues[a]=new VpnDelay(57,"GET");UpdateCell(a);
        shell.UpdateLayout();
        Data.Check(TestControls<TextBlock>(group[0]).Any(t=>t.Text=="57ms"),"swap new number");
        pingValues[a]=new VpnDelay(-1,"Timeout");UpdateCell(a);
        Data.Check(((TextBlock)group[0].Child).Text=="Нет ответа","failed check replaces stale green");
        File.WriteAllBytes(VpnVault.FilePath(PingHistory.Storage),new byte[]{1,2,3});
        results.Clear();PingHistory.Restore(vpn,results);
        Data.Check(results.Count==0,"ignore broken ping cache");
        foreach(var pair in saved){pingValues[pair.Key]=pair.Value;UpdateCell(pair.Key);}
        PingHistory.Write(PingHistory.Fingerprint(vpn),saved);
        Console.WriteLine("Ping history: private storage, reload, repeat, first check, failure, cancel and invalidation OK");
    }
    void TestVpnFavorites(string shared,string active,string other){
        var saved=vpn.Clone();
        int pingCount=pingValues.Count;
        Func<string,Button[]> stars=key=>TestControls<Button>(body).Where(button=>
            AutomationProperties.GetName(button).EndsWith(" · "+ServerTitle(key),StringComparison.Ordinal)).ToArray();
        Action<Button> click=button=>{
            Data.Check(button.IsEnabled,"favorite enabled");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));shell.UpdateLayout();
        };
        Action<Button,bool> check=(button,selected)=>{
            var path=TestControls<System.Windows.Shapes.Path>(button).Single();
            Data.Check(button.Background==Brushes.Transparent&&button.BorderThickness.Left==0,"no visible favorite button backdrop");
            Data.Check(selected?(path.Stroke==null&&((SolidColorBrush)path.Fill).Color==ColorOf("#FFD34F")):
                path.Fill==null&&path.Stroke!=null,"solid yellow favorite or empty star");
            Data.Check(button.ToolTip as string==(selected?"Убрать из избранного":"Добавить в избранное"),"favorite action");
        };
        using(var session=new VpnSession()){
            typeof(VpnSession).GetProperty("ProxyPort").SetValue(session,54219,null);
            vpnRun=session;vpnHasProxy=true;vpnStarted=DateTime.UtcNow;vpnActiveName=ServerTitle(active);
            Navigate(VpnTab);CaptureVpn("stars-before",1110,977);
            var same=stars(shared);var second=same[1];
            Data.Check(same.Length==2&&vpn.Current().Selected==active,"duplicate across independent feeds");
            foreach(double x in new[]{2.0,second.ActualWidth/2,second.ActualWidth-2}){
                var pt=second.TranslatePoint(new Point(x,second.ActualHeight/2),shell);
                var hit=VisualTreeHelper.HitTest(shell,pt);
                DependencyObject node=hit==null?null:hit.VisualHit;
                while(node!=null&&!(node is Button))node=VisualTreeHelper.GetParent(node);
                Data.Check(node==second,"favorite center and edge hit targets");
            }
            check(same[0],false);check(second,false);
            click(second);check(second,true);check(same[0],false);
            click(second);check(second,false);click(second);check(second,true);
            click(stars(other).Single());
            Data.Check(stars(shared)[1]==second&&vpn.Groups[1].Stars.Count==2&&!vpn.Groups[0].Stars.Contains(shared),
                "repeated clicks, stable rows and independent favorites");
            var on=stars(active).Single();check(on,true);click(on);check(on,false);click(on);check(on,true);
            Data.Check(vpnRun==session&&vpn.Current().Selected==active&&pingValues.Count==pingCount,"favorites preserve live session and results");
            var list=(Grid)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(second)));
            list.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
                RoutedEvent=UIElement.MouseLeaveEvent});
            CaptureVpn("favorites",1110,977);
            var unmarked=ServerTitle(vpn.Groups[1].Links[0]);
            Data.Check(stars(shared)[1]!=second&&TestControls<TextBlock>(body).Where(t=>t.Text==ServerTitle(shared)).Last()
                .TranslatePoint(new Point(),shell).Y<TestControls<TextBlock>(body).Single(t=>t.Text==unmarked).TranslatePoint(new Point(),shell).Y,
                "reorder after pointer leaves the list");
            var search=TestControls<TextBox>(body).Single();search.Text="резервная";shell.UpdateLayout();
            click(stars(shared).Single());Data.Check(search.Text=="резервная"&&!vpn.Groups[1].Stars.Contains(shared),"filter retained");
            click(stars(shared).Single());vpn.Save();vpn=VpnVault.Read<VpnBook>("vpn");
            Data.Check(vpn.Groups[1].Stars.Contains(shared)&&!vpn.Groups[0].Stars.Contains(shared),"protected favorites survive reload");
            vpnRun=null;vpnHasProxy=false;vpnLatency="";
        }
        var replacement=shared.Split('#')[0]+"#Renamed";
        var current=vpn.Groups[1];
        vpn.Import(VpnFeed.Parse(replacement,current.Url),false);
        Data.Check(vpn.Groups[1].Stars.Count==0,"no guessing when two existing entries share a key");
        replacement=active.Split('#')[0]+"#Renamed";
        current=vpn.Groups[0];
        vpn.Import(VpnFeed.Parse(replacement,current.Url),false);
        Data.Check(vpn.Groups[0].Stars.SequenceEqual(new[]{replacement}),"unique renamed server stays starred");
        vpn.Import(VpnFeed.Parse(active+"\n"+active.Split('#')[0]+"#Duplicate",current.Url),false);
        Data.Check(vpn.Groups[0].Stars.Count==0,"never transfer a favorite to ambiguous duplicates");
        var large=new VpnBook();
        var entries=Enumerable.Range(1,100).Select(i=>active.Split('#')[0]+"#"+i+new string('a',11000)).ToList();
        large.Groups.Add(new VpnGroup{Links=entries,Selected=entries[0],Stars=entries.ToList()});
        large.Clone().Save();
        Data.Check(VpnVault.Read<VpnBook>("vpn").Current().Stars.SequenceEqual(entries),"large starred feed survives serialization");
        vpn=saved;vpn.Save();Navigate(VpnTab);CaptureVpn("feeds",1110,977);
        var inactive=stars(shared)[0];
        click(inactive);check(inactive,true);click(inactive);check(inactive,false);
        Console.WriteLine("Favorites: live and idle, hit targets, repeated clicks, fill, sorting, filters, refresh, duplicates and reload OK");
    }
    public void TestVpn(){
        Data.Check(sim,"VPN preview must be isolated");
        var proxy=new SampleProxy();bool blocked=false;
        File.Delete(VpnVault.FilePath("vpn-proxy"));
        VpnProxy.Start(proxy,10808);
        Data.Check(proxy.Address=="127.0.0.1:10808"&&proxy.Values==3&&File.Exists(VpnVault.FilePath("vpn-proxy")),"system proxy activation");
        VpnProxy.Restore(proxy);
        Data.Check(proxy.Address=="old.invalid:8080"&&proxy.Values==9&&WindowsProxy.VpnEndpoint==null,"restore original flags");
        VpnProxy.Start(proxy,10808);proxy.Address="external.invalid:8888";VpnProxy.Restore(proxy);
        Data.Check(proxy.Address=="external.invalid:8888"&&proxy.Values==3&&proxy.Writes==3,"preserve external changes");
        try{VpnProxy.Start(proxy,10808);}catch{blocked=true;}
        Data.Check(blocked&&proxy.Writes==3,"existing proxy protected");
        blocked=false;proxy.Locked=true;proxy.Values=1;
        try{VpnProxy.Start(proxy,10808);}catch{blocked=true;}
        Data.Check(blocked&&proxy.Writes==3,"policy respected");
        const string url="https://subscription.invalid/sub/private-token-example";
        string a="vless://c6c51e7b-126f-4bb7-8562-571932b73fee@ams.example.org:443?security=tls&type=ws&path=%2Fa#Нидерланды%20%C2%B7%20Амстердам";
        string b="trojan://fake-credential@fra.example.org:443?type=grpc&serviceName=test#Германия%20%C2%B7%20Франкфурт";
        string d="hysteria2://example@fin.example.org:443#Финляндия%20%C2%B7%20Хельсинки";
        string lines=a+"\n"+b+"\n"+d+"\n"+a+"\nunknown://not-imported";
        string base64=Convert.ToBase64String(Encoding.UTF8.GetBytes(lines)).TrimEnd('=').Replace('+','-').Replace('/','_');
        CheckFeedNames(a,url);CheckFeedPlan(a,url);
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sample=VpnFeed.Parse(base64,url,"Моя подписка",new WebHeaderCollection{
            {"Subscription-Userinfo","upload=1073741824; download=1073741824; total=10737418240; expire="+(now+1090000)},
            {"Profile-Title","Northern Lights"},{"Support-Url","https://support.example.org/help"},{"Profile-Web-Page-Url","https://example.org/"}});
        Data.Check(sample.Links.Count==3&&sample.Skipped==1&&sample.Plan.Remaining()==8589934592d&&sample.Plan.TimeLeft(now)=="Ещё 12 дн.","subscription, usage and duplicates");
        var json=Data.Json(new[]{new{remarks="WS profile",outbounds=new[]{new{protocol="vless",
            settings=new{vnext=new[]{new{address="node.invalid",port=443,users=new[]{new{id="c6c51e7b-126f-4bb7-8562-571932b73fee"}}}}},
            streamSettings=new{network="ws",security="tls",wsSettings=new{path="/test"},tlsSettings=new{serverName="node.invalid"}}}},
            inbounds=new[]{new{listen="0.0.0.0",port=1337}}}});
        var safe=VpnFeed.Parse(json);
        Data.Check(safe.Links.Count==1&&!safe.Selected.Contains("0.0.0.0")&&VpnNode.Parse(safe.Selected).Name=="WS profile","ignore non-server JSON");
        sample.Skipped=0;
        var node=VpnNode.Parse(a);
        string xkey=a.Split('?')[0]+"?security=tls&fp=chrome&sni=demo.invalid&type=xhttp&mode=stream-one&path=%2Fdemo&extra="+
            Uri.EscapeDataString("{\"xmux\":{\"maxConnections\":\"1-2\"},\"sockopt\":{\"dialerProxy\":\"bad\"},\"xPaddingBytes\":\"80-100\"}")+"#NL%20Амстердам%20%C2%B7%20Центр";
        var merged=VpnFeed.Merge(VpnFeed.Parse(a+"\n"+b,url),VpnFeed.Parse(a+"\n"+xkey,url));
        Data.Check(merged.Links.Count==3&&merged.Skipped==0&&merged.Links.Contains(b),"auto merges variants without duplicate links");
        var xout=Data.Json(VpnNode.Parse(xkey).Xray);
        Data.Check(xout.Contains("xPaddingBytes")&&xout.Contains("maxConnections")&&!xout.Contains("dialerProxy")&&!xout.Contains("sockopt"),"XHTTP safe options");
        Data.Check(VpnNode.Parse(xkey.Replace("type=xhttp","type=splithttp")).Xray!=null,"SplitHTTP alias");
        var jsonX=Data.Json(new{remarks="Test JSON",outbounds=new[]{new{protocol="vless",settings=new{address="node.invalid",port=443,
            id="c6c51e7b-126f-4bb7-8562-571932b73fee",encryption="none"},streamSettings=new{network="xhttp",security="tls",
            xhttpSettings=new{mode="stream-one",path="/demo",noGRPCHeader=true},tlsSettings=new{serverName="node.invalid",alpn=new[]{"h2"}}}}}});
        Data.Check(Data.Json(VpnNode.Parse(VpnFeed.Parse(jsonX).Selected).Xray).Contains("noGRPCHeader"),"XHTTP flat JSON");
        Data.Check(node.Kind=="vless"&&node.Name.Contains("Амстердам")&&node.Port==443,"name and address");
        var empty=VpnNode.Config(vpn,node);
        Data.Check(empty.Contains("127.0.0.1")&&empty.Contains("mixed")&&!empty.Contains("auto_route")&&!empty.Contains(url),"loopback only");
        var tun=VpnNode.Config(new VpnBook{Tunnel=true,Local=false,MTU=1360},node);
        Data.Check(tun.Contains("1360")&&tun.Contains("auto_detect_interface")&&tun.Contains("hijack-dns")&&!tun.Contains("ip_is_private"),"dual stack TUN");
        var oldBook=Data.Parse<VpnBook>("{\"Groups\":[],\"Windows\":true}");
        Data.Check(oldBook.RefreshOnStart&&!oldBook.PingOnStart&&oldBook.PingMinutes==5&&oldBook.PingMethod==2&&oldBook.PingStyle==2&&oldBook.Apps.Count==0,"legacy 1.7.0 defaults");
        Data.Check(!VpnDelay.Accepted(VpnBook.DefaultTestUrl,200)&&VpnDelay.Accepted(VpnBook.DefaultTestUrl,204)&&
            !VpnDelay.Accepted("http://ping.invalid",302)&&!VpnDelay.Accepted("http://ping.invalid",500),"reject captive portals, redirects and errors");
        var verified=new VpnDelay(401,"GET 204");
        var tcp=VpnDelay.WithDirect(verified,1,77);
        var blockedPing=VpnDelay.WithDirect(verified,0,-1);
        Data.Check(tcp.Ms==77&&tcp.FirstMs==401&&tcp.Verified&&blockedPing.Ms<0&&blockedPing.Verified&&
            !VpnDelay.WithDirect(new VpnDelay(-1,"Timeout"),1,42).Verified,"independent VPN status and direct latency");
        var split=new VpnBook{Tunnel=true,Local=false,AppMode=1,Apps=new List<string>{@"C:\Edge (Test)\Edge+.exe"}};
        var only=VpnNode.Config(split,node);
        Data.Check(only.Contains("process_path_regex")&&only.Contains("\"outbound\":\"vpn\"")&&only.Contains("\"final\":\"local\""),"only selected via VPN");
        split.AppMode=2;string except=VpnNode.Config(split,node);
        Data.Check(except.Contains("\"outbound\":\"local\"")&&except.Contains("\"final\":\"vpn\""),"other apps via VPN");
        split.Tunnel=false;Data.Check(!VpnNode.Config(split,node).Contains("process_path_regex"),"no split in proxy mode");
        split.Tunnel=true;split.Apps.Clear();bool refused=false;
        try{VpnNode.Config(split,node);}catch{refused=true;}Data.Check(refused,"empty split cannot connect");
        Data.Check(VpnDelay.ValidUrl(VpnBook.DefaultTestUrl)&&!VpnDelay.ValidUrl("http://user:pass@demo.invalid")&&!VpnDelay.ValidUrl("file:///C:/test"),"test URL validation");
        Data.Check(VpnFlags.Names.Count>=249&&VpnFlags.Names.Keys.All(id=>VpnFlags.Image(id).PixelWidth>0),"flag library");
        foreach(var label in new[]{"🇳🇱 Нидерланды 13","NL Нидерланды 13","[NL] Нидерланды 13","Нидерланды 13"}){
            var n=new VpnNode{Name=label,Host="x.invalid"};
            Data.Check(VpnFlags.Country(vpn,a,n)=="NL"&&VpnFlags.Title(n,"NL")=="Нидерланды 13","country label "+label);
        }
        var plain=new VpnNode{Name="pl-1.example.org",Host="pl-1.example.org"};
        Data.Check(VpnFlags.Title(plain,VpnFlags.Country(vpn,a,plain))=="Польша","hide hostname");
        vpn.Flags[VpnFlags.Key(a)]="DE";Data.Check(VpnFlags.Country(vpn,a,plain)=="DE","manual flag");vpn.Flags.Clear();
        Navigate(VpnTab);CaptureVpn("empty");ImportDialog();CaptureVpn("import",895,625);closeModal();
        Data.Check(shell.Children[0].IsEnabled&&shell.Children[1].IsEnabled,"modal released");
        vpn.Import(sample,true);vpn.Current().Selected=b;vpn.Current().Stars.Add(b);vpn.Save();
        Data.Check(!Data.Utf.GetString(File.ReadAllBytes(VpnVault.FilePath("vpn"))).Contains("fake-credential"),"protected settings");
        vpn=VpnVault.Read<VpnBook>("vpn");
        Data.Check(vpn.Current().Plan.HasBalance()&&vpn.Current().Plan.Support=="https://support.example.org/help","stored quota and support");
        vpn.Import(VpnFeed.Parse(lines,url,"Other"),true);
        Data.Check(vpn.Groups.Count==1&&vpn.Current().Selected==b&&vpn.Current().Stars.Contains(b)&&vpn.Current().Name=="Моя подписка","refresh retains selection favorites and label");
        bool error=false;
        try{vpn.Import(VpnFeed.Parse("invalid server",url),true);}catch{error=true;}
        Data.Check(error&&vpn.Groups.Count==1&&vpn.Current().Selected==b,"failed refresh keeps profiles");
        error=false;
        try{VpnFeed.Import("http://demo.invalid/secret","",CancellationToken.None);}catch{error=true;}
        Data.Check(error,"insecure feed refused");
        error=false;try{VpnFeed.Parse("trojan://example@example.org:443?allowInsecure=1");}catch{error=true;}
        Data.Check(error,"unsafe TLS rejected");
        vpn.Import(sample,true);vpn.Current().Selected=a;
        pingValues[a]=new VpnDelay(153,"GET");pingValues[b]=new VpnDelay(141,"GET");pingValues[d]=new VpnDelay(-1,"Timeout");
        Data.Check(PingRank(b,false)<PingRank(a,false)&&PingRank("?",true)>PingRank(a,true),"ping ordering");
        Navigate(VpnTab);CaptureVpn("servers");CaptureVpn("small",895,625);
        TestPingHistory(a,b,d);
        Data.Check(!TestControls<TextBlock>(body).Any(t=>t.Text.Contains("example.org")||t.Text.Contains("v2rayN")),"user-friendly list");
        var order=TestControls<ComboBox>(body).First(cmb=>cmb.Items.Count==6);
        order.SelectedIndex=1;CaptureVpn("sorted");
        Data.Check(TestControls<TextBlock>(body).First(t=>t.Text.Contains("Франкфурт")||t.Text.Contains("Хельсинки")).Text.Contains("Франкфурт"),"sorted server list");
        order.SelectedIndex=0;
        var query=TestControls<TextBox>(body).Single();query.Text="Франкфурт";CaptureVpn("search");
        var target=TestControls<TextBlock>(body).First(t=>t.Text=="Германия · Франкфурт");
        DependencyObject child=target;while(child!=null&&!(child is Button))child=VisualTreeHelper.GetParent(child);
        Data.Check(child!=null,"select server");
        ((Button)child).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.Current().Selected==b&&vpnName.Text=="Германия · Франкфурт","selected profile persisted in model");
        string secondUrl="https://feed.invalid/access-token-test";
        var sources=VpnFeed.Sources(url+"\r\n"+secondUrl+"\n"+url);
        Data.Check(sources.Length==2&&sources[1]==secondUrl&&VpnFeed.Sources(a+"\n"+b).Length==1,"multiple subscription URLs, distinct from key lists");
        string se=b.Split('#')[0]+"#SE%20Швеция%20%C2%B7%20Стокгольм";
        string pl=a.Split('#')[0]+"#PL%20Польша%20%C2%B7%20Варшава";
        vpn.Import(VpnFeed.Parse(se+"\n"+pl+"\n"+a,secondUrl,"Резервная подписка"),false);
        pingValues[se]=new VpnDelay(78,"GET");pingValues[pl]=new VpnDelay(97,"GET");
        Navigate(VpnTab);CaptureVpn("feeds",1110,977);CaptureVpn("feeds-small",895,625);
        Data.Check(TestControls<TextBlock>(body).Count(t=>t.Text=="Поддержка"||t.Text=="Сайт")==2&&
            TestControls<TextBlock>(body).Any(t=>t.Text=="Осталось 8 ГБ из 10 ГБ"),"only show returned provider controls");
        Data.Check(pingWidgets[a].Count==2&&TestControls<TextBlock>(body).Any(t=>t.Text=="Резервная подписка"),"single feed with shared links");
        TestVpnFavorites(a,b,pl);
        var other=TestControls<TextBlock>(body).Single(t=>t.Text=="Польша · Варшава");
        DependencyObject button=other;while(button!=null&&!(button is Button))button=VisualTreeHelper.GetParent(button);
        ((Button)button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.Group==1&&vpn.Current().Selected==pl&&vpn.Groups[0].Selected==b,"select across feeds");
        var edited=vpn.Clone();edited.DropServer(0,a);
        Data.Check(edited.Current().Links.Contains(a)&&!edited.Groups[0].Links.Contains(a),"remove in one feed only");
        edited.DropGroup(0);Data.Check(edited.Current().Selected==pl&&edited.Group==0,"keep active subscription");
        TestControls<TextBox>(body).Single().Text="резервная";CaptureVpn("feeds-search");
        Data.Check(pingWidgets.Count==3&&pingWidgets[a].Count==1&&pingWidgets.ContainsKey(se),"subscription search");
        var longFeed=VpnFeed.Parse(string.Join("\n",Enumerable.Range(1,151).Select(i=>b.Split('#')[0]+"#Test-"+i)),"https://large.invalid/test","Большая подписка");
        vpn.Import(longFeed,false);Navigate(VpnTab);CaptureVpn("many");
        Data.Check(pingWidgets.Count<42&&scroll.ScrollableHeight>5400,"long list virtualized");
        scroll.ScrollToEnd();scroll.UpdateLayout();CaptureVpn("many-end");
        Data.Check(pingWidgets.ContainsKey(longFeed.Links.Last())&&pingWidgets.Count<45,"reach last server without show more");
        vpn.DropGroup(2);
        var example=vpn.Clone();
        string[] places={"PL Польша","EE Эстония","CH Швейцария","FR Франция","GB Великобритания","TR Турция","BR Бразилия","SG Сингапур",
            "JP Япония","AR Аргентина","KR Южная Корея","US США","AE ОАЭ","CA Канада","MD Молдова","LV Латвия","KZ Казахстан","IN Индия",
            "DE Германия","LT Литва","PH Филиппины","EG Египет","NG Нигерия"};
        vpn.Import(VpnFeed.Parse(string.Join("\n",places.Select((label,i)=>xkey.Split('#')[0]+"#"+Uri.EscapeDataString(label+" "+(i+1)))),url,"Test"),true);
        Navigate(VpnTab);CaptureVpn("xhttp",1110,880);
        TestControls<Button>(body).Single(btn=>btn.ToolTip as string=="Выбрать страну").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CaptureVpn("countries",1110,880);
        var choice=TestControls<Button>(modal).First(btn=>TestControls<TextBlock>(btn).Any(t=>t.Text.StartsWith("Бразилия")));
        choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CaptureVpn("filtered",895,710);
        Data.Check(pingWidgets.Count==1&&pingWidgets.Keys.Single().Contains("xhttp"),"country filter and XHTTP server");
        vpn=example;
        TestUpdateUI();
        vpnTabPart=1;Navigate(VpnTab);CaptureVpn("groups");
        TestControls<Button>(body).First(btn=>btn.ToolTip as string=="Изменить название").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var rename=TestControls<TextBox>(body).Single();
        Data.Check(rename.Text=="Моя подписка","edit existing title");
        rename.Clear();CaptureVpn("auto-name",1110,955);
        TestControls<Button>(body).Single(btn=>btn.ToolTip as string=="Сохранить название").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.Groups[0].Name=="Northern Lights"&&vpn.Groups[1].Name=="Резервная подписка","restore automatic name, keep other group");
        CaptureVpn("auto-groups",1110,955);
        vpnTabPart=2;
        // Render a connected session without applying a real proxy or starting a core.
        using(var preview=new VpnSession()){
            typeof(VpnSession).GetProperty("ProxyPort").SetValue(preview,54219,null);
            vpnRun=preview;vpnHasProxy=true;vpnStarted=DateTime.UtcNow;
            vpnActiveName=ServerTitle(vpn.Current().Selected);
            Navigate(VpnTab);
            var liveKey=vpn.Current().Selected;
            pendingPing.Add(liveKey);ShowVpnHealth();
            Data.Check(vpnTitle.Text=="Прокси запущен"&&vpnLatency.Contains("97 мс"),"cache is not proof of a new connection");
            pingValues[liveKey]=new VpnDelay(97,"GET");ShowVpnHealth();
            Data.Check(vpnTitle.Text=="VPN подключён"&&vpnLatency.Contains("97 мс"),"repeat check keeps header");
            pendingPing.Clear();
            CaptureVpn("proxy-active",1110,1180);CaptureVpn("proxy-narrow",895,740);
            Data.Check(VpnLine().Contains("54219")&&TestControls<TextBlock>(body).Count(t=>t.Text.Contains("127.0.0.1:54219"))>=2&&
                vpn.Port==10808,"display actual port without saving it as preferred");
            vpnRun=null;vpnHasProxy=false;vpnLatency="";
        }
        Navigate(VpnTab);CaptureVpn("proxy",1110,1180);CaptureVpn("xsettings",1110,960);CaptureVpn("xsmall",895,780);
        var modeBoxes=TestControls<ComboBox>(body).ToArray();
        modeBoxes[0].SelectedIndex=1;modeBoxes[1].SelectedIndex=2;
        Data.Check(vpn.FeedMode==1&&vpn.XhttpMode==2,"format and protocol selection");
        modeBoxes[0].SelectedIndex=0;modeBoxes[1].SelectedIndex=0;
        Data.Check(!TestControls<TextBlock>(body).Any(t=>t.Text.Contains("v2rayN")||t.Text.Contains("без поддержки системного")),"simplified settings");
        toast.Visibility=Visibility.Collapsed;
        vpnTabPart=3;Navigate(VpnTab);CaptureVpn("ping",1110,920);CaptureVpn("ping-small",895,625);
        var firstToggle=TestControls<CheckBox>(body).Single();
        firstToggle.IsChecked=true;firstToggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Data.Check(vpn.PingFirst&&pingValues.Count==0,"changing ping measurement invalidates cached timings");
        TestControls<Button>(body).Single(btn=>btn.Content is TextBlock&&((TextBlock)btn.Content).Text=="TCP").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.PingMethod==1&&!TestControls<CheckBox>(body).Any(),"TCP does not present HTTP timing choice");
        CaptureVpn("ping-tcp",1110,920);
        TestControls<Button>(body).Single(btn=>btn.Content is TextBlock&&((TextBlock)btn.Content).Text=="HTTP GET").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.PingMethod==2&&TestControls<CheckBox>(body).Single().IsChecked==true,"remember first response choice");
        for(int i=0;i<4;i++){SavePingSetting(v=>v.PingStyle=i);Data.Check(Signal(53,i,"53ms")!=null,"style "+i);}
        SavePingSetting(v=>{v.PingStyle=2;v.PingOnStart=true;v.PingMinutes=10;});
        vpn.Tunnel=true;vpn.AppMode=1;vpnTabPart=4;Navigate(VpnTab);
        body.Children.Clear();var prior=c.Apps.ToArray();
        new ExclusionsView(this,true).Build(()=>new[]{@"C:\Demo\Studio.exe",@"C:\Demo\Studio Voice.exe"});
        CaptureVpn("picker");
        TestControls<Button>(body).Single(bt=>bt.Content as string=="Из запущенных").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var filter=TestControls<TextBox>(body).Single();filter.Text="Studio";CaptureVpn("picker-open");
        foreach(var plus in TestControls<Button>(body).Where(bt=>bt.ToolTip as string=="Добавить в список").ToArray())plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Data.Check(vpn.Apps.Count==2&&filter.Text=="Studio"&&prior.SequenceEqual(c.Apps),"independent VPN multi-add");
        vpn.Save();vpn=VpnVault.Read<VpnBook>("vpn");
        Data.Check(vpn.PingFirst&&vpn.PingOnStart&&vpn.PingMinutes==10&&vpn.Apps.Count==2&&vpn.AppMode==1,"saved VPN settings");
        vpn.Apps=new List<string>{Path.Combine(Environment.SystemDirectory,"curl.exe"),Path.Combine(Environment.SystemDirectory,"mstsc.exe")};
        Navigate(VpnTab);CaptureVpn("apps",1110,940);
        vpnTabPart=2;
        vpn.Tunnel=true;Navigate(VpnTab);CaptureVpn("tun");CaptureVpn("tun-small",895,625);
        Data.Check(!File.ReadAllText(Data.Config).Contains("fake-credential"),"Zapret config remains separate");
        Console.WriteLine("VPN import, protected profiles, refresh, proxy restoration, TUN and WPF pages OK");
    }
    void TestUpdateUI(){
        var current=AppRelease.Installed;
        var next=new Version(current.Major,current.Minor,current.Build+1,0);
        string future="v"+AppRelease.Display(next);
        var asset=new Asset{name="AVEN-ZAPRET.exe",digest="sha256:"+new string('a',64),size=2700000,
            browser_download_url=AppRelease.Root+future+"/AVEN-ZAPRET.exe"};
        var release=new Release{tag_name=future,assets=new[]{asset}};
        Data.Check(AppRelease.Find(release,next)==null&&AppRelease.Find(release,new Version(current.Major+1,0,0,0))==null,"no downgrade or equal version");
        release.prerelease=true;Data.Check(AppRelease.Find(release,AppRelease.Installed)==null,"no preview prompts");release.prerelease=false;
        release.draft=true;Data.Check(AppRelease.Find(release,AppRelease.Installed)==null,"skip drafts");release.draft=false;
        var original=asset.browser_download_url;asset.browser_download_url="https://invalid.example/AVEN-ZAPRET.exe";
        bool rejected=false;try{AppRelease.Find(release,AppRelease.Installed);}catch{rejected=true;}Data.Check(rejected,"reject foreign download");
        asset.browser_download_url=original;
        offered=AppRelease.Find(release,AppRelease.Installed);
        rejected=false;try{offered.SaveVerified(new byte[asset.size],Data.User);}catch{rejected=true;}Data.Check(rejected,"tampering refused");
        appStatus="Установлена "+AppRelease.Display(current)+"  ·  2,6 МБ";Navigate(0);CaptureVpn("release",1110,870);
        Data.Check(appBanner.Visibility==Visibility.Visible&&TestControls<Button>(appBanner).Any(t=>t.Content as string=="Скачать"),"visible app update action");
        Navigate(4);CaptureVpn("updates",895,770);
        Data.Check(appBanner.Visibility==Visibility.Collapsed&&TestControls<Button>(appCard).Any(t=>t.Content as string=="Скачать"),"AVEN update separate from Flowseal");
        offered=null;appStatus="";RenderAppUpdate();
        Console.WriteLine("Multiple subscriptions, long scrolling, release versions, banner and verification OK");
    }
    static IEnumerable<T> TestControls<T>(DependencyObject root) where T:DependencyObject{
        if(root is T)yield return (T)root;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var item in TestControls<T>(VisualTreeHelper.GetChild(root,i)))yield return item;
    }
    public void TestStrategyPicker(){
        Data.Check(sim,"Preview only");
        Action<Button> click=b=>{
            Data.Check(b.IsEnabled,"strategy button enabled");
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            shell.Measure(new Size(895,625));shell.Arrange(new Rect(0,0,895,625));shell.UpdateLayout();
        };
        Func<Button[]> choices=()=>TestControls<Button>(modal).Where(b=>b.Tag is int).ToArray();
        click(strategy);
        Data.Check(choices().Length==pack.Strategies.Length+1,"strategy options");
        click(choices().First(b=>(int)b.Tag==0));
        Data.Check(modal==null&&Data.Parse<Options>(Data.Read(Data.Config)).Automatic,"auto selection saved");
        click(strategy);
        var filter=TestControls<TextBox>(modal).Single();
        filter.Text="no such strategy";shell.UpdateLayout();
        Data.Check(choices().Length==1,"empty search retains automatic");
        filter.Text=Package.Label(pack.Strategies.Last()).ToLowerInvariant();shell.UpdateLayout();
        click(choices().Single(b=>(int)b.Tag==pack.Strategies.Length));
        var manual=Data.Parse<Options>(Data.Read(Data.Config));
        Data.Check(!manual.Automatic&&manual.Strategy==pack.Strategies.Last(),"last manual selection");
        click(strategy);closeModal();
        Data.Check(modal==null&&StrategyIndex()==pack.Strategies.Length,"dismiss without change");
        click(strategy);click(choices().First(b=>(int)b.Tag==0));
        Navigate(0);click(strategy);
        Data.Check(choices().All(b=>b.ActualWidth>180&&b.ActualHeight>=34),"strategy tile size");
        Console.WriteLine("Strategy picker, search, dismiss and save OK");
    }
    public void TestExclusions(){
        Data.Check(sim,"Exclusions test needs isolated preview mode");
        var paths=new[]{@"C:\Demo\Studio.exe",@"C:\Demo\studio.exe",@"C:\Tools\Studio.exe",
            @"C:\Demo\Studio Audio.exe",@"C:\Demo\Studio Player.exe",@"C:\Demo\Studio Video.exe",
            @"C:\Demo\Studio Web.exe",@"C:\Demo\Studio Sync.exe",@"C:\Demo\Other.exe"};
        var original=Data.Json(c);
        c.Apps.Clear();status=new State{Phase="on",Service=true,Name=c.Strategy,Version=c.Core};
        Navigate(1);body.Children.Clear();
        int reads=0;
        new ExclusionsView(this).Build(()=>{reads++;return paths;});
        Action layout=()=>{
            shell.Measure(new Size(1110,800));shell.Arrange(new Rect(0,0,1110,800));shell.UpdateLayout();
        };
        Action<Button> click=b=>{
            Data.Check(b.IsEnabled,"Expected an enabled button");
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));layout();
        };
        layout();click(TestControls<Button>(body).Single(b=>b.Content as string=="Из запущенных"));
        var filter=TestControls<TextBox>(body).Single();
        var viewport=TestControls<ScrollViewer>(body).Single(s=>s.Content is StackPanel);
        var results=(StackPanel)viewport.Content;
        Func<int,int,Button> button=(row,col)=>(Button)((Grid)results.Children[row]).Children[col];
        Func<Options> saved=()=>Data.Parse<Options>(Data.Read(Data.Config));
        filter.Text="Studio";filter.CaretIndex=3;layout();
        Data.Check(results.Children.Count==7,"Distinct paths, case insensitive");
        var all=TestControls<Button>(body).Single(b=>(b.Content as string??"").StartsWith("Добавить все"));
        var first=button(0,1);var second=button(1,1);
        // Verify both the icon and the padding near the right edge hit the dedicated add button.
        foreach(double x in new[]{3.0,first.ActualWidth/2,first.ActualWidth-3}){
            var pt=first.TranslatePoint(new Point(x,first.ActualHeight/2),shell);
            var hit=VisualTreeHelper.HitTest(shell,pt);
            DependencyObject node=hit==null?null:hit.VisualHit;
            while(node!=null&&!(node is Button))node=VisualTreeHelper.GetParent(node);
            Data.Check(node==first,"Plus hit target, x="+x);
        }
        click(first);click(second);
        Data.Check(saved().Apps.Count==2&&!first.IsEnabled&&!second.IsEnabled&&first==button(0,1),"Sequential plus clicks");
        Data.Check(filter.Text=="Studio"&&filter.CaretIndex==3&&reads==1&&all.Content.ToString().EndsWith("5"),"Filter retained");
        shell.Measure(new Size(895,625));shell.Arrange(new Rect(0,0,895,625));shell.UpdateLayout();
        Data.Check(first.ActualWidth==38&&results.ActualWidth<610,"Compact window hit area");
        var frame=new System.Windows.Media.Imaging.RenderTargetBitmap(895,625,96,96,PixelFormats.Pbgra32);
        var bg=new DrawingVisual();
        using(var dc=bg.RenderOpen())dc.DrawRectangle(Background,null,new Rect(0,0,895,625));
        frame.Render(bg);frame.Render(shell);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));
        using(var file=File.Create("exclusions.png"))encoder.Save(file);
        layout();
        viewport.ScrollToBottom();layout();
        var offset=viewport.VerticalOffset;
        Data.Check(offset>0,"Scroll test requires overflow");
        click(button(5,0));click(button(6,1));
        Data.Check(saved().Apps.Count==4&&viewport.VerticalOffset==offset&&filter.Text=="Studio","Row and plus preserve scroll");
        click(all);
        var appPaths=saved().Apps;
        Data.Check(appPaths.Count==7&&!appPaths.Contains(paths.Last())&&appPaths.Contains(paths[0])&&appPaths.Contains(paths[2]),"Filtered batch and duplicate names");
        Data.Check(prefs.Undo.Settings.Apps.Count==4&&!all.IsEnabled,"Batch is one undo operation");
        click(TestControls<Button>(body).First(b=>AutomationProperties.GetName(b)=="Убрать из исключений "+appPaths[0]));
        Data.Check(saved().Apps.Count==6&&first.IsEnabled&&all.IsEnabled&&filter.Text=="Studio","Remove in place");
        click(first);
        Data.Check(saved().Apps.Count==7&&!all.IsEnabled,"Re-add without duplicates");
        filter.Text="  sTuDiO  ";layout();Data.Check(!all.IsEnabled&&results.Children.Count==7,"Case and outer spaces");
        filter.Text="missing";layout();Data.Check(!(results.Children[0] is Grid)&&all.Visibility==Visibility.Collapsed,"No matches");
        filter.Text=" ";layout();Data.Check(all.Visibility==Visibility.Collapsed&&results.Children.Count==8,"No unfiltered batch");
        click(TestControls<Button>(body).Single(b=>b.ToolTip as string=="Закрыть список"));
        Data.Check(saved().Apps.Count==7&&reads==1,"Close preserves changes without re-reading processes");
        c=Data.Parse<Options>(original);Save();
        Console.WriteLine("Exclusions: hit targets, repeated adds, query, scroll, filter, batch, undo and removal OK");
    }
}
class Tests{
 static int Free(){var t=new TcpListener(IPAddress.Loopback,0); t.Start();int p=((IPEndPoint)t.LocalEndpoint).Port;t.Stop();return p;}
 static void RoundTrip(int inlet,bool socks){
   var host=new TcpListener(IPAddress.Loopback,0);host.Start();
   int port=((IPEndPoint)host.LocalEndpoint).Port;
   try{
    using(var client=new TcpClient("127.0.0.1",inlet)){
     client.ReceiveTimeout=4500;var stream=client.GetStream();byte[] dst=new byte[512];int length;
     if(!socks){
      string dest="127.0.0.1:"+port; var request=Encoding.ASCII.GetBytes("CONNECT "+dest+" HTTP/1.1\r\nHost: "+dest+"\r\n\r\n");
      stream.Write(request,0,request.Length);
      length=stream.Read(dst,0,dst.Length);Data.Check(Encoding.ASCII.GetString(dst,0,length).Contains("200"),"CONNECT response");
     }else{
      stream.Write(new byte[]{5,1,0},0,3);Data.Check(stream.ReadByte()==5&&stream.ReadByte()==0,"SOCKS handshake");
      stream.Write(new byte[]{5,1,0,1,127,0,0,1,(byte)(port>>8),(byte)port},0,10);
      length=stream.Read(dst,0,dst.Length);Data.Check(length>=10&&dst[1]==0,"SOCKS CONNECT");
     }
     stream.WriteByte(39);
     var a=host.AcceptTcpClientAsync();Data.Check(a.Wait(3500),"timeout");
     using(var app=a.Result){app.ReceiveTimeout=4500;Data.Check(app.GetStream().ReadByte()==39,"send");app.GetStream().WriteByte(42);Data.Check(stream.ReadByte()==42,"receive");}
    }
   }finally{host.Stop();}
 }
 static void TestRepeatedPing(string core,string file,string raw,X509Certificate2 certificate,int method,bool firstOnly,bool redirect,CancellationToken token){
    var server=new TcpListener(IPAddress.Loopback,0);server.Start();
    try{
        int port=((IPEndPoint)server.LocalEndpoint).Port;
        int count=firstOnly?1:redirect?2:4;
        var read=Task.Run(()=>{
            // All four requests must arrive on this one connection through the XHTTP peer.
            using(var conn=server.AcceptTcpClient())
            using(var output=new SslStream(conn.GetStream(),false)){
                conn.ReceiveTimeout=4000;
                output.AuthenticateAsServer(certificate,false,SslProtocols.Tls12,false);
                var reader=new StreamReader(output);
                for(int i=0;i<count;i++){
                    string start=reader.ReadLine();
                    Data.Check(start!=null&&start.StartsWith(method==3?"HEAD ":"GET "),"same socket and verb at "+i);
                    while(!string.IsNullOrEmpty(reader.ReadLine())){}
                    if(count==4)Thread.Sleep(new[]{260,12,175,20}[i]);
                    string status=redirect&&i==1?"302 Found\r\nLocation: http://ping.invalid/wrong":"204 No Content";
                    var response=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nConnection: keep-alive\r\nContent-Length: 0\r\n\r\n");
                    output.Write(response,0,response.Length);
                }
            }
        });
        VpnDelay value=null;
        VpnProbe.Batch(new[]{raw},core,method,"https://ping.invalid:"+port+"/",token,(key,res)=>value=res,file,0,firstOnly);
        Data.Check(read.Wait(4000)&&value!=null,"XHTTP request sequence completed");
        Console.WriteLine("XHTTP "+count+" responses: "+value.Info);
        if(redirect)Data.Check(!value.Verified&&value.Ms<0,"reject redirect even after successful first response");
        else if(firstOnly)Data.Check(value.Verified&&value.Ms==value.FirstMs&&!value.Info.Contains("Повторные"),"single measurement");
        else Data.Check(value.Verified&&value.FirstMs>=240&&value.Ms<150&&value.Info.Contains("Повторные"),"exclude handshake and isolated spike");
    }finally{server.Stop();}
 }
 static void TestXray(string core,string uuid,CancellationToken cancel){
    var file=XrayCore.Prepare(n=>{},cancel);
    int gateway=Free();
    var stream=new{network="xhttp",security="none",xhttpSettings=new{path="/sample",mode="auto"}};
    var config=Data.Json(new{log=new{loglevel="warning"},inbounds=new[]{new{
        listen="127.0.0.1",port=gateway,protocol="vless",settings=new{clients=new[]{new{id=uuid}},decryption="none"},streamSettings=stream}},
        outbounds=new[]{new{protocol="freedom",settings=new{redirect="127.0.0.1:0",
            firewall=new[]{new{action="allow",ip=new[]{"127.0.0.1/32"}}}}}}});
    string raw="vless://"+uuid+"@127.0.0.1:"+gateway+"?type=xhttp&path=%2Fsample&security=none&mode=stream-one#Demo";
    var node=VpnNode.Parse(raw);
    var bridge=XrayCore.Configure(new[]{node},0);
    var book=new VpnBook{Windows=false,Port=Free(),Local=false};
    using(var peer=VpnSession.Start(file,config,cancel,false,true)){
        var occupied=new TcpListener(IPAddress.Loopback,book.Port);occupied.Start();
        try{
            using(var chain=VpnSession.Linked(XrayCore.Launch(file,bridge,cancel),()=>VpnSession.StartProxy(core,book,node,cancel))){
                Data.Check(chain.ProxyPort!=book.Port&&chain.ProxyPort>=1024,"XHTTP proxy fallback");
                RoundTrip(chain.ProxyPort,true);RoundTrip(chain.ProxyPort,false);
                Data.Check(!occupied.Pending(),"never connect to the unrelated listener");
                Console.WriteLine("XHTTP fallback via sing-box + Xray: SOCKS and HTTP CONNECT delivery OK");
            }
        }finally{occupied.Stop();}
        var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        try{
            int port=((IPEndPoint)server.LocalEndpoint).Port;
            var read=Task.Run(()=>{
                using(var conn=server.AcceptTcpClient()){
                    conn.ReceiveTimeout=4000;
                    var output=conn.GetStream();var reader=new StreamReader(output);
                    Data.Check(reader.ReadLine().StartsWith("GET "),"GET via XHTTP");
                    while(!string.IsNullOrEmpty(reader.ReadLine())){}
                    var response=Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");
                    output.Write(response,0,response.Length);
                }
            });
            VpnDelay good=null,bad=null;
            VpnProbe.Batch(new[]{raw,raw.Replace(uuid,Guid.NewGuid().ToString())},core,2,"http://ping.invalid:"+port+"/",cancel,
                (key,result)=>{if(key==raw)good=result;else bad=result;},file);
            Data.Check(good!=null&&good.Ms>0&&bad!=null&&bad.Ms<0&&read.Wait(4000),"XHTTP independent verification");
            Console.WriteLine("XHTTP verification: good key accepted and bad key rejected");
        }finally{server.Stop();}
        // Plain HTTP proxies may close connections after each response. Test reuse over HTTPS CONNECT.
        using(var key=new RSACng(2048)){
            var request=new CertificateRequest("CN=ping.invalid",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            // Schannel needs a temporary key container on .NET Framework. Do not install a certificate.
            using(var temporary=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddMinutes(5)))
            using(var cert=new X509Certificate2(temporary.Export(X509ContentType.Pfx))){
                var previous=ServicePointManager.ServerCertificateValidationCallback;
                try{
                    // This test process trusts only the specific fixture for this reserved host.
                    ServicePointManager.ServerCertificateValidationCallback=(sender,leaf,chain,errors)=>
                        sender is HttpWebRequest&&((HttpWebRequest)sender).RequestUri.Host=="ping.invalid"&&
                        leaf!=null&&leaf.GetRawCertData().SequenceEqual(cert.RawData);
                    TestRepeatedPing(core,file,raw,cert,2,false,false,cancel);
                    TestRepeatedPing(core,file,raw,cert,3,false,false,cancel);
                    TestRepeatedPing(core,file,raw,cert,2,true,false,cancel);
                    TestRepeatedPing(core,file,raw,cert,2,false,true,cancel);
                }finally{ServicePointManager.ServerCertificateValidationCallback=previous;}
            }
        }
    }
    for(int protocol=0;protocol<=2;protocol++){
        var tls=VpnNode.Parse("vless://"+uuid+"@host.invalid:443?security=tls&type=xhttp&mode=stream-one&fp=chrome&path=%2Fdemo#Test");
        string worker=XrayCore.Configure(new[]{tls},protocol);
        using(VpnSession.Start(file,worker,cancel,true,true)){}
        string tun=VpnNode.Config(new VpnBook{Tunnel=true,AppMode=1,Apps=new List<string>{@"C:\Demo\App.exe"}},tls,new VpnProbe());
        using(VpnSession.Start(core,tun,cancel,true)){}
    }
    Console.WriteLine("XHTTP automatic, H2 and H3 config checks and split TUN OK");
 }
 public static int TestLocalVpn(){
  try{
   Data.User=Path.GetFullPath("test-vpn");Directory.CreateDirectory(Data.User);var token=CancellationToken.None;
   var core=VpnAssets.Prepare(false,n=>{},token);
   var gate=Free();string uuid=Guid.NewGuid().ToString();
   TestXray(core,uuid,token);
   var server=Data.Json(new{inbounds=new[]{new{type="vless",listen="127.0.0.1",listen_port=gate,users=new[]{new{uuid=uuid}}}},outbounds=new[]{new{type="direct"}},
     route=new{rules=new[]{new{action="route-options",override_address="127.0.0.1"}}}});
   var group=VpnFeed.Parse("vless://"+uuid+"@127.0.0.1:"+gate+"?type=tcp&security=none#Loopback");
   var book=new VpnBook{Windows=false,Port=Free(),Local=false};book.Import(group,true);
   var link=VpnNode.Parse(book.Current().Selected);
   for(int mode=1;mode<=2;mode++){
    var s=new VpnBook{Tunnel=true,AppMode=mode,Local=mode==1,Apps=new System.Collections.Generic.List<string>{@"C:\Edge (Test)\Edge+.exe",@"C:\Программы\My.exe"}};
    using(VpnSession.Start(core,VpnNode.Config(s,link,new VpnProbe()),token,true)){}
   }
   Console.WriteLine("Both split-tunnel configs passed sing-box check without launching TUN");
    // Test actual process matching on a mixed loopback listener without activating a TUN.
    {
     string process;using(var self=Process.GetCurrentProcess())process=self.MainModule.FileName;
     string path=@"(?i)^\Q"+process.ToUpperInvariant().Replace(@"\E",@"\E\\E\Q")+@"\E$";
     int port=Free();
     string config=Data.Json(new{inbounds=new[]{new{type="mixed",listen="127.0.0.1",listen_port=port}},
      outbounds=new[]{new{type="direct",tag="local"}},route=new{rules=new object[]{
        new{process_path_regex=new[]{path},action="route",outbound="local"},new{action="reject"}}}});
     using(var run=VpnSession.Start(core,config,token)){
      RoundTrip(port,false);
      Console.WriteLine("Only selected process: Windows path matched, HTTP CONNECT accepted");
     }
    }
   using(var peer=VpnSession.Start(core,server,token)){
    int preferred=book.Port;
    string invalid=group.Selected.Replace(uuid,Guid.NewGuid().ToString());
    Data.Check(VpnDelay.Direct(VpnNode.Parse(invalid),1,token).Ms>0,"TCP should connect even when the key is wrong");
    for(int mode=0;mode<4;mode++){
     int method=mode;var test=new TcpListener(IPAddress.Loopback,0);test.Start();
     try{
      int port=((IPEndPoint)test.LocalEndpoint).Port;
      var read=Task.Run(()=>{
       using(var conn=test.AcceptTcpClient()){
        conn.ReceiveTimeout=3000;
        var stream=conn.GetStream();
        var input=new StreamReader(stream);
        var header=input.ReadLine();Data.Check(header.StartsWith(method==3?"HEAD ":"GET "),"HTTP verb");
        string line;while(!string.IsNullOrEmpty(line=input.ReadLine()))Data.Check(!line.StartsWith("Proxy-Authorization"),"No credential forwarded");
        var answer=Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");stream.Write(answer,0,answer.Length);
       }
      });
      VpnDelay result=null,wrong=null;
      VpnProbe.Batch(new[]{group.Selected,invalid},core,method,"http://ping.invalid:"+port+"/probe",token,
        (key,r)=>{if(key==invalid)wrong=r;else result=r;});
      Data.Check(read.Wait(3000)&&result.Ms>0&&wrong.Ms<0,"reject bad VPN key even when TCP succeeds");
      Console.WriteLine(result.Info+" OK, bad key on same port rejected");
     }finally{test.Stop();}
    }
    {
     var secure=new TcpListener(IPAddress.Loopback,0);secure.Start();
     try{
       int dest=((IPEndPoint)secure.LocalEndpoint).Port;
       var hello=Task.Run(()=>{using(var c=secure.AcceptTcpClient()){c.ReceiveTimeout=2800;return c.GetStream().ReadByte();}});
       VpnProbe.Batch(new[]{group.Selected},core,2,"https://ping.invalid:"+dest+"/probe",token,(key,r)=>Data.Check(r.Ms<0,"TLS failure must not show latency"));
       Data.Check(hello.Wait(3000)&&hello.Result==22,"HTTPS client must reach VLESS target via authenticated CONNECT");
       Console.WriteLine("HTTPS reached simulated target, TLS client hello OK");
     }finally{secure.Stop();}
    }
    for(int i=0;i<20;i++)using(var run=VpnSession.StartProxy(core,book,link,token)){
     Data.Check(run.ProxyPort==preferred&&book.Port==preferred,"return to preferred port on reconnect");
     RoundTrip(run.ProxyPort,i%2==1);
     if(i==0){
      using(var second=VpnSession.StartProxy(core,book,link,token)){
       Data.Check(second.ProxyPort!=preferred&&book.Port==preferred&&run.Active&&second.Active,"keep both sessions and preference");
       var proxy=new Main.SampleProxy();
       VpnProxy.Start(proxy,second.ProxyPort);
       try{
        var actual=new VpnProbe(second.ProxyPort);
        Data.Check(proxy.Address=="127.0.0.1:"+actual.Port&&proxy.Values==3,"use actual port for Windows and VPN checks");
        RoundTrip(actual.Port,false);RoundTrip(actual.Port,true);
       }finally{VpnProxy.Restore(proxy);}
       Data.Check(proxy.Address=="old.invalid:8080"&&proxy.Values==9,"restore after fallback");
      }
      RoundTrip(run.ProxyPort,true);
      Console.WriteLine("Port collision: both proxies work, preference preserved, simulated Windows proxy restored");
     }
    }
   }
   Console.WriteLine("20x rapid reconnect, HTTP CONNECT and SOCKS5 round trips through local VLESS OK");
   return 0;
  }catch(Exception e){Console.WriteLine(e);return 1;}
 }

    static void UpdateScenario(Options profile){
        using(var original=new ZipArchive(new MemoryStream(Data.Resource("core.zip")),ZipArchiveMode.Read))
        using(var mem=new MemoryStream()){
            using(var target=new ZipArchive(mem,ZipArchiveMode.Create,true)){
                foreach(var e in original.Entries){
                    var q=target.CreateEntry(e.FullName.Replace("2.0.0","2.0.1"));
                    using(var from=e.Open())using(var to=q.Open()){
                        if(e.Name=="service.bat"){
                            var b=Data.Utf.GetBytes(new StreamReader(from).ReadToEnd().Replace("LOCAL_VERSION=2.0.0","LOCAL_VERSION=2.0.1"));
                            to.Write(b,0,b.Length);
                        }else from.CopyTo(to);
                    }
                }
            }
            string path=Path.Combine(Data.SystemDir,"core-2.0.1.zip");var buf=mem.ToArray();
            Data.Write(path,buf);Data.Write(path+".sha256",Data.Hash(buf));Data.Write(Path.Combine(Data.SystemDir,"pending.txt"),"2.0.1");
            var x=Data.Parse<Options>(Data.Json(profile));x.AutoUpdate=false;Manager.UsePending(x);Data.Check(x.Core=="2.0.0","disabled update");
            x.AutoUpdate=true;Manager.UsePending(x);Data.Check(x.Core=="2.0.1"&&x.Apps.SequenceEqual(profile.Apps)&&x.Strategy==profile.Strategy,"staged package");
            x.Core=Data.BaseVersion;Data.Write(path,"broken");Manager.UsePending(x);Data.Check(x.Core==Data.BaseVersion,"damaged package");
            Console.WriteLine("Simulated service upgrade, disabled updates and invalid archives OK");
        }
    }
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr luaL_newstate();
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern void luaL_openlibs(IntPtr L);
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern int luaL_loadstring(IntPtr L,string s);
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern int lua_pcallk(IntPtr L,int n,int r,int e,IntPtr ctx,IntPtr k);
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern IntPtr lua_tolstring(IntPtr L,int i,IntPtr n);
    [DllImport("lua54.dll",CallingConvention=CallingConvention.Cdecl)]static extern void lua_close(IntPtr L);
    static void CheckLua(int udp,int tcp,bool skip) {
        var old=Directory.GetCurrentDirectory();var L=luaL_newstate();luaL_openlibs(L);
        try{
            Directory.SetCurrentDirectory(Path.Combine(Data.RunDir,"bin"));
            string lua=@"function clock_gettime() return os.clock(),0 end
                function fake(ctx,d) return 7 end
                dofile('lua/aven.lua')
                local u="+udp+@"
                local t="+tcp+@"
                local expect="+(skip?"nil":"7")+@"
                for i=1,10 do
                  assert(fake(1,{outgoing=true,dis={udp={uh_sport=u}},track={lua_state={}}})==expect,'UDP')
                  assert(fake(1,{outgoing=false,dis={tcp={th_dport=t}},track={lua_state={}}})==expect,'TCP')
                end";
            if(luaL_loadstring(L,lua)!=0||lua_pcallk(L,0,0,0,IntPtr.Zero,IntPtr.Zero)!=0)throw new Exception(Marshal.PtrToStringAnsi(lua_tolstring(L,-1,IntPtr.Zero)));
        }finally{lua_close(L);Directory.SetCurrentDirectory(old);}
    }
    class FakeProxy:IManualProxy {
        public int Value,Changes;
        public bool Locked,ImmediateReset,Unreadable;
        public bool? Enabled(){return Unreadable?null:(bool?)((Value&2)!=0);}
        public bool Managed(){return Locked;}
        public int Flags(){return Value;}
        public void ApplyFlags(int value){Changes++;Value=ImmediateReset?value|2:value;}
    }
    static void ProxyTests(){
        for(int mask=0;mask<16;mask++){
            var fake=new FakeProxy{Value=mask};
            bool changed=ProxyAction.Disable(fake);
            Data.Check(changed==((mask&2)!=0)&&fake.Changes==(changed?1:0),"manual mode only");
            Data.Check((fake.Value&12)==(mask&12)&&(fake.Value&2)==0,"keep PAC and discovery");
            ProxyAction.Verify(fake);
            Data.Check(!ProxyAction.Disable(fake),"proxy already off");
        }
        foreach(var fake in new[]{new FakeProxy{Value=15,Locked=true},new FakeProxy{Value=3,Unreadable=true},new FakeProxy{Value=7,ImmediateReset=true}}){
            bool rejected=false;
            try{ProxyAction.Disable(fake);ProxyAction.Verify(fake);}catch{rejected=true;}
            Data.Check(rejected&&fake.Changes==(fake.ImmediateReset?1:0),"policy, failure or immediate reactivation");
        }
        // Exercise RegNotifyChangeKeyValue against a disposable, unrelated volatile key.
        string testKey=@"Software\AVEN-ProxyWatchTest-"+Guid.NewGuid().ToString("N");
        using(var signal=new AutoResetEvent(false)){
            bool? last=null;int count=0;
            using(var key=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(testKey,Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree,Microsoft.Win32.RegistryOptions.Volatile))
            try{
                key.SetValue("ProxyEnable",1);
                using(var watcher=new ProxyWatcher(()=>Microsoft.Win32.Registry.CurrentUser.OpenSubKey(testKey),value=>{last=value;count++;signal.Set();})){
                    Data.Check(signal.WaitOne(2000)&&last==true,"proxy enabled on startup");
                    key.SetValue("ProxyEnable",1);key.SetValue("Other",100);
                    Data.Check(!signal.WaitOne(100),"proxy warning duplicate");
                    key.SetValue("ProxyEnable",0);
                    Data.Check(signal.WaitOne(2000)&&last==false,"proxy disabled");
                    key.SetValue("ProxyEnable",1);
                    Data.Check(signal.WaitOne(2000)&&last==true&&count==3,"proxy re-enabled");
                }
            }finally{Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(testKey,false);}
        }
        var actual=new WindowsProxy();
        Console.WriteLine("Proxy startup, events, no duplicates, policies and all 16 flag combinations OK");
        Console.WriteLine("Read only: WinINet manual="+((actual.Flags()&2)!=0)+", registry manual="+actual.Enabled());
    }
    static void BootTests(){
        var start=DateTime.UtcNow;
        var marker=start.AddHours(-2);
        var cycle=new BootCycle(start,()=>marker);
        cycle.Signal();
        Data.Check(!cycle.Poll(start.AddSeconds(1)),"startup logon is not another boot");
        Data.Check(!cycle.Poll(start.AddHours(1)),"ordinary sleep");
        marker=start.AddHours(2);
        Data.Check(cycle.Poll(marker.AddSeconds(1)),"resume after fast startup without signal");
        cycle.Signal();
        Data.Check(!cycle.Poll(marker.AddSeconds(2)),"duplicate logon");
        cycle.Signal();
        var next=marker.AddHours(1);
        Data.Check(!cycle.Poll(next),"journal not ready");
        marker=next.AddSeconds(-1);
        for(int i=1;i<12;i++)Data.Check(!cycle.Poll(next.AddSeconds(i)),"early retry");
        Data.Check(cycle.Poll(next.AddSeconds(12)),"late boot record");
        Data.Check(!cycle.Poll(next.AddHours(1)),"subsequent sleep");
        Data.Check(BootCycle.Mode(2)=="scan"&&BootCycle.Mode(1)=="start"&&
            BootCycle.UpgradeMode(2,start.Ticks,marker)=="scan"&&BootCycle.UpgradeMode(1,start.Ticks,marker)=="start"&&
            BootCycle.UpgradeMode(2,next.Ticks,marker)=="start","boot and upgrade modes");
        Console.WriteLine("Fast startup, delayed log, duplicate logon, sleep and upgrade OK. Last fast start UTC: "+BootCycle.LastFastStart().ToString("s"));
    }
    static void AutomaticTests(Package pkg){
        BootTests();
        var all=pkg.Strategies;
        var now=DateTime.UtcNow;
        Func<string,Checkpoint> ok=name=>new Checkpoint{Strategy=name,Time=now.Ticks,Times=new[]{216,162,200,215}};
        var partial=ok(all[0]);partial.Times[1]=-1;
        var lost=ok(all[0]);lost.Times[0]=lost.Times[1]=-1;
        var opposite=ok(all[0]);opposite.Times[3]=opposite.Times[2]=-1;
        var policy=new AutoPolicy(now);
        Data.Check(!policy.Observe(now,lost,true)&&policy.Next==now.AddSeconds(15),"one failure");
        Data.Check(!policy.Observe(now,ok(all[0]),true)&&policy.Next==now.AddMinutes(1),"recovered without switching");
        Data.Check(!policy.Observe(now,lost,true)&&!policy.Observe(now,opposite,true),"different sites");
        Data.Check(!policy.Observe(now,opposite,false)&&!policy.Observe(now,opposite,true),"disconnected");
        Data.Check(policy.Observe(now,opposite,true),"same target twice");
        policy.Recovered(now,true);
        for(int n=1;n<5;n++)Data.Check(!policy.Observe(now.AddMinutes(n),lost,true),"cooldown");
        policy=new AutoPolicy(now);
        Data.Check(!policy.Observe(now,partial,true)&&!policy.Observe(now,partial,true)&&policy.Observe(now,partial,true),"three partial failures");
        var scores=new System.Collections.Generic.List<Sample>();
        var winner=AutoPolicy.Find(lost,all,ok,name=>name==all[0]?lost:ok(name),()=>false,scores);
        Data.Check(winner.Strategy==all[1]&&scores.Count==2,"retest alternative");
        Data.Check(AutoPolicy.Find(lost,all.Take(3).ToArray(),n=>opposite,ok,()=>false,scores)==null,"no regression");
        Data.Check(AutoPolicy.Find(lost,all,ok,ok,()=>true,scores)==null,"cancel");
        var slow=ok(all[0]);slow.Times[2]=1800;
        policy=new AutoPolicy(now);
        Data.Check(!policy.Observe(now,slow,true)&&!policy.Observe(now,ok(all[0]),true)&&
            !policy.Observe(now,slow,true)&&!policy.Observe(now,slow,true)&&policy.Observe(now,slow,true),"sustained latency only");
        var marginal=ok(all[1]);marginal.Times[2]=1600;
        Data.Check(!AutoPolicy.Better(slow,marginal)&&!AutoPolicy.Better(slow,partial)&&AutoPolicy.Better(slow,ok(all[1])),"meaningful improvement");
        var swap=ok(all[1]);swap.Times[0]=-1;
        Data.Check(AutoPolicy.Find(lost,all.Take(1).ToArray(),n=>partial,n=>swap,()=>false,scores)==null,"different recovered endpoints");
        var probes=Bench.Sites(new Options(),"scan");
        Data.Check(Bench.QuickOk(probes[0],204,"0","")&&!Bench.QuickOk(probes[1],302,"0","")&&
            !Bench.QuickOk(probes[2],200,"123","text/html")&&Bench.QuickOk(probes[2],200,"35","application/json;charset=utf-8")&&
            Bench.QuickOk(probes[3],200,"1268","image/png")&&!Bench.QuickOk(probes[3],200,"0","image/png"),"unexpected responses");
        var leaders=all.Take(3).Select(n=>AutoPolicy.Score(ok(n))).ToList();
        var best=AutoPolicy.Confirm(leaders,n=>AutoPolicy.Score(n==all[0]?lost:ok(n)),()=>false);
        Data.Check(best.Name==all[1]&&best.Confirmed&&!leaders[0].Both,"reject false leader");
        var shortList=all.Take(5).ToArray();
        Data.Check(AutoPolicy.Remaining(all,shortList,true,best).Length==0&&
            AutoPolicy.Remaining(all,shortList,false,null).Length==0&&
            AutoPolicy.Remaining(all,shortList,true,AutoPolicy.Score(slow)).SequenceEqual(all.Skip(5))&&
            AutoPolicy.Remaining(all,shortList,true,AutoPolicy.Score(partial)).SequenceEqual(all.Skip(5)),"expand only weak automatic shortlist");
        Data.Check(AutoPolicy.Confirm(new List<Sample>{AutoPolicy.Score(partial)},n=>AutoPolicy.Score(swap),()=>false)==null,"no stable YouTube endpoint");
        Console.WriteLine("Slow responses, HTTP checks, leader confirmation and expanded selection OK");
        var rounds=Round.Read();
        Data.Check(AutoPolicy.Initial(all,all[0],new System.Collections.Generic.List<Round>()).SequenceEqual(all),"fresh install");
        Data.Check(AutoPolicy.Initial(all,all[10],rounds).SequenceEqual(new[]{all[10]}.Concat(all.Take(4))),"ranked start");
        Data.Check(!AutoPolicy.Candidates(all,all[0],rounds,5,5).Intersect(all.Take(6)).Any(),"rotate alternatives");
        var original=new Options{Automatic=true,Strategy=all[5]};
        var auto=SavedPreset.Capture("Авто",original);
        var other=SavedPreset.FromCode(SavedPreset.Share(original),new Options(),pkg);
        Data.Check(other.Automatic&&other.Strategy==all[0]&&auto.Matches(other)&&auto.Restore(other,pkg).Automatic,"profiles and codes");
        Data.Check(!SavedPreset.FromCode("AVEN-112-ALT5",original,pkg).Automatic,"switch to fixed strategy");
        var status=Data.Parse<State>(Data.Json(new State{Automatic=true,LastCheck=ok(all[0])}));
        Data.Check(status.Automatic&&status.LastCheck.Good(0)==2,"service telemetry");
        Console.WriteLine("Auto mode, selection, confirmation, failback, cooldown, profile and telemetry OK");
    }
    static void OrbitTests(){
        foreach(bool on in new[]{false,true}){
            var orb=new Orbit{Width=600,Height=198,Snow=true};orb.Measure(new System.Windows.Size(600,198));orb.Arrange(new System.Windows.Rect(0,0,600,198));orb.Burst();
            for(int i=0;i<6;i++){
                orb.Next(.28,on?1:0,true);orb.UpdateLayout();
                var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(600,198,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(orb);
                var pixels=new byte[600*198*4];bmp.CopyPixels(pixels,2400,0);
                int bright=0,bad=0;
                for(int p=0;p<pixels.Length;p+=4){
                    int b=pixels[p],g=pixels[p+1],r=pixels[p+2];
                    if(on?g-r>32&&g>b:b-g>33&&r>g)bright++;
                    if(on?b-g>33&&r>g:g-r>32&&g>b)bad++;
                }
                Data.Check(bright>35&&bad==0,"wrong orbit tint "+on+" "+bright+" / "+bad);
            }
        }
        Console.WriteLine("12 frames of both orbit colors, trails and sparkles OK");
    }
    static void NapTests(){
        var pet=new Flame{Hat=1};var canvas=new System.Windows.Media.DrawingVisual();
        double last=0;
        using(var dc=canvas.RenderOpen()){
            dc.DrawRectangle(Art.Solid(Art.Rgb(0x151620)),null,new System.Windows.Rect(0,0,1050,320));
            int[] frames={1,17,30,44,55,68,85,110,123,128,134,140,146,160};
            for(int i=1;i<=160;i++){
                pet.Snooze=i<=120;
                pet.Step(1.0/30,true,false,145,-20);
                Data.Check((i<=120?pet.Rest>=last:pet.Rest<=last)&&Math.Abs(pet.Rest-last)<.05,"sleep continuity");
                last=pet.Rest;
                if(i==100)Data.Check(pet.Rest==1,"fully asleep");
                int j=Array.IndexOf(frames,i);if(j<0)continue;
                dc.PushTransform(new System.Windows.Media.TranslateTransform(150*(j%7),160*(j/7)));
                pet.Paint(dc,150,160);dc.Pop();
            }
        }
        Data.Check(pet.Rest==0,"fully awake");
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(1050,320,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(canvas);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var file=File.Create("nap.png"))png.Save(file);
        pet.StillFor=33;for(int f=0;f<27;f++)pet.Step(.033,false,false,145,-20);
        double mid=pet.Rest;pet.Step(.033,false,false,183,0);
        Data.Check(mid>0&&pet.Rest>0&&pet.Rest<mid,"reversible dozing");
        var preview=new Flame{Hat=1,Green=1,Happy=1};
        var framesForPreview=new System.Collections.Generic.List<byte[]>();
        for(int i=-42;i<164;i++){
            preview.Snooze=i>=18&&i<109;
            preview.Step(1.0/24,true,false,138*Math.Cos(2*Math.PI*Art.Clamp((i-88)/68.0)),25);
            if(i<0)continue;
            var scene=new System.Windows.Media.DrawingVisual();
            using(var dc=scene.RenderOpen())preview.Paint(dc,320,320,false,true);
            var shot=new System.Windows.Media.Imaging.RenderTargetBitmap(320,320,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            shot.Render(scene);
            var encode=new System.Windows.Media.Imaging.PngBitmapEncoder();encode.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
            using(var stream=new MemoryStream()){encode.Save(stream);framesForPreview.Add(stream.ToArray());}
        }
        using(var stream=File.Create("nap-preview.png"))StickerPack.Animated(stream,framesForPreview.ToArray(),24);
        Console.WriteLine("Nap and wake at 30 fps, interrupted nap OK");
    }
    [STAThread] static int Main(string[] args){
        try{
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            if(args.Contains("--quick-probes")){
                var test=Bench.Run("general","scan",Bench.Sites(new Options(),"scan"),()=>false);
                Console.WriteLine(test.Details);
                return test.Good==4?0:1;
            }
            if(args.Contains("--vpn-loopback"))return TestLocalVpn();
            if(args.Contains("--release-download")){
                var testFolder=Path.GetFullPath("test-release-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(testFolder);
                var current=Data.Parse<Release>(Data.Utf.GetString(Data.Fetch(AppRelease.Api,2000000)));
                var item=AppRelease.Find(current,new Version(0,0,0,0));
                string path=item.SaveVerified(Data.Fetch(item.FileAsset.browser_download_url,(int)item.FileAsset.size),testFolder);
                Console.WriteLine("GitHub stable v"+item.Label+" EXE download, version, SHA-256 and Internet zone OK, not executed.");
                File.Delete(path);Directory.Delete(testFolder);
                return 0;
            }
            Data.User=Path.GetFullPath("test-user");Data.SystemDir=Path.GetFullPath("test-system");
            Directory.CreateDirectory(Data.User);Directory.CreateDirectory(Data.SystemDir);
            var p=new Package(Data.GetZip(Data.BaseVersion,false),Data.BaseVersion);
            Console.WriteLine("strategies "+p.Strategies.Length+", targets "+p.Targets.Length);
            var c=new Options();c.Apps.Add(Data.FileName);c.Targets=p.Targets;
            int total=0;
            foreach(var s in p.Strategies)for(int w=0;w<4;w++)for(int g=0;g<4;g++){
                c.Games=g;c.Youtube=w;c.Validate();
                string a=p.Args(s,c);Data.Check(a.Contains("aven.lua")&&a.Contains("GooglevideoWS")==(w!=0)&&a.StartsWith("--chdir --wf-tcp-out="),s);total++;
            }
            Console.WriteLine("args: "+total);
            c=new Options();c.Apps.Add(Data.FileName);c.Targets=p.Targets;
            Data.Save(c);c=Data.Parse<Options>(Data.Read(Data.Config));c.Validate();
            p.Expand(Data.RunDir,c,p.NetworkList());
            var udp=new UdpClient(0);int port=((IPEndPoint)udp.Client.LocalEndPoint).Port;
            var tcp=new TcpListener(IPAddress.Loopback,0);tcp.Start();int t=((IPEndPoint)tcp.LocalEndpoint).Port;
            using(var lookup=new OwnerLookup(c.Apps)){
                Data.Check(lookup.Decide(false,port)=='X',"UDP owner");
                Data.Check(lookup.Decide(true,t)=='X',"TCP owner");
                Console.WriteLine("UDP + TCP owners OK");
                var bin=Path.Combine(Data.RunDir,"bin");lookup.Start(bin);
                var token="U"+port.ToString("00000")+"88888888";
                using(var ask=new FileStream(Path.Combine(bin,"ipc","aven.ask"),FileMode.Create,FileAccess.Write,FileShare.ReadWrite)){
                    ask.Write(Encoding.ASCII.GetBytes(token),0,14);ask.Flush();
                    Thread.Sleep(150);Data.Check(Data.Read(Path.Combine(bin,"aven.ans"))==token+"X","IPC");Console.WriteLine("port lookup OK");
                }
                if(File.Exists("lua54.dll")){CheckLua(port,t,true);Data.Check(lookup.Skipped==21,"skipped count");Console.WriteLine("Lua skip 20/20");}
            }
            if(File.Exists("lua54.dll"))using(var lookup=new OwnerLookup(new string[0])){
                lookup.Start(Path.Combine(Data.RunDir,"bin"));CheckLua(port,t,false);Console.WriteLine("Lua allow 20/20");
            }
            tcp.Stop();udp.Close();
            if(!args.Contains("--local")){
            Console.WriteLine(Bench.Run("general","scan",Bench.Sites(c,"scan"),()=>false).Details);
            Console.WriteLine(Manager.Diagnose(c));
            var latest=Data.Latest();Console.WriteLine(Data.Zip(latest).name);
            Console.WriteLine("download: "+Aven.Main.Download(latest,Data.Zip(latest),Data.User).Strategies.Length);
            Console.WriteLine(Manager.HostBlock(Data.Utf.GetString(Data.Fetch(Data.Raw+"hosts"))).Length);
            Console.WriteLine(Manager.ValidateIP(Data.Utf.GetString(Data.Fetch(Data.Raw+"ipset-service.txt"))).Length);
            }
            UpdateScenario(c);
            var all=new[]{new Sample{Name="a",Good=2,Ms=10},new Sample{Name="b",Good=4,Ms=101},new Sample{Name="c",Good=4,Ms=92}};
            Data.Check(Bench.Top(all).Name=="c"&&Bench.Top(new[]{new Sample()})==null,"rank");
            Console.WriteLine("ranking, tie and no-response OK");
            foreach(var strategy in p.Strategies){
                var sharing=new Options{Strategy=strategy,Games=1,IPSet=2,Youtube=3,Domains="example.org",Apps={Data.FileName}};
                var code=SavedPreset.Share(sharing);var decoded=SavedPreset.FromCode(code,c,p);
                Data.Check(!code.Contains(".exe")&&!code.Contains("example.org")&&decoded.Domains==c.Domains&&decoded.Strategy==strategy&&decoded.Youtube==3&&decoded.Games==1&&decoded.IPSet==2,"shared configuration");
            }
            foreach(string invalid in new[]{"","xxx","AVEN-999-ALT","AVEN-123-ALT --args","AVEN-111-Foo"}){
                bool fail=false;try{SavedPreset.FromCode(invalid,c,p);}catch{fail=true;}Data.Check(fail,"invalid code");
            }
            Console.WriteLine("All strategy codes round-trip, private data excluded, invalid codes rejected");
            var saved=SavedPreset.Capture("Игры",c);
            c.Apps.Clear();var active=new Options{Boot=2,AutoUpdate=false,Games=1};
            var kept=saved.Restore(active,p);
            Data.Check(saved.Matches(kept)&&kept.Boot==2&&!kept.AutoUpdate&&kept.Apps.Count==1&&!saved.Matches(active),"profile copy, isolation");
            var prefs=new Preferences{Undo=saved,Profiles={SavedPreset.Capture("Мой профиль",c)},Stars={p.Strategies[0],p.Strategies[1]}};
            prefs.Save();prefs=Preferences.Load(c);
            Data.Check(prefs.Profiles[0].Matches(c)&&prefs.Undo.Matches(kept),"preset round trip");
            var testPath=Path.Combine(Data.SystemDir,"old-report.txt");
            var recent=new Sample{Name=p.Strategies[5],Good=4,Count=4,Ms=322};
            Data.Write(testPath,"28.12.2026    ·    Test\r\n\r\n"+recent.Summary()+"\r\n\r\n...");
            var old=Round.Previous(p,testPath);Data.Check(old!=null&&old.Table[0].Ms==322&&old.Table[0].Name==recent.Name,"import from 1.1.0");
            for(int j=0;j<13;j++)Round.Push(p.Strategies.Select((s,i)=>new Sample{Name=s,Count=4,Good=i<10?4:3,Ms=300+i*33}),j==12);
            var results=Round.Read();Data.Check(results.Count==12&&results[0].Fast&&results[0].Table[0].Ok==4,"history cap");
            Data.Check(Round.Shortlist(p,prefs.Stars,results).SequenceEqual(prefs.Stars)&&Round.Shortlist(p,new System.Collections.Generic.List<string>(),results).Length==5,"express");
            var history=Enumerable.Range(0,200).Select(i=>new Checkpoint{Strategy=c.Strategy,Time=DateTime.UtcNow.AddMinutes(-i).Ticks,Times=new[]{212+i%5*61,180+i%3*49,i==2?-1:340+i%7*63,i==1||i==2?-1:300}}).ToList();
            Data.Write(Checkpoint.Storage,Data.Json(history));history=Checkpoint.Read();
            Data.Check(history.Count==180&&history[1].Good(1)==1&&history[2].Value(1)==-1&&history[0].Value(0)==196,"latency, partial and offline");
            var icon=new Flame();for(int j=0;j<4;j++)icon.Tap();Data.Check(icon.Face=="party","mascot taps");
            Console.WriteLine("Presets, import, ratings, express selection, history and mascot OK");
            ProxyTests();AutomaticTests(p);NapTests();OrbitTests();
            Data.Save(c);
            var app=new System.Windows.Application();
            var win=new Aven.Main(true);
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            Action<string,object[]> call=(name,values)=>typeof(Aven.Main).GetMethod(name,flags).Invoke(win,values);
            var viewSettings=(Preferences)typeof(Aven.Main).GetField("prefs",flags).GetValue(win);
            var viewStatus=typeof(Aven.Main).GetField("status",flags);
            for(int i=0;i<26;i++) {
                if(i==6)typeof(Aven.Main).GetField("external",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(win,true);
                if(i==7){
                    typeof(Aven.Main).GetField("external",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(win,false);
                    typeof(Aven.Main).GetField("status",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(win,new State{Phase="on",Service=true,Name=c.Strategy,Version=c.Core});
                }
                if(i==15)call("Compact",new object[]{false});
                if(i==15||i==17)viewStatus.SetValue(win,new State());
                if(i==16)viewStatus.SetValue(win,new State{Phase="scan",Name=c.Strategy,Done=7,Total=24,Message="Проверяю ALT8"});
                win.Navigate(i>=13?0:i>=9?i-3:i>=6?0:i);
                if(i==13)call("Commands",null);
                if(i==14)call("Compact",new object[]{true});
                if(i==15)call("AfterPause",new object[]{5});
                if(i==16)call("ClearPause",null);
                if(i==17){viewSettings.Motion=false;win.Navigate(0);}
                if(i==18){viewSettings.Motion=true;win.Navigate(7);call("InspectPoint",new object[]{12});}
                if(i==19){
                    ((System.Windows.Controls.Border)typeof(Aven.Main).GetField("toast",flags).GetValue(win)).Visibility=System.Windows.Visibility.Collapsed;
                    win.TestStrategyPicker();
                }
                if(i==20){
                    var cfg=(Options)typeof(Aven.Main).GetField("c",flags).GetValue(win);
                    cfg.Boot=2;
                    var logo=(Flame)typeof(Aven.Main).GetField("mascot",flags).GetValue(win);
                    logo.Green=logo.Happy=1;logo.InvalidateVisual();
                    viewStatus.SetValue(win,new State{Phase="on",Service=true,Automatic=true,Name=cfg.Strategy,Version=c.Core,AutoNote="Все 4 адреса доступны"});
                    win.Navigate(0);
                }
                if(i==21)win.Navigate(7);
                if(i==22||i==23)call("ProxyChanged",new object[]{true});
                if(i==24){
                    call("DismissProxy",null);call("ProxyChanged",new object[]{true});win.Navigate(3);
                    var banner=(System.Windows.Controls.Border)typeof(Aven.Main).GetField("proxyBanner",flags).GetValue(win);
                    var button=(System.Windows.Controls.Button)typeof(Aven.Main).GetField("proxyInfoButton",flags).GetValue(win);
                    Data.Check(banner.Visibility==System.Windows.Visibility.Collapsed&&button.IsEnabled,"dismiss keeps manual button");
                }
                if(i==25){
                    call("ProxyChanged",new object[]{false});call("ProxyChanged",new object[]{true});
                    var banner=(System.Windows.Controls.Border)typeof(Aven.Main).GetField("proxyBanner",flags).GetValue(win);
                    Data.Check(banner.Visibility==System.Windows.Visibility.Visible,"proxy banner rearmed");
                    var popup=(System.Windows.Controls.Border)typeof(Aven.Main).GetMethod("BuildProxyBanner",flags).Invoke(win,new object[]{true});
                    popup.Resources.MergedDictionaries.Add(win.Resources);
                    popup.VerticalAlignment=System.Windows.VerticalAlignment.Top;
                    popup.Margin=new System.Windows.Thickness(8);win.Content=popup;
                }
                if(i>=7&&i<9){
                    var mascot=(Flame)typeof(Aven.Main).GetField("mascot",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(win);
                    var ball=(Orbit)typeof(Aven.Main).GetField("orbit",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(win);
                    for(int j=0;j<90;j++){mascot.Step(.033,true,i==8,i==8?27*Math.Sin(j*.4):270,92);ball.Next(.033,mascot.Green,false);}
                    Data.Check(mascot.Green>.9&&mascot.Happy>.9&&((i==8&&mascot.Pet>.85)||(i==7&&mascot.GazeX>.8)),"animation");
                }
                var content=(System.Windows.FrameworkElement)win.Content;
                int width=i==25?403:i==14?358:(i==17||i==16||i==23?895:1110),height=i==25?244:i==14?112:(i==17||i==16||i==23?625:800);
                content.Measure(new System.Windows.Size(width,height));
                content.Arrange(new System.Windows.Rect(0,0,width,height));content.UpdateLayout();
                var img=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                var v=new System.Windows.Media.DrawingVisual();
                using(var dc=v.RenderOpen())dc.DrawRectangle(win.Background,null,new System.Windows.Rect(0,0,width,height));
                img.Render(v);img.Render(content);
                var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
                using(var f=File.Create("page"+i+".png"))png.Save(f);
                Console.WriteLine("page "+i);
            }
            var log=(System.Collections.Generic.List<Checkpoint>)typeof(Aven.Main).GetField("checks",flags).GetValue(win);
            call("SaveHistory",null);log.Clear();call("SaveHistory",null);call("FlushHistory",null);
            Data.Check(Data.Read(Checkpoint.Storage)=="[]","history clear serialized after previous save");
            log.Add(history[1]);call("SaveHistory",null);call("FlushHistory",null);
            Data.Check(Checkpoint.Read().Single().Time==history[1].Time,"write after clearing");
            Console.WriteLine("Background history write, clear, re-save OK");
            var pet=new Flame{Width=120,Height=130};
            for(int i=0;i<6;i++)foreach(var mood in new[]{"shock","love","star","party","think","sleep","cool","wink"}){
                pet.Hat=i;pet.Hue=i%4;pet.React(mood);pet.Step(.1,i>2,false,12,-10);
                var drawing=new System.Windows.Media.DrawingVisual();
                using(var dc=drawing.RenderOpen())pet.Paint(dc,122,135);
                new System.Windows.Media.Imaging.RenderTargetBitmap(122,135,96,96,System.Windows.Media.PixelFormats.Pbgra32).Render(drawing);
            }
            Console.WriteLine("48 combinations of accessories and live expressions OK");
            var bytes=StickerPack.Make(1,0,true).GetAwaiter().GetResult();
            using(var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read)){
                Data.Check(zip.Entries.Count==16,"sticker count");
                foreach(var entry in zip.Entries)using(var stream=entry.Open()){
                    var bmp=new System.Windows.Media.Imaging.PngBitmapDecoder(stream,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    Data.Check(bmp.Frames[0].PixelWidth==320&&bmp.Frames[0].PixelHeight==320,"sticker dimensions");
                }
            }
            File.WriteAllBytes("stickers.zip",bytes);
            Console.WriteLine("Stickers PNG + APNG 320x320 OK");
            new Aven.Main(true).TestShortcuts();
            new Aven.Main(true).TestExclusions();
            new Aven.Main(true).TestVpn();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
}

