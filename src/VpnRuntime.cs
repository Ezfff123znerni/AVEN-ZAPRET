using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Threading;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Aven {
// Only signed-off package versions are allowed, independent of subscription contents.
static class VpnAssets {
    // Interoperate with the single-instance window activation event used by v2rayN.
    // The lowercase MD5 of the process path is an IPC name, never an integrity check.
    internal static string WindowEvent(string path){
        using(var id=MD5.Create())return BitConverter.ToString(id.ComputeHash(Data.Utf.GetBytes(path))).Replace("-","").ToLowerInvariant();
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    public static bool ShowExisting(){
        var clients=Process.GetProcessesByName("v2rayN");
        try{
            int session;using(var current=Process.GetCurrentProcess())session=current.SessionId;
            foreach(var client in clients){
                if(client.HasExited||client.SessionId!=session)continue;
                try{
                    EventWaitHandle show;
                    if(EventWaitHandle.TryOpenExisting(WindowEvent(client.MainModule.FileName),
                        System.Security.AccessControl.EventWaitHandleRights.Modify,out show)){
                        using(show)if(show.Set())return true;
                    }
                }catch{}
                var hwnd=client.MainWindowHandle;
                if(hwnd!=IntPtr.Zero){
                    if(IsIconic(hwnd))ShowWindowAsync(hwnd,9);
                    if(SetForegroundWindow(hwnd))return true;
                }
                throw new Exception("v2rayN уже работает. Откройте его по значку в трее.");
            }
            return false;
        }finally{foreach(var p in clients)p.Dispose();}
    }
    const string CoreName="sing-box-1.14.12-windows-amd64", FullName="v2rayN-windows-64";
    const string CoreUrl="https://github.com/SagerNet/sing-box/releases/download/v1.14.12/"+CoreName+".zip";
    const string FullUrl="https://github.com/2dust/v2rayN/releases/download/7.25.6/"+FullName+".zip";
    const string CoreArchive="9ac21f14aa2b5e7c9f93109959403fcdbce16932af774e134c34f0ee0da89a47";
    const string FullArchive="9b94718c2a214a246b04dec84b9a27f1f0ced8489c2dd25eb80a0fbb806bd13f";
    const string CoreExe="a6537f3611a5b3859569d4669cc25668d6989d90b2345782e8b94754a7fd168c";
    const string FullExe="49bd4774269b7e0b23229b54baab21db85c13b08740ec9beedec37e1357b5749";
    static string Folder(bool full){return Path.Combine(Data.User,full?"v2rayN-7.25.6":"sing-box-1.14.12");}
    static string Exe(bool full){return full?"v2rayN.exe":"sing-box.exe";}
    public static bool Installed(bool full){return File.Exists(Path.Combine(Folder(full),Exe(full)));}
    internal static void CheckHash(string file,string expected){
        using(var input=File.OpenRead(file))using(var sha=SHA256.Create()){
            var hash=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
            Data.Check(hash==expected,"Контрольная сумма компонента VPN не совпала. Запуск отменён.");
        }
    }
    static void Download(bool full,string file,Action<int> progress,CancellationToken cancel){
        DownloadArchive(full?FullUrl:CoreUrl,full?168730000:31405525,file,progress,cancel);
    }
    internal static void DownloadArchive(string url,long length,string file,Action<int> progress,CancellationToken cancel){
        Uri u=new Uri(url);
        for(int i=0;i<5;i++){
            cancel.ThrowIfCancellationRequested();
            Data.Check(u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo==""&&
                (u.Host=="github.com"||u.Host=="release-assets.githubusercontent.com"||u.Host=="objects.githubusercontent.com"),
                "Неожиданный адрес загрузки VPN.");
            var req=(HttpWebRequest)WebRequest.Create(u);
            req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
            req.UserAgent="AVEN-ZAPRET/"+AppRelease.Display(AppRelease.Installed);
            using(cancel.Register(req.Abort))
            using(var res=(HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode>=300&&(int)res.StatusCode<400){u=new Uri(u,res.Headers["Location"]);continue;}
                Data.Check(res.StatusCode==HttpStatusCode.OK,"Компонент VPN недоступен.");
                using(var src=res.GetResponseStream())using(var dst=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] buf=new byte[65536];int n,prev=-1;
                    while((n=src.Read(buf,0,buf.Length))>0){
                        cancel.ThrowIfCancellationRequested();
                        if(dst.Position+n>length)throw new IOException();
                        dst.Write(buf,0,n);int percent=(int)(dst.Position*100/length);
                        if(prev!=percent){prev=percent;progress(percent);}
                    }
                    Data.Check(dst.Length==length,"Не удалось скачать весь архив VPN.");
                }
                return;
            }
        }
        throw new IOException();
    }
    internal static void Install(bool full,string archive,CancellationToken cancel){
        CheckHash(archive,full?FullArchive:CoreArchive);
        var path=Folder(full);string temp=path+"-"+Guid.NewGuid().ToString("N");
        string prefix=(full?FullName:CoreName)+"/";
        Directory.CreateDirectory(temp);
        try{
            using(var input=new ZipArchive(File.OpenRead(archive),ZipArchiveMode.Read)){
                foreach(var e in input.Entries){
                    cancel.ThrowIfCancellationRequested();
                    if(e.Name=="")continue;
                    Data.Check(e.FullName.StartsWith(prefix,StringComparison.Ordinal),"Неверный архив VPN.");
                    var file=Path.GetFullPath(Path.Combine(temp,e.FullName.Substring(prefix.Length)));
                    Data.Check(file.StartsWith(temp+"\\",StringComparison.OrdinalIgnoreCase),"Неверный путь в архиве VPN.");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using(var s=e.Open())using(var dest=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))s.CopyTo(dest);
                }
            }
            CheckHash(Path.Combine(temp,Exe(full)),full?FullExe:CoreExe);
            cancel.ThrowIfCancellationRequested();
            string previous=null;
            if(!full&&Directory.Exists(path)){
                var location=Path.GetFullPath(path);
                Data.Check(String.Equals(Path.GetDirectoryName(location),Path.GetFullPath(Data.User).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)&&
                    (File.GetAttributes(location)&FileAttributes.ReparsePoint)==0,"Проверьте папку ядра VPN.");
                previous=location+"-incomplete-"+Guid.NewGuid().ToString("N");Directory.Move(location,previous);
            }
            try{Directory.Move(temp,path);}
            catch{if(previous!=null&&!Directory.Exists(path))Directory.Move(previous,path);throw;}
        }finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
    }
    static readonly SemaphoreSlim preparing=new SemaphoreSlim(1,1);
    public static string Prepare(bool full,Action<int> progress,CancellationToken cancel){
        preparing.Wait(cancel);
        try{return PrepareLocked(full,progress,cancel);}finally{preparing.Release();}
    }
    static string PrepareLocked(bool full,Action<int> progress,CancellationToken cancel){
        var file=Path.Combine(Folder(full),Exe(full));
        if(!File.Exists(file)||!full&&!File.Exists(Path.Combine(Folder(false),"libcronet.dll"))){
            var zip=Path.Combine(Data.User,"vpn-"+Guid.NewGuid().ToString("N")+".zip");
            try{Download(full,zip,progress,cancel);Install(full,zip,cancel);}
            finally{if(File.Exists(zip))File.Delete(zip);}
        }
        cancel.ThrowIfCancellationRequested();
        CheckHash(file,full?FullExe:CoreExe);
        if(!full)CheckHash(Path.Combine(Folder(false),"libcronet.dll"),"605af9efeb8daeab3926f6c3f34e0f075edf31645e2952be2e2a5dca13a97fc2");
        return file;
    }
}

// KILL_ON_JOB_CLOSE tears down only the private VPN worker if the GUI exits unexpectedly.
sealed class VpnSession:IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Limits {
        public long ProcessTime,JobTime;
        public uint Flags;
        public UIntPtr MinSet,MaxSet;
        public uint Active;
        public UIntPtr Affinity;
        public uint Priority,Scheduling;
        public ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
        public UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;
    }
    [DllImport("kernel32.dll")] static extern IntPtr CreateJobObject(IntPtr attributes,string name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job,int type,ref Limits info,int length);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr proc);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    IntPtr job;
    Process proc;
    volatile bool ready,bindError;
    sealed class PortBusy:Exception{}
    public int ProxyPort{get;private set;}
    public static VpnSession StartProxy(string exe,VpnBook book,VpnNode node,CancellationToken cancel){
        Data.Check(!book.Tunnel,"Для запуска прокси выберите режим «Прокси».");
        for(int attempt=0;attempt<5;attempt++){
            cancel.ThrowIfCancellationRequested();
            int port=book.Port;
            if(attempt>0){
                try{port=VpnProbe.FreePort();}
                catch(SocketException){continue;}
            }
            // Only a successful bind by the core commits the choice. Never change the saved preference.
            string config=VpnNode.Config(book,node,null,port);
            try{
                var session=Start(exe,config,cancel);
                session.ProxyPort=port;
                return session;
            }catch(PortBusy){continue;}
        }
        cancel.ThrowIfCancellationRequested();
        throw new Exception("Не удалось открыть свободный локальный порт для прокси. Проверьте сетевые ограничения Windows.");
    }
    VpnSession companion;
    public bool Active {get{return proc!=null&&!proc.HasExited&&(companion==null||companion.Active);}}
    public static VpnSession Linked(VpnSession side,Func<VpnSession> launch){
        try{
            var main=launch();main.companion=side;return main;
        }catch{if(side!=null)side.Dispose();throw;}
    }
    public static VpnSession Start(string exe,string config,CancellationToken cancel,bool check=false,bool xray=false){
        var s=new VpnSession();
        try{s.Run(exe,config,cancel,check,xray);return s;}
        catch{s.Dispose();throw;}
    }
    void Run(string file,string config,CancellationToken cancel,bool check,bool xray){
        cancel.ThrowIfCancellationRequested();
        job=CreateJobObject(IntPtr.Zero,null);
        var limits=new Limits{Flags=0x2000};
        Data.Check(job!=IntPtr.Zero&&SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(typeof(Limits))),"Не удалось создать сеанс VPN.");
        string args=xray?"run "+(check?"-test ":"")+"-format json -c stdin:":(check?"check":"run")+" --disable-color -c stdin";
        var start=new ProcessStartInfo(file,args){
            WorkingDirectory=Path.GetDirectoryName(file),UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true
        };
        proc=Process.Start(start);
        Data.Check(AssignProcessToJobObject(job,proc.Handle),"Не удалось привязать сеанс VPN к AVEN.");
        // Never mirror raw logs to UI or disk. They can contain credentials and destination addresses.
        DataReceivedEventHandler line=(o,e)=>{
            if(e.Data==null)return;
            if(xray?e.Data.Contains("Xray ")&&e.Data.Contains(" started"):e.Data.Contains("sing-box started"))ready=true;
            if(e.Data.IndexOf("bind:",StringComparison.OrdinalIgnoreCase)>=0||e.Data.Contains("address already in use"))bindError=true;
        };
        proc.ErrorDataReceived+=line;proc.OutputDataReceived+=line;proc.BeginErrorReadLine();proc.BeginOutputReadLine();
        var bytes=Data.Utf.GetBytes(config);
        try{using(var input=proc.StandardInput.BaseStream)input.Write(bytes,0,bytes.Length);}
        finally{Array.Clear(bytes,0,bytes.Length);}
        var sw=Stopwatch.StartNew();
        while(sw.ElapsedMilliseconds<18000){
            cancel.ThrowIfCancellationRequested();
            if(proc.WaitForExit(60)){
                proc.WaitForExit();
                if(check&&proc.ExitCode==0)return;
                if(!check&&bindError)throw new PortBusy();
                throw new Exception(check?"Ядро не поддерживает параметры этого ключа. Проверьте формат сервера.":"Не удалось запустить VPN. Проверьте настройки и другие VPN.");
            }
            if(!check&&ready)return;
        }
        throw new Exception("Ядро VPN не ответило вовремя.");
    }
    public void Dispose(){
        try{CloseSession();}finally{if(companion!=null){companion.Dispose();companion=null;}}
    }
    void CloseSession(){
        if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
        if(proc==null)return;
        try{if(!proc.WaitForExit(600)){proc.Kill();proc.WaitForExit(1000);}}catch(InvalidOperationException){}
        finally{proc.Dispose();proc=null;}
    }
}
}
