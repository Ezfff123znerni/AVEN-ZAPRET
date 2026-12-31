using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Aven {
partial class Main {
    int pingReturn=2;
    static readonly string[] PingMethods={"ICMP","TCP","HTTP GET","HTTP HEAD"};
    static readonly string[] PingStyles={"Цифры","Шкала","Оба","Точки"};
    FrameworkElement Choices(string[] names,int selected,Action<int> change){
        var line=new UniformGrid{Rows=1,Columns=names.Length};
        for(int i=0;i<names.Length;i++){
            int index=i;
            var button=Btn("",()=>{if(index!=selected)change(index);},"",false,false,false);
            button.Content=T(names[i],14,selected==index?Accent:Mute,selected==i);
            button.Padding=Pad(6,9);button.Margin=new Thickness(3,0,3,0);
            button.Background=B(selected==i?"#39324E":"#1A1A23");
            button.BorderBrush=B(selected==i?Accent:Line);
            line.Children.Add(button);
        }
        return line;
    }
    void VpnApplications(){
        var titleLine=T("VPN по приложениям",17,Fg,true);
        var mode=Choices(new[]{"Все","Только выбранные","Кроме выбранных"},vpn.AppMode,
            i=>SaveVpn(v=>{v.AppMode=i;if(i!=0)v.Tunnel=true;}));
        string text=vpn.AppMode==0?"Все приложения используют VPN. Выберите правило, чтобы разделить трафик.":
            vpn.AppMode==1?"Выбранные приложения идут через VPN. Остальные подключения идут напрямую.":
            "Выбранные приложения подключаются напрямую. Остальные используют VPN.";
        var box=Stack(titleLine,Below(mode,14),Below(T(text,13,Mute),12));
        if(!vpn.Tunnel){
            var select=Btn("Включить туннель",()=>SaveVpn(v=>v.Tunnel=true),"VPN");
            box.Children.Add(Rule());box.Children.Add(Row("Правила работают в туннеле","В режиме прокси список приостановлен.",select));
        }
        box.IsEnabled=VpnEditable;Add(Card(box,18,16),12);
        if(vpn.AppMode!=0||vpn.Apps.Count!=0)new ExclusionsView(this,true).Build(RunningAppPaths);
    }
    FrameworkElement FeedOptions(bool transport){
        var format=Combo(new[]{"Авто · оба списка","v2rayN","Стандартный"},vpn.FeedMode,180);
        format.SelectionChanged+=delegate{
            if(!initial&&format.SelectedIndex>=0)Safe(()=>{
                SaveVpn(b=>b.FeedMode=format.SelectedIndex,false);
                Notify("Формат сохранён. Нажмите «Обновить все», чтобы загрузить список.");
            });
        };
        var update=Btn("Обновить все",RefreshAllFeeds,"Обновления");
        update.Margin=new Thickness(8,0,0,0);update.Padding=Pad(11,9);
        update.Visibility=vpn.Groups.Any(g=>g.Url!="")?Visibility.Visible:Visibility.Collapsed;
        var box=Stack(Row("Формат подписок","Авто объединяет два ответа провайдера без повторов.",H(format,update)));
        if(transport){
            var protocol=Combo(new[]{"Авто · из подписки","HTTP/2","HTTP/3"},vpn.XhttpMode,180);
            protocol.SelectionChanged+=delegate{
                if(!initial&&protocol.SelectedIndex>=0)Safe(()=>{
                    SaveVpn(b=>b.XhttpMode=protocol.SelectedIndex,false);
                    CancelPings();ClearPingHistory();
                });
            };
            box.Children.Add(Rule());
            box.Children.Add(Row("Xray · XHTTP","Для серверов с TLS. HTTP/3 требует поддержки на сервере. REALITY использует настройки подписки.",protocol));
        }
        box.IsEnabled=VpnEditable;return Card(box,18,14);
    }
    void StartupSettings(){
        var refresh=Switch(vpn.RefreshOnStart,on=>SavePingSetting(v=>v.RefreshOnStart=on));
        var test=Switch(vpn.PingOnStart,on=>SavePingSetting(v=>v.PingOnStart=on));
        var options=Btn("Настроить",()=>{pingReturn=2;vpnTabPart=3;DrawVpn();},"Настройки");
        var box=Stack(Row("Обновлять при запуске","Обновлять подписки при старте приложения.",refresh),Rule(),
            Row("Пинг при запуске","Проверять задержку всех серверов после обновления подписок.",test),Rule(),
            Row("Настройки пинга",PingMethods[vpn.PingMethod]+"  ·  "+PingStyles[vpn.PingStyle]+
                (vpn.PingMinutes==0?"  ·  Вручную":"  ·  Каждые "+vpn.PingMinutes+" мин"),options));
        box.IsEnabled=VpnReady;Add(Card(box,19,15),12);
    }
    void PingSettings(){
        var back=Btn("←   Настройки пинга",()=>{vpnTabPart=pingReturn;DrawVpn();},"",false,true);
        back.HorizontalAlignment=HorizontalAlignment.Left;
        back.Padding=Pad(4,6);back.FontSize=17;
        var sample=Signal(53,vpn.PingStyle,"53ms");sample.Margin=new Thickness(0,0,16,0);
        Add(Pair(back,sample),13);
        var methods=Choices(PingMethods,vpn.PingMethod,i=>{SavePingSetting(v=>v.PingMethod=i);DrawVpn();});
        var styles=Choices(PingStyles,vpn.PingStyle,i=>{SavePingSetting(v=>v.PingStyle=i);DrawVpn();});
        int[] periods={0,1,3,5,10,15,30,60};
        var every=Combo(periods.Select(p=>p==0?"Выключена":p+" мин").ToArray(),Array.IndexOf(periods,vpn.PingMinutes),146);
        every.SelectionChanged+=delegate{if(!initial&&every.SelectedIndex>=0)Safe(()=>SavePingSetting(v=>v.PingMinutes=periods[every.SelectedIndex]));};
        var input=Input(vpn.TestUrl);input.MaxLength=2048;
        Action apply=()=>{
            var text=input.Text.Trim();
            Data.Check(VpnDelay.ValidUrl(text),"Укажите полный HTTP- или HTTPS-адрес без логина, пароля и фрагмента.");
            SavePingSetting(v=>v.TestUrl=text);Notify("Тестовый адрес сохранён.");
        };
        input.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){e.Handled=true;Safe(apply);}};
        var edit=Pair(input,H(TinyButton("Обновления","Вернуть стандартный адрес",()=>{input.Text=VpnBook.DefaultTestUrl;apply();}),
                              TinyButton("save","Сохранить адрес",apply)),6);
        var metric=Stack(Captioned("ЧТО ПОКАЗЫВАТЬ В СПИСКЕ",methods));
        if(vpn.PingMethod>=2){
            var first=Switch(vpn.PingFirst,on=>{SavePingSetting(v=>v.PingFirst=on);DrawVpn();});
            metric.Children.Add(Below(Row("Показывать первый ответ",vpn.PingFirst?
                "Время до ответа сайта, включая установку соединения через VPN.":
                "После подключения берём медиану трёх запросов через VPN. Первый ответ виден при наведении.",first),14));
        }else{
            string hint=vpn.PingMethod==1?"Время подключения к TCP-порту сервера.":"Время ответа сервера на ICMP. Сервер может блокировать такие запросы.";
            metric.Children.Add(Below(T(hint+" Сначала проверяем, что через VPN открывается тестовый сайт.",13,Mute),10));
        }
        var pane=Stack(metric,Below(Captioned("ОТОБРАЖЕНИЕ ПИНГА",styles),16),
            Below(Captioned("ТЕСТОВЫЙ URL  ·  ЧЕРЕЗ VPN",edit),16),Rule(),
            Row("Автопроверка пинга","Новые проверки запускаются, пока открыт список серверов.",every));
        pane.IsEnabled=VpnReady;
        Add(Card(pane,17,15),8);
        Add(T("TCP и ICMP измеряют задержку до сервера. HTTP GET и HEAD измеряют время ответа сайта через VPN.",13,Mute),12);
    }
}
}
