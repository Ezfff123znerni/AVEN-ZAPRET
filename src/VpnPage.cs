using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Aven {
partial class Main {
    TextBlock vpnTitle;
    Border vpnLed;
    bool VpnEditable{get{return VpnReady&&!VpnOn;}}
    string VpnLine(){
        if(vpnWork!=null)return vpnAction;
        if(!VpnOn)return vpn.Tunnel?"Виртуальный адаптер  ·  TUN":vpn.Windows?"Прокси Windows":"Локальный прокси  ·  127.0.0.1:"+vpn.Port;
        var t=DateTime.UtcNow-vpnStarted;
        string mode=vpn.Tunnel?"TUN":vpnHasProxy?"Прокси Windows · "+vpnRun.ProxyPort:"127.0.0.1:"+vpnRun.ProxyPort;
        return mode+"    ·    "+(int)t.TotalHours+":"+t.Minutes.ToString("00")+":"+t.Seconds.ToString("00")+
            (vpnLatency==""?"":"    ·    "+vpnLatency);
    }
    static TextBlock VpnText(string text,double size,string color,bool bold=false){
        var line=T(text,size,color,bold);line.TextWrapping=TextWrapping.NoWrap;line.TextTrimming=TextTrimming.CharacterEllipsis;
        return line;
    }
    Button ModeChoice(bool tun,string titleText,string sub,string icon){
        bool chosen=vpn.Tunnel==tun;string tone=chosen?Accent:Mute;
        var b=Btn("",()=>{if(!chosen)SaveVpn(x=>x.Tunnel=tun);},"",false,false,false);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=Pad(16,12);
        b.Background=B(chosen?"#29263D":PanelBg);b.BorderBrush=B(chosen?"#9F8CE0":Line);
        b.Content=Pair(Pair(IconShape(icon,tone,22),Stack(T(titleText,15,chosen?Accent:Fg,true),Below(T(sub,13,Mute),3)),12,true),
            chosen?IconShape("check",Accent,18):new Border{Width=17,Height=17,CornerRadius=new CornerRadius(10),BorderBrush=B("#666779"),BorderThickness=new Thickness(1)},8);
        b.IsEnabled=VpnEditable||chosen;return b;
    }
    void VpnPage(){
        var group=vpn.Current();
        bool empty=group==null;
        string titleText=vpnStopping?"Отключение VPN":VpnOn?(vpn.Tunnel?"Туннель запущен":"Прокси запущен"):vpnWork!=null?"Подготовка VPN":"VPN выключен";
        vpnLive=VpnText(VpnLine(),13,VpnOn?Mint:Mute,true);
        vpnLed=Dot(Accent,8);
        var led=Pair(vpnLed,vpnLive,0,true);
        string sub=VpnOn?vpnActiveName:empty?"Добавьте ссылку на подписку или ключ сервера.":ServerTitle(group.Selected);
        var primary=Btn(vpnStopping?"Отключение…":vpnWork!=null?"Отменить":VpnOn?"Отключить":empty?"Добавить сервер":"Подключить",
            PowerVpn,vpnWork!=null?"close":empty?"add":"power",true);
        primary.IsEnabled=!vpnDamaged&&!vpnStopping;
        primary.Background=B(VpnOn?Mint:Accent);primary.Height=38;
        var test=Btn("Проверить",CheckVpn,"Мониторинг",false,true);
        test.Visibility=VpnOn&&vpnWork==null?Visibility.Visible:Visibility.Collapsed;
        test.ToolTip="Проверить ответ сайта через активный сервер";test.Margin=new Thickness(8,0,0,0);
        vpnName=VpnText(sub,14,"#D0CCDE");
        vpnTitle=T(titleText,27,Fg,true);
        var block=Stack(led,Below(vpnTitle,3),Below(vpnName,4),Below(H(primary,test),15));
        block.Margin=new Thickness(24,0,182,0);block.VerticalAlignment=VerticalAlignment.Center;
        orbit=new Orbit{Snow=prefs.Snow,Hue=prefs.Hue,Green=VpnOn?1:0};
        ShowVpnHealth();
        var top=new Grid{Height=174};top.Children.Add(orbit);top.Children.Add(block);Add(Card(top,0,0),0);
        if(vpnError!="")Add(Card(T(vpnError,13,Amber),15,11),10);
        string proxyHint=VpnOn&&!vpn.Tunnel?(vpnHasProxy?"Windows · ":"")+"127.0.0.1:"+vpnRun.ProxyPort:
            vpn.Windows?"Системный · HTTP и SOCKS5":"Только 127.0.0.1";
        var proxy=ModeChoice(false,"Прокси",proxyHint, "network");
        var tun=ModeChoice(true,"Туннель",vpn.AppMode==0?"Трафик Windows через TUN":vpn.AppMode==1?"Только выбранные приложения":"Все, кроме выбранных","VPN");
        Add(Split(proxy,tun),13);
        var tabsRow=H();
        string[] labels={"Серверы","Подписки","По приложениям","Настройки"};
        int[] sections={0,1,4,2};
        for(int i=0;i<labels.Length;i++){
            int index=sections[i];bool active=vpnTabPart==index||vpnTabPart==3&&index==2;
            var tab=Btn("",()=>{vpnTabPart=index;DrawVpn();},"",false,true,false);
            tab.Content=T(labels[i],14,active?Accent:Mute,true);
            tab.Background=B(active?"#322D48":"#08C2B2FF");
            tab.BorderThickness=new Thickness(1);
            tab.BorderBrush=B(active?"#80C2B2FF":"#33C2B2FF");
            tab.Padding=Pad(13,8);tab.Margin=new Thickness(0,0,7,0);tabsRow.Children.Add(tab);
        }
        Add(tabsRow,17);
        if(vpnTabPart==0)ServersPage(group);
        else if(vpnTabPart==1)SubscriptionsPage();
        else if(vpnTabPart==3)PingSettings();
        else if(vpnTabPart==4)VpnApplications();
        else VpnSettings();
        if(VpnOn)Add(T("Чтобы выбрать другой сервер или изменить настройки, сначала отключите VPN. Сворачивание в трей сохраняет подключение.",13,Mute),12);
    }
    Button AddVpnButton(string caption){
        var b=Btn(caption,ImportDialog,"add",true);b.IsEnabled=VpnEditable;return b;
    }
    void ServersPage(VpnGroup group){
        if(group==null){
            var box=Stack(T("С чего начать",17,Fg,true),
                Below(T("Вставьте ключ или несколько HTTPS-ссылок на подписки, каждую с новой строки. AVEN соберёт серверы в один список.",14,Mute),7));
            var paste=Btn("Вставить из буфера",()=>OpenImport(true),"copy");paste.IsEnabled=VpnEditable;
            Add(Card(Pair(box,paste)),12);
            Add(T("Поддерживаются VLESS, VMess, Trojan, Shadowsocks, Hysteria2 и TUIC.",13,Mute),13);
            return;
        }
        var find=Input("");find.Tag="Подписка, страна или сервер";find.MaxLength=160;
        string[] visible=new string[0];string selectedCountry=null;
        pingAction=Btn("Пинг",()=>{if(pingJob!=null)CancelPings();else BeginPings(visible,find.Text.Trim()!=""||selectedCountry!=null);},"Мониторинг");
        pingAction.Padding=Pad(12,9);UpdatePingAction();
        Add(Pair(Pair(find,pingAction,9),AddVpnButton("Добавить"),9),12);
        var sort=Combo(new[]{"Сначала избранные","По пингу ↑","По пингу ↓","По странам","По названию","Как в подписке"},vpn.ServerSort,184);
        var summary=VpnText("",13,Mute,true);
        var pingOptions=TinyButton("Настройки","Настройки пинга",()=>{pingReturn=0;vpnTabPart=3;DrawVpn();});
        Action show=null;
        var countryGroups=vpn.Groups.SelectMany(g=>g.Links).Select(ServerRow).GroupBy(r=>r.Code)
            .OrderBy(g=>g.Key=="").ThenBy(g=>g.First().Country).ToArray();
        var countryMenu=Btn("",()=>{
            var choices=new List<Command>{new Command("Все страны","network",()=>{selectedCountry=null;show();})};
            foreach(var region in countryGroups){
                string code=region.Key;
                string label=(code==""?"Страна не указана":VpnFlags.Names[code])+"  ·  "+region.Count();
                choices.Add(new Command(label,"",()=>{selectedCountry=code;show();}){FlagCode=code});
            }
            Popup("Страны в подписках",choices,true);
        },"",false,false,false);
        countryMenu.Padding=Pad(12,9);countryMenu.MaxWidth=206;countryMenu.ToolTip="Выбрать страну";
        Add(Pair(Pair(countryMenu,summary,12,true),H(sort,pingOptions),7),9);
        var list=new Grid{Background=Brushes.Transparent};
        bool favoritesMoved=false;
        Action favoriteChanged=()=>{favoritesMoved=vpn.ServerSort==0;};
        Add(Card(list,10,9),10);
        var collapsed=new HashSet<int>();
        // Keep one document scrollbar, with a small buffer of controls around the visible rows.
        var slots=new List<Func<FrameworkElement>>();
        const int rowHeight=38;
        int first=-1,last=-1;
        Action paint=()=>{
            int start=0,count=20;
            if(list.IsArrangeValid&&list.ActualHeight>0&&scroll.ViewportHeight>0){
                start=Math.Max(0,(int)(-list.TranslatePoint(new Point(),scroll).Y/rowHeight));
                count=(int)Math.Ceiling(scroll.ViewportHeight/rowHeight)+1;
            }
            start=Math.Min(start,Math.Max(0,slots.Count-count));
            if(first>=0&&first<=start&&last>=Math.Min(slots.Count,start+count))return;
            first=Math.Max(0,start-10);last=Math.Min(slots.Count,start+count+10);
            list.Children.Clear();pingWidgets.Clear();
            for(int i=first;i<last;i++){
                var item=slots[i]();
                item.VerticalAlignment=VerticalAlignment.Top;item.Height=rowHeight;item.Margin=new Thickness(0,i*rowHeight,0,0);
                list.Children.Add(item);
            }
        };
        show=()=>{
            favoritesMoved=false;
            string query=find.Text.Trim();
            var items=new List<string>();
            slots.Clear();
            for(int j=0;j<vpn.Groups.Count;j++){
                int index=j;var feed=vpn.Groups[j];var stars=new HashSet<string>(feed.Stars);
                bool entire=feed.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
                var found=feed.Links.Select(ServerRow).Where(r=>(selectedCountry==null||r.Code==selectedCountry)&&
                    (entire||r.Search.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0));
                switch(vpn.ServerSort){
                    case 0:found=found.OrderByDescending(r=>index==vpn.Group&&r.Key==feed.Selected).ThenByDescending(r=>stars.Contains(r.Key));break;
                    case 1:case 2:found=found.OrderBy(r=>PingRank(r.Key,vpn.ServerSort==2));break;
                    case 3:found=found.OrderBy(r=>r.Country=="").ThenBy(r=>r.Country).ThenBy(r=>r.Name);break;
                    case 4:found=found.OrderBy(r=>r.Name);break;
                }
                var matches=found.ToArray();
                if(matches.Length==0)continue;
                items.AddRange(matches.Select(m=>m.Key));
                bool folded=query==""&&selectedCountry==null&&collapsed.Contains(index);
                slots.Add(()=>{
                    var title=VpnText(feed.Name,13.5,Accent,true);
                    var arrow=IconShape(folded?"arrow":"countryList",Accent,16);
                    var number=T("Серверы  ·  "+matches.Length,12,Mute,true);
                    var header=Btn("",()=>{
                        if(query!=""||selectedCountry!=null)return;
                        if(!collapsed.Remove(index))collapsed.Add(index);show();
                    },"",false,true,false);
                    header.ToolTip=query!=""?feed.Name:folded?"Развернуть список":"Свернуть список";
                    header.HorizontalContentAlignment=HorizontalAlignment.Stretch;header.Padding=Pad(10,6);
                    header.Background=B("#2B283D");
                    header.Content=Pair(Pair(arrow,title,6,true),number);
                    return header;
                });
                if(folded)continue;
                if(feed.Plan.Visible())slots.Add(()=>new Border{Child=PlanLine(feed),Padding=Pad(10,0)});
                foreach(var match in matches){
                    var entry=match;
                    slots.Add(()=>ServerItem(index,entry,show,favoriteChanged));
                }
                if(feed.Skipped>0&&query==""&&selectedCountry==null)slots.Add(()=>T("Пропущено при импорте  ·  "+feed.Skipped,13,Amber));
            }
            visible=items.Distinct().ToArray();
            string countryName=selectedCountry==null?"Все страны  ·  "+countryGroups.Count(c=>c.Key!=""):
                selectedCountry==""?"Без страны":VpnFlags.Names[selectedCountry];
            var current=VpnText(countryName,13.5,Fg,true);current.MaxWidth=119;
            var down=IconShape("countryList",Mute,15);down.Margin=new Thickness(10,0,0,0);
            if(selectedCountry==null)countryMenu.Content=H(current,down);
            else{current.Margin=new Thickness(8,0,0,0);countryMenu.Content=H(Flag(selectedCountry),current,down);}
            summary.Text="Серверы  ·  "+items.Count;
            if(slots.Count==0)slots.Add(()=>T("Серверы не найдены.",14,Mute));
            first=-1;last=-1;list.Height=slots.Count*rowHeight;paint();
        };
        // Keep the clicked row under the pointer while marking several servers.
        list.MouseLeave+=delegate{if(favoritesMoved&&body.IsAncestorOf(list))show();};
        list.IsKeyboardFocusWithinChanged+=delegate{
            if(favoritesMoved&&!list.IsKeyboardFocusWithin&&!list.IsMouseOver&&body.IsAncestorOf(list))show();
        };
        find.TextChanged+=delegate{show();};
        sort.IsEnabled=VpnReady;
        sort.SelectionChanged+=delegate{if(!initial&&sort.SelectedIndex>=0)Safe(()=>{SavePingSetting(v=>v.ServerSort=sort.SelectedIndex);show();});};
        afterPings=()=>{if(vpn.ServerSort==1||vpn.ServerSort==2)show();};
        vpnScroll=(o,e)=>{if(e.OriginalSource==scroll)paint();};
        scroll.ScrollChanged+=vpnScroll;
        show();
    }
    ScrollChangedEventHandler vpnScroll;
    void PaintVpnFavorite(Button button,string name,bool selected,bool animate){
        var icon=FavoriteIcon(button,selected);
        button.ToolTip=selected?"Убрать из избранного":"Добавить в избранное";
        System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip+" · "+name);
        if(!animate||sim||!prefs.Motion)return;
        var scale=new ScaleTransform(1,1);
        icon.RenderTransformOrigin=new Point(.5,.5);icon.RenderTransform=scale;
        var pulse=new System.Windows.Media.Animation.DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(210)){
            EasingFunction=new System.Windows.Media.Animation.BackEase{Amplitude=1.6,EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}};
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,pulse);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty,pulse);
    }
    FrameworkElement ServerItem(int index,ServerLabel entry,Action show,Action favoriteChanged){
        bool picked=index==vpn.Group&&entry.Key==vpn.Current().Selected;
        var b=Btn("",()=>{
            if(picked||!VpnEditable)return;
            SaveVpn(x=>x.Pick(index,entry.Key),false);show();vpnName.Text=entry.Name;
        },"",false,true,false);
        var main=VpnText(entry.Name,13.5,picked?Mint:Fg,true);
        b.ToolTip=entry.Name+"  ·  "+(entry.Xhttp?"Xray / XHTTP":"sing-box");
        var status=new Border{Width=17,Margin=new Thickness(7,0,0,0),Child=picked?IconShape("check",Mint,16):null};
        b.Content=Pair(Pair(Flag(entry.Code,true),main,10,true),H(entry.Xhttp?T("XHTTP",10.5,Mute,true):null,status),6);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=Pad(10,7);
        b.IsEnabled=VpnEditable||picked;b.Opacity=1;
        if(picked)b.Background=B("#25343A");
        Button fav=null;
        fav=Btn("",()=>{
            bool added=ToggleVpnFavorite(index,entry.Key);
            PaintVpnFavorite(fav,entry.Name,added,true);
            favoriteChanged();
        },"",false,true,false);
        fav.Width=36;fav.Height=34;fav.Padding=new Thickness(0);fav.IsEnabled=VpnReady;
        PaintVpnFavorite(fav,entry.Name,vpn.Groups[index].Stars.Contains(entry.Key),false);
        if(!fav.IsEnabled){
            fav.ToolTip="Дождитесь завершения операции.";
            ToolTipService.SetShowOnDisabled(fav,true);
        }
        var more=TinyButton("Настройки","Действия с сервером",()=>NodeActions(index,entry.Key));
        more.IsEnabled=VpnEditable;more.Content=T("⋯",18,Mute,true);more.Padding=Pad(8,4);
        return Pair(b,H(fav,PingCell(entry.Key),more),5);
    }
    void NodeActions(int index,string key){
        var actions=new List<Command>();
        actions.Add(new Command("Проверить через VPN","Мониторинг",()=>{CancelPings();BeginPings(new[]{key},true);}));
        actions.Add(new Command("Выбрать страну","network",()=>ChooseFlag(key)));
        actions.Add(new Command("Копировать ключ сервера","copy",()=>{
            if(Confirm("Скопировать приватный ключ? Другие приложения и журнал буфера могут его прочитать.")){
                Clipboard.SetText(key);Notify("Ключ скопирован.");
            }
        }));
        actions.Add(new Command("Удалить сервер из списка","close",()=>{
            if(!Confirm("Удалить этот сервер из AVEN? При обновлении подписки он может появиться снова."))return;
            SaveVpn(x=>x.DropServer(index,key));
        }));
        Popup("Действия с сервером",actions,false);
    }
    TextBlock vpnName;

    void EditFeedName(StackPanel card,int index,VpnGroup group){
        if(!VpnEditable)return;
        if(card.Children.Count>1){card.Children.RemoveAt(1);return;}
        var input=Input(group.CustomName());input.MaxLength=72;input.Tag=group.DefaultName();
        input.TextWrapping=TextWrapping.NoWrap;
        Action save=()=>SaveVpn(book=>book.Groups[index].Rename(input.Text));
        Action cancel=()=>card.Children.RemoveAt(1);
        input.KeyDown+=(o,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;Safe(save);}
            if(e.Key==Key.Escape){e.Handled=true;cancel();}
        };
        var actions=H(TinyButton("check","Сохранить название",save),TinyButton("close","Отменить",cancel));
        card.Children.Add(Below(Stack(Pair(input,actions,6),
            Below(T("Очистите поле, чтобы брать название из подписки.",13,Mute),6)),12));
        input.Focus();input.SelectAll();
    }

    void SubscriptionsPage(){
        Add(FeedOptions(false),12);
        var add=AddVpnButton("Добавить");
        var auto=Switch(vpn.Auto,v=>SaveVpn(x=>x.Auto=v,false));auto.IsEnabled=VpnEditable;
        Add(Card(Pair(Row("Автообновление","Раз в 12 часов, пока VPN отключён.",auto),add,22),17,14),12);
        if(vpn.Groups.Count==0)Add(T("Здесь появятся подписки и добавленные вручную ключи.",14,Mute),16);
        foreach(var g in vpn.Groups){
            var current=g;int index=vpn.Groups.IndexOf(g);
            var buttons=H();
            var content=Stack();
            if(g.Url!=""){
                buttons.Children.Add(TinyButton("edit","Изменить название",()=>EditFeedName(content,index,current)));
                var update=TinyButton("Обновления","Обновить подписку",()=>ImportVpn(current.Url,""));
                buttons.Children.Add(update);
                var copy=TinyButton("copy","Скопировать приватную ссылку",()=>{
                    if(Confirm("Скопировать ссылку с ключом доступа? Другие приложения и журнал буфера могут её прочитать.")){
                        Clipboard.SetText(current.Url);Notify("Ссылка скопирована.");
                    }
                });
                buttons.Children.Add(copy);
            }
            var drop=TinyButton("close","Удалить группу",()=>{
                if(!Confirm("Удалить группу «"+current.Name+"» и её серверы из AVEN?"))return;
                SaveVpn(x=>x.DropGroup(index));
            });
            buttons.Children.Add(drop);buttons.IsEnabled=VpnEditable;
            string time=new DateTime(g.Updated,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy  HH:mm");
            var text=Stack(VpnText(g.Title(),15,Fg,true),Below(T((g.Url==""?"Добавлено":"Обновлено")+"  ·  "+time,13,Mute),4));
            var servers=g.Links.Select(ServerRow).ToList();
            int countries=servers.Select(row=>row.Code).Where(code=>code!="").Distinct().Count();
            int xhttp=servers.Count(row=>row.Xhttp);
            text.Children.Add(Below(T("Страны  ·  "+countries+"      XHTTP  ·  "+xhttp+"      Остальные  ·  "+(servers.Count-xhttp),13,Accent),4));
            if(!g.Plan.Visible()&&g.Usage!="")text.Children.Add(Below(T(g.Usage,13,Mint),4));
            content.Children.Add(Stack(Pair(text,buttons),g.Plan.Visible()?Below(PlanLine(g),10):null));
            Add(Card(content,17,14),10);
        }
        Add(T("Ключи и ссылки хранятся в зашифрованном виде в вашей учётной записи Windows.",13,Mute),13);
    }
    void VpnSettings(){
        Add(FeedOptions(true),12);
        StartupSettings();
        var box=Stack();
        if(!vpn.Tunnel){
            var use=Switch(vpn.Windows,v=>SaveVpn(x=>x.Windows=v));
            box.Children.Add(Row("Прокси Windows","На время подключения направлять через VPN приложения, которые учитывают системный прокси.",use));
            box.Children.Add(Rule());
            var port=Input(vpn.Port.ToString());port.Width=87;port.MaxLength=5;
            Action save=()=>{
                int n;
                Data.Check(int.TryParse(port.Text.Trim(),out n)&&n>=1024&&n<65536,"Допустимые порты от 1024 до 65535.");
                SaveVpn(x=>x.Port=n);Notify("Порт сохранён.");
            };
            port.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Safe(save);}};
            string details=VpnOn?"Текущий адрес  ·  127.0.0.1:"+vpnRun.ProxyPort:
                "Если порт занят, AVEN подберёт свободный на время подключения.";
            box.Children.Add(Row("Предпочитаемый порт",details,H(port,TinyButton("save","Сохранить порт",save))));
        }else{
            int[] sizes={1280,1360,1400,1420,1500};
            var mtu=Combo(sizes.Select(v=>v.ToString()).ToArray(),Array.IndexOf(sizes,vpn.MTU),135);
            mtu.SelectionChanged+=delegate{if(!initial&&mtu.SelectedIndex>=0)Safe(()=>SaveVpn(v=>v.MTU=sizes[mtu.SelectedIndex],false));};
            box.Children.Add(Row("MTU","Размер пакетов виртуального адаптера.",mtu));box.Children.Add(Rule());
            var dns=Combo(new[]{"Cloudflare","Google"},vpn.Dns,135);
            dns.SelectionChanged+=delegate{if(!initial&&dns.SelectedIndex>=0)Safe(()=>SaveVpn(v=>v.Dns=dns.SelectedIndex,false));};
            box.Children.Add(Row("DNS для туннеля","DNS через HTTPS внутри VPN. Адрес сервера определяется напрямую.",dns));
        }
        box.Children.Add(Rule());
        box.Children.Add(Row("Локальная сеть напрямую","Для частных IP-адресов использовать прямое соединение.",Switch(vpn.Local,v=>SaveVpn(x=>x.Local=v,false))));
        box.IsEnabled=VpnEditable;Add(Card(box),12);
    }
    void ImportDialog(){OpenImport(false);}
    void OpenImport(bool pasteNow){
        if(!VpnEditable)return;
        if(closeModal!=null)closeModal();
        var name=Input("");name.MaxLength=64;name.Tag="Оставьте пустым, чтобы взять название из подписки";
        var secret=new PasswordBox{FontSize=14,Height=40,Foreground=B(Fg),Background=Brushes.Transparent,BorderThickness=new Thickness(0),
            Padding=Pad(12,9),CaretBrush=B(Accent),VerticalContentAlignment=VerticalAlignment.Center,MaxLength=65535};
        var wrap=new Border{Child=secret,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),BorderBrush=B("#665A8F"),Background=B("#1B1B1F")};
        var info=T("Можно вставить несколько ссылок на подписки или несколько ключей. Каждая запись — на новой строке.",13,Mute);
        string multi=null;
        secret.PasswordChanged+=delegate{multi=null;};
        Action<string> put=raw=>{
            var data=raw.Trim();
            if(data==""||data.Length>2000000){info.Text="Буфер пуст или текст слишком большой.";return;}
            secret.Password="";multi=data;
            if(data.Length<65535&&data.IndexOfAny(new[]{'\n','\r'})<0){secret.Password=data;secret.SelectAll();}
            else{secret.Password="********";multi=data;}
            try{
                var sources=VpnFeed.Sources(data);
                info.Text=sources.Length>1?"Подписок к загрузке  ·  "+sources.Length:"Вставлено из буфера. Данные скрыты.";
            }catch{info.Text="Проверьте список. Вставляйте ссылки отдельно от ключей, до 24 подписок.";}
        };
        Action paste=()=>put(Clipboard.GetText());
        DataObject.AddPastingHandler(secret,(o,e)=>{
            if(!e.DataObject.GetDataPresent(DataFormats.UnicodeText))return;
            string data=e.DataObject.GetData(DataFormats.UnicodeText) as string;
            if(data==null||data.IndexOfAny(new[]{'\n','\r'})<0)return;
            e.CancelCommand();put(data);
        });
        Action accept=()=>{
            string data=multi??secret.Password;string caption=name.Text.Trim();
            if(string.IsNullOrWhiteSpace(data)){info.Text="Вставьте URL подписки или ключ.";secret.Focus();return;}
            closeModal();ImportVpn(data,caption);
        };
        var line=Pair(wrap,Btn("Вставить",paste,"copy"),8);
        var buttons=Pair(T("Ключ доступен только в текущей учётной записи Windows.",12,Mute),Btn("Импортировать",accept,"add",true),16);
        var content=Stack(Pair(T("Добавить серверы",20,Fg,true),TinyButton("close","Закрыть",()=>closeModal())),
            Below(Captioned("Название группы  ·  необязательно",name),13),
            Below(Captioned("HTTPS-ссылки на подписки или ключи",line),15),Below(info,8),Rule(),buttons);
        var card=Card(content,24,20);card.Width=512;card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Center;
        modal=new Grid{Background=B("#B5080910")};Grid.SetColumnSpan(modal,3);modal.Children.Add(card);shell.Children.Add(modal);
        shell.Children[0].IsEnabled=shell.Children[1].IsEnabled=false;
        closeModal=()=>{
            secret.Clear();multi=null;shell.Children.Remove(modal);modal=null;closeModal=null;
            shell.Children[0].IsEnabled=shell.Children[1].IsEnabled=true;
        };
        modal.MouseLeftButtonDown+=(o,e)=>{if(e.OriginalSource==modal)closeModal();};
        modal.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Safe(accept);}};
        secret.Focus();if(pasteNow)Safe(paste);Appear(card);
    }
}
}
