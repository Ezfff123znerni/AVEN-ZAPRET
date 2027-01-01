using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Aven {
enum ShortcutAction {
    ToggleZapret,ToggleVpn,StartZapret,StopZapret,StartVpn,StopVpn,BestStrategy,ShowWindow
}

static class ShortcutKey {
    public static readonly ShortcutAction[] Actions=(ShortcutAction[])Enum.GetValues(typeof(ShortcutAction));
    public static string Title(ShortcutAction action){
        switch(action){
            case ShortcutAction.ToggleZapret:return "Включить / выключить Zapret";
            case ShortcutAction.ToggleVpn:return "Включить / выключить VPN";
            case ShortcutAction.StartZapret:return "Включить Zapret";
            case ShortcutAction.StopZapret:return "Выключить Zapret";
            case ShortcutAction.StartVpn:return "Включить VPN";
            case ShortcutAction.StopVpn:return "Выключить VPN";
            case ShortcutAction.BestStrategy:return "Найти лучший обход";
            case ShortcutAction.ShowWindow:return "Показать / скрыть AVEN";
            default:throw new ArgumentOutOfRangeException("action");
        }
    }

    // WM_HOTKEY packs the virtual key in the high word and modifiers in the low word.
    public static int Encode(ModifierKeys modifiers,Key key){
        return (KeyInterop.VirtualKeyFromKey(key)<<16)|(int)modifiers;
    }
    public static string Error(int code){
        int modifiers=code&0xffff;
        int count=Enumerable.Range(0,4).Count(bit=>(modifiers&(1<<bit))!=0);
        if(modifiers>15||count<1||count>2)
            return "Используйте один или два модификатора и основную клавишу.";
        int vk=code>>16;
        if(vk<8||vk>254||vk==27||vk==16||vk==17||vk==18||vk==91||vk==92||vk>=160&&vk<=165||
           KeyInterop.KeyFromVirtualKey(vk)==Key.None)
            return "Выберите букву, цифру или функциональную клавишу.";
        if(vk==0x7B||code==Encode(ModifierKeys.Alt,Key.F4)||code==Encode(ModifierKeys.Alt,Key.Tab)||
           code==Encode(ModifierKeys.Windows,Key.L)||code==Encode(ModifierKeys.Control|ModifierKeys.Alt,Key.Delete))
            return "Эту комбинацию использует Windows. Выберите другую.";
        if(code==Encode(ModifierKeys.Control,Key.K)||code==Encode(ModifierKeys.Control,Key.M)||
           code==Encode(ModifierKeys.Control,Key.R))return "Это сочетание уже используется в AVEN.";
        return null;
    }
    public static string[] Parts(int code){
        var parts=new List<string>();
        var mods=(ModifierKeys)(code&15);
        if((mods&ModifierKeys.Control)!=0)parts.Add("Ctrl");
        if((mods&ModifierKeys.Alt)!=0)parts.Add("Alt");
        if((mods&ModifierKeys.Shift)!=0)parts.Add("Shift");
        if((mods&ModifierKeys.Windows)!=0)parts.Add("Win");
        int vk=code>>16;
        if(vk>0){
            string key=vk>=48&&vk<=57?((char)vk).ToString():new KeyConverter().ConvertToInvariantString(KeyInterop.KeyFromVirtualKey(vk));
            parts.Add(key);
        }
        return parts.ToArray();
    }
}

// A message-only window also receives shortcuts when the main window has never been shown.
sealed class GlobalShortcuts:IDisposable {
    const int HotkeyMessage=0x0312,NoRepeat=0x4000;
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr window,int id,int modifiers,int vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr window,int id);

    readonly HwndSource source;
    readonly Action<ShortcutAction,int> dispatch;
    readonly Dictionary<ShortcutAction,int> active=new Dictionary<ShortcutAction,int>();
    readonly Preferences prefs;
    public GlobalShortcuts(Preferences settings,Action<ShortcutAction,int> callback){
        prefs=settings;
        dispatch=callback;
        source=new HwndSource(new HwndSourceParameters("AVEN shortcuts"){
            ParentWindow=new IntPtr(-3),WindowStyle=0,Width=0,Height=0
        });
        source.AddHook(Receive);
    }
    public bool Active(ShortcutAction action){return active.ContainsKey(action);}
    public int Saved(ShortcutAction action){
        int code;
        return prefs.Shortcuts.TryGetValue(action.ToString(),out code)?code:0;
    }
    public void Restore(){
        foreach(var action in ShortcutKey.Actions){
            int code=Saved(action);
            if(code==0||ShortcutKey.Error(code)!=null||Active(action))continue;
            int id=1+(int)action;
            if(Register(id,code))active.Add(action,id);
        }
    }
    bool Register(int id,int code){
        return RegisterHotKey(source.Handle,id,(code&15)|NoRepeat,code>>16);
    }
    public string Assign(ShortcutAction action,int code){
        int old=Saved(action),oldId;
        bool registered=active.TryGetValue(action,out oldId);
        if(code==old&&(registered||code==0))return null;
        // Reserve the replacement before releasing the previous binding.
        int nextId=1+(int)action;
        if(nextId==oldId)nextId+=ShortcutKey.Actions.Length;
        if(code!=0){
            string error=ShortcutKey.Error(code);
            if(error!=null)return error;
            foreach(var other in ShortcutKey.Actions){
                if(other!=action&&Saved(other)==code)return "Уже назначено для «"+ShortcutKey.Title(other)+"».";
            }
            if(!Register(nextId,code))return "Сочетание занято или зарезервировано Windows.";
        }
        string name=action.ToString();
        if(code==0)prefs.Shortcuts.Remove(name);
        else prefs.Shortcuts[name]=code;
        try{prefs.Save();}
        catch{
            if(code!=0)UnregisterHotKey(source.Handle,nextId);
            if(old==0)prefs.Shortcuts.Remove(name);
            else prefs.Shortcuts[name]=old;
            return "Не удалось сохранить сочетание. Проверьте доступ к настройкам.";
        }
        if(registered)UnregisterHotKey(source.Handle,oldId);
        if(code==0)active.Remove(action);
        else active[action]=nextId;
        return null;
    }
    IntPtr Receive(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled){
        if(message!=HotkeyMessage)return IntPtr.Zero;
        int id=wParam.ToInt32(),code=lParam.ToInt32()&~NoRepeat;
        foreach(var pair in active){
            if(pair.Value!=id||Saved(pair.Key)!=code)continue;
            handled=true;
            var action=pair.Key;
            source.Dispatcher.BeginInvoke(new Action(()=>{
                int current;
                if(active.TryGetValue(action,out current)&&current==id&&Saved(action)==code)dispatch(action,code);
            }));
            break;
        }
        return IntPtr.Zero;
    }
    public void Dispose(){
        foreach(int id in active.Values)UnregisterHotKey(source.Handle,id);
        active.Clear();
        source.RemoveHook(Receive);
        source.Dispose();
    }
}

partial class Main {
    GlobalShortcuts shortcuts;
    void StartShortcuts(){
        try{
            shortcuts=new GlobalShortcuts(prefs,DispatchShortcut);
            shortcuts.Restore();
            var failed=ShortcutKey.Actions.Where(a=>shortcuts.Saved(a)!=0&&!shortcuts.Active(a)).ToArray();
            if(failed.Length>0)Notify("Не удалось включить горячие клавиши. Проверьте сочетания в настройках.",true);
        }catch(Exception){Notify("Горячие клавиши недоступны. Проверьте настройки AVEN.",true);}
    }
    void DispatchShortcut(ShortcutAction action,int code){
        if(quitting)return;
        if(recordShortcut!=null){recordShortcut(code);return;}
        if(modal!=null)return;
        Safe(()=>RunShortcut(action));
    }
    void RunShortcut(ShortcutAction action){
        if(action==ShortcutAction.ShowWindow){
            if(WindowShown&&IsActive)Hide();else Reveal();
            return;
        }
        if(action==ShortcutAction.ToggleVpn||action==ShortcutAction.StartVpn||action==ShortcutAction.StopVpn){
            if(!VpnReady)return;
            if(action==ShortcutAction.StartVpn&&VpnOn||action==ShortcutAction.StopVpn&&!VpnOn)return;
            if(!VpnOn&&vpn.Current()==null){
                Reveal();Navigate(VpnTab);Notify("Добавьте сервер или подписку VPN.");return;
            }
            PowerVpn();
            return;
        }
        if(busy)return;
        if(action==ShortcutAction.BestStrategy){
            if(!Scanning)StartTask("scan");
            return;
        }
        if(action==ShortcutAction.StartZapret&&(Running||Scanning))return;
        if(action==ShortcutAction.StopZapret&&!Running&&!Scanning)return;
        Power();
    }
}
}
