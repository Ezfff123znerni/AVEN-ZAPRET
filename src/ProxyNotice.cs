using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

namespace Aven {
partial class Main {
    const string ProxyTitle="В Windows включён ручной прокси";
    const string ProxyHint="Он может мешать работе Zapret. Отключение затронет и другие приложения.";
    const string ProxyButton="Отключить прокси";
    const string Amber="#FFD08B";
    readonly IManualProxy windowsProxy=new WindowsProxy();
    bool? proxyOn;
    bool proxyWorking,proxyDismissed;
    ProxyWatcher proxyWatcher;
    Border proxyBanner;
    Button proxyMainButton,proxyInfoButton,proxyPopupButton;
    TextBlock proxyInfo;
    Forms.ToolStripMenuItem proxyMenu;
    Window proxyPopup;
    DateTime popupUntil;

    void WatchProxy(){
        if(sim)return;
        proxyWatcher=new ProxyWatcher(WindowsProxy.OpenKey,value=>{
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(new Action(()=>{if(!quitting)Safe(()=>ProxyChanged(value));}));
        });
    }
    void StopWatchingProxy(){
        if(proxyWatcher!=null){proxyWatcher.Dispose();proxyWatcher=null;}
        HideProxyPopup();
    }
    void ProxyChanged(bool? enabled){
        if(proxyOn==enabled)return;
        proxyOn=enabled;
        if(enabled==false)proxyDismissed=false;
        RefreshProxy();
        if(enabled!=true){HideProxyPopup();return;}
        if(proxyWorking||proxyDismissed)return;
        if(WindowShown&&!mini)Appear(proxyBanner);
        if(!sim&&!prefs.Quiet&&(!WindowShown||mini||!IsActive))ShowProxyPopup();
    }
    void DismissProxy(){
        proxyDismissed=true;HideProxyPopup();RefreshProxy();
    }
    void RefreshProxy(){
        bool enabled=proxyOn==true;
        if(proxyBanner!=null)proxyBanner.Visibility=enabled&&!proxyDismissed?Visibility.Visible:Visibility.Collapsed;
        if(proxyMenu!=null){proxyMenu.Visible=enabled;proxyMenu.Enabled=!proxyWorking;}
        foreach(var b in new[]{proxyMainButton,proxyPopupButton,proxyInfoButton}){
            if(b==null)continue;
            b.IsEnabled=enabled&&!proxyWorking;
            b.Content=proxyWorking?"Отключаю…":ProxyButton;
        }
        if(proxyInfo!=null){
            proxyInfo.Text=enabled?"Включён. Может мешать работе Zapret.":WindowsProxy.VpnEndpoint!=null?"Используется VPN в AVEN":proxyOn==false?"Выключен":"Не удалось определить состояние.";
            proxyInfo.Foreground=B(enabled?Amber:proxyOn==false?Mint:Mute);
        }
    }
    Button MakeProxyButton(){
        var button=Btn(ProxyButton,DisableWindowsProxy,"",true);
        button.Background=B(Amber);button.Padding=Pad(14,9);
        button.ToolTip="Выключить ручной прокси Windows для вашей учётной записи. Адрес, порт и исключения сохранятся.";
        return button;
    }
    Border BuildProxyBanner(bool popup){
        var icon=IconShape("warning",Amber,22);
        var heading=T(ProxyTitle,15,Amber,true);
        var help=T(ProxyHint,13,"#E2CFB5");
        var close=TinyButton("close","Скрыть до следующего включения прокси",DismissProxy);
        var action=MakeProxyButton();
        FrameworkElement content;
        if(popup){
            proxyPopupButton=action;
            action.HorizontalAlignment=HorizontalAlignment.Left;
            var brand=Pair(icon,T("AVEN ZAPRET",13,Amber,true),9,true);
            content=Stack(Pair(brand,close),Below(heading,9),Below(help,5),Below(action,16));
        }else{
            proxyMainButton=action;
            var message=Pair(icon,Stack(heading,Below(help,3)),13,true);
            close.Margin=new Thickness(7,0,0,0);
            content=Pair(message,H(action,close),12);
        }
        var card=Card(content,popup?19:16,popup?16:12);
        card.Background=B("#312A22");card.BorderBrush=B("#66513B");
        return card;
    }
    void ShowProxyPopup(){
        if(proxyPopup!=null||quitting)return;
        var area=SystemParameters.WorkArea;
        var popup=new Window{
            Width=Math.Min(387,area.Width-32),SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,
            WindowStartupLocation=WindowStartupLocation.Manual,ResizeMode=ResizeMode.NoResize,
            ShowActivated=false,ShowInTaskbar=false,Topmost=true,AllowsTransparency=true,
            Background=Brushes.Transparent,FontFamily=FontFamily,Foreground=Foreground,
            Title="AVEN ZAPRET · Прокси Windows",UseLayoutRounding=true
        };
        popup.Resources.MergedDictionaries.Add(Resources);
        popup.Content=BuildProxyBanner(true);
        popup.Left=area.Right-popup.Width-16;
        popup.Top=area.Bottom-232;
        popup.SizeChanged+=delegate{popup.Top=Math.Max(area.Top+10,area.Bottom-popup.ActualHeight-16);};
        popup.Closed+=delegate{if(proxyPopup==popup){proxyPopup=null;proxyPopupButton=null;}};
        proxyPopup=popup;popupUntil=DateTime.UtcNow.AddSeconds(16);
        popup.Show();
    }
    void HideProxyPopup(){if(proxyPopup!=null)proxyPopup.Close();}
    void CheckProxyPopup(){
        if(proxyPopup==null)return;
        if(prefs.Quiet||WindowShown&&!mini&&IsActive||
          DateTime.UtcNow>=popupUntil&&!proxyPopup.IsMouseOver&&!proxyWorking)HideProxyPopup();
    }
    void ProxyDiagnostic(){
        proxyInfo=T("",13,Mute);
        proxyInfoButton=MakeProxyButton();
        Add(Card(Pair(Stack(T("Ручной прокси Windows",15,Fg,true),Below(proxyInfo,4)),proxyInfoButton)),14);
        RefreshProxy();
    }
    async void DisableWindowsProxy(){
        if(sim||quitting||proxyWorking||proxyOn!=true)return;
        proxyWorking=true;RefreshProxy();
        try{
            bool changed=false;string failure=null;
            try{
                changed=await Task.Run(()=>ProxyAction.Disable(windowsProxy));
                if(changed)await Task.Delay(350);
                await Task.Run(()=>ProxyAction.Verify(windowsProxy));
            }catch(Exception e){failure=e.Message;}
            if(quitting)return;
            if(failure==null){
                ProxyChanged(false);
                Notify(changed?"Ручной прокси Windows отключён. Адрес и исключения сохранены.":"Прокси уже выключен.");
            }else{
                var current=await Task.Run(()=>windowsProxy.Enabled());
                if(quitting)return;
                ProxyChanged(current);HideProxyPopup();
                proxyDismissed=false;
                Notify("Не удалось отключить ручной прокси. "+failure,true);
            }
        }finally{
            proxyWorking=false;
            if(!quitting)RefreshProxy();
        }
    }
}
}

