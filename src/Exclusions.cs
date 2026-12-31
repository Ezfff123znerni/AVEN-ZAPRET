using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Aven {
partial class Main {
    void Exclusions(){new ExclusionsView(this).Build(RunningAppPaths);}
    static IEnumerable<string> RunningAppPaths(){
        var windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\";
        return Process.GetProcesses().Select(p=>{
            using(p){try{return OwnerLookup.Image(p.Id);}catch{return null;}}
        }).Where(x=>!string.IsNullOrEmpty(x)&&x.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&
                    !x.StartsWith(windows,StringComparison.OrdinalIgnoreCase));
    }

    // One instance per visit. Editing exclusions never rebuilds the search pane or its scroll viewer.
    sealed class ExclusionsView {
        readonly Main ui;
        readonly StringComparer comparer=StringComparer.OrdinalIgnoreCase;
        readonly TextBlock title=T("",17,Fg,true);
        readonly Border selected=Card(null);
        readonly TextBox filter=Input("");
        readonly StackPanel results=Stack();
        readonly ScrollViewer viewport;
        readonly Border picker;
        readonly Button addAll;
        readonly TextBlock summary=T("",13,Mute);
        readonly List<Action<HashSet<string>>> syncRows=new List<Action<HashSet<string>>>();
        readonly bool needsApply,forVpn;
        List<string> Selection{get{return forVpn?ui.vpn.Apps:ui.c.Apps;}}
        string[] paths=new string[0], matches=new string[0], pending=new string[0];

        public ExclusionsView(Main owner,bool vpn=false){
            ui=owner;
            forVpn=vpn;needsApply=!vpn&&(ui.Running||Manager.Installed);
            filter.Tag="Название программы или путь к .exe";
            filter.TextChanged+=delegate{Search();};
            results.Margin=new Thickness(0,0,9,0);
            viewport=new ScrollViewer{MaxHeight=280,Content=results,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                                      HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            addAll=ui.Btn("Добавить все",()=>AddPaths(pending),"",true,false,false);
            addAll.Padding=Pad(13,7);addAll.Height=34;addAll.Visibility=Visibility.Collapsed;
            var close=ui.TinyButton("close","Закрыть список",Close);
            close.Margin=new Thickness(10,0,0,0);
            var header=Pair(T("Поиск по имени программы",15,Fg,true),H(addAll,close),8);
            picker=Card(Stack(header,Below(filter,8),Below(viewport,8),Below(summary,10)));
            picker.Visibility=Visibility.Collapsed;
            picker.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
        }
        void Close(){picker.Visibility=Visibility.Collapsed;}
        public void Build(Func<IEnumerable<string>> snapshot){
            if(!forVpn)ui.Intro("Выберите программы, для которых Zapret должен пропускать соединения без изменений.");
            var file=ui.Btn("Выбрать .exe",()=>{
                var dlg=new OpenFileDialog{Title=forVpn?"Выбрать приложения для VPN":"Добавить приложение в исключения",Filter="Приложения Windows (*.exe)|*.exe",Multiselect=true};
                if(dlg.ShowDialog(ui)==true)AddPaths(dlg.FileNames);
            },"add",true);
            var open=ui.Btn("Из запущенных",()=>{
                paths=snapshot().Distinct(comparer).OrderBy(x=>Path.GetFileName(x),comparer).ThenBy(x=>x,comparer).ToArray();
                picker.Visibility=Visibility.Visible;Search();filter.Focus();
            });
            open.Margin=new Thickness(10,0,0,0);
            var actions=H(file,open);
            if(forVpn)actions.IsEnabled=picker.IsEnabled=selected.IsEnabled=ui.VpnEditable;
            if(needsApply){
                var apply=ui.Btn("Применить настройки",ui.Apply,"Обновления");
                apply.Margin=new Thickness(10,0,0,0);actions.Children.Add(apply);
            }
            ui.Add(actions,19);ui.Add(picker,14);ui.Add(title,20);ui.Add(selected);
            ui.Add(T(forVpn?"Правила привязаны к пути .exe. Добавьте и сетевые процессы программы. После обновления проверьте, не изменился ли путь. DNS остаётся общим для туннеля.":"Правило действует по полному пути .exe. Если программа использует отдельный сетевой процесс, добавьте его тоже. При общем порте или неизвестном владельце AVEN оставляет соединение без изменений.",13,Mute),16);
            ShowSelection();
        }
        void AddPaths(IEnumerable<string> extra){
            SaveSelection(Selection.Concat(extra).Distinct(comparer).ToList());
        }
        void SaveSelection(List<string> next){
            var old=Selection;
            if(old.SequenceEqual(next,comparer))return;
            if(forVpn){
                Data.Check(next.Count<=256,"Максимум 256 приложений VPN.");
                ui.SaveVpn(v=>v.Apps=next,false);ShowSelection();SyncResults();return;
            }
            Data.Check(next.Count<=Options.MaxApps,"Можно добавить ещё "+(Options.MaxApps-old.Count)+" приложений. Лимит исключений — "+Options.MaxApps+".");
            ui.Remember();ui.c.Apps=next;
            try{ui.Changed(picker.Visibility!=Visibility.Visible);}
            catch{ui.c.Apps=old;throw;}
            ShowSelection();SyncResults();
        }
        void ShowSelection(){
            title.Text=(forVpn?"Выбранные приложения":"Исключённые приложения")+"  ·  "+Selection.Count;
            var list=Stack();
            if(Selection.Count==0){
                list.Children.Add(T("Список пуст",15,Fg,true));
                list.Children.Add(Below(T("Здесь появятся приложения, которые вы выберете.",14,Mute),6));
            }
            foreach(string path in Selection){
                string current=path;
                if(list.Children.Count>0)list.Children.Add(Rule());
                var hint=forVpn?"Убрать из списка":"Убрать из исключений";
                var remove=ui.TinyButton("close",hint,()=>
                    SaveSelection(Selection.Where(x=>!comparer.Equals(x,current)).ToList()));
                AutomationProperties.SetName(remove,hint+" "+current);
                list.Children.Add(Row(Path.GetFileName(path),(File.Exists(path)?"":"Файл не найден · ")+path,remove));
            }
            selected.Child=list;
        }
        void Search(){
            var query=filter.Text.Trim();
            matches=paths.Where(x=>x.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            results.Children.Clear();syncRows.Clear();
            if(matches.Length==0)results.Children.Add(Below(T("Совпадений нет. Попробуйте другое название.",14,Mute),10));
            foreach(string path in matches)AddResult(path);
            SyncResults();viewport.ScrollToTop();
        }
        void AddResult(string path){
            // Keep both hit targets fixed, even with hover and press animations enabled.
            Action add=()=>AddPaths(new[]{path});
            var label=ui.Btn("",add,"",false,true,false);
            label.HorizontalContentAlignment=HorizontalAlignment.Stretch;label.Padding=Pad(8,8);
            label.Content=Stack(T(Path.GetFileName(path),15,Fg,true),Below(T(path,13,Mute),4));
            var plus=ui.Btn("",add,"",false,true,false);
            plus.Width=plus.Height=38;plus.Padding=new Thickness(0);
            results.Children.Add(Pair(label,plus,6));
            bool? previous=null;
            syncRows.Add(included=>{
                bool done=included.Contains(path);
                if(previous==done)return;
                previous=done;
                label.IsEnabled=plus.IsEnabled=!done;
                label.Opacity=done?.8:1;plus.Opacity=1;
                plus.Content=IconShape(done?"check":"add",done?Mint:Accent,20);
                plus.Background=B(done?"#263E3C":"#363249");
                plus.ToolTip=forVpn?(done?"Уже в списке":"Добавить в список"):(done?"Уже в исключениях":"Добавить в исключения");
                var name=(done?(forVpn?"В списке ":"В исключениях "):"Добавить ")+path;
                AutomationProperties.SetName(label,name);AutomationProperties.SetName(plus,name);
            });
        }
        void SyncResults(){
            var included=new HashSet<string>(Selection,comparer);
            foreach(var update in syncRows)update(included);
            pending=matches.Where(x=>!included.Contains(x)).ToArray();
            addAll.Visibility=matches.Length>1&&filter.Text.Trim().Length>0?Visibility.Visible:Visibility.Collapsed;
            addAll.Content=pending.Length==0?"Все добавлены":"Добавить все  ·  "+pending.Length;
            addAll.IsEnabled=pending.Length>0;
            summary.Text="Найдено  ·  "+matches.Length+(forVpn?"      В списке  ·  ":"      В исключениях  ·  ")+(matches.Length-pending.Length);
            if(ui.dirty&&needsApply)summary.Text+="      Нажмите «Применить настройки»";
        }
    }
}
}
