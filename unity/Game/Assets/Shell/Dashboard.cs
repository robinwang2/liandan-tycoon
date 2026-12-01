using System;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine.UIElements;
using static Liandan.Shell.GameShell;

namespace Liandan.Shell
{
    internal sealed class Dashboard
    {
        readonly GameShell game;
        readonly VisualElement list;
        GameState State => game.View;
        JsonObject Data => State.Snapshot;
        internal Dashboard(GameShell game, VisualElement list) { this.game=game; this.list=list; }
        string Text(string key, params (string,object)[] vars) => game.Text(key,vars);
        static double Num(JsonNode? row,string key) => row?[key] is JsonNode value ? Number(value) : 0;
        static bool Flag(JsonNode? row,string key) => row?[key] is JsonValue value && (value.TryGetValue<bool>(out var flag)?flag:Number(value)!=0);
        static string Fixed(double value,int digits=0) => GameState.DisplayFixed(value,digits);
        string Date(JsonNode row,string key="t") => State.DateText(Num(row,key));
        JsonNode Def(string key) => game.DisplayTables.Definition(key);
        double Param(string key) => game.DisplayTables.Parameter(key);
        void Heading(string text, string? sub = null, bool first = false)
        {
            var row = Box(list, "dash-h4-row");
            if (first) row.AddToClassList("dash-h4-first");
            Label(row, text, "dash-h4");
            if (!string.IsNullOrEmpty(sub)) Label(row, sub!, "dash-h4-sub");
        }
        static void Meter(VisualElement parent,double percent,string fillClass="fill") => Box(Box(parent,"meter"),fillClass).style.width=Length.Percent((float)Math.Max(0,Math.Min(percent,100)));
        internal void Side(string key)
        {
            switch(key) {
                case "fin": Finance(); break;
                case "board": Board(); break;
                case "diplomacy": Diplomacy(list); break;
                case "team": Team(); break;
                case "chain": Projects(); break;
                case "safe": Safe(); break;
                case "perks": Cards(); break;
                case "log":
                    game.CeoReports(list);
                    foreach(var entry in Data["log"]!.AsArray())
                    {
                        var row=Box(list,"lg-row");
                        Label(row,Date(entry!),"lg-date");
                        Label(row,game.Language.HistoryDates(entry!["msg"]!.ToString()),"lg-text");
                    }
                    break;
            }
        }
        void Finance()
        {
            var revenue=State.Revenue(); var costs=State.Costs();
            void Row(string key,double value,bool total=false)
            {
                var line=Box(list,total?"fr-row fr-tot":"fr-row");
                Label(line,Text("ui.fin."+key),"fr-label");
                Label(line,State.Currency(value,true),value<0?"fr-val bad":"fr-val good");
            }
            Heading(Text("ui.fin.rev"), first: true);
            foreach(string key in new[]{"sub","api","b2b"}) if(Num(revenue,key)>0.05) Row(key,Num(revenue,key));
            Heading(Text("ui.fin.cost"));
            foreach(string key in new[]{"salary","rent","gpu","api","misc"}) if(Num(costs,key)>0.05) Row(key=="api"?"upstream":key,-Num(costs,key));
            Row("net",Num(revenue,"total")-Num(costs,"total"),total:true);
            Label(list,Text("ui.fin.market",("赛道",Def("TRACKS")[State.Company.Track]!["name"]!), ("盘子",State.UsersText(State.Market)),("份额",Fixed(State.ShareCap*100)),("体验",Fixed(Num(Data,"quality")))),"note-copy");
            var stages=Def("STAGES").AsArray(); int stage=(int)Num(Data,"stage");
            if(stage<stages.Count-2){var next=stages[stage+1]!; Label(list,Text("ui.fin.next",("轮次",next["name"]!), ("用户",State.UsersText(Num(next,"users"))), ("收入",State.Currency(Num(next,"rev")))),"note-copy");}
            if(Data["vam"] is JsonObject vam) Label(list,Text("ui.fin.vam")+Text("ui.fin.vam.text",("日期",Date(vam,"due")),("目标",State.UsersText(Num(vam,"target")))),"note-copy bad");
        }
        void Board()
        {
            var rows=State.Leaderboard(includeCeo:true); var min=rows.Min(row=>Num(row,"bench"))-6; var max=rows.Max(row=>Num(row,"bench")); int rank=0;
            foreach(var row in rows){
                var ceo=row!["ceo"] as JsonObject;
                var card=Box(list,"rank-card");
                var line=Box(card,"rank-line");
                if(ceo==null) line.AddToClassList("rank-me");
                Label(line,(++rank).ToString(),"rank-index");
                var names=Box(line,"rank-names");
                Label(names,row["name"]!.ToString(),"rank-company");
                Label(names,row["model"]!.ToString(),"rank-model");
                var fill=Box(Box(line,"meter"),"fill");
                fill.style.width=Length.Percent((float)Math.Max(4,(Num(row,"bench")-min)/(max-min)*100));
                var color=ceo==null ? Data["co"]?["brand"] : Data["rivals"]!.AsArray().FirstOrDefault(r=>r!["id"]?.ToString()==ceo["id"]?.ToString())?["color"];
                if(UnityEngine.ColorUtility.TryParseHtmlString(color?.ToString()??"#888888",out var tint)) fill.style.backgroundColor=tint;
                Label(line,Fixed(Num(row,"bench"),1),"rank-score");
                if(ceo!=null) game.CeoDetail(card,ceo);
            }
            Label(list,Text(Flag(Data,"ownModel")?"ui.board.note.own":"ui.board.note",("前沿",Fixed(State.Frontier(Num(Data,"t")),1)),("火候",Fixed(State.MyCap,1))),"note-copy");
        }
        void Diplomacy(VisualElement parent)
        {
            var ov=State.DiplomacyOverview();
            bool unlocked=(bool)ov["unlocked"]!;
            double dipStart=Num(ov,"dipStart");
            int actionLeft=(int)Num(ov,"actionLeft");
            int alliedCount=(int)Num(ov,"alliedCount");
            int hostileCount=(int)Num(ov,"hostileCount");
            var card=Box(parent,"dip-entry");
            var head=Box(card,"dip-entry-head");
            Label(head,State.DiplomacyText("diplomacy"),"dip-entry-title");
            var badge=Label(head,$"{actionLeft}/1","dip-entry-quota");
            if(actionLeft>0)badge.AddToClassList("on");
            var grid=Box(card,"dip-entry-grid");
            void Stat(string label,string value,string cls=""){
                var cell=Box(grid,"dip-stat");
                Label(cell,label,"dip-stat-k");
                var v=Label(cell,value,"dip-stat-v");
                if(cls!="")v.AddToClassList(cls);
            }
            Stat(game.Language.Tr("同盟数"),alliedCount.ToString(),alliedCount>0?"good":"");
            Stat(game.Language.Tr("敌对数"),hostileCount.ToString(),hostileCount>0?"bad":"");
            Stat(game.Language.Tr("本月行动"),$"{actionLeft}/1");
            string quotaSub=!unlocked && Num(Data,"t")<dipStart
                ? game.Language.Tr("{日期}开启").Replace("{日期}",State.DateText(dipStart))
                : actionLeft>0 ? game.Language.Tr("本月可用") : game.Language.Tr("本月已用完");
            string counts=game.Language.Tr("盟约 {盟约} · 封锁 {封锁} · 竞价 {竞价}")
                .Replace("{盟约}",ov["pactCount"]!.ToString())
                .Replace("{封锁}",ov["blockadeCount"]!.ToString())
                .Replace("{竞价}",ov["bidCount"]!.ToString());
            Label(card,$"{quotaSub} · {counts}","note-copy");
            var openBtn=game.Button(card,"diplomacy:open",game.Language.Tr("打开外交"),()=>game.OpenDiplomacy());
            openBtn.AddToClassList("primary");
            openBtn.AddToClassList("dip-open-btn");
        }
        internal void Candidates()
        {
            var cands=Data["cands"]!.AsArray();
            Heading(Text("ui.cand.h"),Text("ui.cand.tip",("人数",Data["staff"]!.AsArray().Count),("上限",State.ReadBotValue("teamCap"))));
            foreach(var person in cands) Person(person!,false,inLeft:true);
            if(cands.Count==0) Label(list,Text("ui.cand.none"),"empty-copy");
        }
        void Team()
        {
            var staff=Data["staff"]!.AsArray();
            Label(list,Text("ui.team.note",("人数",staff.Count),("上限",State.ReadBotValue("teamCap")),("月薪",State.Currency(Num(State.Costs(),"salary")))),"note-copy");
            foreach(var person in staff) Person(person!,true,inLeft:false);
            if(staff.Count==0) Label(list,Text("ui.team.none"),"empty-copy");
        }
        void Person(JsonNode person,bool hired,bool inLeft)
        {
            string uid=person["uid"]!.ToString(); var role=Def("ROLES")[person["role"]!.ToString()]!;
            var card=Box(list,"cand-row");
            card.name="who-row:"+uid;
            if(game.ActivePersonUid==uid) card.AddToClassList("cand-on");
            var salary=State.Currency(State.MonthlySalary(person)); string quirk=person["quirk"]?.ToString()??"";
            var look=Look.Of(uid,person["role"]!.ToString());
            game.Avatar(card,look,36);
            var info=Box(card,"cand-bd");
            var trait=quirk==""?null:Def("STAFF_QUIRKS")[quirk];
            var line1=Box(info,"cand-line1");
            Label(line1,person["name"]!.ToString(),"cand-name");
            string meta=role["name"]!.ToString();
            if(trait!=null) meta+=" · "+trait["name"];
            if(Flag(person,"red") && Data["ideo"]!=null) meta+=" · "+State.StoryText("ideo.page.redTag");
            Label(line1,meta,"cand-meta");
            Label(info,game.UiCopy("skill",person["skill"]!)+" · "+Text("ui.person.pay",("月薪",salary)),"cand-sub");
            Button actionBtn;
            if(!hired)
            {
                string? why=State.HireReason(person);
                actionBtn=game.Button(card,"hire:"+uid,Text("ui.cand.hire"),()=>{
                    var result=game.LocalResult(s=>s.Hire(uid));if(result==null)return;if(result["err"]==null)game.State.FinishFocus("hire:"+uid);game.Cue(result["err"]==null?"hire":"error");game.ActionFeedback(result);
                },why==null);
                actionBtn.AddToClassList("btn-sm");
                if(why!=null)
                {
                    actionBtn.tooltip=why;
                    card.RegisterCallback<PointerDownEvent>(e=>{if(actionBtn.worldBound.Contains(e.position))game.Cue("error");},TrickleDown.TrickleDown);
                }
            }
            else
            {
                actionBtn=game.Button(card,"fire:"+uid,"✕",()=>game.OpenFireDialog(uid));
                actionBtn.AddToClassList("btn-ghost-xs");
                actionBtn.tooltip=Text("ui.team.fire",("月数",Param("fire.payMonths")));
            }
            card.tooltip=Text("ui.person.tip");
            card.RegisterCallback<PointerDownEvent>(e=>{
                if(e.button!=0 || actionBtn.worldBound.Contains(e.position)) return;
                game.TogglePersonPopup(uid,card,inLeft);
                e.StopPropagation();
            });
            game.Controls["who:"+uid]=()=>game.TogglePersonPopup(uid,card,inLeft);
        }
        internal JsonNode? Chain(string id) => id=="ideo"?new JsonObject{["title"]=State.StoryText("ideo.page.chain"),["icon"]=State.StoryText("ideo.page.chainIcon")}:game.DisplayTables.Chain(id)??State.StoryChainInfo(id);
        void Projects()
        {
            if(Data["sprint"] is JsonObject sprint){var percent=Num(sprint,"done")/Num(sprint,"need")*100; Label(list,Text("ui.w.dev",("功能",game.DisplayTables.Feature(sprint["id"]!.ToString())["name"]!),("进度",Math.Floor(percent+.5))),"note-copy");Meter(list,percent);}
            var projects=Data["projects"]!.AsArray();
            if(projects.Count==0) Label(list,Text("ui.proj.none"),"empty-copy");
            foreach(var entry in projects){
                var project=entry!; string kind=project["kind"]!.ToString(),uid=project["uid"]!.ToString(); double need=Num(project,"need"),done=Num(project,"done"),left=need-done,rate=State.ProjectRate(kind);
                var ch=project["chain"]!=null?Chain(project["chain"]!.ToString()):null;
                var card=Box(list,"proj-card");
                Label(card,(ch!=null?ch["icon"]+" ":"📌 ")+project["name"],"proj-title");
                Label(card,project["desc"]!.ToString(),"proj-desc");
                Meter(card,done/need*100,"fill proj-fill");
                var eta=Text(left<=0?"ui.proj.check":kind=="ap"?"ui.proj.apOnly":rate>.01?"ui.proj.eta":"ui.proj.stalled",("月数",rate>0?Math.Ceiling(left/rate):0));
                bool late=left>0 && Num(project,"due")-Num(Data,"t")<=Param("advice.proj.urgent");
                Label(card,Text("ui.proj.line",("类型",Def("KIND_NAME")[kind]!), ("进度",eta),("日期",Date(project,"due")))+(late?"  "+Text("ui.proj.late"):""),late?"proj-desc bad":"proj-desc");
                var btn=game.Button(card,"push:"+uid,Text("ui.proj.push"),()=>{var result=game.LocalResult(s=>s.PushProject(uid));if(result!=null){game.State.FinishFocus("push:"+uid);game.ActionFeedback(result);}},left>0 && Num(Data,"ap")>=1);
                btn.AddToClassList("btn-sm");
            }
            var chains=Data["chains"]!.AsObject();
            if(chains.Count>0) Heading(Text("ui.chain.log"));
            foreach(var row in chains.Select(pair=>pair.Value!).OrderBy(row=>Flag(row,"done")).ThenByDescending(row=>Num(row,"t"))){
                var info=Chain(row["id"]!.ToString());
                var block=Box(list,"chainlog");
                if(Flag(row,"done")) block.AddToClassList("done");
                var head=Box(block,"chainlog-head");
                Label(head,(info?["icon"]+" ")+(info?["title"]??row["id"]),"chainlog-title");
                if(Flag(row,"done")) Label(head,Text("ui.chain.done"),"chainlog-done");
                foreach(var note in row["notes"]!.AsArray().Reverse()){
                    Label(block,Date(note!),"chainlog-date");
                    Label(block,note!["text"]!.ToString(),"chainlog-text");
                }
            }
        }
        void Safe()
        {
            var dirt=Data["dirt"]!.AsArray();
            if(dirt.Count==0) Label(list,Text("ui.dirt.none"),"empty-copy");
            foreach(var row in dirt){
                var card=Box(list,"dirt-card");
                var head=Box(card,"dirt-head");
                Label(head,row!["name"]!.ToString(),"dirt-title");
                if(Flag(Def("DIRT")[row["type"]!.ToString()],"crime")) Label(head,Text("ui.dirt.crime"),"crime-badge");
                Meter(card,Num(row,"sev")*2.5,"fill dirt-fill");
                Label(card,Text("ui.dirt.line",("严重度",Math.Floor(Num(row,"sev")+.5)),("日期",Date(row))),"dirt-meta");
            }
            string crime=Num(Data,"exposedCrime")<Param("ui.crimeShow")?"":Text("ui.dirt.exposedCrime",("违法",Math.Floor(Num(Data,"exposedCrime")+.5)),("经侦线",Param("scandal.probeLine")));
            Label(list,Text("ui.dirt.note")+"\n"+Text("ui.dirt.exposed",("累计",Math.Floor(Num(Data,"exposed")+.5)),("违法",crime)),"note-copy");
        }
        internal void Operations()
        {
            bool firstHeading=true;
            if(Flag(Data,"ownModel"))
            {
                double count=Num(Data,"gpu"),quota=State.ReadBotValue("quota"),need=State.ReadBotValue("inferNeed");
                double scale=Math.Max(1,Math.Max(quota,count));
                double inferPct=Math.Min(need,count)/scale*100;
                double trainPct=Math.Max(0,count-need)/scale*100;
                Heading(Text("ui.gpu.h"),Text("ui.gpu.price",("单价",State.Currency(State.ReadBotValue("gpuPrice"))),("配额",quota)),first:true);
                firstHeading=false;
                var gpuBox=Box(list,"gpu-card");
                var bar=Box(gpuBox,"gpu-bar");
                Box(bar,"gpu-infer").style.width=Length.Percent((float)inferPct);
                Box(bar,"gpu-train").style.width=Length.Percent((float)trainPct);
                if(count>quota)
                {
                    var qline=Box(bar,"gpu-qline");
                    qline.style.left=Length.Percent((float)(quota/scale*100));
                }
                var row=Box(gpuBox,"gpu-row");
                void Set(double value){game.State.SetGpu(value);if(value>count)game.State.FinishFocus("gpu:+");game.Store.SaveGame(game.State);game.Draw();}
                game.Button(row,"gpu:min","0",()=>Set(0)).AddToClassList("btn-sm");
                game.Button(row,"gpu:-","−",()=>Set(count-State.GpuStep),count>0).AddToClassList("btn-sm");
                Label(row,Text("ui.gpu.count",("张数",count)),"gpu-count");
                game.Button(row,"gpu:+","+",()=>Set(count+State.GpuStep)).AddToClassList("btn-sm");
                var maxBtn=game.Button(row,"gpu:max",Text("ui.gpu.max"),()=>Set(quota));
                maxBtn.AddToClassList("btn-sm");
                maxBtn.tooltip=Text("ui.gpu.max.tip");
                string detail=Text("ui.gpu.infer",("用了",Math.Min(need,count)),("需要",need))+(need>count?" "+Text("ui.gpu.short"):"")+" · "+Text("ui.gpu.train",("张数",Math.Max(0,count-need)))+"\n"+Text("ui.gpu.rent",("月租",State.Currency(State.GpuBill)));
                if(State.GpuDetail.Length>0) detail+=" · "+State.GpuDetail;
                if(State.BrainGpu>0) detail+="\n"+Text("ui.gpu.brain",("卡",Text("ui.gpu.brain.n",("张数",State.BrainGpu))));
                Label(gpuBox,detail,need>count?"gpu-note bad":"gpu-note");
            }
            else
            {
                Label(list,State.WrapperDetail,"note-copy");
                firstHeading=false;
            }
            if(game.Open("policy"))
            {
                foreach(var pair in Def("POLICIES").AsObject())
                {
                    var key=pair.Key; var policy=pair.Value!; var active=Data["policies"]![key]!.ToString();
                    Heading(policy["name"]!.ToString(),first:firstHeading);
                    firstHeading=false;
                    var seg=Box(list,"seg");
                    foreach(var entry in policy["opts"]!.AsObject())
                    {
                        var value=entry.Key;
                        var btn=game.Button(seg,"pol:"+key+":"+value,entry.Value!["name"]!.ToString(),()=>{
                            game.State.SetPolicy(key,value);game.State.FinishFocus("pol:"+key+":"+value);game.Draw();
                        },true,value==active);
                        btn.AddToClassList("seg-btn");
                        btn.tooltip=entry.Value["desc"]?.ToString()??"";
                    }
                    Label(list,policy["opts"]![active]!["desc"]?.ToString()??"","note-copy");
                }
            }
            Heading(Text("ui.acts.h"),first:firstHeading);
        }
        internal static void DrawIdeoBars(VisualElement parent,GameShell game,JsonObject story)
        {
            bool us=story["v"]?.ToString()=="us";
            var ibars=Box(parent,"ibars");
            void BarRow(string cls,string icon,string name,double val)
            {
                var row=Box(ibars,"ib-row");
                row.AddToClassList(cls);
                Label(row,icon+" "+name,"ib-name");
                var meter=Box(row,"ib-meter");
                Box(meter,"ib-fill").style.width=Length.Percent((float)Math.Max(0,Math.Min(100,val)));
                Label(row,Math.Round(val).ToString(),"ib-val");
            }
            BarRow("ib-red",game.View.StoryText("ideo.page.redIcon"),game.View.SideName("red"),Num(story,"red"));
            BarRow("ib-cap",game.View.StoryText("ideo.page.capIcon"),game.View.SideName("cap"),Num(story,"cap"));
            if(us) BarRow("ib-heat",game.View.StoryText("ideo.page.heatIcon"),game.Text("chip.heat"),Num(story,"heat"));
        }
        internal void Ideology()
        {
            string Story(string key,params (string,object)[] vars)=>State.StoryText("ideo.page."+key,vars);
            var goal=State.CompanyGoal();
            var story=Data["ideo"] as JsonObject;
            var result=story?["result"]?.ToString();
            var goalBox=Box(list,"goal-box");
            if(result=="red") goalBox.AddToClassList("goal-red");
            if(story?["v"]?.ToString()=="us") goalBox.AddToClassList("goal-us");
            Label(goalBox,Story("goal"),"goal-kicker");
            Label(goalBox,goal["name"]!.ToString(),"goal-title");
            if(!string.IsNullOrEmpty(goal["desc"]?.ToString())) Label(goalBox,goal["desc"]!.ToString(),"goal-desc");
            if(story==null){Label(list,Story("empty"),"empty-copy");return;}
            bool active=Flag(story,"on");
            if(active)
            {
                Heading(Story("chain"),Story("stage",("级",Math.Min(State.StoryLength,Num(story,"n")+1)),("总",State.StoryLength)));
                DrawIdeoBars(list,game,story);
                Label(list,State.LeanText(),"note-copy");
                Label(list,Story("rule")+"\n"+Story("equity",("股权",Fixed(Num(Data,"equity"))+"%"),("底线",Param("ideo.equity"))),"note-copy");
                foreach(var status in State.StoryStatus()) Label(list,status,"note-copy");
                Heading(Story("cast"));
                var castBox=Box(list,"cast-list");
                foreach(var key in new[]{"rep","red","cap"})
                {
                    var actor=State.StoryCast()[key]!;
                    var card=Box(castBox,"cast-card");
                    card.AddToClassList("cast-"+key);
                    Label(card,actor["name"]+" · "+actor["role"],"cast-name");
                    Label(card,actor["desc"]!.ToString(),"cast-desc");
                }
                if(story["picks"] is JsonArray picks && picks.Count>0)
                {
                    Heading(Story("picks"));
                    var picksBox=Box(list,"ipicks-list");
                    foreach(var pick in picks.Reverse().Take(6))
                    {
                        var row=Box(picksBox,"ipick-row");
                        if(pick!["side"]?.ToString() is string s) row.AddToClassList("ipick-"+s);
                        Label(row,Story("pickN",("级",pick["n"]!))+"  "+pick["label"],"ipick-text");
                    }
                }
                return;
            }
            var resBox=Box(list,"iresult-box");
            if(result=="red") resBox.AddToClassList("iresult-red");
            else if(result=="fail") resBox.AddToClassList("iresult-fail");
            Label(resBox,Story("result."+result+".icon"),"iresult-icon");
            var resText=Box(resBox,"iresult-text");
            Label(resText,Story("result."+result+".title"),"iresult-title");
            Label(resText,Story("result."+result+".desc"),"iresult-desc");
            DrawIdeoBars(list,game,story);
            if(story["plan"] is JsonObject plan) Label(list,Story("plan",("日期",Date(plan,"due"))),"note-copy");
            if(Flag(Data["flags"],"yank")) Label(list,Story("yank"),"note-copy");
            foreach(var status in State.StoryStatus()) Label(list,status,"note-copy");
        }
        void Cards()
        {
            var perks=Data["perks"]!.AsArray();
            if(perks.Count==0) Label(list,Text("ui.perks.none"),"empty-copy");
            foreach(var id in perks)
            {
                var row=game.DisplayTables.Perk(id!.ToString());
                var card=Box(list,"perk-card");
                card.AddToClassList("perk-r"+row["r"]);
                Label(card,row["icon"]!.ToString(),"perk-icon");
                var body=Box(card,"perk-body");
                Label(body,row["name"]!.ToString(),"perk-title");
                Label(body,row["desc"]?.ToString()??"","perk-desc");
            }
            var feats=Data["feats"]!.AsArray();
            if(feats.Count>0)
            {
                Heading(Text("ui.perks.feats"));
                var wrap=Box(list,"feats-wrap");
                foreach(var id in feats)
                {
                    var row=game.DisplayTables.Feature(id!.ToString());
                    var pill=Label(wrap,row["icon"]+" "+row["name"],"feat-pill");
                    string tip=row["desc"]?.ToString()??"";
                    pill.tooltip=tip;
                    game.Hover(pill,()=>tip);
                }
            }
            var temps=Data["temp"]!.AsArray().Where(row=>Num(row,"until")-Num(Data,"t")<900).ToArray();
            if(temps.Length>0)
            {
                Heading(Text("ui.perks.temps"));
                foreach(var row in temps)
                {
                    var key=row!["key"]!.ToString();
                    Label(list,"• "+(Def("MOD_NAME")[key]?.ToString()??key)+" "+(row["mult"]!=null?"×"+Num(row,"mult").ToString("G15"):(Num(row,"add")>0?"+":"")+Num(row,"add").ToString("G15"))+" · "+Text("ui.perks.left",("月数",Num(row,"until")-Num(Data,"t"))),"temp-line");
                }
            }
            Heading(Text("ui.perks.founder",("名字",State.Founder.Name)));
            var attrWrap=Box(list,"feats-wrap");
            foreach(var attr in Def("ATTRS").AsArray())
            {
                var pill=Label(attrWrap,attr!["icon"]+" "+attr["name"]+" "+State.Founder.Attributes[attr["id"]!.ToString()],"feat-pill");
                string tip=attr["desc"]?.ToString()??"";
                pill.tooltip=tip;
                game.Hover(pill,()=>tip);
            }
            var traitWrap=Box(list,"feats-wrap");
            foreach(var id in State.Founder.Traits)
            {
                var row=game.DisplayTables.Trait(id!.ToString());
                var pill=Label(traitWrap,row["icon"]+" "+row["name"],"feat-pill");
                string tip=row["desc"]?.ToString()??"";
                pill.tooltip=tip;
                game.Hover(pill,()=>tip);
            }
        }
    }
}
