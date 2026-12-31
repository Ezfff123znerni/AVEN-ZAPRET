using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace Aven {
sealed class VpnPlan {
    public long? Upload,Download,Total,Expire;
    public string Support="",Website="";
    public static VpnPlan Parse(Dictionary<string,string> meta,string source){
        var plan=new VpnPlan();
        foreach(Match m in Regex.Matches(meta["subscription-userinfo"]??"",
            @"(?i)(?:^|[;,])\s*(upload|download|total|expire)\s*=\s*(\d+)\s*(?=$|[;,])")){
            long n;
            if(!long.TryParse(m.Groups[2].Value,out n))continue;
            switch(m.Groups[1].Value.ToLowerInvariant()){
                case "upload":plan.Upload=n;break;
                case "download":plan.Download=n;break;
                case "total":plan.Total=n;break;
                case "expire":if(n<253402300800L)plan.Expire=n;break;
            }
        }
        plan.Support=Link(meta["support-url"],source);
        plan.Website=Link(meta["profile-web-page-url"],source);
        return plan;
    }
    public void FillMissing(VpnPlan other){
        Upload=Upload??other.Upload;Download=Download??other.Download;
        Total=Total??other.Total;Expire=Expire??other.Expire;
        if(Support=="")Support=other.Support;
        if(Website=="")Website=other.Website;
    }
    // Never start a custom URL handler or use the secret feed URL as a provider link.
    internal static string Link(string raw,string source){
        if(string.IsNullOrWhiteSpace(raw)||raw.Length>2048)return "";
        raw=raw.Trim();
        var tg=Regex.Match(raw,@"^tg://resolve\?domain=([A-Za-z0-9_]{5,32})$",RegexOptions.IgnoreCase);
        if(tg.Success)raw="https://t.me/"+tg.Groups[1].Value;
        Uri uri,feed;
        if(raw.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||c=='\\'||c=='"')||
           !Uri.TryCreate(raw,UriKind.Absolute,out uri)||uri.Scheme!="https"||!uri.IsWellFormedOriginalString()||
           uri.UserInfo!=""||uri.IsLoopback||uri.HostNameType!=UriHostNameType.Dns||
           !uri.Host.Contains(".")||uri.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase)||
           !Uri.TryCreate(source,UriKind.Absolute,out feed)||uri.Equals(feed))return "";
        if(uri.Host==feed.Host&&uri.AbsolutePath==feed.AbsolutePath&&feed.AbsolutePath!="/")return "";
        if(Uri.UnescapeDataString(raw).Contains(Uri.UnescapeDataString(source)))return "";
        return uri.AbsoluteUri;
    }
    public bool Visible(){
        return Total.HasValue||Upload.HasValue||Download.HasValue||Expire>0||Support!=""||Website!="";
    }
    public double Used(){return (double)(Upload??0)+(Download??0);}
    public bool HasBalance(){return Total>0&&(Upload.HasValue||Download.HasValue);}
    public double Remaining(){return Math.Max(0,(Total??0)-Used());}
    static string Size(double n){
        string[] units={"Б","КБ","МБ","ГБ","ТБ","ПБ","ЭБ"};
        int i=0;
        while(n>=1024&&i<units.Length-1){n/=1024;i++;}
        return n.ToString("0.#")+" "+units[i];
    }
    public string Traffic(){
        if(Total==0)return "Безлимит";
        if(HasBalance())return "Осталось "+Size(Remaining())+" из "+Size(Total.Value);
        if(Total.HasValue)return "Лимит "+Size(Total.Value);
        return Upload.HasValue||Download.HasValue?"Расход "+Size(Used()):"";
    }
    public string TimeLeft(long now){
        if(!(Expire>0))return "";
        long seconds=Expire.Value-now;
        if(seconds<=0)return "Срок истёк";
        if(seconds<3600)return "Меньше часа";
        if(seconds<86400)return "Ещё "+seconds/3600+" ч";
        return "Ещё "+seconds/86400+" дн.";
    }
    public string Details(){
        var lines=new List<string>();
        if(Upload.HasValue||Download.HasValue)lines.Add("Использовано  ·  "+Size(Used()));
        if(Expire>0)lines.Add("Действует до "+DateTimeOffset.FromUnixTimeSeconds(Expire.Value).ToLocalTime().ToString("dd.MM.yyyy HH:mm"));
        return string.Join("\n",lines);
    }
}
partial class Main {
    Button ProviderLink(VpnGroup group,string address,string title,string icon){
        string link=VpnPlan.Link(address,group.Url);
        if(link=="")return null;
        var b=Btn("",()=>{
            if(sim)return;
            try{using(Process.Start(new ProcessStartInfo(link){UseShellExecute=true,Verb="open"})){}}
            catch{Notify("Не удалось открыть ссылку в браузере.",true);}
        },"",false,true,false);
        b.ToolTip=title+"  ·  "+new Uri(link).IdnHost;
        var glyph=IconShape(icon,Mint,14);glyph.Margin=new Thickness(0,0,6,0);
        b.Content=H(glyph,T(title,12,Mint,true));b.Background=B("#213837");
        b.Padding=Pad(10,6);b.Margin=new Thickness(6,0,0,0);
        return b;
    }
    static FrameworkElement BalanceBar(double ratio,string tone){
        var track=new Grid{Height=5,VerticalAlignment=VerticalAlignment.Center};
        track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(ratio,GridUnitType.Star)});
        track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1-ratio,GridUnitType.Star)});
        var background=new Border{Background=B("#3A3B47"),CornerRadius=new CornerRadius(3)};
        Grid.SetColumnSpan(background,2);track.Children.Add(background);
        if(ratio>0)track.Children.Add(new Border{Background=B(tone),CornerRadius=new CornerRadius(3)});
        return track;
    }
    FrameworkElement PlanLine(VpnGroup group){
        var plan=group.Plan;
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string time=plan.TimeLeft(now),traffic=plan.Traffic();
        double ratio=plan.HasBalance()?plan.Remaining()/plan.Total.Value:1;
        string tone=ratio<=.1?"#FF939E":ratio<=.25?Amber:Mint;
        FrameworkElement left=VpnText(traffic,12.5,plan.HasBalance()?tone:Mute,true);
        if(plan.HasBalance())left=Pair(BalanceBar(ratio,tone),left,12);
        if(time!="")left=Pair(VpnText(time,12.5,plan.Expire-now<86400?Amber:Mute,true),left,12,true);
        string details=plan.Details();
        if(details!="")left.ToolTip=details;
        var links=H(ProviderLink(group,plan.Support,"Поддержка","help"),
                    ProviderLink(group,plan.Website,"Сайт","external"));
        var row=Pair(left,links,links.Children.Count==0?0:8);
        row.VerticalAlignment=VerticalAlignment.Center;
        return row;
    }
}
}
