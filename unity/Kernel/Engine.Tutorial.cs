using System.Linq;
using System.Text.Json.Nodes;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        private static readonly string[] TutorialSteps = "start pr team product model cap dirt policy chain perks done".Split(' ');
        public bool TutorialOpen(string key) => !Snapshot["tut"].On("on") || Snapshot["tut"]!["open"].On(key);
        public bool TutorialAllows(string group,string id)=>TutorialOpen((group,id) switch {
            ("left","rd") or ("act","code") or ("chip","cash" or "users")=>"start",
            ("left","ideo") or ("left","cap") or ("chip","val" or "equity") or ("gauge","bubble") or ("act","raise" or "roadshow" or "ipo" or "selfdev" or "subsidy")=>"cap",
            ("left","ops") or ("right","board" or "diplomacy") or ("act","release" or "furnace" or "paper" or "beg" or "sweep")=>"model",
            ("right","fin") or ("act","sprint")=>"product",
            ("right","team" or "log") or ("left","team") or ("gauge","morale") or ("act","headhunt" or "teambuild" or "pie" or "office")=>"team",
            ("left","pr") or ("gauge","hype" or "rep") or ("act","hype" or "ads" or "goodpr" or "sellcourse")=>"pr",
            ("right","safe") or ("gauge","dirt") or ("act","navy" or "fakeusers" or "wash" or "digdirt")=>"dirt",
            ("act","lobby") or ("gauge","reg")=>"policy", ("right","chain" or "perks")=>id, _=>"start" });
        // 右边栏：团队或公关开放后才出现
        public bool TutorialRightOpen => TutorialOpen("team") || TutorialOpen("pr");
        public void AdvanceTutorial()
        {
            var tutorial = Snapshot["tut"];
            if (!tutorial.On("on")) return;
            var open = tutorial!["open"]!.AsObject(); var queue = tutorial["queue"]!.AsArray();
            foreach (var key in TutorialSteps) {
                if (open.On("done")) break;
                if (open.On(key)) continue;
                bool ready = key switch {
                    "start" => true,
                    // 写完代码紧接着教造势：同一个月里就能看到「下月新增用户」明显变多
                    "pr" => (open.On("start") && queue.All(x => x!.ToString() != "start")) || Snapshot.N("t") >= P("tut.pr"),
                    "chain" => List("projects").Count > 0 || Map("chains").Count > 0,
                    "perks" => List("perks").Count > 0,
                    "cap" => Snapshot.N("t") >= P("tut.cap") || Runway() < P("tut.capRunway"),
                    "dirt" => Snapshot.N("t") >= P("tut.dirt") || Snapshot.N("exposed") > 0 || List("dirt").Count > tutorial.N("dirt0"),
                    "done" => Snapshot.N("t") >= P("tut.done") && open.On("policy"), _ => Snapshot.N("t") >= P("tut." + key) };
                if (ready) { open[key] = 1; queue.Add(key); }
            }
            if (open.On("done") && queue.Count == 0) tutorial["on"] = false;
        }
        public string? TutorialTip => (Snapshot["tut"]?["queue"] as JsonArray)?.FirstOrDefault()?.ToString();
        public void DismissTutorial() {
            var tutorial = Snapshot["tut"]; if (tutorial?["queue"] is not JsonArray queue || queue.Count == 0) return;
            if (TutorialTip == "done") queue.Clear(); else queue.RemoveAt(0);
            if (tutorial["open"].On("done") && queue.Count == 0) tutorial["on"] = false;
        }
    }
}
