using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace Aven {
public class Checkpoint {
    public long Time;
    public string Strategy;
    public int[] Times;
    public int Value(int group){
        var ok=Times.Skip(group*2).Take(2).Where(x=>x>=0).ToArray();
        return ok.Length==0?-1:(int)Math.Round(ok.Average());
    }
    public int Good(int group){return Times.Skip(2*group).Take(2).Count(x=>x>=0);}
    public static string Storage{get{return Path.Combine(Data.User,"checks.json");}}
    public static List<Checkpoint> Read(){
        try{
            if(File.Exists(Storage))return Data.Parse<List<Checkpoint>>(Data.Read(Storage)).Where(x=>x!=null&&x.Times!=null&&x.Times.Length==4&&x.Time>0&&x.Time<DateTime.MaxValue.Ticks).Take(180).ToList();
        }catch{}
        return new List<Checkpoint>();
    }
    public static Checkpoint Measure(string name,Func<bool> cancel=null){
        if(cancel==null)cancel=()=>false;
        var hosts=Bench.Sites(new Options(),"scan");
        int[] values=Enumerable.Repeat(-1,4).ToArray();
        Parallel.For(0,4,i=>{
            var test=Bench.CheckSite(hosts[i],0,false,cancel,true);
            if(test.Ok)values[i]=Math.Max(1,(int)Math.Round(test.Ms));
        });
        return new Checkpoint{Strategy=name,Time=DateTime.UtcNow.Ticks,Times=values};
    }
    public string Date{get{return new DateTime(Time,DateTimeKind.Utc).ToLocalTime().ToString("dd.MM   HH:mm:ss");}}
}
class TraceLine:FrameworkElement {
    public int[] Samples=new int[0];
    public Color Tone;
    public bool Large;
    public Action<int> Hover;
    public int CursorIndex=-1;
    public TraceLine(){
        MouseMove+=(o,e)=>{
            if(!Large||Samples.Length==0||ActualWidth<10)return;
            int k=(int)Math.Round((Samples.Length-1)*(e.GetPosition(this).X-4)/(ActualWidth-8));
            k=Math.Max(0,Math.Min(k,Samples.Length-1));
            if(k!=CursorIndex&&Hover!=null)Hover(k);
        };
        MouseLeave+=delegate{if(Large&&Hover!=null)Hover(-1);};
    }
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        if(w<8||h<8)return;
        if(Large)dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
        var grid=Art.Stroke(Art.Fade(Tone,.17),1);
        for(int i=1;i<=3;i++)dc.DrawLine(grid,new Point(0,h*i/4),new Point(w,h*i/4));
        int max=Math.Max(200,Samples.DefaultIfEmpty(0).Max());
        Pen pen=Art.Stroke(Tone,2);
        Point? prior=null;
        var gradient=new LinearGradientBrush(Art.Fade(Tone,.32),Art.Fade(Tone,.01),90);
        for(int i=0;i<Samples.Length;i++){
            int n=Samples[i];
            double x=Samples.Length==1?w*.5:4+(w-8)*i/(Samples.Length-1);
            double y=n<0?h-4:h-5-(h-11)*n/(double)max;
            var pt=new Point(x,y);
            if(prior.HasValue&&n>=0){
                var poly=new StreamGeometry();
                using(var ctx=poly.Open()){
                    ctx.BeginFigure(new Point(prior.Value.X,h),true,true);ctx.LineTo(prior.Value,false,false);ctx.LineTo(pt,false,false);ctx.LineTo(new Point(x,h),false,false);
                }
                dc.DrawGeometry(gradient,null,poly);dc.DrawLine(pen,prior.Value,pt);
            }
            if(n<0||i==Samples.Length-1||Large||Samples.Length<8){
                var tint=n<0?Art.Rgb(0xff9889):Tone;
                double r=i==Samples.Length-1?3:2;
                if(i==Samples.Length-1)dc.DrawEllipse(Art.Solid(Art.Fade(tint,.21)),null,pt,7,7);
                dc.DrawEllipse(Art.Solid(tint),null,pt,r,r);
            }
            if(CursorIndex==i){
                dc.DrawLine(Art.Stroke(Art.Fade(Tone,.65),1),new Point(x,0),new Point(x,h));
                dc.DrawEllipse(Art.Solid(n<0?Art.Rgb(0xff9889):Tone),Art.Stroke(Art.Rgb(0xffffff),1.5),pt,4.2,4.2);
            }
            prior=n<0?(Point?)null:pt;
        }
    }
}
partial class Main{
    List<Checkpoint> checks;
    Task historyWrite=Task.FromResult(0);
    async void SaveHistory(){
        // Snapshot on the dispatcher. Serial writes keep a later clear ahead of any stale data.
        var copy=checks.ToArray();
        string destination=Checkpoint.Storage;
        try{
            historyWrite=historyWrite.ContinueWith(_=>Data.Write(destination,Data.Json(copy)),TaskScheduler.Default);
            await historyWrite;
        }catch(Exception e){
            if(!quitting)Notify("Не удалось сохранить историю замеров. "+e.Message,true);
        }
    }
    void FlushHistory(){
        if(historyWrite.IsCompleted)return;
        try{historyWrite.Wait(1000);}catch(AggregateException){}
    }
    DateTime nextMeasure=DateTime.MinValue;
    TextBlock chartLabel;
    TextBlock[] health=new TextBlock[2];
    void InspectPoint(int index){
        if(page!=7||chartLabel==null)return;
        var point=index<0?null:checks.Take(32).Reverse().ElementAtOrDefault(index);
        foreach(var trace in traces){trace.CursorIndex=point==null?-1:index;trace.InvalidateVisual();}
        chartLabel.Text=point==null?(checks.Count>0?"Наведите курсор на график, чтобы сравнить оба сервиса.":"Проверки не переключают текущую стратегию."):
          point.Date+"    ·    "+Package.Label(point.Strategy)+"    ·    YouTube   "+Ms(point.Value(0))+"    ·    Discord   "+Ms(point.Value(1));
        chartLabel.Foreground=B(point==null?Mute:Accent);
    }
    static string Quality(List<Checkpoint> window,int service){
        if(window.Count==0)return "Нет истории";
        int full=window.Count(x=>x.Good(service)==2);
        var ok=window.Select(x=>x.Value(service)).Where(v=>v>=0).OrderBy(v=>v).ToArray();
        int n=ok.Length;
        var median=n==0?"—":Ms((int)Math.Round((ok[(n-1)/2]+(double)ok[n/2])*.5));
        return "Оба адреса   "+full+" / "+window.Count+"     ·     Медиана   "+median;
    }
    bool measuring;
    bool[] warned=new bool[2];
    TextBlock checkTime;
    Button manualCheck;
    TextBlock[] times=new TextBlock[2],condition=new TextBlock[2];
    TraceLine[] traces=new TraceLine[2];
    TextBlock[] fineTimes=new TextBlock[4];
    StackPanel logRows;
    const string Rose="#FF9992",Blue="#9BAEFF";
    static string Ms(int v){return v<0?"Нет ответа":v+" мс";}
    static FrameworkElement Split(FrameworkElement a,FrameworkElement b,int gap=12){
        Grid row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition());row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(gap)});row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(b,2);row.Children.Add(a);row.Children.Add(b);return row;
    }
    static FrameworkElement Meter(double amount,string color){
        var grid=new Grid{Height=4};
        grid.Children.Add(new Border{Background=B("#393943"),CornerRadius=new CornerRadius(2)});
        var fill=new Grid();
        fill.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,amount),GridUnitType.Star)});
        fill.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,1-amount),GridUnitType.Star)});
        fill.Children.Add(new Border{Background=B(color),CornerRadius=new CornerRadius(2)});
        grid.Children.Add(fill);return grid;
    }
    static Border ChipIcon(string icon,string ink,string fill,int size=33){
        return new Border{Child=IconShape(icon,ink,19),Width=size,Height=size,CornerRadius=new CornerRadius(10),Background=B(fill),VerticalAlignment=VerticalAlignment.Center};
    }
    FrameworkElement LiveCard(int i,bool large){
        string ink=i==0?Rose:Blue;
        var badge=ChipIcon(i==0?"video":"voice",ink,i==0?"#472F36":"#303751",34);
        badge.Margin=new Thickness(0,0,10,0);
        var name=T(i==0?"YouTube":"Discord",15,Fg,true);
        times[i]=T("—",large?23:19,Fg,true);condition[i]=T("Нет замеров",12.5,Mute);
        var line=traces[i]=new TraceLine{Height=large?83:40,Tone=ColorOf(ink),Large=large,VerticalAlignment=VerticalAlignment.Center};
        Grid layout=Pair(H(badge,Stack(name,Below(condition[i],2))),times[i],4);
        if(large){line.Hover=InspectPoint;line.Cursor=Cursors.Cross;health[i]=T("",12.5,Mute);}
        var card=Card(Stack(layout,large?Below(line,12):null,large?Below(health[i],10):null),large?18:16,large?16:15);
        if(!large){
            name.Text+="   ";line.Width=67;
            layout.Children.Remove(times[i]);var end=H(line,times[i]);times[i].Margin=new Thickness(9,0,0,0);
            Grid.SetColumn(end,2);layout.Children.Add(end);
            card.SizeChanged+=delegate{line.Visibility=card.ActualWidth<350?Visibility.Collapsed:Visibility.Visible;};
            card.Cursor=Cursors.Hand;card.MouseLeftButtonUp+=delegate{Navigate(7);};
            card.ToolTip="Открыть мониторинг и историю";
        }
        return card;
    }
    void LivePanel(bool expanded){
        manualCheck=Btn("Проверить",()=>MeasureNow(true),"Диагностика",false,true);manualCheck.Padding=Pad(9,6);
        checkTime=T("",12.5,Mute);
        var head=Pair(H(T(expanded?"Последний замер":"Доступность",16,Fg,true),new Border{Width=12},checkTime),manualCheck);
        Add(head,expanded?0:10);Add(Split(LiveCard(0,expanded),LiveCard(1,expanded)),6);
        UpdateCheck();
    }
    void MonitorPage(){
        LivePanel(true);
        chartLabel=T("",13,Accent);Add(chartLabel,9);InspectPoint(-1);
        var hosts=Bench.Sites(c,"scan");var list=Stack();
        for(int i=0;i<4;i++){
            fineTimes[i]=T("",14,Fg,true);
            var row=Pair(T(hosts[i],14,Mute),fineTimes[i]);
            list.Children.Add(Below(row,i>0?10:0));
        }
        Add(Card(list));Add(T("График и статистика охватывают последние 32 замера HTTPS. При частичном сбое учитывается доступный адрес. Красная точка означает, что оба адреса не ответили.",13,Mute),10);
        Section("Проверки");
        if(c.Automatic||status.Automatic)Add(T("Авторежим проверяет связь раз в минуту при работающем Zapret, даже в трее. Настройки ниже управляют историей и дополнительными замерами.",13,Accent),9);
        var choices=new[]{0,30,60,180,300};var combo=Combo(new[]{"Только вручную","30 секунд","1 минута","3 минуты","5 минут"},Array.IndexOf(choices,prefs.Interval),157);
        combo.SelectionChanged+=delegate{if(combo.SelectedIndex>=0){prefs.Interval=choices[combo.SelectedIndex];prefs.Save();nextMeasure=DateTime.MinValue;UpdateCheck();}};
        Add(Card(Stack(Row("Интервал","Автоматические замеры идут при включённом Zapret.",combo),Rule(),
          Row("Проверять в трее","Продолжать замеры при скрытом окне.",Switch(prefs.Background,v=>{prefs.Background=v;prefs.Save();})),Rule(),
          Row("Сообщать о сбоях","После двух полных сбоев подряд и при восстановлении.",Switch(prefs.Alerts,v=>{prefs.Alerts=v;prefs.Save();})))));
        logRows=Stack();Add(Pair(T("История",17,Fg,true),H(Btn("Скопировать",CopyHistory,"copy",false,true),Btn("Очистить",()=>{
            if(checks.Count==0||!Confirm("Удалить все сохранённые замеры на этом компьютере? Рейтинг и профили останутся."))return;
            checks.Clear();SaveHistory();warned=new bool[2];UpdateCheck();
        },"close",false,true))),16);Add(Card(logRows,16,12));
        Add(T("Последние 180 замеров хранятся на этом компьютере.",13,Mute));
        UpdateCheck();
    }
    void CopyHistory(){
        Data.Check(checks.Count>0,"В истории пока нет замеров.");
        string rows=string.Join("\r\n",checks.Select(x=>x.Date+"\t"+Package.Label(x.Strategy)+"\t"+Ms(x.Value(0))+"\t"+Ms(x.Value(1))));
        Clipboard.SetText("Дата\tСтратегия\tYouTube\tDiscord\r\n"+rows);Notify("История скопирована без личных путей и IP-адресов.");
    }
    void UpdateCheck(){
        if((!sim&&(!WindowShown||mini))||(page!=7&&page!=0)||manualCheck==null)return;
        var recent=checks.FirstOrDefault();
        bool same=recent!=null&&recent.Strategy==(Running?status.Name:"Без Zapret");
        string stamp=recent==null?"":new DateTime(recent.Time,DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss");
        checkTime.Text=measuring?"Проверяю…":Scanning?"Идёт подбор":recent==null?"":stamp+(same?"":" · прошлый замер");
        manualCheck.IsEnabled=!measuring&&!Scanning&&!busy;
        for(int i=0;i<2;i++){
            if(times[i]==null)continue;
            int good=recent==null?-1:recent.Good(i);
            times[i].Text=recent==null?"—":Ms(recent.Value(i));
            times[i].FontSize=good==0?14:page==7?23:19;
            condition[i].Text=good==2?"Доступен":good==1?"Доступен частично":good==0?"Недоступен":"Нет замеров";
            condition[i].Foreground=B(good==2?Mint:good==1?"#FDC978":good==0?Rose:Mute);
            traces[i].Samples=checks.Take(page==7?32:12).Reverse().Select(x=>x.Value(i)).ToArray();traces[i].InvalidateVisual();
        }
        if(page!=7||logRows==null)return;
        InspectPoint(-1);
        for(int i=0;i<2;i++)health[i].Text=Quality(checks.Take(32).ToList(),i);
        for(int i=0;i<4;i++)fineTimes[i].Text=recent==null?"—":Ms(recent.Times[i]);
        if(logRows.Children.Count!=0&&object.ReferenceEquals(logRows.Tag,recent))return;
        logRows.Tag=recent;
        logRows.Children.Clear();
        var rows=checks.Take(24).ToList();
        if(rows.Count==0)logRows.Children.Add(T("Нажмите «Проверить», чтобы сделать первый замер.",13,Mute));
        else {
            Func<string,string,string,string,bool,Grid> row=(when,st,y,d,head)=>{
                var left=T(when,13,Mute);left.Width=128;
                var yt=T(y,13,head?Mute:Fg);yt.Width=93;
                var ds=T(d,13,head?Mute:Fg);ds.Width=93;
                return Pair(Pair(left,T(st,13,head?Mute:Fg),8,true),H(yt,ds),6);
            };
            logRows.Children.Add(row("Время","Стратегия","YouTube","Discord",true));
            foreach(var x in rows)logRows.Children.Add(Below(row(x.Date,Package.Label(x.Strategy),Ms(x.Value(0)),Ms(x.Value(1)),false),12));
        }
    }
    void CheckIfDue(){
        if(!sim&&!measuring&&!busy&&!Scanning&&Running&&prefs.Interval>0&&DateTime.UtcNow>=nextMeasure&&
            (prefs.Background||(IsVisible&&WindowState!=WindowState.Minimized&&(page==0||page==7||mini)))){
            if(status.Automatic){
                var last=status.LastCheck;
                if(last!=null&&last.Strategy==status.Name&&last.Times!=null&&last.Times.Length==4&&
                    last.Time>(checks.Count==0?0:checks[0].Time)&&last.Time>DateTime.UtcNow.AddSeconds(-72).Ticks){
                    RememberCheck(last);UpdateCheck();
                    nextMeasure=DateTime.UtcNow.AddSeconds(Math.Max(0,prefs.Interval-5));return;
                }
                if(prefs.Interval>=60)return;
            }
            MeasureNow(false);
        }
    }
    void RememberCheck(Checkpoint point){
            string active=point.Strategy;
            checks.Insert(0,point);if(checks.Count>180)checks.RemoveRange(180,checks.Count-180);
            SaveHistory();
            for(int i=0;i<2;i++){
                string name=i==0?"YouTube":"Discord";
                if(prefs.Alerts&&Running&&checks.Count>1&&checks[1].Strategy==active){
                    if(point.Good(i)==0&&checks[1].Good(i)==0&&!warned[i]){warned[i]=true;Notify(name+" не отвечает второй раз подряд."+(status.Automatic?" Автоматический режим следит за связью.":" Проверьте другой обход."),true);}
                    else if(warned[i]&&point.Good(i)==2){warned[i]=false;Notify(name+" снова доступен.");}
                }
            }
    }
    async void MeasureNow(bool manual){
        if(measuring||Scanning||busy)return;
        string key=status.Id,phase=status.Phase,active=Running?status.Name:"Без Zapret";
        measuring=true;UpdateCheck();
        try{
            var point=await Task.Run(()=>Checkpoint.Measure(active));
            if(quitting||status.Id!=key||status.Phase!=phase||busy||Scanning||Running&&status.Name!=active)return;
            RememberCheck(point);
            if(manual){
                Notify("YouTube  ·  "+Ms(point.Value(0))+"     Discord  ·  "+Ms(point.Value(1)));
                mascot.React(point.Times.All(v=>v>=0)?"win":"think");
            }
        }catch(Exception e){if(manual)Notify(e.Message,true);}
        finally{
            nextMeasure=DateTime.UtcNow.AddSeconds(Math.Max(10,prefs.Interval));measuring=false;UpdateCheck();
        }
    }
}
}


