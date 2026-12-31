using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Aven {
// Store only timing data and opaque IDs in a separate per-user vault.
// A broken cache must never prevent loading a subscription or starting VPN.
sealed class PingHistory {
    internal const string Storage="vpn-ping";
    public string Settings;
    public Dictionary<string,long[]> Rows=new Dictionary<string,long[]>();
    internal static string Fingerprint(VpnBook book){
        return Data.Hash(Data.Utf.GetBytes(string.Join("|",book.PingMethod,book.PingFirst,book.XhttpMode,book.TestUrl)));
    }
    internal static void Write(string settings,KeyValuePair<string,VpnDelay>[] snapshot){
        var history=new PingHistory{Settings=settings};
        foreach(var item in snapshot){
            var value=item.Value;
            history.Rows[VpnFlags.Key(item.Key)]=new long[]{value.Ms,value.FirstMs,value.When.Ticks};
        }
        VpnVault.Put(Storage,history);
    }
    internal static void Restore(VpnBook book,Dictionary<string,VpnDelay> values){
        try{
            var history=VpnVault.Read<PingHistory>(Storage);
            if(history==null||history.Settings!=Fingerprint(book)||history.Rows==null||history.Rows.Count>2000)return;
            long now=DateTime.UtcNow.Ticks;
            foreach(string key in book.Groups.SelectMany(g=>g.Links).Distinct()){
                long[] row;
                if(!history.Rows.TryGetValue(VpnFlags.Key(key),out row)||row==null||row.Length!=3||
                    row[0]<-1||row[0]>int.MaxValue||row[1]<-1||row[1]>int.MaxValue||
                    row[0]>=0&&row[1]<=0||row[2]<=0||row[2]>now)continue;
                values[key]=new VpnDelay((int)row[0],(int)row[1],new DateTime(row[2],DateTimeKind.Utc));
            }
        }catch(Exception){/* Optional cache. A new measurement will replace it. */}
    }
}
partial class Main {
    Task pingWrite=Task.FromResult(0);
    DateTime nextPingSave;
    void StartPingRows(string[] keys){
        pendingPing.UnionWith(keys);
        nextPingSave=DateTime.UtcNow.AddSeconds(5);
        // Keep measured rows untouched, including their ordering and signal bars.
        foreach(string key in keys)if(!pingValues.ContainsKey(key))UpdateCell(key);
    }
    void ClearPingHistory(){
        pingValues.Clear();nextPing=DateTime.MinValue;
        SavePingHistory();ShowVpnHealth();
    }
    void SavePingHistory(){
        if(sim)return;
        var settings=PingHistory.Fingerprint(vpn);
        var snapshot=pingValues.ToArray();
        nextPingSave=DateTime.UtcNow.AddSeconds(5);
        // Queue snapshots in order so that a late write cannot undo a removal.
        pingWrite=pingWrite.ContinueWith(_=>{
            try{PingHistory.Write(settings,snapshot);}catch(Exception){/* Retry on the next batch. */}
        },TaskScheduler.Default);
    }
    void FlushPingHistory(){
        if(!pingWrite.IsCompleted)pingWrite.Wait(1500);
    }
}
}
