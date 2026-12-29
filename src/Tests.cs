using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
namespace Aven {
partial class Main {
    static IEnumerable<T> TestControls<T>(DependencyObject root) where T:DependencyObject{
        if(root is T)yield return (T)root;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var item in TestControls<T>(VisualTreeHelper.GetChild(root,i)))yield return item;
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
    static void AutomaticTests(Package pkg){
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
                    var picker=(System.Windows.Controls.ComboBox)typeof(Aven.Main).GetField("strategy",flags).GetValue(win);
                    Data.Check((string)picker.Items[0]=="Автоматический"&&picker.Items.Count==p.Strategies.Length+1,"selector");
                    picker.SelectedIndex=0;
                    Data.Check(Data.Parse<Options>(Data.Read(Data.Config)).Automatic,"auto selection saved");
                    picker.SelectedIndex=p.Strategies.Length;
                    var manual=Data.Parse<Options>(Data.Read(Data.Config));
                    Data.Check(!manual.Automatic&&manual.Strategy==p.Strategies.Last(),"last manual selection");
                    picker.SelectedIndex=0;win.Navigate(0);
                }
                if(i==20){
                    var cfg=(Options)typeof(Aven.Main).GetField("c",flags).GetValue(win);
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
            new Aven.Main(true).TestExclusions();
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
}

