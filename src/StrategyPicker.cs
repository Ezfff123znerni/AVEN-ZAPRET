using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Aven {
partial class Main {
    void ShowStrategy(){
        var label=c.Automatic?"Автоматический":Package.Label(c.Strategy);
        var text=T(label,14,Fg,true);
        text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
        strategy.Background=B("#2C2A3E");strategy.BorderBrush=B("#504A69");
        strategy.Content=Pair(Pair(IconShape(c.Automatic?"scan":"Профили",Accent,19),text,10,true),
                              IconShape("tiles",Accent,17),8);
        AutomationProperties.SetName(strategy,"Выбрать стратегию, "+label);
    }
    void ChooseMode(){
        if(busy||Scanning||modal!=null)return;
        var names=new[]{"Автоматический"}.Concat(pack.Strategies.Select(Package.Label)).ToArray();
        int selected=StrategyIndex();
        var filter=Input("");filter.Width=224;filter.Height=36;
        filter.Padding=new Thickness(33,6,9,6);
        var prompt=T("Поиск стратегий",14,Mute);
        prompt.Margin=new Thickness(35,0,9,0);prompt.IsHitTestVisible=false;
        AutomationProperties.SetName(filter,"Поиск стратегий");
        var glass=IconShape("magnify",Mute,17);glass.IsHitTestVisible=false;
        glass.HorizontalAlignment=HorizontalAlignment.Left;glass.Margin=new Thickness(10,0,0,0);
        var find=new Grid();find.Children.Add(filter);find.Children.Add(glass);find.Children.Add(prompt);
        var close=TinyButton("close","Закрыть",()=>closeModal());
        AutomationProperties.SetName(close,"Закрыть выбор стратегии");
        close.Margin=new Thickness(8,0,0,0);
        var header=Pair(T("Выбор стратегии",20,Fg,true),H(find,close));
        var grid=new UniformGrid{Columns=3,Margin=new Thickness(-3,0,-3,0)};
        var caption=T("",13,Mute,true);
        var empty=T("Ничего не найдено. Попробуйте другое название.",14,Mute);
        empty.HorizontalAlignment=HorizontalAlignment.Center;empty.Margin=Pad(0,32);
        var viewport=new ScrollViewer{Content=grid,Height=320,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false};
        var results=new Grid();results.Children.Add(viewport);results.Children.Add(empty);
        Action<int> choose=index=>{
            if(busy||Scanning){closeModal();Notify("Дождитесь окончания проверки.");return;}
            closeModal();SelectMode(index);
        };
        Func<int,Button> option=index=>{
            bool auto=index==0,picked=index==selected;
            var button=Btn("",()=>choose(index),"",false,false,false);
            button.Tag=index;button.Height=auto?62:34;
            button.Padding=Pad(auto?15:11,0);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Margin=auto?Gap(16):new Thickness(3);
            button.Background=B(picked?"#39344E":"#292B36");
            button.BorderBrush=B(picked?"#AD9BEA":"#373946");
            var marks=H();
            if(!auto&&prefs.Stars.Contains(pack.Strategies[index-1])){
                var fav=IconShape("star","#FFD34F",15,true);
                fav.Margin=new Thickness(0,0,picked?6:0,0);marks.Children.Add(fav);
            }
            if(picked)marks.Children.Add(IconShape("check",Accent,18));
            var text=T(names[index],auto?15:13.5,picked?"#D6CAFF":Fg,auto||picked);
            text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
            if(names[index].Length>20)button.ToolTip=names[index];
            FrameworkElement label=text;
            if(auto){
                var info=Stack(text,Below(T("Следит за связью и меняет обход при повторных сбоях",13,Mute),3));
                info.VerticalAlignment=VerticalAlignment.Center;
                label=Pair(IconShape("scan",Accent,26),info,13,true);
            }
            button.Content=Pair(label,marks,5);
            AutomationProperties.SetName(button,names[index]+(picked?", выбрано":""));
            return button;
        };
        var automatic=option(0);
        var items=Enumerable.Range(1,names.Length-1).Select(option).ToArray();
        var box=Card(Stack(header,automatic,Below(caption,16),Below(results,7)),21,18);
        box.Width=704;box.HorizontalAlignment=HorizontalAlignment.Center;box.VerticalAlignment=VerticalAlignment.Center;
        box.BorderBrush=B("#4A4A5E");ShowOverlay(box);
        KeyboardNavigation.SetTabNavigation(modal,KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetDirectionalNavigation(modal,KeyboardNavigationMode.Contained);
        Action render=()=>{
            var query=filter.Text.Trim();
            prompt.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            grid.Children.Clear();
            for(int i=0;i<items.Length;i++)
                if(names[i+1].IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)grid.Children.Add(items[i]);
            caption.Text=(query.Length==0?"Вручную":"Найдено")+"   ·   "+grid.Children.Count;
            empty.Visibility=grid.Children.Count==0?Visibility.Visible:Visibility.Collapsed;
            viewport.ScrollToTop();
        };
        filter.TextChanged+=delegate{render();};
        filter.PreviewKeyDown+=(s,e)=>{
            if(e.Key!=Key.Enter&&e.Key!=Key.Down)return;
            e.Handled=true;
            if(e.Key==Key.Enter&&filter.Text.Trim()=="")return;
            var target=filter.Text.Trim()==""?automatic:grid.Children.OfType<Button>().FirstOrDefault();
            if(target==null)return;
            if(e.Key==Key.Down)target.Focus();else Safe(()=>choose((int)target.Tag));
        };
        render();filter.Focus();Appear(box);
    }
}
}
