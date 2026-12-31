using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Aven {
interface IManualProxy {
    bool? Enabled();
    bool Managed();
    int Flags();
    void ApplyFlags(int value);
}

static class ProxyAction {
    const int Direct=1,Manual=2;
    public static int WithoutManual(int flags){
        int next=flags&~Manual;
        return next==0?Direct:next;
    }
    public static bool Disable(IManualProxy proxy){
        var enabled=proxy.Enabled();
        if(enabled==false)return false;
        Data.Check(enabled.HasValue,"Не удалось проверить настройки прокси Windows.");
        Data.Check(!proxy.Managed(),"Прокси управляется политикой Windows. AVEN не менял параметры.");
        int flags=proxy.Flags();
        enabled=proxy.Enabled();
        if(enabled==false)return false;
        Data.Check(enabled.HasValue,"Не удалось проверить настройки прокси Windows.");
        proxy.ApplyFlags(WithoutManual(flags));
        return true;
    }
    public static void Verify(IManualProxy proxy){
        Data.Check(proxy.Enabled()==false&&(proxy.Flags()&Manual)==0,
            "Прокси остался включён или включился снова. Проверьте, не управляет ли им другая программа.");
    }
}

// The watcher treats the endpoint managed by this AVEN session separately.
sealed class WindowsProxy:IManualProxy {
    internal static volatile string VpnEndpoint;
    public const string Settings=@"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    const string MachinePolicy=@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\CurrentVersion\Internet Settings";
    const string Locked=@"\Software\Policies\Microsoft\Internet Explorer\Control Panel";
    const int PerConnection=75,FlagsOption=1,UiFlagsOption=10,Refresh=37,ProxyChanged=95;
    static bool MachineWide(){return Convert.ToInt32(Registry.GetValue(MachinePolicy,"ProxySettingsPerUser",1)??1)==0;}
    public bool Managed(){
        return MachineWide()||Convert.ToInt32(Registry.GetValue("HKEY_CURRENT_USER"+Locked,"Proxy",0))!=0||
               Convert.ToInt32(Registry.GetValue("HKEY_LOCAL_MACHINE"+Locked,"Proxy",0))!=0;
    }
    internal static RegistryKey OpenKey(){return (MachineWide()?Registry.LocalMachine:Registry.CurrentUser).OpenSubKey(Settings,false);}
    internal static bool? ReadSwitch(RegistryKey key){
        if(key==null)return null;
        object raw=key.GetValue("ProxyEnable",0);
        var ours=VpnEndpoint;
        if(ours!=null&&String.Equals(key.GetValue("ProxyServer","") as string,ours,StringComparison.OrdinalIgnoreCase))return false;
        return raw is int?(bool?)((int)raw!=0):null;
    }
    internal static string Endpoint(){
        using(var key=OpenKey()){
            if(key==null)throw new InvalidOperationException();
            return (string)key.GetValue("ProxyServer","",RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
    }
    public bool? Enabled(){
        try{using(var key=OpenKey())return ReadSwitch(key);}catch{return null;}
    }
    // WinINet only in the interactive desktop process. NULL connection is the LAN/default profile.
    [StructLayout(LayoutKind.Sequential)] struct Option {
        public int Id;
        public long Value; // Four-byte DWORD inside the aligned, eight-byte WinINet union on x64.
    }
    [StructLayout(LayoutKind.Sequential)] struct OptionsList {
        public int Size;
        public IntPtr Connection;
        public int Count,Error;
        public IntPtr Items;
    }
    [DllImport("wininet.dll",EntryPoint="InternetQueryOptionW",SetLastError=true)]
    static extern bool Query(IntPtr handle,int option,ref OptionsList data,ref int length);
    [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true)]
    static extern bool Set(IntPtr handle,int option,ref OptionsList data,int length);
    [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true)]
    static extern bool Changed(IntPtr handle,int option,IntPtr data,int length);
    static int Access(int id,int? set){
        int size=Marshal.SizeOf(typeof(OptionsList));
        var list=new OptionsList{Size=size,Count=1,Items=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Option)))};
        try{
            Marshal.StructureToPtr(new Option{Id=id,Value=set.GetValueOrDefault()},list.Items,false);
            bool ok=set.HasValue?Set(IntPtr.Zero,PerConnection,ref list,size):Query(IntPtr.Zero,PerConnection,ref list,ref size);
            if(!ok)throw new Win32Exception(Marshal.GetLastWin32Error());
            return (int)((Option)Marshal.PtrToStructure(list.Items,typeof(Option))).Value;
        }finally{Marshal.FreeHGlobal(list.Items);}
    }
    public int Flags(){
        try{return Access(UiFlagsOption,null);}catch(Win32Exception){return Access(FlagsOption,null);}
    }
    public void ApplyFlags(int value){
        Access(FlagsOption,value);
        Changed(IntPtr.Zero,ProxyChanged,IntPtr.Zero,0);
        Changed(IntPtr.Zero,Refresh,IntPtr.Zero,0);
    }
    internal static void ApplyEndpoint(string address,int flags){
        int size=Marshal.SizeOf(typeof(OptionsList)),stride=Marshal.SizeOf(typeof(Option));
        var list=new OptionsList{Size=size,Count=2,Items=Marshal.AllocHGlobal(2*stride)};
        var text=IntPtr.Zero;
        try{
            text=Marshal.StringToHGlobalUni(address);
            Marshal.StructureToPtr(new Option{Id=2,Value=text.ToInt64()},list.Items,false);
            Marshal.StructureToPtr(new Option{Id=FlagsOption,Value=flags},IntPtr.Add(list.Items,stride),false);
            if(!Set(IntPtr.Zero,PerConnection,ref list,size))throw new Win32Exception(Marshal.GetLastWin32Error());
            Changed(IntPtr.Zero,ProxyChanged,IntPtr.Zero,0);
            Changed(IntPtr.Zero,Refresh,IntPtr.Zero,0);
        }finally{Marshal.FreeHGlobal(text);Marshal.FreeHGlobal(list.Items);}
    }
}

// Wait for registry changes even in the tray, with no recurring work in the render loop.
sealed class ProxyWatcher:IDisposable {
    [DllImport("advapi32.dll")]
    static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key,bool subtree,int filter,SafeWaitHandle signal,bool async);
    readonly Func<RegistryKey> open;
    readonly Action<bool?> changed;
    readonly ManualResetEvent stop=new ManualResetEvent(false);
    readonly Thread worker;
    public ProxyWatcher(Func<RegistryKey> open,Action<bool?> changed){
        this.open=open;this.changed=changed;
        worker=new Thread(Watch){IsBackground=true,Name="AVEN · прокси Windows"};
        worker.Start();
    }
    void Watch(){
        const int LastSet=4;
        bool? last=null;
        using(var signal=new AutoResetEvent(false)){
            var events=new WaitHandle[]{stop,signal};
            while(!stop.WaitOne(0)){
                try{
                    using(var key=open()){
                        if(key==null)throw new InvalidOperationException();
                        while(!stop.WaitOne(0)){
                            bool armed=RegNotifyChangeKeyValue(key.Handle,false,LastSet,signal.SafeWaitHandle,true)==0;
                            var value=WindowsProxy.ReadSwitch(key);
                            if(value!=last){last=value;changed(value);}
                            if(!armed)break;
                            if(WaitHandle.WaitAny(events)==0)return;
                        }
                    }
                }catch(Exception){
                    if(last.HasValue){last=null;changed(null);}
                }
                if(stop.WaitOne(4000))break;
            }
        }
    }
    public void Dispose(){
        stop.Set();
        if(worker.Join(750))stop.Dispose();
    }
}
}

