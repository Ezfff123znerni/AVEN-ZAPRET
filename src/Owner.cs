using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Linq;
namespace Aven {
sealed class OwnerLookup:IDisposable {
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table,ref int size,bool order,int family,int type,uint reserved);
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(IntPtr table,ref int size,bool order,int family,int type,uint reserved);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    HashSet<string> excluded;
    public volatile int Skipped,Unknown;
    FileStream ask,ans;
    volatile bool done;
    AutoResetEvent signal=new AutoResetEvent(false);
    FileSystemWatcher watch;
    string askPath;
    Thread thread;
    public OwnerLookup(IEnumerable<string> paths){excluded=new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);}
    public static string Image(int pid){
        var h=OpenProcess(0x1000,false,pid);
        if(h==IntPtr.Zero)return null;
        try{int length=2048;var b=new StringBuilder(length);return QueryFullProcessImageName(h,0,b,ref length)?b.ToString():null;}finally{CloseHandle(h);}
    }
    static bool Collect(bool tcp,bool six,int port,HashSet<int> owners) {
        int n=32768,af=six?23:2;
        for(int step=0;step<4;step++) {
            IntPtr mem=Marshal.AllocHGlobal(n);
            try {
                uint result=tcp?GetExtendedTcpTable(mem,ref n,false,af,5,0):GetExtendedUdpTable(mem,ref n,false,af,1,0);
                if(result==122)continue;
                if(result==232)return true;
                if(result!=0)return false;
                int stride=tcp?(six?56:24):(six?28:12);
                int local=six?20:(tcp?8:4);
                int count=Marshal.ReadInt32(mem);
                for(int i=0;i<count;i++){
                    int start=4+i*stride;
                    int p=Marshal.ReadByte(mem,start+local)*256+Marshal.ReadByte(mem,start+local+1);
                    if(p==port){int pid=Marshal.ReadInt32(mem,start+stride-4);if(pid>0)owners.Add(pid);}
                }
                return true;
            }finally{Marshal.FreeHGlobal(mem);}
        }return false;
    }
    public char Decide(bool tcp,int port){
        var owners=new HashSet<int>();
        if(!Collect(tcp,false,port,owners)||!Collect(tcp,true,port,owners)||owners.Count==0)return '?';
        bool unknown=false;
        foreach(var pid in owners) {
            var image=Image(pid);
            if(image==null){unknown=true;continue;}
            if(excluded.Contains(image))return 'X';
        }
        return unknown||owners.Count!=1?'?':'A';
    }
    public void Start(string bin) {
        string ipc=Path.Combine(bin,"ipc");
        Directory.CreateDirectory(ipc);
        askPath=Path.Combine(ipc,"aven.ask");
        if(File.Exists(askPath))File.Delete(askPath);
        ans=Open(Path.Combine(bin,"aven.ans"),15);
        watch=new FileSystemWatcher(ipc,"aven.ask"){NotifyFilter=NotifyFilters.LastWrite};
        watch.Changed+=delegate{if(!done)signal.Set();};watch.EnableRaisingEvents=true;
        thread=new Thread(Listen){IsBackground=true,Name="AVEN · владельцы соединений"};thread.Start();
    }
    FileStream Open(string path,int n){
        var f=new FileStream(path,FileMode.Create,FileAccess.ReadWrite,FileShare.ReadWrite|FileShare.Delete,1);
        f.Write(new byte[n],0,n);f.Flush();return f;
    }
    void Listen(){
        var buf=new byte[15];string last="";
        while(!done)try{
            if(ask==null){
                if(!File.Exists(askPath)){signal.WaitOne(12);continue;}
                ask=new FileStream(askPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,1);
            }
            ask.Position=0;
            if(ask.Read(buf,0,14)==14&&(buf[0]=='T'||buf[0]=='U')){
                string token=Encoding.ASCII.GetString(buf,0,14);int port;
                if(last!=token&&int.TryParse(token.Substring(1,5),out port)){
                    char result=Decide(buf[0]=='T',port);
                    if(result=='X')Skipped++;if(result=='?')Unknown++;
                    buf[14]=(byte)result;ans.Position=0;ans.Write(buf,0,15);ans.Flush();last=token;continue;
                }
            }
            signal.WaitOne(12);
        }catch{Thread.Sleep(10);}
    }
    public void Dispose(){
        done=true;signal.Set();if(watch!=null)watch.Dispose();if(thread!=null)thread.Join();
        if(ask!=null)ask.Dispose();if(ans!=null)ans.Dispose();
    }
}
}

