using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aven {
// AVEN releases and the Flowseal archive have independent repositories and version numbers.
sealed class AppRelease {
    const string Repo="Ezfff123znerni/AVEN-ZAPRET";
    public const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
    public const string Root="https://github.com/"+Repo+"/releases/download/";
    public static readonly Version Installed=typeof(AppRelease).Assembly.GetName().Version;
    public static string Display(Version v){return v.ToString(v.Revision>0?4:3);}
    public Version Version;
    public Asset FileAsset;
    public string Label{get{return Display(Version);}}
    public static AppRelease Find(Release release,Version current){
        Data.Check(release!=null,"GitHub не вернул данные о релизе.");
        if(release.draft||release.prerelease)return null;
        string tag=release.tag_name??"";
        var match=Regex.Match(tag,@"\A[vV]?(\d{1,5}\.\d{1,5}\.\d{1,5}(?:\.\d{1,5})?)\z");
        Data.Check(match.Success,"Не удалось определить версию AVEN по тегу релиза.");
        var version=new Version(match.Groups[1].Value);
        if(version.Revision<0)version=new Version(version.Major,version.Minor,version.Build,0);
        if(version<=current)return null;
        var files=release.assets??new Asset[0];
        var file=files.FirstOrDefault(x=>x!=null&&x.name=="AVEN-ZAPRET.exe")??
            files.FirstOrDefault(x=>x!=null&&x.name=="AVEN-ZAPRET-"+Display(version)+".exe");
        Data.Check(file!=null&&file.browser_download_url==Root+tag+"/"+file.name&&file.size>0&&file.size<=80000000&&
            Regex.IsMatch(file.digest??"",@"\Asha256:[0-9a-f]{64}\z"),"Ждём EXE с контрольной суммой в релизе AVEN.");
        return new AppRelease{Version=version,FileAsset=file};
    }
    public static AppRelease Latest(){
        return Find(Data.Parse<Release>(Data.Utf.GetString(Data.Fetch(Api,2000000))),Installed);
    }
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
    static string Downloads(){
        var downloads=new Guid("374DE290-123F-4565-9164-39C4925E467B");
        IntPtr path;int hr=SHGetKnownFolderPath(ref downloads,0,IntPtr.Zero,out path);
        try{
            Marshal.ThrowExceptionForHR(hr);
            string folder=Marshal.PtrToStringUni(path);
            Data.Check(Directory.Exists(folder),"Не найдена папка загрузок Windows.");
            return folder;
        }finally{Marshal.FreeCoTaskMem(path);}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string path,uint access,uint share,
        IntPtr security,uint mode,uint attrs,IntPtr template);
    static void InternetZone(string file){
        using(var handle=CreateFile(file+":Zone.Identifier",0x40000000,0,IntPtr.Zero,2,128,IntPtr.Zero)){
            Data.Check(!handle.IsInvalid,"Не удалось сохранить метку загрузки Windows.");
            using(var stream=new FileStream(handle,FileAccess.Write)){
                var marker=System.Text.Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
                stream.Write(marker,0,marker.Length);
            }
        }
    }
    public string Download(){
        var current=Latest();
        Data.Check(current!=null&&current.Version==Version&&current.FileAsset.digest==FileAsset.digest,"Релиз изменился. Проверьте обновления ещё раз.");
        return SaveVerified(Data.Fetch(FileAsset.browser_download_url,(int)FileAsset.size),Downloads());
    }
    internal string SaveVerified(byte[] bytes,string folder){
        Data.Check(bytes.LongLength==FileAsset.size&&"sha256:"+Data.Hash(bytes)==FileAsset.digest,
            "Проверка SHA-256 не прошла. Файл отклонён.");
        string part=Path.Combine(folder,"AVEN-"+Guid.NewGuid().ToString("N")+".download");
        try{
            using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(bytes,0,bytes.Length);
            var info=FileVersionInfo.GetVersionInfo(part);
            var actual=new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart,info.FilePrivatePart);
            Data.Check(actual==Version,"Версия EXE отличается от тега релиза. Файл отклонён.");
            InternetZone(part);
            for(int i=0;i<100;i++){
                string dest=Path.Combine(folder,"AVEN-ZAPRET-"+Label+(i==0?"":" ("+i+")")+".exe");
                if(File.Exists(dest)||Directory.Exists(dest))continue;
                File.Move(part,dest);return dest;
            }
            throw new IOException();
        }finally{if(File.Exists(part))File.Delete(part);}
    }
}

partial class Main {
    DateTime nextAppCheck=DateTime.UtcNow.AddSeconds(12);
    bool checkingApp,downloadingApp,releaseBalloon;
    AppRelease offered;
    string downloadedApp="",hiddenRelease="",appStatus="Стабильные выпуски на GitHub";
    Border appBanner,appCard;
    void RenderAppUpdate(){
        if(quitting)return;
        bool available=offered!=null;
        bool saved=available&&downloadedApp!=""&&File.Exists(downloadedApp);
        bool busyApp=checkingApp||downloadingApp;
        string text=available?(saved?"Загружен AVEN ZAPRET ":"Новая версия AVEN ZAPRET ")+offered.Label:
            "AVEN ZAPRET "+AppRelease.Display(AppRelease.Installed);
        string hint=downloadingApp?"Загружаю и проверяю файл…":checkingApp?"Проверяю GitHub…":
            saved?"Файл в папке загрузок. Перед установкой выйдите из AVEN через трей.":appStatus;
        Func<Button> action=()=>{
            var button=Btn(downloadingApp?"Загрузка…":saved?"Показать в папке":"Скачать",()=>{
                if(saved){
                    using(Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                        "/select,"+Data.Quote(downloadedApp)){UseShellExecute=false})){}
                }
                else DownloadApp();
            },"",true);
            button.IsEnabled=!busyApp;return button;
        };
        if(appBanner!=null){
            bool visible=available&&page!=4&&hiddenRelease!=offered.Label;
            appBanner.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            if(visible){
                var close=TinyButton("close","Скрыть до следующего запуска",()=>{hiddenRelease=offered.Label;RenderAppUpdate();});
                var emblem=IconShape("Обновления",Accent,21);
                var titleLine=Stack(T(text,15,Fg,true),Below(T(hint,12,Mute),3));
                appBanner.Child=Pair(Pair(emblem,titleLine,12,true),H(action(),close),10);
            }
        }
        if(page==4&&appCard!=null){
            var check=Btn("Проверить",()=>CheckAppUpdate(true),"Обновления",!available,available);
            check.IsEnabled=!busyApp;
            var buttons=H(check);if(available)buttons.Children.Add(action());
            var row=Row(text,hint,buttons);
            var auto=Switch(prefs.AppChecks,v=>{prefs.AppChecks=v;prefs.Save();if(v)CheckAppUpdate(true);});
            appCard.Child=Stack(row,Rule(),Row("Искать обновления AVEN","При запуске и каждые 6 часов. Скачивание по кнопке.",auto));
        }
    }
    async void CheckAppUpdate(bool manual){
        if(sim||quitting||checkingApp||downloadingApp)return;
        nextAppCheck=DateTime.UtcNow.AddHours(6);checkingApp=true;RenderAppUpdate();
        try{
            var latest=await Task.Run(()=>AppRelease.Latest());
            if(quitting)return;
            bool changed=latest!=null&&(offered==null||offered.Version!=latest.Version||offered.FileAsset.digest!=latest.FileAsset.digest);
            if(changed||latest==null)downloadedApp="";
            if(changed||manual)hiddenRelease="";
            offered=latest;
            appStatus=latest==null?"Установлена актуальная версия. Проверено в "+DateTime.Now.ToString("HH:mm")+".":
                "Установлена "+AppRelease.Display(AppRelease.Installed)+"  ·  "+(latest.FileAsset.size/1048576d).ToString("0.#")+" МБ";
            if(changed&&tray!=null&&(!WindowShown||mini)&&!prefs.Quiet){
                releaseBalloon=true;
                tray.ShowBalloonTip(7000,"Новая версия AVEN ZAPRET "+latest.Label,"Откройте обновления, чтобы скачать EXE.",System.Windows.Forms.ToolTipIcon.Info);
            }
        }catch{
            nextAppCheck=DateTime.UtcNow.AddMinutes(30);
            appStatus="Не удалось проверить релиз AVEN. Повторите позже.";
        }finally{checkingApp=false;RenderAppUpdate();}
    }
    async void DownloadApp(){
        if(sim||quitting||offered==null||checkingApp||downloadingApp)return;
        var item=offered;
        downloadingApp=true;RenderAppUpdate();
        try{
            downloadedApp=await Task.Run(()=>item.Download());
            if(!quitting)Notify("AVEN ZAPRET "+item.Label+" сохранён в папке загрузок. SHA-256 проверен.");
        }catch(Exception e){
            appStatus=e.GetType()==typeof(Exception)&&e.TargetSite!=null&&e.TargetSite.DeclaringType.Assembly==typeof(Main).Assembly
                ?e.Message:"Не удалось скачать обновление. Проверьте сеть и доступ к папке загрузок.";
            if(!quitting)Notify(appStatus,true);
        }finally{downloadingApp=false;RenderAppUpdate();}
    }
}
}
