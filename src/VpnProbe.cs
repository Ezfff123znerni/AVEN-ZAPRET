using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Aven {
// A probe has no direct route. Each local port is pinned to exactly one outbound.
sealed class VpnProbe {
    public readonly int Port;
    public readonly string Password;
    public VpnProbe(int port=0){
        if(port!=0){Port=port;return;}
        Port=FreePort();
        Password=Guid.NewGuid().ToString("N");
    }
    internal static int FreePort(){
        var listener=new TcpListener(IPAddress.Loopback,0);
        try{listener.Start();return ((IPEndPoint)listener.LocalEndpoint).Port;}
        finally{listener.Stop();}
    }
    public object Inbound(string tag){
        return new{type="mixed",tag=tag,listen="127.0.0.1",listen_port=Port,
            users=new[]{new{username="aven",password=Password}}};
    }
    public static object Rule(string tag,string outbound){
        return new{inbound=new[]{tag},action="route",outbound=outbound};
    }
    public IWebProxy Proxy(){
        var proxy=new WebProxy("http://127.0.0.1:"+Port,false);
        if(Password!=null)proxy.Credentials=new NetworkCredential("aven",Password);
        return proxy;
    }
    static string Config(VpnNode[] nodes,VpnProbe[] probes){
        var inputs=new List<object>();var outputs=new List<object>();var rules=new List<object>();
        for(int i=0;i<nodes.Length;i++){
            var outbound=nodes[i].Outbound;
            string tag="sample-"+i;outbound["tag"]=tag;
            inputs.Add(probes[i].Inbound("in-"+i));outputs.Add(outbound);
            rules.Add(Rule("in-"+i,tag));
        }
        rules.Add(new{action="reject"});
        return Data.Json(new{log=new{level="info"},inbounds=inputs,outbounds=outputs,
            dns=new{servers=new[]{new{type="local",tag="system"}}},route=new{default_domain_resolver="system",rules=rules}});
    }
    // A malformed profile must not invalidate the other profiles in the batch.
    public static void Batch(string[] keys,string core,int method,string url,CancellationToken cancel,Action<string,VpnDelay> publish,string xray=null,int protocol=0,bool firstOnly=false){
        cancel.ThrowIfCancellationRequested();
        var probes=keys.Select(k=>new VpnProbe()).ToArray();
        VpnSession worker;
        try{
            var nodes=keys.Select(VpnNode.Parse).ToArray();
            var side=XrayCore.Configure(nodes,protocol);
            var config=Config(nodes,probes);
            worker=VpnSession.Linked(XrayCore.Launch(xray,side,cancel),()=>VpnSession.Start(core,config,cancel));
        }
        catch{
            cancel.ThrowIfCancellationRequested();
            if(keys.Length==1){publish(keys[0],new VpnDelay(-1,"Не удалось запустить профиль"));return;}
            int middle=keys.Length/2;
            Batch(keys.Take(middle).ToArray(),core,method,url,cancel,publish,xray,protocol,firstOnly);
            Batch(keys.Skip(middle).ToArray(),core,method,url,cancel,publish,xray,protocol,firstOnly);
            return;
        }
        using(worker){
            Parallel.For(0,keys.Length,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=cancel},i=>{
                var result=VpnDelay.Measure(keys[i],method,url,probes[i],cancel,firstOnly);
                cancel.ThrowIfCancellationRequested();
                publish(keys[i],result);
            });
        }
    }
}
}
