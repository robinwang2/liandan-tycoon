using System;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        private string? lastTip;
        private int floorOffice=-1,floor=-1;
        internal bool Open(string key)=>State.TutorialOpen(key);
        internal bool Allows(string group,string id)=>State.TutorialAllows(group,id);
        private void PrepareTutorial(){State.AdvanceTutorial();var tip=State.TutorialTip;if(lastTip!=tip){lastTip=tip;switch(tip){case "team":Tab="team";Side="team";break;case "product":Tab="rd";Side="fin";break;case "model":Tab="ops";Side="board";break;case "cap":Tab="cap";break;case "dirt":Side="safe";break;case "policy":Tab="ops";break;case "chain":case "perks":Side=tip;break;}}
            if(!Allows("left",Tab))Tab="rd";if(!Allows("right",Side))Side=new[]{"board","diplomacy","chain","team","safe","perks","fin","log"}.FirstOrDefault(key=>Allows("right",key))??"board";}
        private void DrawTutorial(VisualElement block){if(theme!="default")Label(block,(theme=="soviet"?"★  ":theme=="rose"?"❀  ":"◇  ")+View.CompanyGoal()["name"],"medal");string? tip=State.TutorialTip;if(tip==null)return;string key="tut."+(tip=="model" && !(bool)State.Snapshot["ownModel"]!?"model.app":tip);
            string Line(string suffix)=>Text(key+suffix,("流血线",Rows["raise"]["p"]!["流血线"]!),("监管线",Tables.Parameter("reg.high")));
            Label(block,Text("ui.tutor.h",("标题",Line(".title"))),"section");Label(block,Line(".text"));
            string? highlight=tip switch {"start"=>"act:code","team"=>"tab:team","product"=>"act:sprint","pr"=>"tab:pr","model" or "policy"=>"tab:ops","cap"=>"tab:cap",_=>null};if(highlight!=null)Root.Q<Button>(highlight)?.AddToClassList("highlight");}
        private void DrawFooter(VisualElement middle){var data=View.Snapshot;var footer=Box(middle,"footer");var line=Box(footer,"station-strip");
            footer.pickingMode=line.pickingMode=PickingMode.Ignore;
            string Fixed(double value,int digits)=>GameState.DisplayFixed(value,digits);
            void Widget(string id,string icon,string title,string status,string detail,Action click,bool enabled)
            {
                var card=Button(line,"station:"+id,"",click,enabled);
                card.AddToClassList(id+"-widget");
                Label(card,icon,"widget-icon");
                var lines=Box(card,"widget-lines");
                var head=Box(lines,"metric-head");
                Label(head,title,"widget-title");
                if(status.Length>0) Label(head,status,"widget-status");
                Label(lines,detail,"widget-detail");
            }
            if((bool)data["ownModel"]! && Open("model")){bool ready=View.ActionState("release")["why"]==null,cold=View.FurnaceGain<=0;var source=data["furnace"]?["data"]?.ToString()??"open";
                string stats=Text("ui.w.stats",("现役",data["model"] is JsonNode model?Fixed(Number(model["cap"]!),1):"—"),("榜首",Fixed(View.Rivals.Max(r=>r.Bench),1)),("数据",DisplayTables.Definition("DATA_SOURCES")[source]!["name"]!));
                Widget("furnace",cold?"⏸":"🖥",Text("ui.w.furnace",("火候",Fixed(View.MyCap,1))),
                    ready?Text("ui.w.ready"):cold?Text("ui.w.cold"):Text("ui.w.gain",("涨",Fixed(View.FurnaceCapChange,2))),
                    stats,()=>{if(ready)Act("release");else{Tab="ops";Draw();}},ready||cold);}
            if(Open("product")){bool idle=View.SprintIdle,now=idle && Number(data["ap"]!)>=Number(Rows["sprint"]["ap"]!);var track=DisplayTables.Definition("TRACKS")[data["co"]!["track"]!.ToString()]!;
                string note=data["sprint"] is JsonNode sprint?Text("ui.w.dev",("功能",DisplayTables.Feature(sprint["id"]!.ToString())["name"]!),("进度",Fixed(100*Number(sprint["done"]!)/Number(sprint["need"]!),0))):Text(!idle?"ui.w.allDone":now?"ui.w.idle":"ui.w.idleLater");
                Widget("product",track["icon"]!.ToString(),Text("ui.w.product",("赛道",track["name"]!),("体验",Fixed(Number(data["quality"]!),0))),
                    "",note,()=>{if(now)Act("sprint");else{Tab="rd";Draw();}},idle);}
            var projects=data["projects"]!.AsArray();if(projects.Count>0){var project=projects[0]!;Widget("project","📌",Text("ui.w.proj",("个数",projects.Count)),"",project["name"]+" "+Fixed(100*Number(project["done"]!)/Number(project["need"]!),0)+"%",()=>{Side="chain";Draw();},true);line.RegisterCallback<GeometryChangedEvent>(evt=>line.EnableInClassList("station-strip-compact",evt.newRect.width>0f&&evt.newRect.width<=620f));}
            var headlines=new[]{ActionHeadline}.Where(text=>text.Length>0).Concat(data["log"]!.AsArray().Take(3).Select(row=>Language.HistoryDates(row!["msg"]!.ToString()))).Take(3).ToArray();
            var ticker=Label(footer,headlines.FirstOrDefault()??"","ticker");
            if(headlines.Length>1)
            {
                int index=0;
                ticker.schedule.Execute(()=>ticker.text=headlines[++index%headlines.Length]).Every(5000).StartingIn(5000);
            }
            Hover(ticker,()=>string.Join("\n",headlines));
            int office=(int)View.Company.Office;if(floorOffice!=office){floorOffice=office;floor=-1;}if(DisplayTables.Definition("FLOOR_PLANS")[office.ToString()] is JsonArray plan){
                var liftWrap=Box(middle,"lift-wrap");
                liftWrap.pickingMode=PickingMode.Ignore;
                var lift=Box(liftWrap,"lift-panel");
                var lcd=Box(lift,"lift-lcd");
                Label(lcd,"●","lift-arr");
                Label(lcd,floor<0||floor>=plan.Count?Text("ui.lift.lcd"):(floor+1)+"F","lift-lcd-num");
                void Go(int target){MoveFloor(target,plan.Count);Draw();}
                var allBtn=Button(lift,"floor:all",Text("ui.lift.all"),()=>Go(-1),true,floor<0);
                allBtn.AddToClassList("lift-btn");
                allBtn.AddToClassList("lift-all");
                Picture(allBtn,"icon-building",15,15);
                allBtn.tooltip=Text("ui.lift.all.tip");
                var depts=DisplayTables.Definition("DEPTS");int[] counts=new int[plan.Count];foreach(var person in View.Staff){int index=Array.FindIndex(plan.ToArray(),row=>row!.AsArray().Any(role=>role!.ToString()==person.Role));counts[Math.Max(0,index)]++;}
                int boss=Array.FindIndex(plan.ToArray(),row=>row!.AsArray().Any(role=>role!.ToString()=="ceo"));
                for(int index=plan.Count-1;index>=0;index--){
                    int target=index;var roles=plan[index]!.AsArray();
                    var fb=Button(lift,"floor:"+index,"",()=>Go(target),true,floor==index);
                    fb.AddToClassList("lift-btn");
                    Label(fb,(index+1)+"F","lift-f").pickingMode=PickingMode.Ignore;
                    Label(fb,string.Join("·",roles.Select(role=>depts[role!.ToString()]!["short"])),"lift-depts").pickingMode=PickingMode.Ignore;
                    string countText=(index==(boss<0?plan.Count-1:boss)?"👑":"")+(counts[index]>0?counts[index].ToString():"");
                    Label(fb,countText,"lift-count").pickingMode=PickingMode.Ignore;
                    fb.tooltip=Text("ui.lift.floor.tip",("部门",string.Join(Text("ui.sep"),roles.Select(role=>depts[role!.ToString()]!["name"]))));
                }
            }
        }
    }
}
