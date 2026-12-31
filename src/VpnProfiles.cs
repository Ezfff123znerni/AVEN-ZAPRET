using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Aven {
// VPN credentials never enter Options, saved Zapret profiles, command lines or logs.
static class VpnVault {
    // Starred links are stored alongside the full feed. A valid book can exceed 2 MiB.
    internal static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=8*1024*1024};}
    static byte[] Salt(string name){return Data.Utf.GetBytes("AVEN ZAPRET / "+name);}
    public static string FilePath(string name){return Path.Combine(Data.User,name+".dat");}
    public static void Put(string name,object value){
        var bytes=Data.Utf.GetBytes(Serializer().Serialize(value));
        try{Data.Write(FilePath(name),ProtectedData.Protect(bytes,Salt(name),DataProtectionScope.CurrentUser));}
        finally{Array.Clear(bytes,0,bytes.Length);}
    }
    public static T Read<T>(string name) where T:class{
        var file=FilePath(name);if(!File.Exists(file))return null;
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),Salt(name),DataProtectionScope.CurrentUser);
        try{return Serializer().Deserialize<T>(Data.Utf.GetString(bytes));}
        finally{Array.Clear(bytes,0,bytes.Length);}
    }
}
sealed class VpnGroup {
    public string Name="",Url="",Selected="";
    public string ProviderName="";
    public bool? AutoName;
    internal bool NameFromFile;
    public string DefaultName(){
        return Url==""?"Мои ключи":!string.IsNullOrEmpty(ProviderName)?ProviderName:new Uri(Url).Host;
    }
    public string CustomName(){
        // Before 1.7.5 the only automatic label for a subscription was its host.
        bool automatic=AutoName??(Url!=""&&Name==new Uri(Url).Host);
        return automatic?"":Name;
    }
    public void Rename(string text){
        string custom=VpnNode.Label(text);
        AutoName=custom=="";
        Name=custom==""?DefaultName():custom;
    }
    public List<string> Stars=new List<string>();
    public List<string> Links=new List<string>();
    public long Updated;
    public int Skipped;
    public string Usage=""; // Formatted text from versions through 1.7.4.
    public VpnPlan Plan=new VpnPlan();
    public string Title(){return Name+"  ·  "+Links.Count;}
    static string WithoutLabel(string link){
        int marker=link.IndexOf('#');
        return marker<0?link:link.Substring(0,marker);
    }
    public void RestoreFavorites(VpnGroup old){
        var saved=new HashSet<string>(old.Stars);
        Stars=Links.Where(saved.Contains).ToList();
        if(Stars.Count==saved.Count)return;
        // A provider can change only the display name. Do not guess between duplicate endpoints.
        var before=old.Links.ToLookup(WithoutLabel);
        var after=Links.ToLookup(WithoutLabel);
        foreach(string missing in saved.Except(Stars).ToArray()){
            string id=WithoutLabel(missing);
            if(before[id].Count()==1&&after[id].Count()==1)Stars.Add(after[id].First());
        }
    }
}
sealed class VpnBook {
    public List<VpnGroup> Groups=new List<VpnGroup>();
    public int Group,Port=10808,MTU=1400,Dns;
    public bool Tunnel, Windows=true, Local=true,Auto;
    public bool RefreshOnStart=true,PingOnStart,PingFirst;
    public int PingMethod=2,PingStyle=2,AppMode,ServerSort,PingMinutes=5;
    public int FeedMode,XhttpMode;
    public const string DefaultTestUrl="https://www.gstatic.com/generate_204";
    public string TestUrl=DefaultTestUrl;
    public List<string> Apps=new List<string>();
    public Dictionary<string,string> Flags=new Dictionary<string,string>();
    public VpnGroup Current(){return Group>=0&&Group<Groups.Count?Groups[Group]:null;}
    public void Pick(int index,string key){
        Data.Check(Groups[index].Links.Contains(key),"Список обновился. Выберите сервер ещё раз.");
        Group=index;Groups[index].Selected=key;
    }
    public void DropGroup(int index){
        Groups.RemoveAt(index);
        if(index<Group)Group--;
        Group=Math.Max(0,Math.Min(Group,Groups.Count-1));
    }
    public void DropServer(int index,string key){
        var g=Groups[index];g.Stars.Remove(key);g.Links.Remove(key);
        if(g.Links.Count==0)DropGroup(index);
        else if(g.Selected==key)g.Selected=g.Links[0];
    }
    public VpnBook Clone(){
        var json=VpnVault.Serializer();
        return json.Deserialize<VpnBook>(json.Serialize(this));
    }
    public void Save(){
        if(Flags.Count>0){
            var hashes=new HashSet<string>(Groups.SelectMany(g=>g.Links).Select(VpnFlags.Key));
            foreach(var hash in Flags.Keys.Where(k=>!hashes.Contains(k)).ToArray())Flags.Remove(hash);
        }
        Data.Check(Groups.Count<=24&&Groups.Sum(g=>g.Links.Count)<=2000&&Groups.Sum(g=>g.Links.Sum(s=>s.Length))<=1350000,
            "Слишком много серверов. Удалите ненужные подписки.");
        VpnVault.Put("vpn",this);
    }
    public void Import(VpnGroup fresh,bool select){
        int index=Groups.FindIndex(g=>g.Url==fresh.Url);
        if(index<0){index=Groups.Count;Groups.Add(fresh);}
        else{
            var old=Groups[index];
            if(fresh.Url=="")fresh.Links=old.Links.Concat(fresh.Links).Distinct(StringComparer.Ordinal).ToList();
            else{
                if(fresh.ProviderName=="")fresh.ProviderName=old.ProviderName;
                string custom=old.CustomName();
                fresh.Rename(custom==""?fresh.CustomName():custom);
            }
            fresh.RestoreFavorites(old);
            fresh.Selected=fresh.Links.Contains(old.Selected)?old.Selected:fresh.Links[0];
            Groups[index]=fresh;
        }
        if(select)Group=index;
    }
}
static class VpnFeed {
    const int MaxBytes=2000000;
    public static string[] Sources(string text){
        Data.Check(!string.IsNullOrWhiteSpace(text)&&text.Length<=MaxBytes,"Пустой или слишком большой список VPN.");
        string value=text.Trim().TrimStart('\uFEFF');
        if(value.StartsWith("[")||value.StartsWith("{"))return new[]{value};
        var lines=Data.Lines(value).Distinct(StringComparer.Ordinal).ToArray();
        if(!lines.Any(s=>s.StartsWith("https://",StringComparison.OrdinalIgnoreCase)))return new[]{value};
        Data.Check(lines.All(s=>s.StartsWith("https://",StringComparison.OrdinalIgnoreCase)),
            "Вставьте HTTPS-ссылки на подписки отдельно от ключей. Каждая ссылка — на новой строке.");
        Data.Check(lines.Length<=24,"Можно добавить до 24 подписок за раз.");
        return lines;
    }
    internal static string Decode(string s){
        s=s.Replace('-','+').Replace('_','/').Trim();
        s=Regex.Replace(s,@"\s+","");
        return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(s.PadRight((s.Length+3)/4*4,'=')));
    }
    static string ReadTitle(string value){
        if(string.IsNullOrWhiteSpace(value)||value.Length>2048)return "";
        try{
            value=value.Trim();
            if(value.StartsWith("base64:",StringComparison.OrdinalIgnoreCase))value=Decode(value.Substring(7));
            else if(value.Contains("%"))value=Uri.UnescapeDataString(value);
            else if(value.Any(c=>c>=128)&&value.All(c=>c<=255)){
                // HttpWebResponse can expose the bytes of a raw UTF-8 header as Latin-1.
                try{value=new UTF8Encoding(false,true).GetString(Encoding.GetEncoding(28591).GetBytes(value));}
                catch(DecoderFallbackException){} // Already a plain Latin-1 name.
            }
            // Metadata is untrusted. Do not copy URLs or access keys into visible labels.
            if(value.Contains("://")||value.IndexOfAny(new[]{'\r','\n','\0','\uFFFD','\u2028','\u2029'})>=0)return "";
            return VpnNode.Label(value);
        }catch(FormatException){return "";}
        catch(DecoderFallbackException){return "";}
    }
    static string FileTitle(string disposition){
        if(string.IsNullOrEmpty(disposition)||disposition.Length>8192)return "";
        string fallback="";
        foreach(Match m in Regex.Matches(disposition,@"(?i)(?:^|;)\s*filename(\*)?\s*=\s*(?:""([^""]*)""|([^;]*))")){
            string value=m.Groups[2].Success?m.Groups[2].Value:m.Groups[3].Value.Trim();
            bool encoded=m.Groups[1].Success;
            if(encoded){
                var fields=value.Split(new[]{'\''},3);
                if(fields.Length!=3||!fields[0].Equals("UTF-8",StringComparison.OrdinalIgnoreCase))continue;
                value=fields[2];
            }
            string title=ReadTitle(value);
            if(title==""||title.Contains("/")||title.Contains("\\"))continue;
            title=Regex.Replace(title,@"(?i)\.(txt|json|yaml|yml|conf|sub|base64)$","").Trim();
            if(encoded&&title!="")return title;
            fallback=title;
        }
        return fallback;
    }
    // Providers can put the same metadata in leading comments, including inside base64 lists.
    static readonly string[] Fields={"profile-title","subscription-userinfo","support-url","profile-web-page-url"};
    static string StripMetadata(string text,Dictionary<string,string> meta){
        int start=0;
        for(int i=0;i<10&&start<text.Length;i++){
            if(text[start]!='#'&&!(text[start]=='/'&&start+1<text.Length&&text[start+1]=='/'))break;
            int end=text.IndexOfAny(new[]{'\r','\n'},start);
            if(end<0)end=text.Length;
            if(end-start<=2100){
                string line=text.Substring(start,end-start).TrimStart('#','/',' ','\t');
                int colon=line.IndexOf(':');
                if(colon>0){
                    string key=line.Substring(0,colon).Trim();
                    if(meta.ContainsKey(key)&&string.IsNullOrWhiteSpace(meta[key]))meta[key]=line.Substring(colon+1).Trim();
                }
            }
            start=end;
            while(start<text.Length&&char.IsWhiteSpace(text[start]))start++;
        }
        return start==0?text:text.Substring(start);
    }
    public static VpnGroup Parse(string text,string url="",string name="",WebHeaderCollection headers=null){
        Data.Check(text!=null&&text.Length>0&&text.Length<=MaxBytes,"Пустой или слишком большой список VPN.");
        var meta=Fields.ToDictionary(key=>key,key=>headers==null?null:headers[key],StringComparer.OrdinalIgnoreCase);
        text=StripMetadata(text.Trim().TrimStart('\uFEFF').TrimStart(),meta);
        if(!text.StartsWith("{")&&!text.StartsWith("[")&&text.IndexOf("://",StringComparison.Ordinal)<0){
            try{text=StripMetadata(Decode(text).TrimStart('\uFEFF').TrimStart(),meta);}
            catch{throw new Exception("Нужна HTTPS-подписка или ключ сервера.");}
        }
        text=text.Trim();
        if(text.StartsWith("{")||text.StartsWith("[")){
            try{text=VpnJson.Read(text);}catch{throw new Exception("Невозможно прочитать JSON. Проверьте формат подписки.");}
        }
        var group=new VpnGroup{Url=url,Updated=DateTime.UtcNow.Ticks};
        if(url!=""){
            group.Plan=VpnPlan.Parse(meta,url);
            group.ProviderName=ReadTitle(meta["profile-title"]);
            if(group.ProviderName==""&&headers!=null){
                group.ProviderName=FileTitle(headers["Content-Disposition"]);
                group.NameFromFile=group.ProviderName!="";
            }
        }
        group.Rename(name);
        var known=new HashSet<string>();
        foreach(string line in Data.Lines(text)){
            if(!known.Add(line))continue;
            Data.Check(known.Count<=3000,"В подписке слишком много строк.");
            try{
                VpnNode.Parse(line);group.Links.Add(line);
            }catch{group.Skipped++;}
        }
        Data.Check(group.Links.Count>0,"Нет совместимых ключей. Проверьте формат подписки.");
        group.Selected=group.Links[0];return group;
    }
    internal static VpnGroup Merge(VpnGroup original,VpnGroup extended){
        if(original==null)return extended;
        if(extended==null)return original;
        var result=extended;
        result.Links=extended.Links.Concat(original.Links).Distinct(StringComparer.Ordinal).ToList();
        result.Skipped=Math.Max(extended.Skipped,original.Skipped);
        result.Plan.FillMissing(original.Plan);
        if(original.ProviderName!=""&&(result.ProviderName==""||result.NameFromFile&&!original.NameFromFile)){
            result.ProviderName=original.ProviderName;
            result.NameFromFile=original.NameFromFile;
            result.Rename(result.CustomName());
        }
        return result;
    }
    public static VpnGroup Import(string input,string name,CancellationToken cancel,int mode=0){
        if(!input.Trim().StartsWith("https://",StringComparison.OrdinalIgnoreCase)||mode==2)return Fetch(input,name,cancel,false);
        if(mode==1)return Fetch(input,name,cancel,true);
        VpnGroup extended=null,normal=null;
        try{extended=Fetch(input,name,cancel,true);}catch{cancel.ThrowIfCancellationRequested();}
        try{normal=Fetch(input,name,cancel,false);}catch{cancel.ThrowIfCancellationRequested();if(extended==null)throw;}
        return Merge(normal,extended);
    }
    static VpnGroup Fetch(string input,string name,CancellationToken cancel,bool extended){
        string value=input.Trim();
        if(value.StartsWith("http://",StringComparison.OrdinalIgnoreCase))throw new Exception("Для загрузки подписки нужен HTTPS.");
        if(!value.StartsWith("https://",StringComparison.OrdinalIgnoreCase))return Parse(value,"",name);
        Uri uri;
        Data.Check(value.Length<=8192&&!value.Any(char.IsWhiteSpace),"Вставьте одну HTTPS-ссылку на подписку.");
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri))throw new Exception("Некорректная ссылка подписки.");
        try{
            for(int i=0;i<5;i++){
                cancel.ThrowIfCancellationRequested();
                if(uri.Scheme!="https"||uri.UserInfo!=""||uri.IsLoopback)break;
                var q=(HttpWebRequest)WebRequest.Create(uri);
                q.AllowAutoRedirect=false;q.Timeout=16000;q.ReadWriteTimeout=15000;
                q.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                q.UserAgent=(extended?"v2rayN/7.25.6 ":"")+"AVEN-ZAPRET/"+AppRelease.Display(AppRelease.Installed);
                q.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                q.Headers["Cache-Control"]="no-cache";q.UseDefaultCredentials=false;
                using(cancel.Register(q.Abort))
                using(var r=(HttpWebResponse)q.GetResponse()){
                    if((int)r.StatusCode>=300&&(int)r.StatusCode<400){
                        uri=new Uri(uri,r.Headers["Location"]);continue;
                    }
                    if(r.StatusCode!=HttpStatusCode.OK||r.ContentLength>MaxBytes)break;
                    string payload;
                    using(var from=r.GetResponseStream())using(var mem=new MemoryStream()){
                        int n;var b=new byte[16384];
                        while((n=from.Read(b,0,b.Length))>0){
                            cancel.ThrowIfCancellationRequested();if(mem.Length+n>MaxBytes)throw new IOException();
                            mem.Write(b,0,n);
                        }
                        payload=Data.Utf.GetString(mem.ToArray());
                    }
                    return Parse(payload,value,name,r.Headers);
                }
            }
        }catch(Exception e){
            cancel.ThrowIfCancellationRequested();
            if(e.Message.StartsWith("Нет совместимых ключей.",StringComparison.Ordinal))throw;
        }
        throw new Exception("Не удалось загрузить подписку. Проверьте ссылку, доступ к сети и срок действия.");
    }
}

sealed class VpnNode {
    public string Name,Host,Kind;
    public int Port;
    public Map Outbound;
    public Map Xray;
    public static string Label(string s){
        var plain=new string((s??"").Where(c=>!char.IsControl(c)&&CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(72).ToArray()).Trim();
        if(plain.Length>0&&char.IsHighSurrogate(plain[plain.Length-1]))plain=plain.Substring(0,plain.Length-1);
        return plain;
    }
    static string Get(Dictionary<string,string> q,string k,string d=""){
        string s;return q.TryGetValue(k,out s)&&s!=""?s:d;
    }
    static Dictionary<string,string> Query(string value){
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var part in value.TrimStart('?').Split('&')){
            int n=part.IndexOf('=');if(n>0)map[Uri.UnescapeDataString(part.Substring(0,n))]=Uri.UnescapeDataString(part.Substring(n+1));
        }
        return map;
    }
    static void Require(bool ok){if(!ok)throw new FormatException();}
    static string Id(string key){Guid id;Require(Guid.TryParse(key,out id));return id.ToString();}
    static Map Tls(Dictionary<string,string> q,string host,string security){
        Require(!new[]{"1","true"}.Contains(Get(q,"allowInsecure",Get(q,"insecure")).ToLowerInvariant()));
        string sni=Get(q,"sni",Get(q,"serverName",host));
        var tls=new Map{{"enabled",true},{"server_name",sni}};
        string alpn=Get(q,"alpn");if(alpn!="")tls.Add("alpn",alpn.Split(','));
        string fp=Get(q,"fp",security=="reality"?"chrome":"");
        if(fp!="")tls["utls"]=new{enabled=true,fingerprint=fp};
        if(security=="reality"){
            var pbk=Get(q,"pbk");Require(pbk.Length>0);
            tls["reality"]=new{enabled=true,public_key=pbk,short_id=Get(q,"sid")};
        }
        return tls;
    }
    static void Transport(Map o,Dictionary<string,string> q){
        var net=Get(q,"type","tcp").ToLowerInvariant();string h=Get(q,"host"),path=Get(q,"path","/");
        if(net=="tcp"||net=="raw"){Require(Get(q,"headerType","none")=="none");return;}
        var trans=new Map{{"type",net}};
        if(net=="ws"||net=="httpupgrade"){
            trans["path"]=path;
            if(h!=""){if(net=="ws")trans["headers"]=new{Host=h};else trans["host"]=h;}
        }else if(net=="grpc")trans["service_name"]=Get(q,"serviceName",Get(q,"path"));
        else if(net=="http"||net=="h2"){trans["type"]="http";trans["path"]=path;if(h!="")trans["host"]=h.Split(',');}
        else throw new FormatException();
        o["transport"]=trans;
    }
    public static VpnNode Parse(string line){
        Require(line.Length<=16384&&line.IndexOf("://",StringComparison.Ordinal)>0);
        string kind=line.Substring(0,line.IndexOf(':')).ToLowerInvariant();
        string host,name,key;int port;
        var o=new Map{{"tag","vpn"}};Map xray=null;
        if(kind=="vmess"){
            var raw=Data.Parse<Map>(VpnFeed.Decode(line.Substring(8).Split('#')[0]));
            var fields=raw.ToDictionary(x=>x.Key,x=>Convert.ToString(x.Value));
            host=Get(fields,"add");port=int.Parse(Get(fields,"port"));name=Get(fields,"ps");key=Get(fields,"id");
            o["uuid"]=Id(key);o["security"]=Get(fields,"scy","auto");o["alter_id"]=int.Parse(Get(fields,"aid","0"));
            fields["type"]=Get(fields,"net","tcp");
            if(Get(fields,"tls")=="tls")o["tls"]=Tls(fields,host,"tls");
            Transport(o,fields);
        }else{
            if(kind=="ss"&&!line.Split('#')[0].Contains("@")){
                string[] parts=line.Substring(5).Split('#');var decoded=VpnFeed.Decode(parts[0]);
                int at=decoded.LastIndexOf('@');Require(at>0);
                line="ss://"+Uri.EscapeDataString(decoded.Substring(0,at))+decoded.Substring(at)+(parts.Length>1?"#"+parts[1]:"");
            }
            var uri=new Uri(line,UriKind.Absolute);
            host=uri.IdnHost.Trim('[',']');port=uri.Port;key=Uri.UnescapeDataString(uri.UserInfo);
            name=Uri.UnescapeDataString(uri.Fragment.TrimStart('#'));
            var q=Query(uri.Query);
            Require(!String.IsNullOrWhiteSpace(key));
            if(kind=="vless"||kind=="trojan"){
                if(kind=="vless"){
                    Require(Get(q,"encryption","none")=="none");o["uuid"]=Id(key);
                    if(Get(q,"flow")!=""){Require(q["flow"]=="xtls-rprx-vision");o["flow"]=q["flow"];}
                }else o["password"]=key;
                string sec=Get(q,"security",kind=="trojan"?"tls":"none");
                Require(sec=="none"||sec=="tls"||sec=="reality");
                if(sec!="none")o["tls"]=Tls(q,host,sec);
                string net=Get(q,"type","tcp").ToLowerInvariant();
                if(kind=="vless"&&(net=="xhttp"||net=="splithttp"))
                    xray=XrayCore.Outbound(host,port,(string)o["uuid"],sec,q);
                else Transport(o,q);
            }else if(kind=="ss"){
                kind="shadowsocks";Require(Get(q,"plugin")=="");
                if(!key.Contains(":"))key=VpnFeed.Decode(key);
                int p=key.IndexOf(':');Require(p>0&&p<key.Length-1);
                o["method"]=key.Substring(0,p);o["password"]=key.Substring(p+1);
            }else if(kind=="hy2"||kind=="hysteria2"||kind=="tuic"){
                if(kind=="tuic"){
                    int p=key.IndexOf(':');Require(p>0);
                    o["uuid"]=Id(key.Substring(0,p));o["password"]=key.Substring(p+1);
                    o["congestion_control"]=Get(q,"congestion_control","cubic");
                }else{
                    kind="hysteria2";o["password"]=key;
                    if(Get(q,"obfs")!=""){Require(Get(q,"obfs")=="salamander");o["obfs"]=new{type="salamander",password=Get(q,"obfs-password")};}
                }
                o["tls"]=Tls(q,host,"tls");
            }else throw new FormatException();
        }
        Require(port>0&&port<=65535&&(Data.Host(host)||Data.IsIP(host)&&!host.Contains("/")));
        o["type"]=kind;o["server"]=host;o["server_port"]=port;
        name=Label(name);
        return new VpnNode{Kind=kind,Host=host,Port=port,Name=name==""?host:name,Outbound=xray==null?o:null,Xray=xray};
    }
    public static string Config(VpnBook book,VpnNode node,VpnProbe probe=null,int? proxyPort=null){
        Data.Check(node.Outbound!=null,"Для XHTTP требуется запустить Xray.");
        int port=proxyPort??book.Port;
        Data.Check(port>=1024&&port<65536&&book.MTU>=1280&&book.MTU<=9000,"Проверьте порт и MTU.");
        var routes=new List<object>();
        var output=new List<object>{node.Outbound};
        var route=new Map{{"final","vpn"},{"rules",routes}};
        var inbound=new Map{{"type","mixed"},{"listen","127.0.0.1"},{"listen_port",port}};
        if(book.Tunnel&&probe!=null)routes.Add(VpnProbe.Rule("verify","vpn"));
        var config=new Map{{"log",new{level="info",disabled=false}},{"route",route},{"outbounds",output}};
        if(book.Tunnel){
            inbound=new Map{{"type","tun"},{"interface_name","AVEN VPN"},{"address",new[]{"172.29.55.1/30","fdfe:dcba:9876::1/126"}},
              {"auto_route",true},{"strict_route",true},{"stack","mixed"},{"dns_mode","hijack"},{"mtu",book.MTU}};
            route["auto_detect_interface"]=true;route["default_domain_resolver"]="bootstrap";
            string resolver=book.Dns==1?"8.8.8.8":"1.1.1.1";
            var dnsRules=new List<object>();
            if(node.Xray!=null&&Data.Host(node.Host))dnsRules.Add(new{domain=new[]{node.Host},action="route",server="bootstrap"});
            config["dns"]=new{servers=new object[]{new{type="udp",tag="bootstrap",server=resolver},
                new{type="https",tag="secure",server=resolver,detour="vpn"}},rules=dnsRules,final="secure"};
            routes.Add(new{port=53,action="hijack-dns"});
            // The local Xray process must reach the remote server outside its own tunnel.
            if(node.Xray!=null)routes.Add(new{process_path_regex=new[]{@"(?i)^\Q"+XrayCore.PathName.Replace(@"\E",@"\E\\E\Q")+@"\E$"},action="route",outbound="local"});
        }else{
            config["dns"]=new{servers=new[]{new{type="local",tag="system"}}};
            route["default_domain_resolver"]="system";
        }
        bool split=book.Tunnel&&book.AppMode!=0;
        if(book.Local||split||book.Tunnel&&node.Xray!=null)output.Add(new{type="direct",tag="local"});
        if(book.Local)routes.Add(new{ip_is_private=true,action="route",outbound="local"});
        if(split){
            Data.Check((book.AppMode==1||book.AppMode==2)&&book.Apps.Count>0,"Выберите приложения для VPN или включите режим «Все».");
            // RE2 literals for Windows paths. Match the entire path, case-insensitively.
            var paths=book.Apps.Select(p=>@"(?i)^\Q"+p.Replace(@"\E",@"\E\\E\Q")+@"\E$").ToArray();
            bool only=book.AppMode==1;
            routes.Add(new{process_path_regex=paths,action="route",outbound=only?"vpn":"local"});
            route["final"]=only?"local":"vpn";
        }
        config["inbounds"]=book.Tunnel&&probe!=null?new object[]{inbound,probe.Inbound("verify")}:new object[]{inbound};
        return Data.Json(config);
    }
}
}
