using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Aven {
partial class Main {
    public readonly string[] Pages={"Главная","Исключения","Фильтры","Диагностика","Обновления","Настройки","Профили","Мониторинг","Рейтинг","Огонёк"};
    readonly List<Button> tabs=new List<Button>();
    Grid shell;
    StackPanel body;
    ScrollViewer scroll;
    TextBlock heading,notice,title,hint,small,updateInfo;
    Button refresh,power,search,apply,pauseButton,fastButton;
    ComboBox strategy;
    Border toast,statusDot;
    Orbit orbit;
    ProgressBar progress;
    int page;
    bool initial;
    public void Navigate(int index){
        if(closeModal!=null)closeModal();
        if(mini)Compact(false);
        page=index;initial=true;
        proxyInfo=null;proxyInfoButton=null;
        body.Children.Clear();scroll.ScrollToTop();
        title=null;updateInfo=null;power=null;search=null;strategy=null;star=null;fastButton=null;manualCheck=null;logRows=null;chartLabel=null;previewPet=null;orbit=null;
        for(int i=0;i<tabs.Count;i++){
            string ink=i==index?Fg:"#B4B4BD";
            var sym=IconShape(Pages[i],i==index?Accent:ink,20);
            sym.Margin=new Thickness(0,0,13,0);tabs[i].Content=H(sym,T(Pages[i],14.5,ink,i==index));
            tabs[i].Background=i==index?B("#2B283D"):Brushes.Transparent;
        }
        heading.Text=Pages[page];
        switch(page){case 0:Home();break;case 1:Exclusions();break;case 2:Filters();break;case 3:Diagnostics();break;case 4:Updates();break;case 5:Settings();break;
        case 6:ProfilesPage();break;case 7:MonitorPage();break;case 8:RatingPage();break;case 9:PetPage();break;}
        initial=false;Display();Appear(body);
    }
    int StrategyIndex(){return c.Automatic?0:1+Array.IndexOf(pack.Strategies,c.Strategy);}
    void SelectMode(int index){
        if(index<0||index==StrategyIndex())return;
        Remember();c.Automatic=index==0;
        if(!c.Automatic)c.Strategy=pack.Strategies[index-1];
        Save();UpdateStar();
        if(!Running&&!sim&&Manager.Installed)dirty=true;
        Display();
    }
    void Home(){
        statusDot=Dot("#B4B4BD",8);small=T("",13,Mute,true);
        title=T("",32,Fg,true);
        power=Btn("Включить",()=>Power(),"power",true);power.HorizontalAlignment=HorizontalAlignment.Left;power.MinWidth=148;power.Padding=Pad(19,11);
        apply=Btn("Применить",Apply,"",true);apply.Margin=new Thickness(10,0,0,0);apply.Height=42;
        pauseButton=Btn("Пауза",PauseMenu,"pause",false,true);pauseButton.Margin=new Thickness(9,0,0,0);pauseButton.Height=42;
        var text=Stack(H(statusDot,small),Below(title,6),Below(H(power,apply,pauseButton),20));text.Margin=new Thickness(28,0,208,0);text.VerticalAlignment=VerticalAlignment.Center;
        var hero=new Grid{Height=198};orbit=new Orbit{Snow=prefs.Snow,Hue=prefs.Hue};hero.Children.Add(orbit);hero.Children.Add(text);
        hero.MouseLeftButtonDown+=(o,e)=>{var pt=e.GetPosition(hero);if(prefs.Motion&&pt.X>hero.ActualWidth-280){orbit.Burst();mascot.React("star");}};
        progress=new ProgressBar{Maximum=100,Height=3,Background=B("#3F3B4D"),Foreground=B(Accent),BorderThickness=new Thickness(0),Margin=new Thickness(26,0,26,10),VerticalAlignment=VerticalAlignment.Bottom,Visibility=Visibility.Collapsed};
        hero.Children.Add(progress);Add(Card(hero,0,0),0);
        strategy=Combo(new[]{"Автоматический"}.Concat(pack.Strategies.Select(Package.Label)).ToArray(),StrategyIndex());
        strategy.ToolTip="Автоматический режим проверяет связь в том числе в трее и подбирает замену после повторных сбоев.";
        strategy.SelectionChanged+=(sender,e)=>{if(!initial&&sender==strategy)Safe(()=>SelectMode(strategy.SelectedIndex));};
        star=TinyButton("star","Избранное",()=>Star(c.Strategy));star.Height=40;star.Width=40;UpdateStar();
        search=Btn("Найти лучший обход",()=>StartTask("scan"),"scan",true);search.Height=40;search.ToolTip="Сравнить все стратегии по доступности YouTube и Discord, затем по времени ответа";
        fastButton=TinyButton("bolt","Экспресс-подбор  ·  "+string.Join(", ",PickFast().Select(Package.Label)),()=>StartTask("fast"));
        fastButton.Height=40;fastButton.Background=B("#39344B");fastButton.Width=40;
        hint=T("",13,Mute);
        var ranking=Btn("Рейтинг",()=>Navigate(8),"Рейтинг",false,true);ranking.Padding=Pad(9,5);
        var parameters=Stack(Pair(T("Стратегия подключения",16,Fg,true),ranking),Below(Pair(Pair(star,strategy,8,true),Pair(fastButton,search,8,true),12),10),Below(hint,11));
        Add(Card(parameters,19,15),14);LivePanel(false);
        var boot=Combo(new[]{"Только вручную","Без проверки","Подбирать лучший обход"},c.Boot,225);
        boot.SelectionChanged+=delegate{if(!initial&&boot.SelectedIndex>=0&&boot.SelectedIndex!=c.Boot)ChangeMode(boot.SelectedIndex);};
        Add(Card(Row("При запуске компьютера",c.Boot==2?"Сравнить все стратегии и включить лучшую.":c.Boot==1?"Сразу включить сохранённую стратегию.":"Ожидать включения в приложении.",boot),18,15),14);
        var who=prefs.Profiles.FirstOrDefault(x=>x.Matches(c));
        Add(Split(Btn(who==null?"Мои профили":"Профиль  ·  "+who.Name,()=>Navigate(6),"Профили",false,true),Btn("Исключения  ·  "+c.Apps.Count,()=>Navigate(1),"Исключения",false,true)),10);
    }
    void Exclusions(){
        Intro("Выберите программы, для которых Zapret должен пропускать соединения без изменений.");
        var file=Btn("Выбрать .exe",()=>{
            var dlg=new OpenFileDialog{Title="Добавить приложение в исключения",Filter="Приложения Windows (*.exe)|*.exe",Multiselect=true};
            if(dlg.ShowDialog(this)==true)AddApps(dlg.FileNames);
        },"add",true);
        var open=Btn("Из запущенных",()=>{
            var names=Process.GetProcesses().Select(p=>{try{return OwnerLookup.Image(p.Id);}catch{return null;}finally{p.Dispose();}})
                .Where(x=>x!=null&&x.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&!x.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>Path.GetFileName(x)).ToArray();
            var items=Stack();var filter=Input("");
            Action render=()=>{items.Children.Clear();foreach(var path in names.Where(x=>x.IndexOf(filter.Text,StringComparison.OrdinalIgnoreCase)>=0)){
                string picked=path;var row=Btn("",()=>AddApps(new[]{picked}),"",false,true);
                row.HorizontalContentAlignment=HorizontalAlignment.Stretch;row.Padding=Pad(8,8);
                row.Content=Row(Path.GetFileName(path),path,IconShape("add",Accent));items.Children.Add(row);
            }};
            filter.TextChanged+=delegate{render();};render();
            var pane=Card(Stack(Pair(T("Поиск по имени программы",15,Fg,true),Btn("",()=>Navigate(1),"close",false,true)),Below(filter,8),Below(new ScrollViewer{MaxHeight=280,Content=items,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},6)));
            Navigate(1);body.Children.Insert(2,Below(pane,14));filter.Focus();
        });
        open.Margin=new Thickness(10,0,0,0);Add(H(file,open),19);
        Section("Исключённые приложения  ·  "+c.Apps.Count);
        if(c.Apps.Count==0)Add(Card(Stack(T("Список пуст",15,Fg,true),Below(T("Здесь появятся приложения, которые вы выберете.",14,Mute),6)),21,25));
        else {
            var list=Stack();
            foreach(string path in c.Apps){
                string current=path;if(list.Children.Count>0)list.Children.Add(Rule());
                var remove=Btn("",()=>{Remember();c.Apps.Remove(current);Changed();Navigate(1);},"close",false,true);remove.ToolTip="Убрать из исключений";
                list.Children.Add(Row(Path.GetFileName(path),(File.Exists(path)?"":"Файл не найден · ")+path,remove));
            }
            Add(Card(list));
        }
        Add(T("Правило действует по полному пути .exe. Если программа использует отдельный сетевой процесс, добавьте его тоже. При общем порте или неизвестном владельце AVEN оставляет соединение без изменений.",13,Mute),16);
        ApplyBar();
    }
    void AddApps(IEnumerable<string> paths){
        Remember();var old=c.Apps;c.Apps=c.Apps.Concat(paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        try{Changed();}catch{c.Apps=old;throw;}Navigate(1);
    }
    void ApplyBar(){
        if(Running||Manager.Installed)Add(Btn("Применить настройки",()=>Apply(),"Обновления"),15);
    }
    void Apply(){if(Running)StartTask("start");else if(Manager.Installed)ChangeMode(Math.Max(1,c.Boot));else Notify("Параметры сохранены.");}
    void Filters(){
        Intro("Настройки сетевых фильтров и списки сайтов для выбранной стратегии.");
        var games=Combo(new[]{"Выключен","TCP и UDP","Только TCP","Только UDP"},c.Games,195);
        var tcp=Input(c.TCP);var udp=Input(c.UDP);tcp.Width=udp.Width=265;
        var ip=Combo(new[]{"Выключен","Все адреса","Из списка IPSet"},c.IPSet,195);
        var youtube=Combo(new[]{"Выключен","WS Fake","WS Disorder","WS Disorder 2"},c.Youtube,195);
        Add(Card(Stack(Row("Игровой фильтр","Задайте используемые протоколы.",games),Rule(),Row("Порты TCP","Пример диапазона — 1024-65535",tcp),Below(Row("Порты UDP","Несколько диапазонов разделяйте запятой.",udp),10),Rule(),Row("IPSet","Фильтрация по IP-адресам.",ip),Rule(),Row("YouTube WS","Настройка подключения к Google Video.",youtube))),18);
        Section("Пакеты UDP");
        string[] blobs=new[]{"Из сборки"}.Concat(pack.Blobs).ToArray();
        var discord=Combo(blobs,Array.IndexOf(blobs,c.Discord),320);var game=Combo(blobs,Array.IndexOf(blobs,c.Game),320);
        Add(Card(Stack(Row("Discord","По умолчанию — "+pack.Active("DISCORD"),discord),Rule(),Row("Игровой фильтр","По умолчанию — "+pack.Active("GAME"),game))));
        Section("Пользовательские списки");
        var include=Input(c.Domains,100);var exclude=Input(c.Ignore,100);var ips=Input(c.IgnoreIP,100);
        Add(Card(Stack(T("Один адрес на строку. Укажите домен без https:// или IP-адрес с маской подсети.",13,Mute),Below(Captioned("Включить для доменов",include),13),Below(Captioned("Исключить домены",exclude),14),Below(Captioned("Исключить IP-адреса и подсети",ips),14))));
        var save=Btn("Сохранить фильтры",()=>{
            var next=Data.Parse<Options>(Data.Json(c));
            next.Games=games.SelectedIndex;next.TCP=tcp.Text.Replace(" ","").Trim();next.UDP=udp.Text.Replace(" ","").Trim();next.IPSet=ip.SelectedIndex;next.Youtube=youtube.SelectedIndex;
            next.Discord=discord.SelectedIndex==0?"":(string)discord.SelectedItem;next.Game=game.SelectedIndex==0?"":(string)game.SelectedItem;
            next.Domains=include.Text;next.Ignore=exclude.Text;next.IgnoreIP=ips.Text;next.Validate();
            Remember();c=next;Changed();if(Running||Manager.Installed)Apply();
        },"",true);save.HorizontalAlignment=HorizontalAlignment.Left;Add(save,16);
    }
    void Diagnostics(){
        Intro("Проверка соединения, тесты стратегий и управление службами Windows.");
        ProxyDiagnostic();
        if(external){
            var old=Process.GetProcessesByName("winws2").FirstOrDefault();
            if(old!=null){
                int pid=old.Id;
                Add(Card(Row("Другой Zapret уже работает","winws2.exe   ·   PID "+pid+". После закрытия управление перейдёт в AVEN.",Btn("Закрыть старый",()=>{if(Confirm("Завершить старый winws2.exe (PID "+pid+")? Соединения могут прерваться. Файлы останутся на месте."))Admin("closeold",()=>{Navigate(0);Notify("Прежний процесс закрыт. Теперь можно включить AVEN.");},pid.ToString());}))));
            }
        }
        var detail=Stack();
        var diagnostics=Btn("Проверить",()=>Diagnose(detail),"Диагностика");
        Add(Card(Stack(Row("Состояние системы","Драйвер, прокси, DNS, службы и возможные конфликты.",diagnostics),detail,Rule(),
            Row("Встроенная сборка","Проверить параметры и исключения без перехвата трафика.",Btn("Проверить ядро",()=>Admin("verify",()=>Notify("Встроенные стратегии и модуль исключений прошли проверку.")))))),16);
        Section("Тесты стратегий");
        var mode=Combo(new[]{"Доступность и задержка","HTTP, TLS и ping","DPI TCP 16–20 КБ"},0,226);
        var subset=Stack();var selections=new List<CheckBox>();
        foreach(string s in pack.Strategies){
            var ck=Switch(c.Subset.Length==0||c.Subset.Contains(s),v=>{});selections.Add(ck);
            subset.Children.Add(Below(Row(Package.Label(s),"",ck),8));
        }
        var list=new ScrollViewer{Content=subset,MaxHeight=215,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pick=Btn("Выбрать все",()=>selections.ForEach(x=>x.IsChecked=true));var clear=Btn("Снять выбор",()=>selections.ForEach(x=>x.IsChecked=false));clear.Margin=new Thickness(10,0,0,0);
        var choice=Stack(T("Стратегии",14,Fg,true),Below(H(pick,clear),7),list);
        var hosts=Input(string.Join("\r\n",c.Targets),125);
        var standard=Stack(Captioned("Адреса теста · домен или PING:1.1.1.1",hosts),Below(Btn("Вернуть адреса из сборки",()=>hosts.Text=string.Join("\r\n",pack.Targets)),8));
        var host=Input(c.DpiHost);
        var dpi=Stack(Captioned("Домен для проверки · пустое поле использует список DPI Checkers",host),Below(T("Тест отправит по 64 КБ случайных данных на каждый адрес для каждого протокола и каждой стратегии.",13,Mute),6));
        Action visibility=()=>{choice.Visibility=mode.SelectedIndex>0?Visibility.Visible:Visibility.Collapsed;standard.Visibility=mode.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;dpi.Visibility=mode.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;};
        mode.SelectionChanged+=delegate{visibility();};visibility();
        var report=Input("",255);report.IsReadOnly=true;report.Visibility=Visibility.Collapsed;
        var test=Btn(Scanning?"Остановить":"Запустить",()=>{
            if(Scanning){StopTask();return;}
            if(mode.SelectedIndex>0){
                string[] selected=pack.Strategies.Where((s,k)=>selections[k].IsChecked==true).ToArray();
                Data.Check(selected.Length>0,"Выберите хотя бы одну стратегию.");
                var next=Data.Parse<Options>(Data.Json(c));next.Subset=selected.Length==pack.Strategies.Length?new string[0]:selected;
                if(mode.SelectedIndex==1){next.Targets=Data.Lines(hosts.Text);Data.Check(next.Targets.Length>0,"Укажите хотя бы один адрес.");}
                else {next.DpiHost=host.Text.Trim();if(!Confirm("Запустить тест DPI? Он может потребовать значительный объём трафика. В тесте используются только случайные данные."))return;}
                next.Validate();c=next;Save();
            }
            StartTask(new[]{"scan","test","dpi"}[mode.SelectedIndex]);
        },Scanning?"stop":"play",true);
        var show=Btn("Результаты",()=>{string path=Path.Combine(Data.SystemDir,"results.txt");Data.Check(File.Exists(path),"Сначала выполните тест.");report.Text=Data.Read(path);report.Visibility=Visibility.Visible;});show.Margin=new Thickness(10,0,0,0);
        Add(Card(Stack(Row("Тип проверки","Быстрый тест также включает победителя.",mode),Below(choice,14),Below(standard,13),Below(dpi,13),Below(H(test,show),15),Below(report,12))));
        Section("Службы и обслуживание");
        var installed=Manager.Installed;
        Add(Card(Stack(Row("Служба AVEN ZAPRET",installed?"Установлена. При переустановке настройки обновятся.":"Запускает Zapret до входа в Windows.",Btn(installed?"Переустановить":"Установить",()=>ChangeMode(Math.Max(1,c.Boot)))),
           installed?Below(Row("Убрать из автозапуска","Служба остановится и будет удалена.",Btn("Удалить службу",()=>ChangeMode(0))),14):null,
           Rule(),Row("Временные метки TCP","Изменяет глобальный параметр Windows.",Btn("Включить",()=>{if(Confirm("Включить TCP timestamps в настройках Windows?"))Admin("tcp",()=>Notify("Временные метки включены."));})),
           Rule(),Row("Кэш Discord","Закройте Discord, PTB, Canary и Development.",Btn("Очистить",()=>{if(Confirm("Удалить папки Cache, Code Cache и GPUCache у установленных версий Discord?"))Notify("Очищено папок кэша — "+Manager.ClearDiscord());})),
           Rule(),Row("Старые службы","Отдельное удаление после подтверждения.",Btn("Управление",()=>LegacyTools())))));
    }
    void LegacyTools(){
        var available=Manager.Conflicts.Where(name=>Manager.StatusOf(name)!="не найдена").ToArray();
        var commands=Stack(T("Удаление старых служб",16,Fg,true));bool any=false;
        Action<string,string,string> add=(label,action,list)=>{
            any=true;commands.Children.Add(Below(Row(label,"",Btn("Удалить",()=>{if(Confirm("Остановить и удалить службы "+label+"? Другие программы могут зависеть от них."))Admin(action,()=>{Notify("Запрос на удаление выполнен.");Navigate(3);},list);})),13));
        };
        if(Manager.StatusOf("zapret")!="не найдена")add("zapret","legacy","");
        foreach(var name in available)add(name,"conflict",name);
        if(Manager.StatusOf("WinDivert")!="не найдена"||Manager.StatusOf("WinDivert14")!="не найдена")add("WinDivert и WinDivert14","driver","");
        if(!any)Notify("Старых служб не найдено.");else {Add(Card(commands));scroll.UpdateLayout();scroll.ScrollToEnd();}
    }
    async void Diagnose(StackPanel pane) {
        try{
            pane.Children.Clear();var text=Input("Выполняется проверка…",235);text.IsReadOnly=true;pane.Children.Add(Below(text,14));
            text.Text=await Task.Run(()=>Manager.Diagnose(c));
        }catch(Exception e){Notify(e.Message,true);}
    }
    void Updates(){
        Intro("Стабильные выпуски Flowseal загружаются прямо в приложение.");
        updateInfo=T(lastCheck,13,Mute);
        var update=Btn("Обновить",()=>UpdateNow(false),"Обновления",true);
        Add(Card(Stack(Pair(Stack(T("Zapret  "+c.Core,21,Fg,true),Below(updateInfo,6)),update),Rule(),Row("Автообновление","Проверять при запуске и каждые 6 часов. Новая версия применится при следующем запуске ядра.",Switch(c.AutoUpdate,SetAuto)))),18);
        Section("Списки и адреса");
        var preview=Stack();
        Add(Card(Stack(Row("Список IPSet","Загрузить актуальные подсети и включить режим «Из списка IPSet».",Btn("Обновить IPSet",UpdateIP)),Rule(),Row("Системный файл hosts","Предпросмотр записей с резервной копией перед изменением.",Btn("Проверить hosts",()=>Preview(preview))),preview)));
        Add(T("Источник обновлений — github.com/Flowseal/zapret-discord-youtube/releases",13,Mute),16);
        ApplyBar();
    }
    void Settings(){
        Intro("Запуск приложения и поведение в Windows.");
        Add(Card(Stack(Row("Запускать AVEN ZAPRET свёрнутым","Показывать значок в трее при входе в Windows.",Switch(c.Tray,v=>{Startup(v);c.Tray=v;Save();Notify(v?"Автозапуск включён.":"Автозапуск приложения отключён.");})),
            Rule(),Row("Автообновление","Загружать новые стабильные версии Flowseal.",Switch(c.AutoUpdate,SetAuto)),
            Rule(),Row("Запуск ядра","Выберите способ включения Zapret на главной.",Btn(c.Boot==1?"Без проверки":c.Boot==2?"Автоподбор":"Вручную",()=>Navigate(0),"arrow")))),18);
        Section("Управление");
        Add(Card(Stack(Row("Тихий режим","Убрать всплывающие сообщения в трее, кроме ошибок.",Switch(prefs.Quiet,v=>{prefs.Quiet=v;prefs.Save();})),Rule(),
            Row("Быстрые команды","Ctrl + K   ·   поиск команд, профилей и стратегий",Btn("Открыть",Commands,"command")),Rule(),
            Row("Мини-окно","Ctrl + M   ·   поверх других окон. Esc возвращает полный вид.",Btn("Открыть",()=>Compact(true),"mini")),Rule(),
            Row("Проверить связь","Ctrl + R   ·   без перезапуска Zapret",Btn("Проверить",()=>MeasureNow(true),"Мониторинг")))));
        Section("Версия");
        Add(Card(Stack(Row("AVEN ZAPRET", "Интерфейс 1.6.2   ·   Flowseal "+c.Core+"   ·   Windows x64",Tag(Launch.Elevated?"Администратор":"Обычный режим")),Rule(),
           T("Крестик сворачивает окно в трей. Чтобы открыть его снова, нажмите на значок AVEN ZAPRET рядом с часами.",14,Mute),
           Below(T("Приложение использует zapret2, WinDivert и сборку Flowseal. Обновления из Releases относятся к сборке Zapret.",13,Mute),10),
           Below(Row("Закрыть приложение","Установленная служба продолжит работу.",Btn("Выйти",Quit)),19))));
    }
}
}


