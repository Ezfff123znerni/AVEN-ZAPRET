using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Aven {
// Only translate supported Xray server fields. Never pass a subscription's JSON
// (including its inbounds, file names, routing rules and API options) to a worker.
static class VpnJson {
    static object At(Map m,string key){object v;return m!=null&&m.TryGetValue(key,out v)?v:null;}
    static string Value(Map m,string key,string def=""){
        object v=At(m,key);
        return (v is string||v is int||v is long)?v.ToString():def;
    }
    static IEnumerable<Map> Rows(object value){
        if(value is Map){yield return (Map)value;yield break;}
        var rows=value as IEnumerable;
        if(rows!=null&&!(value is string))foreach(var row in rows.OfType<Map>())yield return row;
    }
    static string Enc(string s){return Uri.EscapeDataString(s);}
    static string ConvertNode(Map server,string label){
        var settings=At(server,"settings") as Map;
        string protocol=Value(server,"protocol");
        if(protocol!="vless"&&protocol!="trojan"&&protocol!="vmess"&&protocol!="shadowsocks")return null;
        bool vnext=protocol=="vless"||protocol=="vmess";
        var connection=Rows(At(settings,vnext?"vnext":"servers")).FirstOrDefault()??settings;
        var user=vnext?Rows(At(connection,"users")).FirstOrDefault()??connection:connection;
        var address=Value(connection,"address");int port=int.Parse(Value(connection,"port"));
        if(!Data.Host(address)&&(!Data.IsIP(address)||address.Contains("/")))return null;
        string auth=Value(user,vnext?"id":"password");
        var stream=At(server,"streamSettings") as Map;
        string network=Value(stream,"network","tcp"),sec=Value(stream,"security",protocol=="trojan"?"tls":"none");
        var tls=At(stream,sec+"Settings") as Map;
        if(At(tls,"allowInsecure") as bool?==true)return null;
        var transport=At(stream,network+"Settings") as Map;
        if(network=="xhttp"||network=="splithttp")transport=transport??At(stream,"xhttpSettings") as Map??At(stream,"splithttpSettings") as Map;
        string host=Value(At(transport,"headers") as Map,"Host",Value(transport,"host"));
        string path=Value(transport,"path",Value(transport,"serviceName"));
        string sni=Value(tls,"serverName"),fp=Value(tls,"fingerprint");
        if(label=="")label=Value(server,"tag",address);
        if(protocol=="vmess"){
            if(sec!="tls"&&sec!="none")return null;
            var raw=Data.Json(new{add=address,port=port,id=auth,ps=label,aid=Value(user,"alterId","0"),
                net=network,sni=sni,fp=fp,path=path,host=host,tls=sec,scy=Value(user,"security","auto")});
            return "vmess://"+Convert.ToBase64String(Data.Utf.GetBytes(raw));
        }
        var extra=new Dictionary<string,string>{{"type",network},{"security",sec},{"sni",sni},{"fp",fp},
            {"pbk",Value(tls,"publicKey",Value(tls,"password"))},{"sid",Value(tls,"shortId")},
            {"path",path},{"serviceName",Value(transport,"serviceName")},{"host",host},
            {"flow",Value(user,"flow")},{"encryption",Value(user,"encryption")}};
        if(network=="xhttp"||network=="splithttp"){
            extra["mode"]=Value(transport,"mode","auto");
            extra["spx"]=Value(tls,"spiderX");
            var alpn=At(tls,"alpn") as IEnumerable;
            if(alpn!=null&&!(alpn is string))extra["alpn"]=string.Join(",",alpn.OfType<string>());
            if(transport!=null)extra["extra"]=Data.Json(XrayCore.Options(At(transport,"extra") as Map??transport));
        }
        if(protocol=="shadowsocks"){
            if(network!="tcp"||sec!="none")return null;
            auth=Convert.ToBase64String(Data.Utf.GetBytes(Value(user,"method")+":"+auth)).TrimEnd('=').Replace('+','-').Replace('/','_');
            protocol="ss";extra.Clear();
        }
        var query=string.Join("&",extra.Where(e=>e.Value!="").Select(e=>e.Key+"="+Enc(e.Value)));
        return protocol+"://"+Enc(auth)+"@"+(address.Contains(":")?"["+address+"]":address)+":"+port+
            (query==""?"":"?"+query)+"#"+Enc(label);
    }
    public static string Read(string raw){
        var lines=new List<string>();
        foreach(var config in Rows(Data.Parse<object>(raw))){
            var outbounds=At(config,"outbounds")??config;
            foreach(var outbound in Rows(outbounds)){
                if(lines.Count>=3000)throw new FormatException();
                string link=null;
                try{link=ConvertNode(outbound,Value(config,"remarks"));}catch{}
                if(link!=null)lines.Add(link);
                else if(!new[]{"freedom","blackhole","dns","direct","block"}.Contains(Value(outbound,"protocol",Value(outbound,"type"))))lines.Add("unsupported://"+lines.Count);
            }
        }
        return string.Join("\n",lines);
    }
}
}
