using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using static System.Math;
using static Liandan.Kernel.Js;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        public void FinishFocus(string key)
        {
            if (Snapshot["focus"].N("month") != t)
                Snapshot["focus"] = Obj(("month", t), ("seen", new JsonObject()));
            Snapshot["focus"]!["seen"]![key] = true;
        }

        private double FocusUrgency(string id)
        {
            double Deficit(double value, string line) => 1 - value / P(line);
            if (id.StartsWith("proj-")) return Deficit(Projects.First(p => p.Record.Str("uid") == id.Substring(5)).Due - t, "advice.proj.months");
            return id switch {
                "cash" => Deficit(Runway(), "advice.cash.runway"),
                "price" => Deficit(Runway(), "advice.raise.short"),
                "coup" => Deficit(rep, "advice.coup.rep"),
                "morale" => Deficit(morale, "advice.morale.line"),
                "crime" => Snapshot.N("exposedCrime") / P("scandal.probeLine"),
                "dirt" => LeakRisk(false), "reg" => reg / P("reg.max"),
                "outage" => 1 - gpu / InferNeed,
                "vam" => Deficit(Map("vam").N("due") - t, "advice.vam.months"),
                "raise" => Max(P("focus.opportunity"), Deficit(Runway(), "advice.raise.short")),
                "ipo" => 1, "code" => 0, "hype" => Deficit(hype, "advice.hype.line"),
                "rep" => Deficit(rep, "advice.rep.line"), _ => P("focus.opportunity")
            };
        }

        public JsonObject? MonthlyFocus()
        {
            if (Snapshot.On("over")) return null;
            var seen = Snapshot["focus"].N("month") == t ? Snapshot["focus"]?["seen"] : null;
            bool Ready(string action) => !seen.On("act:" + action) && TutorialAllows("act", action)
                && TutorialAllows("left", tables.ActionRows[action].Str("tab"))
                && Show(action) && ActionState(action)["why"] == null;
            var hints = Advise();
            double loss = Costs().N("total") - Revenue().N("total");
            if (loss > 0 && Map("policies").Str("price") != "premium")
                hints.Add(Obj(("id","price"), ("lv",Runway() < P("advice.cash.runway") ? "bad" : "gold"),
                    ("hl","pol:price:premium"), ("go",Obj(("ltab","ops"))), ("title",Tx("focus.price")),
                    ("text",Tx("focus.pricing", ("亏损",Money(loss))))));
            if (quality < P("focus.codeQuality"))
                hints.Add(Obj(("id","code"), ("act","code"), ("lv","warn"), ("text",Tx("focus.code", ("体验",RoundJs(quality))))));

            JsonObject? best = null;
            foreach (var h in hints)
            {
                string id = h.Str("id"), target = h.Str("hl"), title = h.Str("title"), reason = h.Str("text");
                if (seen.On(id)) continue;
                if (id == "raise") {
                    double after = equity * P("advice.raise.dilute");
                    bool vulnerable = rep < P("coup.rep") || morale < P("coup.morale") || Snapshot.N("exposed") >= P("coup.exposed");
                    if (after < P("coup.equityLow") || after < P("coup.equity") && vulnerable) continue;
                }
                var actions = new List<string>();
                if (h.On("act")) actions.Add(h.Str("act"));
                switch (id) {
                    case "cash":
                        actions.Add("sellcourse"); actions.Add("subsidy");
                        if (Performance() >= tables.ActionRows["raise"]["p"].N("失败线")) actions.Add("raise");
                        break;
                    case "morale": actions.Add("teambuild"); actions.Add("pie"); break;
                    case "vam": actions.Add("ads"); actions.Add("hype"); break;
                    case "reg": actions.Add("lobby"); actions.Add("goodpr"); break;
                }
                string? act = null;
                var go = h!["go"];
                if (actions.Count > 0) {
                    act = actions.FirstOrDefault(Ready);
                    if (act == null) continue;
                    if (act == "wash") {
                        var p = tables.ActionRows["wash"]["p"];
                        var evidence = InvestigationTargets(true,p).FirstOrDefault(row => id == "dirt" || IsCrime(row));
                        if (evidence == null || WashFee(evidence,p) > cash) continue;
                    }
                    target = "act:" + act; title = ActName(act); go = Obj(("ltab",tables.ActionRows[act]["tab"]));
                    reason = id switch {
                        "cash" => Tx("focus.cash", ("现金",Money(cash)), ("月数",Fixed(Max(0,Runway()),1))),
                        "raise" => Tx("focus.funding", ("业绩",Fixed(Performance(),2)), ("股权",RoundJs(equity))),
                        "morale" => Tx("focus.morale", ("士气",RoundJs(morale))),
                        "vam" => Tx("focus.vam", ("月数",Map("vam").N("due")-t), ("现在",UsersText(users+fake)), ("目标",UsersText(Map("vam").N("target")))),
                        "reg" => Tx("focus.reg", ("压力",RoundJs(reg)), ("上限",P("reg.max"))),
                        "selfdev" => Tx("focus.selfdev", ("现金",Money(cash))),
                        "ipo" when act == "wash" => Tx("focus.wash", ("张数",List("dirt").Count)),
                        "ideo-new" => Tx("focus.ideo", ("行动点",ap)), _ => reason
                    };
                } else {
                    if (target == "" || h.On("later") || (go.On("ltab") && !TutorialAllows("left",go.Str("ltab")))
                        || (go.On("rtab") && (!TutorialOpen("team") || !TutorialAllows("right",go.Str("rtab"))))) continue;
                    if (target.StartsWith("pol:") && !TutorialOpen("policy")) continue;
                    if (id == "hire") {
                        var candidate = Rows("cands").FirstOrDefault(c => "who:" + c.Str("uid") == target);
                        if (candidate == null || HireReason(candidate) != null) continue;
                        target = "hire:" + candidate.Str("uid"); title = Tx("focus.hire", ("姓名",candidate.Str("name")));
                    } else if (target.StartsWith("push:")) {
                        var project = Projects.First(p => "push:" + p.Record.Str("uid") == target);
                        title = Tx("focus.project", ("项目",project.Name));
                    } else if (target == "gpu:+") title = Tx("focus.compute");
                    else if (id == "x996") title = Tx("focus.work");
                }
                if (seen.On(target)) continue;
                string weight = id.StartsWith("proj-") ? "deadlineWeight" : id switch {
                    "cash" => "cashWeight", "coup" => "boardWeight", "crime" => "crimeWeight", "vam" => "deadlineWeight", _ => "weight" };
                double tier = P("focus." + h.Str("lv")), score = P("focus." + weight) * Js.Clamp(FocusUrgency(id), 0, 1);
                if (best != null && (tier < best.N("tier") || tier == best.N("tier") && score <= best.N("score"))) continue;
                if (Snapshot["tut"].On("on")) title = Tx("focus.mentor", ("行动",title));
                best = Obj(("id",id), ("lv",h["lv"]), ("go",go), ("target",target), ("score",score), ("tier",tier), ("title",title), ("text",reason));
                if (act != null) best["act"] = act;
            }
            return best;
        }
    }
}
