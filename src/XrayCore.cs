using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Aven {
// Xray is only used for transports unavailable in the pinned sing-box build.
// Only a typed subset of provider fields enters the locally constructed configuration.
static class XrayCore {
    const string Version="26.12.22";
    const string Archive="911102b2e68f91e38c44a54081657c25c586a1f4119a809b68e24c2e382a369d";
    const string Binary="ae822a90c80378365c4656b6606b3f226d36aa7cd4c1255c37fb8f031fcab3eb";
    const string Url="https://github.com/XTLS/Xray-core/releases/download/v"+Version+"/Xray-windows-64.zip";
    static readonly SemaphoreSlim preparing=new SemaphoreSlim(1,1);
    public static string PathName{get{return Path.Combine(Data.User,"xray-"+Version,"xray.exe");}}
    public static string Prepare(Action<int> progress,CancellationToken cancel){
        preparing.Wait(cancel);
        try{
            var dest=PathName;
            if(!File.Exists(dest)){
                string folder=Path.GetDirectoryName(dest);Directory.CreateDirectory(folder);
                string temp=Path.Combine(folder,Guid.NewGuid().ToString("N"));
                try{
                    VpnAssets.DownloadArchive(Url,17059899,temp+".zip",progress,cancel);
                    VpnAssets.CheckHash(temp+".zip",Archive);
                    using(var z=new ZipArchive(File.OpenRead(temp+".zip"),ZipArchiveMode.Read)){
                        foreach(var item in new[]{"xray.exe","LICENSE"}){
                            using(var input=z.GetEntry(item).Open())
                            using(var output=File.Open(temp+item,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
                        }
                    }
                    VpnAssets.CheckHash(temp+"xray.exe",Binary);cancel.ThrowIfCancellationRequested();
                    if(!File.Exists(Path.Combine(folder,"LICENSE")))File.Move(temp+"LICENSE",Path.Combine(folder,"LICENSE"));
                    File.Move(temp+"xray.exe",dest);
                }finally{
                    foreach(var suffix in new[]{".zip","xray.exe","LICENSE"})if(File.Exists(temp+suffix))File.Delete(temp+suffix);
                }
            }
            cancel.ThrowIfCancellationRequested();
            VpnAssets.CheckHash(dest,Binary);return dest;
        }finally{preparing.Release();}
    }
    static string Value(Dictionary<string,string> q,string key,string def=""){
        string value;
        if(!q.TryGetValue(key,out value)||string.IsNullOrEmpty(value))return def;
        if(value.Any(char.IsControl))throw new FormatException();
        return value;
    }
    static Map Fields(Map src,string[] allowed){
        var result=new Map();
        foreach(var key in allowed){
            object v;
            if(src.TryGetValue(key,out v)&&(v is bool||v is int||v is long||
               v is string&&((string)v).Length<2048&&!((string)v).Any(char.IsControl)))result[key]=v;
        }
        return result;
    }
    public static Map Options(Map src){
        if(src==null)return new Map();
        var result=Fields(src,new[]{"noGRPCHeader","noSSEHeader","xPaddingBytes","scMaxEachPostBytes",
            "scMinPostsIntervalMs","scMaxBufferedPosts","scStreamUpServerSecs","xPaddingObfsMode","xPaddingKey",
            "xPaddingHeader","xPaddingPlacement","xPaddingMethod","uplinkHTTPMethod","sessionPlacement","sessionKey",
            "seqPlacement","seqKey","uplinkDataPlacement","uplinkDataKey","uplinkChunkSize"});
        object mux;
        if(src.TryGetValue("xmux",out mux)&&mux is Map)
            result["xmux"]=Fields((Map)mux,new[]{"maxConcurrency","maxConnections","cMaxReuseTimes","hMaxRequestTimes","hMaxReusableSecs","hKeepAlivePeriod"});
        return result;
    }
    public static Map Outbound(string host,int port,string id,string security,Dictionary<string,string> q){
        string extra=Value(q,"extra"),mode=Value(q,"mode","auto");
        if(!new[]{"auto","stream-one","stream-up","packet-up"}.Contains(mode))throw new FormatException();
        if(Value(q,"flow")!="")throw new FormatException();
        var transport=extra==""?new Map():Options(Data.Parse<Map>(extra));
        transport["path"]=Value(q,"path","/");transport["mode"]=mode;
        if(Value(q,"host")!="")transport["host"]=Value(q,"host");
        var stream=new Map{{"network","xhttp"},{"security",security},{"xhttpSettings",transport}};
        if(security!="none"){
            var tls=new Map{{"serverName",Value(q,"sni",Value(q,"serverName",host))}};
            string fp=Value(q,"fp",security=="reality"?"chrome":"");
            if(fp!="")tls["fingerprint"]=fp;
            if(security=="reality"){
                tls["password"]=Value(q,"pbk");tls["shortId"]=Value(q,"sid");
                if(Value(q,"spx")!="")tls["spiderX"]=Value(q,"spx");
            }else if(Value(q,"alpn")!="")tls["alpn"]=Value(q,"alpn").Split(',');
            stream[security+"Settings"]=tls;
        }
        return new Map{{"protocol","vless"},{"settings",new{address=host,port=port,id=id,encryption="none"}},{"streamSettings",stream}};
    }
    // One authenticated SOCKS listener per profile, pinned to its own outbound.
    public static string Configure(IEnumerable<VpnNode> nodes,int protocol){
        var inbound=new List<object>();var outbound=new List<object>();var rules=new List<object>();
        foreach(var node in nodes.Where(n=>n.Xray!=null)){
            var local=new VpnProbe();string tag="bridge-"+inbound.Count;
            var stream=(Map)node.Xray["streamSettings"];
            if(protocol!=0&&(string)stream["security"]=="tls"){
                var tls=(Map)stream["tlsSettings"];
                tls["alpn"]=new[]{protocol==1?"h2":"h3"};
                if(protocol==2)tls.Remove("fingerprint");
            }
            var options=new{auth="password",accounts=new[]{new{user="aven",pass=local.Password}},udp=true,ip="127.0.0.1"};
            inbound.Add(new{tag=tag,protocol="socks",listen="127.0.0.1",port=local.Port,settings=options});
            node.Xray["tag"]=tag+"-out";outbound.Add(node.Xray);
            rules.Add(new{type="field",inboundTag=new[]{tag},outboundTag=tag+"-out"});
            node.Outbound=new Map{{"tag","vpn"},{"type","socks"},{"server","127.0.0.1"},{"server_port",local.Port},
                {"version","5"},{"username","aven"},{"password",local.Password}};
        }
        if(inbound.Count==0)return null;
        return Data.Json(new{log=new{loglevel="warning"},inbounds=inbound,outbounds=outbound,routing=new{rules=rules}});
    }
    public static VpnSession Launch(string exe,string config,CancellationToken token){
        if(config==null)return null;
        Data.Check(!string.IsNullOrEmpty(exe),"Требуется ядро Xray для XHTTP.");
        return VpnSession.Start(exe,config,token,false,true);
    }
}
}
