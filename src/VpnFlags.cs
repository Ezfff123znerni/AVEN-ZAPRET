using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Aven {
// Offline label matching. Never send endpoints to geolocation sites.
static class VpnFlags {
    static readonly ZipArchive archive=new ZipArchive(new MemoryStream(Data.Resource("flags.dat")));
    static readonly Dictionary<string,BitmapImage> images=new Dictionary<string,BitmapImage>();
    public static readonly Dictionary<string,string> Names=new Dictionary<string,string>();
    static readonly Dictionary<string,string> aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    static readonly Regex emoji=new Regex(@"(?:\ud83c[\udde6-\uddff]){2}\ufe0f?");
    static readonly Regex words=new Regex(@"[\p{L}]+");
    static VpnFlags(){
        using(var reader=new StreamReader(archive.GetEntry("flags.tsv").Open())){
            string line;
            while((line=reader.ReadLine())!=null){
                var row=line.Split('\t');Names[row[0]]=row[1];
                foreach(var name in row.Skip(1))if(name.Length>2&&name!="N/A")aliases[Normal(name)]=row[0];
            }
        }
        foreach(string s in new[]{"US США USA Америка Нью-Йорк","GB UK Англия Британия Лондон","DE Франкфурт Берлин Мюнхен Frankfurt","NL Голландия Амстердам AMS","FR Париж","RU РФ Москва СПБ Россия","PL Варшава","FI Хельсинки","SE Стокгольм","AT Вена","CZ Прага","TR Стамбул","HK Гонконг","JP Токио","AE ОАЭ Дубай","CH Цюрих","ES Мадрид","KR Сеул","LV Рига","KZ Казахстан","CA Торонто","IT Милан","IN Мумбаи","UA Киев","EE Таллин"}){
            var parts=s.Split(' ');foreach(string k in parts.Skip(1))aliases[Normal(k)]=parts[0];
        }
    }
    static string Normal(string text){return string.Join(" ",words.Matches(text).Cast<Match>().Select(m=>m.Value));}
    static string Code(string raw){
        string id=raw.ToUpperInvariant();if(id=="UK")id="GB";
        return id.Length==2&&Names.ContainsKey(id)?id:"";
    }
    static string Detect(string name,string host){
        foreach(Match pair in emoji.Matches(name)){
            string id=Code(new string(new[]{(char)('A'+pair.Value[1]-0xdde6),(char)('A'+pair.Value[3]-0xdde6)}));
            if(id!="")return id;
        }
        var tokens=Normal(name).Split(' ');
        string code=Code(tokens[0]);
        if(code!=""&&(tokens.Length==1||tokens[0]==tokens[0].ToUpperInvariant()||!name.StartsWith(tokens[0]+" ")))return code;
        for(int size=Math.Min(7,tokens.Length);size>0;size--)
            for(int i=0;i<=tokens.Length-size;i++)
                if(aliases.TryGetValue(string.Join(" ",tokens,i,size),out code))return code;
        foreach(var s in tokens)if(s==s.ToUpperInvariant()&&Code(s)!="")return Code(s);
        var prefix=words.Match(host).Value;
        return Code(prefix);
    }
    public static string Key(string raw){return Data.Hash(Data.Utf.GetBytes(raw));}
    public static string Country(VpnBook book,string raw,VpnNode node){
        string choice;
        if(book.Flags.Count!=0&&book.Flags.TryGetValue(Key(raw),out choice)&&Names.ContainsKey(choice))return choice;
        return Detect(node.Name,node.Host);
    }
    public static string Title(VpnNode node,string id){
        string clean=emoji.Replace(node.Name,"").Trim();
        clean=Regex.Replace(clean,@"^\s*[\[(]?\s*([A-Z]{2})[\])]?(?=$|[\W\d_])",m=>Code(m.Groups[1].Value)!=""?"":m.Value);
        if(!string.IsNullOrEmpty(node.Host))clean=Regex.Replace(clean,Regex.Escape(node.Host)+@"(?:\s*[·:]\s*\d+)?","",RegexOptions.IgnoreCase);
        if(Regex.IsMatch(clean.Trim(),@"^(?:[\w-]+\.)+[\w-]+(?::\d+)?$"))clean="";
        clean=clean.Trim(' ','·','|','-',':','—','_','•','–','[',']');
        if(clean==""||Regex.IsMatch(clean,@"^\d+$"))return (id==""?"Сервер":Names[id])+(clean==""?"":" "+clean);
        return clean;
    }
    public static BitmapImage Image(string id){
        BitmapImage flag;
        if(images.TryGetValue(id,out flag))return flag;
        using(var s=archive.GetEntry(id+".png").Open())using(var bytes=new MemoryStream()){
            s.CopyTo(bytes);bytes.Position=0;flag=new BitmapImage();flag.BeginInit();flag.StreamSource=bytes;
            flag.CacheOption=BitmapCacheOption.OnLoad;flag.EndInit();flag.Freeze();images[id]=flag;
        }
        return flag;
    }
}
partial class Main {
    sealed class ServerLabel {
        public string Key,Name,Code,Country,Search;
        public bool Xhttp;
    }
    readonly Dictionary<string,ServerLabel> labelsByKey=new Dictionary<string,ServerLabel>();
    ServerLabel ServerRow(string key){
        ServerLabel row;
        if(labelsByKey.TryGetValue(key,out row))return row;
        var node=VpnNode.Parse(key);string code=VpnFlags.Country(vpn,key,node);
        string country=code==""?"":VpnFlags.Names[code],name=VpnFlags.Title(node,code);
        bool xhttp=node.Xray!=null;
        row=new ServerLabel{Key=key,Code=code,Country=country,Name=name,Xhttp=xhttp,
            Search=name+" "+country+" "+code+" "+node.Kind+(xhttp?" xhttp xray":" sing-box")};
        labelsByKey[key]=row;return row;
    }
    void SetFlag(string key,string id){
        labelsByKey.Remove(key);
        SaveVpn(b=>{if(id=="")b.Flags.Remove(VpnFlags.Key(key));else b.Flags[VpnFlags.Key(key)]=id;});
    }
    static FrameworkElement Flag(string id,bool compact=false){
        if(id=="")return new Border{Child=IconShape("network",Mute,compact?16:20),Width=compact?22:28,ToolTip="Страна не указана"};
        var b=new Border{Width=compact?22:28,Height=compact?16.5:21,Background=new ImageBrush(VpnFlags.Image(id)),CornerRadius=new CornerRadius(compact?3:4),
            VerticalAlignment=VerticalAlignment.Center,BorderBrush=B("#30FFFFFF"),BorderThickness=new Thickness(1),ToolTip=VpnFlags.Names[id]};
        System.Windows.Automation.AutomationProperties.SetName(b,VpnFlags.Names[id]);return b;
    }
    void ChooseFlag(string key){
        var items=new List<Command>{new Command("Определить автоматически","network",()=>SetFlag(key,""))};
        foreach(var pair in VpnFlags.Names.OrderBy(p=>p.Value)){
            string id=pair.Key;
            items.Add(new Command(pair.Value+"  ·  "+id,"",()=>SetFlag(key,id)){FlagCode=id});
        }
        Popup("Выбрать страну",items,true);
    }
}
}
