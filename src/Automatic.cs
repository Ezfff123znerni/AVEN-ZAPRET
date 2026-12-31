using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.NetworkInformation;

namespace Aven {
// Keeps the concrete Flowseal name separate from the user's selection of automatic mode.
sealed class AutoPolicy {
    public const int SlowMs=1500;
    readonly int[] misses=new int[4];
    readonly int[] outages=new int[2];
    DateTime retryAt=DateTime.MinValue;
    public DateTime Next;
    public string Note="";
    public AutoPolicy(DateTime started){Next=started.AddSeconds(10);}
    public static string[] Initial(string[] all,string current,List<Round> rounds){
        if(!rounds.Any(r=>!r.Recovery&&r.Table.Any(x=>x.Ok>0&&all.Contains(x.Name))))return all;
        return new[]{current}.Concat(Candidates(all,current,rounds,0,4)).Intersect(all).ToArray();
    }
    public static string[] Candidates(IEnumerable<string> all,string current,List<Round> rounds,int offset,int size){
        var ranked=rounds.Where(x=>!x.Recovery).SelectMany(x=>x.Table.Where(s=>s.Ok>0).Select(s=>s.Name))
                        .Concat(all).Intersect(all).Where(x=>x!=current).ToArray();
        if(ranked.Length==0)return ranked;
        return ranked.Skip(offset%ranked.Length).Concat(ranked.Take(offset%ranked.Length)).Take(size).ToArray();
    }
    void Reset(){Array.Clear(misses,0,4);Array.Clear(outages,0,2);}
    public bool Observe(DateTime now,Checkpoint point,bool network){
        Next=now.AddMinutes(1);
        if(!network||point==null){
            Reset();Note="Ожидаю сеть";Next=now.AddSeconds(15);return false;
        }
        for(int i=0;i<4;i++)misses[i]=point.Times[i]<0||point.Times[i]>=SlowMs?misses[i]+1:0;
        for(int i=0;i<2;i++)outages[i]=point.Good(i)==0?outages[i]+1:0;
        if(misses.All(x=>x==0)){Note="Все 4 адреса доступны";return false;}
        if(now<retryAt){Note="Повторный подбор после "+retryAt.ToLocalTime().ToString("HH:mm");return false;}
        // Require repeat failures at the same endpoint. A full outage needs only two rounds.
        if(!outages.Any(x=>x>=2)&&!misses.Any(x=>x>=3)){
            Note="Повторная проверка через 15 с";Next=now.AddSeconds(15);return false;
        }
        Reset();return true;
    }
    public void Recovered(DateTime now,bool changed){
        Reset();retryAt=now.AddMinutes(changed?5:1);Next=now.AddMinutes(1);
        Note=changed?"Связь восстановлена":"Сохранил прежний обход";
    }
    public static bool Better(Checkpoint original,Checkpoint trial){
        if(trial==null||trial.Good(0)==0||trial.Good(1)==0||
           Enumerable.Range(0,4).Any(i=>original.Times[i]>=0&&trial.Times[i]<0))return false;
        if(trial.Times.Count(v=>v>=0)>original.Times.Count(v=>v>=0))return true;
        int peak=original.Times.Max();
        return peak>=SlowMs&&trial.Times.Max()<=peak*0.75&&trial.Times.Sum()<original.Times.Sum();
    }
    public static Sample Score(Checkpoint point){
        var ok=point.Times.Where(t=>t>=0).ToArray();
        return new Sample{Name=point.Strategy,Times=point.Times,Count=4,Good=ok.Length,Ms=ok.Length==0?double.MaxValue:ok.Average()};
    }
    public static bool Strong(Sample s){
        return s!=null&&s.Good==4&&s.Times.Max()<SlowMs;
    }
    public static string[] Remaining(string[] all,string[] checkedNames,bool automatic,Sample best){
        return automatic&&!Strong(best)?all.Except(checkedNames).ToArray():new string[0];
    }
    // Keep only endpoints that worked in both passes. A fast partial response from
    // one service cannot win a scan for both YouTube and Discord.
    public static Sample Confirm(List<Sample> scores,Func<string,Sample> repeat,Func<bool> cancel){
        var candidates=scores.Where(x=>!x.Confirmed&&x.Both).OrderByDescending(x=>x.Good)
            .ThenBy(x=>x.Ms).Take(3).ToArray();
        foreach(var first in candidates){
            if(cancel())return null;
            var next=repeat(first.Name);
            if(cancel())return null;
            var point=new Checkpoint{Strategy=first.Name,Times=Enumerable.Range(0,4).Select(i=>
                next==null||first.Times[i]<0||next.Times[i]<0?-1:Math.Max(first.Times[i],next.Times[i])).ToArray()};
            var result=Score(point);result.Confirmed=true;
            scores[scores.IndexOf(first)]=result;
            if(Strong(result))break;
        }
        return Bench.Top(scores.Where(x=>x.Confirmed&&x.Both));
    }
    // Only keep a replacement after a second, independent confirmation on that strategy.
    public static Checkpoint Find(Checkpoint before,string[] names,Func<string,Checkpoint> tryNext,
                                  Func<string,Checkpoint> confirm,Func<bool> cancel,List<Sample> scores){
        foreach(var name in names){
            if(cancel())break;
            var point=tryNext(name);
            if(point==null||cancel())continue;
            if(Better(before,point)){
                var again=confirm(name);
                if(cancel())break;
                if(Better(before,again)){
                    var stable=new Checkpoint{Strategy=name,Time=again.Time,Times=Enumerable.Range(0,4)
                        .Select(i=>point.Times[i]<0||again.Times[i]<0?-1:Math.Max(point.Times[i],again.Times[i])).ToArray()};
                    if(Better(before,stable)){scores.Add(Score(stable));return again;}
                }
                if(again!=null)point=again;
            }
            scores.Add(Score(point));
        }
        return null;
    }
}

partial class Engine {
    static bool Online(){
        try{return NetworkInterface.GetIsNetworkAvailable();}catch{return false;}
    }
    int autoOffset;
    void SaveWinner(){
        if(!S.Service)return;
        var stored=Data.Parse<Options>(Data.Read(Manager.ServiceConfig));
        if(stored.Id!=c.Id)return;
        stored.Strategy=c.Strategy;Data.Write(Manager.ServiceConfig,Data.Json(stored));
    }
    void AutoCheck(AutoPolicy policy){
        var point=Online()?Checkpoint.Measure(c.Strategy,stopping):null;
        if(stopping())return;
        S.LastCheck=point;
        if(!policy.Observe(DateTime.UtcNow,point,point!=null&&Online())){
            S.AutoNote=policy.Note;Publish("on",S.Message);return;
        }
        string before=c.Strategy;
        const int limit=5;
        var names=AutoPolicy.Candidates(pkg.Strategies,before,Round.Read(),autoOffset,limit);
        var scores=new List<Sample>{AutoPolicy.Score(point)};
        S.Done=0;S.Total=names.Length;S.Report="";S.AutoNote="";
        var replacement=AutoPolicy.Find(point,names,name=>{
            S.Name=name;Publish("scan","Автоматический подбор   ·   "+Package.Label(name)+"   ·   "+(S.Done+1)+" из "+S.Total);
            S.Done++;
            try{
                Start(name,false);
                var trial=Checkpoint.Measure(name,stopping);
                return proc.HasExited?null:trial;
            }catch(Exception){
                if(Data.Legacy()&&(proc==null||proc.HasExited))throw;
                return null;
            }
        },name=>{
            var test=Checkpoint.Measure(name,stopping);
            return proc.HasExited?null:test;
        },()=>stopping()||!Online(),scores);
        if(stopping())return;
        if(replacement!=null){
            c.Strategy=replacement.Strategy;autoOffset=0;
            S.Report="Автоматический режим   ·   "+Package.Label(before)+" → "+Package.Label(c.Strategy)+"   ·   "+replacement.Times.Count(x=>x>=0)+" из 4";
            SaveWinner();
        }else{
            autoOffset+=S.Done;
            if(S.Done>0)Start(before,true);
            S.Report="Подходящей замены нет. Оставил "+Package.Label(before)+".";
        }
        if(stopping())return;
        if(scores.Count>1)try{Round.Push(scores,false,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        policy.Recovered(DateTime.UtcNow,replacement!=null);
        S.LastCheck=replacement;S.AutoNote=policy.Note;S.ConnectedAt=DateTime.UtcNow.Ticks;
        S.Name=c.Strategy;Publish("on",S.Report);
    }
}
}

