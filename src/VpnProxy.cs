using System;
using System.IO;

namespace Aven {
// Transactional manual proxy switch. Restore only if our loopback address is still in place.
interface IVpnProxy {
    bool Managed();
    int Flags();
    string Endpoint();
    void Apply(string address,int flags);
}
sealed class WinVpnProxy:IVpnProxy {
    readonly WindowsProxy system=new WindowsProxy();
    public bool Managed(){return system.Managed();}
    public int Flags(){return system.Flags();}
    public string Endpoint(){return WindowsProxy.Endpoint();}
    public void Apply(string address,int flags){WindowsProxy.ApplyEndpoint(address,flags);}
}
sealed class VpnProxy {
    public string Previous="",Local="";
    public int Flags;
    const string Backup="vpn-proxy";
    public static void Check(IVpnProxy system){
        Data.Check(!system.Managed(),"Прокси управляется политикой Windows. Выберите локальный прокси.");
        Data.Check((system.Flags()&2)==0,"Уже включён другой прокси. Отключите его или выключите «Прокси Windows» в настройках VPN.");
    }
    public static void Start(IVpnProxy system,int port){
        Check(system);
        var state=new VpnProxy{Previous=system.Endpoint(),Flags=system.Flags(),Local="127.0.0.1:"+port};
        Data.Check((state.Flags&2)==0&&!File.Exists(VpnVault.FilePath(Backup)),"Проверьте параметры прокси Windows.");
        VpnVault.Put(Backup,state);
        try{
            WindowsProxy.VpnEndpoint=state.Local;
            system.Apply(state.Local,3);
            Data.Check(system.Endpoint()==state.Local&&(system.Flags()&2)!=0,"Не удалось включить прокси Windows.");
        }catch{Restore(system);throw;}
    }
    public static void Restore(IVpnProxy system){
        try{
            var old=VpnVault.Read<VpnProxy>(Backup);if(old==null)return;
            if(system.Endpoint()==old.Local){
                Data.Check(!system.Managed(),"Параметры прокси теперь управляются Windows.");
                int flags=system.Flags();
                // Another program can change auto-discovery or a script during our session.
                system.Apply(old.Previous,(flags&~2)==1||(flags&~2)==0?old.Flags:ProxyAction.WithoutManual(flags));
                Data.Check((system.Flags()&2)==0&&system.Endpoint()==old.Previous,"Проверьте восстановление прокси в Windows.");
            }
            File.Delete(VpnVault.FilePath(Backup));
        }finally{WindowsProxy.VpnEndpoint=null;}
    }
}
}
