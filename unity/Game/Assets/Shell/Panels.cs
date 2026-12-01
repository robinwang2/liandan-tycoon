using System;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine.UIElements;
using static Liandan.Shell.GameShell;

namespace Liandan.Shell
{
    internal static class TopBar
    {
        internal static void Draw(GameShell game)
        {
            var bar = Box(game.Root,"bar"); var state = game.View; var data = state.Snapshot;
            string Fixed(double value,int digits)=>Liandan.Kernel.GameState.DisplayFixed(value,digits);
            var brand=game.Button(bar,"menu","",game.OpenMenu);
            brand.AddToClassList("brand-group");
            var logo=Box(brand,"brand-mark");
            if(data["co"]?["logo"] is JsonNode mark)
                game.Picture(logo,"logo-"+mark+"-"+(data["co"]?["brand"]?.ToString()??"#ff6b4a").TrimStart('#'),36,36);
            else Label(logo,"🖥","brand-symbol");
            var brandText=Box(brand,"brand-lines");
            var brandHead=Box(brandText,"metric-head");
            Label(brandHead,state.Company.Name,"brand-title");
            Label(brandHead,game.DisplayTables.Definition("STAGES")[(int)Number(data["stage"]!)]!["name"]!.ToString(),"brand-stage");
            Label(brandText,state.MonthHeading(),"brand-date");
            var chips = Box(bar,"metric-chips");
            void Chip(string key,string value,Func<string> detail,string? statusClass=null)
            {
                if(key=="rank" ? !game.Open("model") : !game.Allows("chip",key)) return;
                var chip=Box(chips,"metric-chip");
                if(!string.IsNullOrEmpty(statusClass)) chip.AddToClassList(statusClass);
                string icon=key switch {"val"=>"valuation","rank"=>"trophy","equity"=>"pie",_=>key};
                game.Picture(chip,"icon-"+icon,19,19);
                var lines=Box(chip,"metric-lines");
                var head=Box(lines,"metric-head");
                Label(head,game.Text("ui.top."+key),"metric-key");
                Label(head,value,"metric-value");
                Label(lines,detail(),"metric-note");
                game.Hover(chip,()=>value+"\n"+detail());
            }
            double cashRunway=state.ReadBotValue("runway"),cashNet=Number(state.Revenue()["total"]!)-Number(state.Costs()["total"]!);
            string? cashStatus=cashNet<0 && cashRunway<game.Tables.Parameter("advice.cash.runway")?"chip-bad":cashNet>=0?"chip-good":null;
            Chip("cash",state.Currency(Number(data["cash"]!)),()=>{
                double runway=cashRunway,net=cashNet;
                string months=runway<1?game.Text("ui.top.runway.lt1"):Fixed(Math.Floor(runway),0);
                string note=runway>=99?game.Text("ui.top.profit"):game.Text("ui.top.runway",("月数",months));
                return game.Text("ui.top.net",("净",state.Currency(net,true)),("续航",note));
            },cashStatus);
            double users=Number(data["users"]!),fake=Number(data["fake"]!),equity=Number(data["equity"]!);
            Chip("val",state.Currency(state.Valuation()),()=>game.Text("ui.top.perf",("业绩",Fixed(state.Performance(),2))));
            Chip("users",state.UsersText(users+fake),()=>fake>.5?game.Text("ui.top.fake",("假用户",state.UsersText(fake))):game.Text("ui.top.share",("份额",Fixed(users/state.Market*100,1))));
            if(data["model"] is JsonObject model)
                Chip("rank",game.Text("ui.top.rankN",("名次",state.Rank)),()=>game.Text("ui.top.bench",("模型",model["name"]!),("跑分",Fixed(Number(model["bench"]!),1))));
            else Chip("rank",game.Text("ui.top.wrapper"),()=>game.Text("ui.top.model"));
            Chip("equity",Fixed(equity,0)+"%",()=>game.Text(equity<game.DisplayTables.Parameter("coup.equity")?"ui.top.equity.warn":"ui.top.equity.ok"),
                equity<game.Tables.Parameter("ui.equityBad")?"chip-bad":null);
            game.Button(bar,"language",game.Language.English?"中文":"EN",()=>game.SetLanguage(!game.Language.English));
            int ap=(int)Number(data["ap"]!);
            var points=Label(bar,new string('●',Math.Max(0,ap))+new string('○',Math.Max(0,(int)state.MonthlyActionPoints-ap)),"ap-dots");
            points.tooltip=game.Text("ui.top.ap")+" "+ap;
            game.IconButton(bar,"settings","settings",game.Text("ui.set.h"),game.OpenSettings);
            var next=game.Button(bar,"month",game.Text("ui.top.next"),game.NextCeoMonth);
            next.AddToClassList("primary");
            game.Picture(next,"icon-next",18,18);
            game.DrawFps(bar);
        }
    }
    internal static class ActionList
    {
        internal static void Draw(GameShell game, VisualElement parent)
        {
            game.Menu = game.View.ViewMenu(); var tabs = Box(parent,"tab-strip");
            foreach (var row in game.DisplayTables.GetActionTabs())
            {
                string tab = row!["id"]!.ToString();
                if(!game.Allows("left",tab))continue;
                bool suggested=game.Advice.Any(h=>h!["act"] is JsonNode act && game.Recommended(act.ToString()) && game.Rows[act.ToString()]["tab"]!.ToString()==tab);
                string caption=game.Language.English && tab=="ops" ? "Ops" : row["name"]!.ToString();
                var button=game.Button(tabs,"tab:"+tab,caption,()=> { game.Tab=tab; game.Draw(); },true,game.Tab==tab);
                button.tooltip=row["name"]!.ToString();
                button.EnableInClassList("suggested-tab",suggested && game.Tab!=tab);
                var icon=tab switch {"rd"=>"flask","team"=>"people","cap"=>"coins","pr"=>"megaphone","ops"=>"gear",_=>"flag"};game.Picture(button,"icon-"+icon,18,18);
            }
            var list = Scroll(parent);
            var dashboard=new Dashboard(game,list);
            if(game.Tab=="ops") dashboard.Operations();
            if(game.Tab=="ideo") dashboard.Ideology();
            bool hasAct=false;
            foreach (var entry in game.Menu)
            {
                var item=entry!; string id=item["id"]!.ToString(); var row=game.Rows[id]; if(item["name"]==null || row["tab"]!.ToString()!=game.Tab) continue;
                if(!game.Allows("act",id))continue;
                if(!hasAct && game.Tab=="ideo") Label(list,game.Text("ui.acts.h"),"section-divider");
                hasAct=true;
                var why=item["why"]?.ToString(); var cost=game.View.Currency((double)item["cost"]!);
                var cooldown=game.View.CooldownText(id); if(cooldown.Length>0 && why!=cooldown)why=string.Join(" · ",new[]{why,cooldown}.Where(value=>!string.IsNullOrEmpty(value)));
                var action=game.Button(list,"act:"+id,"",()=>game.Act(id),string.IsNullOrEmpty(why));
                action.AddToClassList("action-card");
                if(row["shady"]!=null && (bool)row["shady"]!) action.AddToClassList("shady");
                if(game.Recommended(id) && string.IsNullOrEmpty(why)) action.AddToClassList("rec");
                var icon=Box(action,"action-icon");
                if(id is "code" or "release" or "furnace" or "sprint" or "paper")
                {
                    string glyph=id switch {"release"=>"rocket","furnace"=>"swap","sprint"=>"puzzle",_=>id};
                    game.Picture(icon,"icon-"+glyph,22,22);
                }
                else Label(icon,row["icon"]!.ToString(),"action-glyph");
                var lines=Box(action,"action-lines");
                var title=Box(lines,"action-title");
                Label(title,item["name"]!.ToString(),"action-name");
                if(game.Recommended(id) && string.IsNullOrEmpty(why)) Label(title,game.Text("ui.act.rec"),"recommended");
                Label(lines,item["desc"]?.ToString()??"","action-desc");
                if(!string.IsNullOrEmpty(why)) Label(lines,why!,"action-reason");
                var costs=Box(action,"action-cost");
                Label(costs,new string('●',(int)Number(row["ap"]!)),"ap-dots");
                if(Number(item["cost"]!)>0) Label(costs,cost,"metric-note");
            }
            if(game.Tab=="team") dashboard.Candidates();
            if(list.contentContainer.childCount==0 && game.Tab!="ideo")
            {
                Label(list,game.Text("ui.acts.none"),"note-copy");
                game.Button(list,"empty:month",game.Text("ui.top.next"),game.NextCeoMonth);
            }
        }
    }
    internal static class SidePanel
    {
        internal static void Draw(GameShell game, VisualElement parent)
        {
            var gauges=Box(parent,"row"); gauges.AddToClassList("gauges");foreach(var key in new[]{"hype","rep","morale","reg","bubble","dirt"}){
                if(!game.Allows("gauge",key))continue;
                double value=key=="dirt"?Math.Min(100,game.View.DirtTotal):Number(game.View.Snapshot[key]!);var cell=Box(gauges,"gauge");Label(cell,game.Text("ui.gauge."+key),"gauge-name");
                var fill=Box(Box(cell,"meter"),"fill");
                fill.AddToClassList("gauge-"+key);
                fill.style.width=Length.Percent((float)value);
                Label(cell,Math.Floor(value+.5).ToString(),"gauge-value");
                game.Hover(cell,()=>game.Text("ui.gauge."+key+".tip",("过高",game.DisplayTables.Parameter("reg.high"))));
            }
            var tabs=Box(parent,"side-tabs"); foreach (var (key,icon) in new[]{("board","board"),("diplomacy","board"),("chain","pin"),("team","team"),("safe","safe"),("perks","cards"),("fin","ledger"),("log","news")}){
                if(!game.Allows("right",key))continue;
                int badge=key=="safe"?game.View.Snapshot["dirt"]!.AsArray().Count:key=="chain"?game.View.Snapshot["projects"]!.AsArray().Count:0;
                string caption=(key=="diplomacy"?game.View.DiplomacyText(key):game.Text("ui.rtab."+key))+(badge>0?" · "+badge:"");
                game.IconButton(tabs,"side:"+key,icon,caption,()=> {game.Side=key;game.Draw();},game.Side==key);
            }

            new Dashboard(game,Scroll(parent)).Side(game.Side);
        }
    }
    internal static class EventPanel
    {
        internal static void Draw(GameShell game, VisualElement panel)
        {
            var view=game.DialogView;
            bool sprint=panel.ClassListContains("sprint-panel");
            bool cards=view?["kind"]?.ToString()=="cards";
            bool closable=view?["closable"]!=null && (bool)view["closable"]! && game.ScreenId!="result";
            string catId=view?["cat"]?.ToString()??"sys";
            string? chainId=view?["chain"]?.ToString();
            if(sprint)
            {
                var header=Box(panel,"modal-header");
                game.Button(header,"modal-language",game.Language.English?"中文":"EN",()=>game.SetLanguage(!game.Language.English));
                var categories=game.DisplayTables.Definition("CAT");
                Label(header,(categories[catId]??categories["sys"])!["name"]!.ToString(),"modal-category");
                game.IconButton(header,"settings","settings",game.Text("ui.set.h"),game.OpenSettings);
                if(closable) game.Button(header,"close","×",()=>game.Pump()).tooltip=game.Text("ui.back");
            }
            else
            {
                game.PdxHeader(panel,catId,chainId,closable,"close",()=>game.Pump());
            }
            var body=Scroll(panel);
            if(!sprint) body.AddToClassList("pdx-scroll");
            if(view!=null)
            {
                string titleText=(view["icon"]!=null && view["icon"]!.ToString()!=""?view["icon"]+"  ":"")+view["title"];
                bool hasArt=false;
                if(!cards && view["art"] is JsonNode key)
                {
                    var art=Box(body,"pdx-art");
                    game.Picture(art,"art-"+key,0,247,"art-slot");
                    if(art.Q<Image>("art-slot")!=null)
                    {
                        hasArt=true;
                        Box(art,"pdx-art-fade").pickingMode=PickingMode.Ignore;
                        if(view["portrait"] is JsonNode portrait)
                        {
                            var ava=game.Avatar(art,Look.Of(portrait.ToString(),"biz"),118);
                            ava.AddToClassList("pdx-art-portrait");
                        }
                        var artTitle=Label(art,titleText,"heading");
                        artTitle.AddToClassList("pdx-art-title");
                    }
                    else art.RemoveFromHierarchy();
                }
                if(!hasArt)
                {
                    var ttl=Label(body,titleText,"heading");
                    if(!sprint) ttl.AddToClassList("pdx-title");
                }
                if(chainId=="ideo" && game.View.Snapshot["ideo"] is JsonObject story)
                {
                    var ideoBox=Box(body,"pdx-ideo");
                    Dashboard.DrawIdeoBars(ideoBox,game,story);
                    string id=view["id"]?.ToString()??"";
                    if(id.StartsWith("ideo_") && int.TryParse(id.Substring(5),out int step))
                        Label(ideoBox,game.View.StoryStrip(step,game.ScreenId!="result"),"pdx-ideo-strip");
                }
            }
            if(game.ScreenId=="result")
            {
                var result=game.ResultView!;
                var resRow=Box(body,"pdx-res-row");
                if(result["ok"]!=null)
                {
                    bool ok=(bool)result["ok"]!;
                    var stamp=Label(resRow,game.Text(ok?"ui.ok":"ui.fail"),"pdx-stamp");
                    stamp.AddToClassList(ok?"stamp-ok":"stamp-no");
                }
                var copy=Label(resRow,(result["text"]??result["err"])?.ToString()??"","pdx-copy");
                copy.AddToClassList("pdx-res-text");
                if(result["chips"] is JsonArray chips && chips.Count>0)
                {
                    var fx=Box(body,"pdx-fx");
                    foreach(var chip in chips)
                    {
                        bool? good=chip!["good"]==null?null:(bool?)chip["good"]!.GetValue<bool>();
                        string glyph=good==true?"▲ ":good==false?"▼ ":"◆ ";
                        var fxl=Label(fx,glyph+chip["name"]+" "+chip["v"],"fxl");
                        if(good==true) fxl.AddToClassList("fxl-good");
                        else if(good==false) fxl.AddToClassList("fxl-bad");
                    }
                }
                var optsBox=Box(panel,"pdx-opts");
                var cont=game.Button(optsBox,"advance",game.Text("ui.dlg.continue"),()=>game.Pump());
                cont.AddToClassList("pdx-opt");
                cont.AddToClassList("pdx-opt-go");
                return;
            }
            Label(body,view!["text"]?.ToString()??"",sprint?"sprint-copy":"pdx-copy");
            var options=view["options"]!.AsArray();
            if(cards)
            {
                var choices=Box(body,"card-choices");
                for(int index=0;index<options.Count;index++)
                {
                    int choice=index; var opt=options[index]!; bool enabled=opt["disabled"]==null || !(bool)opt["disabled"]!;
                    var card=opt["card"]!;
                    var button=game.Button(choices,"option:"+choice,"",()=>game.Choose(choice),enabled);
                    button.AddToClassList("rarity-"+card["r"]);
                    Label(button,card["icon"]!.ToString(),"choice-icon").pickingMode=PickingMode.Ignore;
                    Label(button,opt["label"]!.ToString(),"choice-name").pickingMode=PickingMode.Ignore;
                    Label(button,string.Join("\n",new[]{card["desc"],enabled?opt["hint"]:opt["why"],opt["chk"]}.Where(n=>!string.IsNullOrEmpty(n?.ToString()))),"choice-note").pickingMode=PickingMode.Ignore;
                }
                return;
            }
            var optsList=Box(panel,"pdx-opts");
            for(int index=0;index<options.Count;index++)
            {
                int choice=index; var opt=options[index]!; bool enabled=opt["disabled"]==null || !(bool)opt["disabled"]!;
                string? sub=!enabled && opt["why"]!=null?opt["why"]?.ToString():opt["hint"]?.ToString();
                string? chk=opt["chk"]?.ToString();
                string? side=opt["side"]?.ToString();
                var button=game.PdxOption(optsList,"option:"+choice,opt["label"]!.ToString(),sub,chk,side,()=>game.Choose(choice),enabled);
                if(enabled && opt["tip"] is JsonObject tip && tip.Any(pair=>pair.Value is JsonArray lines && lines.Count>0))
                {
                    var groups=tip.Select(pair=>game.Text(pair.Key=="ok"?"ui.ok":pair.Key=="fail"?"ui.fail":"ui.tip.fx")+"\n"+(pair.Value is JsonArray lines && lines.Count>0?string.Join("\n",lines.Select(line=>RichMarks.Wrap(line![0]!.ToString(),line[1]==null?null:(bool?)line[1]!.GetValue<bool>()))):game.Text("ui.tip.nothing")));
                    game.Hover(button,()=>string.Join("\n",groups));
                }
            }
        }
    }
    internal static class EndingPanel
    {
        internal static void Draw(GameShell game,VisualElement panel)
        {
            var data=game.View.Snapshot;
            var over=data["over"]!;
            string endId=over["id"]!.ToString();
            var ending=game.DisplayTables.Definition("ENDINGS")[endId]!;
            bool good=ending["good"]!=null && Number(ending["good"]!)!=0;
            panel.AddToClassList(good?"endc-good":"endc-bad");
            string key=endId switch {"ipo"=>"bell","agi_good" or "agi_bad"=>"awakening","acquired"=>"handshake","sellout"=>"headhunt","giant"=>"launch","unicorn"=>"pitch","small"=>"party","zombie"=>"office_night","bankrupt"=>"crash","jail"=>"police","banned"=>"ministry",_=>"boardroom"};
            var scroll=Scroll(panel);
            scroll.AddToClassList("endc-scroll");
            var artBox=Box(scroll,"endart");
            game.Picture(artBox,"art-"+key,0,130,"endart-img");
            if(artBox.childCount==0) artBox.RemoveFromHierarchy();
            var body=Box(scroll,"endc-body");
            Label(body,ending["icon"]!.ToString(),"endc-icon");
            double months=Math.Min(Number(over["t"]!),game.Tables.Parameter("MONTHS"));
            Label(body,game.Text("ui.end.sub",("公司",game.Language.CompanyName(game.State)),("日期",game.View.DateText(months))),"endc-sub");
            var heading=Label(body,ending["name"]!.ToString(),"heading");
            heading.AddToClassList("endc-title");
            var textBox=Box(body,"etext");
            Label(textBox,game.View.EndingText(),"etext-copy");

            var statsGrid=Box(body,"estats");
            var statsData=data["stats"]!;
            var statItems=new[]{
                ("alive",game.Text("ui.end.months",("月数",months))),
                ("val",game.View.Currency(Number(over["val"]!))),
                ("equity",Liandan.Kernel.GameState.DisplayFixed(Number(data["equity"]!),0)+"%"),
                ("users",game.View.UsersText(Number(statsData["maxUsers"]!))),
                ("raised",game.View.Currency(Number(statsData["raised"]!))),
                ("events",statsData["events"]!.ToString()),
                ("perks",data["perks"]!.AsArray().Count.ToString()),
                ("exposed",Math.Round(Number(data["exposed"]!)).ToString()),
            };
            for(int i=0;i<statItems.Length;i+=4)
            {
                var row=Box(statsGrid,"estats-row");
                for(int j=0;j<4 && i+j<statItems.Length;j++)
                {
                    var cell=Box(row,"estats-cell");
                    if(j>0) cell.AddToClassList("estats-gap");
                    Label(cell,game.Text("ui.end."+statItems[i+j].Item1),"estats-key");
                    Label(cell,statItems[i+j].Item2,"estats-val");
                }
            }

            var summary=game.Summary;
            var scoreRow=Box(body,"escore-row");
            Label(scoreRow,game.Text("ui.end.score",("得分",summary["score"]!),("人脉点",summary["points"]!)),"escore-text");
            if(summary["newEnd"] is JsonNode ne && ne.GetValue<bool>()) Label(scoreRow,game.Text("ui.end.new"),"escore-new");
            if(summary["newAch"] is JsonArray newAch && newAch.Count>0)
            {
                var achs=game.DisplayTables.Definition("ACHIEVEMENTS");
                var each=Box(body,"each-wrap");
                foreach(var id in newAch)
                {
                    var a=achs[id!.ToString()]!;
                    var pill=Label(each,a["icon"]+" "+a["name"],"each-pill");
                    string tip=a["desc"]?.ToString()??"";
                    pill.tooltip=tip;
                    game.Hover(pill,()=>tip);
                }
            }
            var actions=Box(panel,"endc-actions");
            var langBtn=game.Button(actions,"language",game.Language.English?"中":"EN",()=>game.SetLanguage(!game.Language.English));
            langBtn.AddToClassList("wizard-lang-btn");
            var again=game.Button(actions,"new",game.Text("ui.end.again"),game.NewWizard);
            again.AddToClassList("endc-primary");
            var meta=game.Button(actions,"meta",game.Text("ui.meta.h"),()=>{game.metaReturn="end";game.ScreenId="meta";game.Draw();});
            meta.AddToClassList("endc-secondary");
            var title=game.Button(actions,"title",game.Text("ui.end.title"),game.Title);
            title.AddToClassList("endc-ghost");
        }
    }
}
