using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Aven {
public class SavedPreset {
    public string Name="", Saved="";
    public Options Settings;
    public static string Share(Options src){
        return "AVEN-"+src.Games+src.IPSet+src.Youtube+"-"+(src.Automatic?"AUTO":Package.Label(src.Strategy));
    }
    internal static Options FromCode(string text,Options original,Package pack){
        text=(text??"").Trim();
        Data.Check(text.Length<=96,"Код слишком длинный.");
        var m=Regex.Match(text,@"^AVEN-([0-3])([0-2])([0-3])-(.+)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        Data.Check(m.Success,"Нужен код AVEN. Скопируйте его целиком в разделе «Профили».");
        bool automatic=m.Groups[4].Value.Equals("AUTO",StringComparison.OrdinalIgnoreCase);
        var name=automatic?pack.Coerce(original.Strategy):pack.Strategies.FirstOrDefault(x=>string.Equals(Package.Label(x),m.Groups[4].Value,StringComparison.OrdinalIgnoreCase));
        Data.Check(name!=null,"Такой стратегии нет в вашей сборке.");
        var copy=Data.Parse<Options>(Data.Json(original));
        copy.Automatic=automatic;copy.Strategy=name;copy.Games=int.Parse(m.Groups[1].Value);copy.IPSet=int.Parse(m.Groups[2].Value);copy.Youtube=int.Parse(m.Groups[3].Value);
        copy.Validate();return copy;
    }
    public static SavedPreset Capture(string name, Options c){
        name=(name??"").Trim();
        Data.Check(name.Length>0&&name.Length<=36&&!name.Any(char.IsControl),"Дайте профилю название до 36 символов.");
        var copy=Data.Parse<Options>(Data.Json(c));copy.Validate();
        copy.Id="";copy.Resume=false;copy.Subset=new string[0];copy.Targets=new string[0];copy.DpiHost="";copy.Fast=new string[0];
        return new SavedPreset{Name=name,Saved=DateTime.Now.ToString("dd.MM.yyyy  HH:mm"),Settings=copy};
    }
    internal Options Restore(Options original,Package pack){
        var copy=Data.Parse<Options>(Data.Json(original));
        var s=Settings;
        Data.Check(s.Automatic||pack.Strategies.Contains(s.Strategy),"Этой стратегии больше нет в текущей сборке.");
        Data.Check(new[]{s.Game,s.Discord}.All(x=>x==""||pack.Blobs.Contains(x)),"Один из пакетов UDP отсутствует в текущей сборке.");
        copy.Automatic=s.Automatic;copy.Strategy=s.Automatic?pack.Coerce(original.Strategy):s.Strategy;copy.Games=s.Games;copy.TCP=s.TCP;copy.UDP=s.UDP;copy.Youtube=s.Youtube;copy.IPSet=s.IPSet;
        copy.Game=s.Game;copy.Discord=s.Discord;copy.Domains=s.Domains;copy.Ignore=s.Ignore;copy.IgnoreIP=s.IgnoreIP;
        copy.Apps=new List<string>(s.Apps);copy.Validate();return copy;
    }
    public bool Matches(Options c){
        var a=Settings;
        return a.Automatic==c.Automatic&&(a.Automatic||a.Strategy==c.Strategy)&&a.Games==c.Games&&a.TCP==c.TCP&&a.UDP==c.UDP&&a.Youtube==c.Youtube&&a.IPSet==c.IPSet&&
          a.Game==c.Game&&a.Discord==c.Discord&&a.Domains==c.Domains&&a.Ignore==c.Ignore&&a.IgnoreIP==c.IgnoreIP&&a.Apps.SequenceEqual(c.Apps);
    }
}
public class Preferences {
    public Dictionary<string,int> Shortcuts=new Dictionary<string,int>();
    public List<SavedPreset> Profiles=new List<SavedPreset>();
    public List<string> Stars=new List<string>();
    public SavedPreset Undo;
    public bool Alerts=false, Background=false, Motion=true, Snow=true, Quiet=false,AppChecks=true;
    public int Interval=60,Hat=1,Hue=0;
    public long ResumeAt=0;
    public string PauseSession="", PetName="Искра";
    public static string FilePath{get{return Path.Combine(Data.User,"aven.json");}}
    public void Save(){Data.Write(FilePath,Data.Json(this));}
    public static Preferences Load(Options c){
        if(File.Exists(FilePath))try{
            var p=Data.Parse<Preferences>(Data.Read(FilePath));
            if(p==null||p.Profiles==null||p.Stars==null||p.Profiles.Any(x=>x==null||x.Settings==null||x.Settings.Apps==null))throw new Exception();
            if(p.Shortcuts==null)p.Shortcuts=new Dictionary<string,int>();
            p.Interval=new[]{0,30,60,180,300}.Contains(p.Interval)?p.Interval:60;
            p.Hue=Math.Max(0,Math.Min(3,p.Hue));p.Hat=Math.Max(0,Math.Min(5,p.Hat));
            if(string.IsNullOrWhiteSpace(p.PetName)||p.PetName.Length>16)p.PetName="Искра";
            return p;
        }catch{File.Copy(FilePath,FilePath+".bak",true);}
        var prefs=new Preferences();
        prefs.Profiles.Add(SavedPreset.Capture("Мой профиль",c));
        var d=DateTime.Today;
        prefs.Snow=d.Month==12||d.Month==1&&d.Day<=14;
        prefs.Hat=prefs.Snow?1:0;
        prefs.Save();return prefs;
    }
}
public class Score {
    public string Name="";
    public int Ok,Total,Ms;
}
public class Round {
    public long Stamp;
    public bool Fast,Recovery;
    public List<Score> Table=new List<Score>();
    public static string PathName{get{return Path.Combine(Data.SystemDir,"ranking.json");}}
    public static List<Round> Read(){
        try{if(File.Exists(PathName))return Data.Parse<List<Round>>(Data.Read(PathName)).Where(x=>x.Table!=null&&x.Table.Count>0&&x.Stamp>0&&x.Stamp<DateTime.MaxValue.Ticks).Take(12).ToList();}catch{}
        return new List<Round>();
    }
    internal static void Push(IEnumerable<Sample> list,bool fast,bool recovery=false){
        var r=new Round{Stamp=DateTime.UtcNow.Ticks,Fast=fast,Recovery=recovery};
        r.Table=Bench.Ranked(list).Select(x=>new Score{Name=x.Name,Ok=x.Good,Total=x.Count,Ms=x.Good==0?0:(int)Math.Round(x.Ms)}).ToList();
        if(r.Table.Count>0)Data.Write(PathName,Data.Json(new[]{r}.Concat(Read()).Take(12).ToList()));
    }
    internal static Round Previous(Package p,string file){
        if(!File.Exists(file))return null;
        var blocks=Regex.Split(Data.Read(file),@"\r?\n\r?\n");
        if(blocks.Length<2||!blocks[0].Contains(" · "))return null;
        var r=new Round{Stamp=File.GetLastWriteTimeUtc(file).Ticks};
        foreach(string row in Data.Lines(blocks[1])){
            var m=Regex.Match(row,@"^(.+?)\s+·\s+(\d+) из 4\s+·\s+(\d+|нет ответа)");
            if(!m.Success)continue;
            var name=p.Strategies.FirstOrDefault(x=>Package.Label(x)==m.Groups[1].Value.Trim());
            if(name==null)continue;
            int ms;int.TryParse(m.Groups[3].Value,out ms);
            r.Table.Add(new Score{Name=name,Ok=int.Parse(m.Groups[2].Value),Total=4,Ms=ms});
        }
        return r.Table.Count>0?r:null;
    }
    internal static string[] Shortlist(Package p,List<string> stars,List<Round> rounds){
        var pinned=stars.Intersect(p.Strategies).ToArray();
        if(pinned.Length>=2)return pinned;
        var full=rounds.FirstOrDefault(x=>!x.Fast&&!x.Recovery);
        return pinned.Concat(full==null?new string[0]:full.Table.Where(x=>x.Ok>0).Select(x=>x.Name)).Concat(p.Strategies).Intersect(p.Strategies).Take(5).ToArray();
    }
}
partial class Main {
    Preferences prefs;
    List<Round> rounds;
    int roundIndex;
    string[] PickFast(){return Round.Shortlist(pack,prefs.Stars,rounds);}
    void ReloadRounds(){
        rounds=Round.Read();roundIndex=0;
        if(Scanning)return;
        try{
            var legacy=Path.Combine(Data.SystemDir,"results.txt");
            if(rounds.Count!=0&&(!File.Exists(legacy)||File.GetLastWriteTimeUtc(legacy).Ticks<=rounds[0].Stamp+TimeSpan.TicksPerSecond*2||status.ConnectedAt!=0))return;
            var previous=Round.Previous(pack,legacy);
            if(previous!=null&&previous.Table.Count>=2){
                rounds.Insert(0,previous);rounds=rounds.Take(12).ToList();
                if(!sim)Data.Write(Round.PathName,Data.Json(rounds));
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static string Describe(Options opt) {
        return (opt.Automatic?"Автоматический":Package.Label(opt.Strategy))+"   ·   "+new[]{"Без игр","TCP + UDP","Игры TCP","Игры UDP"}[opt.Games]+"   ·   Исключений "+opt.Apps.Count;
    }
    void Remember(){
        prefs.Undo=SavedPreset.Capture("До последнего изменения",c);prefs.Save();
    }
    void ProfileSave(string value){
        var entry=SavedPreset.Capture(value,c);
        var prev=prefs.Profiles.FirstOrDefault(x=>string.Equals(x.Name,entry.Name,StringComparison.CurrentCultureIgnoreCase));
        if(prev!=null){
            if(!Confirm("Обновить настройки профиля «"+entry.Name+"»?"))return;
            prefs.Profiles.Remove(prev);
        }
        Data.Check(prefs.Profiles.Count<30,"Сохранено 30 профилей. Замените ненужный профиль.");
        prefs.Profiles.Insert(0,entry);prefs.Save();Navigate(6);Celebrate();Notify("Профиль «"+entry.Name+"» сохранён.");
    }
    void LoadPreset(SavedPreset entry){
        Data.Check(!busy&&!Scanning,"Дождитесь окончания операции.");
        var next=entry.Restore(c,pack);
        if(!entry.Matches(c))Remember();
        c=next;Save();dirty=true;Navigate(0);
        if(Running||Manager.Installed&&!Paused)Apply();
        else Notify("Профиль выбран. Настройки применятся при включении.");
    }
    void CopyCode(Options src){
        string code=SavedPreset.Share(src);Clipboard.SetText(code);
        Notify("Код скопирован   ·   "+code+"   ·   Можно отправить друзьям.");
    }
    void ImportCode(string code){
        var candidate=SavedPreset.FromCode(code,c,pack);
        var name="Из кода · "+(candidate.Automatic?"Авто":Package.Label(candidate.Strategy));
        var preset=SavedPreset.Capture(name,candidate);
        Data.Check(prefs.Profiles.Count<30,"Уже сохранено 30 профилей.");
        Data.Check(!prefs.Profiles.Any(x=>x.Matches(candidate)),"Такая конфигурация уже есть в ваших профилях.");
        if(!Confirm("Сохранить новый профиль?\n\n"+Describe(candidate)+"\nIPSet   "+new[]{"выкл.","все","список"}[candidate.IPSet]+"    ·    YouTube WS   "+new[]{"выкл.","Fake","Disorder","Disorder 2"}[candidate.Youtube]+"\n\nСписки, порты и исключения будут взяты из ваших настроек. Текущее подключение останется прежним."))return;
        int n=2;while(prefs.Profiles.Any(x=>x.Name==preset.Name))preset.Name=name+" ("+(n++)+")";
        prefs.Profiles.Insert(0,preset);prefs.Save();Navigate(6);Celebrate();Notify("Профиль сохранён. Нажмите «Применить», чтобы переключиться.");
    }
    void ProfilesPage(){
        Intro("Сохраняйте стратегию, фильтры, списки и исключения вместе. Настройки запуска и обновлений останутся общими.");
        var name=Input("");name.Tag="Название профиля";name.MaxLength=36;name.ToolTip="Например, «Игры» или «Вечер дома»";
        var save=Btn("Сохранить профиль",()=>ProfileSave(name.Text),"add",true);
        name.KeyDown+=(o,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;Safe(()=>ProfileSave(name.Text));}};
        Add(Card(Stack(T("Текущая конфигурация",16,Fg,true),Below(T(Describe(c),13,Mute),4),Below(Pair(name,save,10),14))),16);
        var code=Input("");code.Tag="Вставьте код друга";code.MaxLength=96;code.ToolTip="Вставьте код друга, например AVEN-112-ALT5";
        var share=Btn("Скопировать код",()=>CopyCode(c),"copy",false,true);share.Padding=Pad(10,6);
        var receive=Btn("Импортировать",()=>ImportCode(code.Text),"add");
        Add(Card(Stack(Pair(T("Поделиться с друзьями",16,Fg,true),share),
            Below(T("Код включает стратегию, режим игр, IPSet и YouTube WS. Пути, домены и IP-адреса остаются у вас.",13,Mute),5),
            Below(Pair(code,receive,10),12))));
        if(prefs.Undo!=null&&!prefs.Undo.Matches(c))Add(Card(Row("Отменить последнее изменение",Describe(prefs.Undo.Settings),Btn("Вернуть",()=>LoadPreset(prefs.Undo),"undo"))));
        Section("Мои профили  ·  "+prefs.Profiles.Count);
        foreach(var x in prefs.Profiles){
            var saved=x;
            var del=Btn("",()=>{if(Confirm("Убрать «"+saved.Name+"» из профилей? На текущее подключение это не повлияет.")){prefs.Profiles.Remove(saved);prefs.Save();Navigate(6);}},"close",false,true);
            del.ToolTip="Удалить профиль";
            var use=Btn("Применить",()=>LoadPreset(saved));
            var copy=TinyButton("copy","Скопировать код профиля",()=>CopyCode(saved.Settings));
            var controls=H(saved.Matches(c)?(UIElement)Tag("Выбран",Mint):use,copy,del);
            string info=Describe(x.Settings)+"\n"+x.Saved+"   ·   IPSet "+new[]{"выкл.","все","список"}[x.Settings.IPSet]+"   ·   YouTube WS "+new[]{"выкл.","Fake","Disorder","Disorder 2"}[x.Settings.Youtube];
            Add(Card(Row(x.Name,info,controls)));
        }
        if(prefs.Profiles.Count==0)Add(T("Введите имя выше и сохраните текущие настройки.",14,Mute));
        Add(T("При смене профиля активное подключение перезапустится. В меню значка в трее доступны все сохранённые профили.",13,Mute),15);
    }
    void ChooseStrategy(string s){
        Data.Check(pack.Strategies.Contains(s),"Стратегия отсутствует в установленной сборке.");
        Data.Check(!busy&&!Scanning,"Идёт проверка. Дождитесь её завершения.");
        if(c.Automatic||s!=c.Strategy)Remember();
        c.Automatic=false;c.Strategy=s;Save();dirty=true;Navigate(0);StartTask("start");
    }
    void Star(string name){
        if(!prefs.Stars.Remove(name))prefs.Stars.Add(name);
        prefs.Save();if(page==8){double y=scroll.VerticalOffset;Navigate(8);scroll.UpdateLayout();scroll.ScrollToVerticalOffset(y);}
        else UpdateStar();
    }
    Button star;
    void UpdateStar(){
        if(fastButton!=null)fastButton.ToolTip="Экспресс-подбор  ·  "+string.Join(", ",PickFast().Select(Package.Label));
        if(star==null)return;
        bool selected=prefs.Stars.Contains(c.Strategy);
        FavoriteIcon(star,selected);
        star.ToolTip=(selected?"Убрать из избранного":"Добавить в избранное")+"   ·   "+Package.Label(c.Strategy);
    }
    void RatingPage(){
        var subset=PickFast();
        var quick=Btn("Экспресс-подбор  ·  "+subset.Length,()=>StartTask("fast"),"bolt",true);
        var full=Btn("Все "+pack.Strategies.Length,()=>StartTask("scan"),"scan");full.Margin=new Thickness(10,0,0,0);
        quick.IsEnabled=full.IsEnabled=!Scanning&&!busy;
        var lbl=prefs.Stars.Intersect(pack.Strategies).Count()>=2?"Проверю избранные стратегии.":"Отметьте звёздочкой два варианта или больше, чтобы проверить только их.";
        Add(Card(Stack(Pair(T("Сравнить стратегии",17,Fg,true),H(quick,full)),Below(T(lbl,13,Mute),9),Below(T("В экспресс-подборе  ·  "+string.Join(", ",subset.Select(Package.Label)),13,Accent),7))),0);
        var round=rounds.ElementAtOrDefault(roundIndex);
        if(round!=null){
            var dates=Combo(rounds.Select(x=>new DateTime(x.Stamp,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM  HH:mm")+"   ·   "+(x.Recovery?"Авто":x.Fast?"Экспресс":"Полный")).ToArray(),roundIndex,214);
            dates.SelectionChanged+=delegate{if(!initial&&dates.SelectedIndex>=0){roundIndex=dates.SelectedIndex;Navigate(8);}};
            Add(Pair(T("Результаты",18,Fg,true),dates),20);
        }else Add(T("Здесь появится рейтинг после первого подбора. Пока можно отметить избранное.",14,Mute),18);
        var table=round==null?new List<Score>():round.Table;
        var rows=Stack();
        var names=table.Select(x=>x.Name).Concat(pack.Strategies).Distinct().ToList();
        foreach(string n in names){
            string current=n;
            var v=table.FirstOrDefault(z=>z.Name==n);
            bool favorite=prefs.Stars.Contains(n),connected=Running&&n==status.Name;
            bool available=pack.Strategies.Contains(n);
            var b=Btn("",()=>Star(current),"",false,true);b.Padding=Pad(6,7);FavoriteIcon(b,favorite);
            b.ToolTip=favorite?"Убрать из избранного":"В избранное";
            var order=T(v==null?"–":(table.IndexOf(v)+1).ToString("00"),12,Mute,true);order.Width=24;
            var label=T(Package.Label(n),14,connected?Mint:Fg,true);
            var identity=Pair(H(order,b),label,8,true);
            var right=Stack();right.Width=126;right.VerticalAlignment=VerticalAlignment.Center;
            if(v!=null){
                right.Children.Add(Pair(T(v.Ok+" / "+v.Total,13,v.Ok==v.Total?Mint:"#F5C47F",true),T(v.Ok==0?"—":v.Ms+" мс",13,Mute)));
                right.Children.Add(Below(Meter(v.Ok/(double)Math.Max(1,v.Total),v.Ok==v.Total?Mint:"#F5C47F"),5));
            }else right.Children.Add(T("Нет замера",13,Mute));
            var button=Btn(connected?"Активна":"Включить",()=>ChooseStrategy(current),"",false,true);button.Width=102;button.IsEnabled=!connected&&available&&!busy&&!Scanning;
            if(connected){button.Foreground=B(Mint);button.Background=B("#203C37");}
            var item=Pair(identity,Pair(right,button,13,true));
            if(rows.Children.Count>0)rows.Children.Add(new Border{Background=B(Line),Height=1,Margin=Pad(0,7)});
            rows.Children.Add(item);
        }
        Add(Card(rows,16,12));
        Add(T("Рейтинг учитывает успешные запросы и среднее время ответа. Переключение стратегии может ненадолго прервать связь. Хранятся 12 последних подборов.",13,Mute),16);
    }
}
}


