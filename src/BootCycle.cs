using System;
using System.Diagnostics.Eventing.Reader;
using System.Threading;

namespace Aven {
// Kernel-Boot 27 distinguishes Windows Fast Startup from an ordinary resume.
// Query only after a power/session signal or a gap in the worker's heartbeat.
sealed class BootCycle {
    readonly Func<DateTime> read;
    DateTime last,handled,retry=DateTime.MaxValue;
    int signaled;
    public BootCycle(DateTime started,Func<DateTime> source){last=handled=started;read=source;}
    public void Signal(){Interlocked.Exchange(ref signaled,1);}
    public static DateTime LastFastStart(){
        try{
            var query=new EventLogQuery("System",PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]"){ReverseDirection=true};
            using(var log=new EventLogReader(query))
            using(var entry=log.ReadEvent()){
                if(entry!=null&&entry.TimeCreated.HasValue&&entry.Properties.Count>0&&
                   Convert.ToInt32(entry.Properties[0].Value)==1)return entry.TimeCreated.Value.ToUniversalTime();
            }
        }catch(EventLogException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}
        catch(FormatException){}catch(InvalidCastException){}catch(OverflowException){}
        return DateTime.MinValue;
    }
    public bool Poll(DateTime now){
        bool wake=Interlocked.Exchange(ref signaled,0)!=0||now-last>TimeSpan.FromSeconds(6);
        last=now;
        if(!wake&&now<retry)return false;
        // The Event Log service may still be starting at the first power notification.
        retry=wake?now.AddSeconds(12):DateTime.MaxValue;
        var boot=read();
        if(boot<=handled||boot>now)return false;
        handled=boot;retry=DateTime.MaxValue;
        return true;
    }
    public static string Mode(int boot){return boot==2?"scan":"start";}
    public static string UpgradeMode(int boot,long connectedAt,DateTime fastStart){
        return connectedAt>0&&connectedAt<fastStart.Ticks?Mode(boot):"start";
    }
}
}
