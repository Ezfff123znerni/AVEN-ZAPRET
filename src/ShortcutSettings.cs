using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aven {
partial class Main {
    Action<int> recordShortcut;
    Action confirmShortcut;
    bool shortcutDetails;

    static FrameworkElement KeyCaps(int code,bool large){
        var row=H();
        foreach(string name in ShortcutKey.Parts(code)){
            if(row.Children.Count!=0){
                var plus=T("+",large?17:13,Mute);
                plus.Margin=Pad(large?9:5,0);
                row.Children.Add(plus);
            }
            row.Children.Add(new Border{
                Child=T(name,large?17:13.5,"#E1DAFF",true),Padding=Pad(large?14:9,large?8:4),
                CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1,1,1,2),
                Background=B("#38344B"),BorderBrush=B("#605779")
            });
        }
        return row;
    }

    void ShortcutSettings(){
        Section("Горячие клавиши");
        var rows=Stack(T("Работают во всех приложениях, пока AVEN открыт или свёрнут в трей.",13,Mute));
        var extra=Stack();
        foreach(var action in ShortcutKey.Actions){
            bool main=action==ShortcutAction.ToggleZapret||action==ShortcutAction.ToggleVpn;
            var section=main?rows:extra;
            string titleText=ShortcutKey.Title(action);
            string icon=action==ShortcutAction.ToggleZapret?"power":"VPN";
            FrameworkElement label=main?(FrameworkElement)Pair(IconShape(icon,Accent,19),T(titleText,15,Fg,true),11,true):T(titleText,14);
            Action render=null;
            var set=Btn("",()=>EditShortcut(action,render),"",false,true,false);
            set.Padding=Pad(9,5);
            set.Height=40;set.MinWidth=123;
            var clear=TinyButton("close","Снять сочетание",()=>{
                if(shortcuts==null){Notify("Горячие клавиши недоступны. Перезапустите AVEN.",true);return;}
                string reason=shortcuts.Assign(action,0);
                if(reason!=null){Notify(reason,true);return;}
                render();set.Focus();
            });
            AutomationProperties.SetName(clear,"Снять сочетание для «"+titleText+"»");
            render=()=>{
                int code;
                bool assigned=prefs.Shortcuts.TryGetValue(action.ToString(),out code)&&code!=0;
                bool valid=assigned&&ShortcutKey.Error(code)==null;
                bool unavailable=assigned&&(!valid||shortcuts==null||!shortcuts.Active(action));
                string caption=valid?string.Join(" + ",ShortcutKey.Parts(code)):"Назначить";
                set.Content=valid?KeyCaps(code,false):Caption("Назначить","add",Accent,13);
                set.Background=B(valid?"#002B293E":"#2E2B41");
                set.ToolTip=unavailable?"Сочетание недоступно. Нажмите для замены.":"Изменить сочетание";
                set.BorderBrush=B(unavailable?Amber:"#594F73");
                set.BorderThickness=new Thickness(unavailable||!assigned?1:0);
                clear.Visibility=assigned?Visibility.Visible:Visibility.Collapsed;
                AutomationProperties.SetName(set,titleText+", "+caption);
            };
            render();
            var row=Pair(label,H(set,clear));
            if(section.Children.Count>0)section.Children.Add(new Border{Background=B(Line),Height=1,Margin=Pad(0,8)});
            section.Children.Add(row);
        }
        Action update=null;
        var expand=Btn("",()=>{shortcutDetails=!shortcutDetails;update();},"",false,true,false);
        expand.HorizontalAlignment=HorizontalAlignment.Left;
        expand.Padding=Pad(0,5);
        update=()=>{
            extra.Visibility=shortcutDetails?Visibility.Visible:Visibility.Collapsed;
            expand.Content=Caption(shortcutDetails?"Свернуть":"Ещё действия",shortcutDetails?"countryList":"arrow",Accent,13);
        };
        update();
        rows.Children.Add(Below(extra,14));rows.Children.Add(Below(expand,9));
        Add(Card(rows,19,15));
    }

    void CaptureShortcut(KeyEventArgs e){
        Key key=e.Key==Key.System?e.SystemKey:e.Key;
        ModifierKeys mods=Keyboard.Modifiers;
        if(mods==ModifierKeys.None&&key==Key.Tab)return;
        e.Handled=true;
        if(e.IsRepeat)return;
        if(key==Key.Escape){closeModal();return;}
        if(key==Key.Enter&&mods==ModifierKeys.None){confirmShortcut();return;}
        if(key==Key.LeftCtrl||key==Key.RightCtrl||key==Key.LeftAlt||key==Key.RightAlt||
           key==Key.LeftShift||key==Key.RightShift||key==Key.LWin||key==Key.RWin)return;
        recordShortcut(ShortcutKey.Encode(mods,key));
    }

    void EditShortcut(ShortcutAction action,Action render){
        if(modal!=null)return;
        if(shortcuts==null){Notify("Горячие клавиши недоступны. Перезапустите AVEN.",true);return;}
        string name=ShortcutKey.Title(action);
        int selected=0;
        var prompt=T("Нажмите сочетание",16,Accent,true);
        prompt.HorizontalAlignment=HorizontalAlignment.Center;
        var field=Card(prompt);
        field.Background=B("#191923");field.BorderBrush=B("#8172AC");field.Height=86;
        var hint=T("Например, Ctrl + F8 или Ctrl + Shift + V",13,Mute);
        var cancel=Btn("Отмена",()=>closeModal(),"",false,true);
        var save=Btn("Сохранить",()=>confirmShortcut(),"check",true);
        save.IsEnabled=false;save.Margin=new Thickness(8,0,0,0);
        var buttons=H(cancel,save);buttons.HorizontalAlignment=HorizontalAlignment.Right;
        var card=Card(Stack(Pair(T(name,18,Fg,true),TinyButton("close","Закрыть",()=>closeModal())),
            Below(T("Удерживайте одну или две клавиши из Ctrl, Alt, Shift, Win и нажмите ещё одну клавишу.",14,Mute),8),
            Below(field,16),Below(hint,10),Below(buttons,18)),22,20);
        card.Width=490;card.HorizontalAlignment=HorizontalAlignment.Center;
        card.VerticalAlignment=VerticalAlignment.Center;card.BorderBrush=B("#49495C");
        ShowOverlay(card);
        KeyboardNavigation.SetTabNavigation(modal,KeyboardNavigationMode.Cycle);
        var close=closeModal;
        EventHandler leave=delegate{if(recordShortcut!=null)closeModal();};
        closeModal=()=>{
            Deactivated-=leave;
            recordShortcut=null;confirmShortcut=null;
            close();
        };
        Deactivated+=leave;
        recordShortcut=code=>{
            selected=code;
            string reason=ShortcutKey.Error(code);
            var caps=KeyCaps(code,true);
            caps.HorizontalAlignment=HorizontalAlignment.Center;field.Child=caps;
            foreach(var other in ShortcutKey.Actions)
                if(other!=action&&shortcuts.Saved(other)==code)reason="Уже назначено для «"+ShortcutKey.Title(other)+"».";
            save.IsEnabled=reason==null;
            hint.Text=reason??"Enter — сохранить     ·     Esc — отменить";
            hint.Foreground=B(reason==null?Mute:Amber);
        };
        confirmShortcut=()=>{
            if(!save.IsEnabled)return;
            string reason=shortcuts.Assign(action,selected);
            if(reason!=null){hint.Foreground=B(Amber);hint.Text=reason;return;}
            closeModal();render();
        };
        modal.Focusable=true;modal.Focus();Appear(card);
    }
}
}
