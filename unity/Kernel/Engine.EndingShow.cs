using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using static Liandan.Kernel.Js;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        public void BeginEndingJournal()
        {
            Snapshot["runId"] ??= Guid.NewGuid().ToString();
            Snapshot["endingJournal"] ??= Obj(("expenses", new JsonArray()), ("rounds", new JsonArray()), ("scandals", new JsonArray()));
        }
        private JsonArray? EndingFacts(string kind) => Snapshot["endingJournal"]?[kind] as JsonArray;

        public string EndingPhase => D("ENDINGS")[Snapshot["over"].Str("id")].On("seconds") && !Snapshot.On("endingComplete") ? "prelude" : "end";

        public JsonObject EndingCard()
        {
            var over = Snapshot["over"]!;
            var spec = D("ENDINGS")[over.Str("id")]!;
            var journal = Snapshot["endingJournal"];
            IEnumerable<JsonNode> Facts(string key) => (journal?[key] as JsonArray ?? new JsonArray()).Select(x => x!);
            double month = Math.Min(over.N("t"), P("MONTHS"));
            string intro = tables.FillRuntime(spec.Str("intro"), null, ("现金", Money(cash)), ("估值", Money(over.N("val"))),
                ("月数", month), ("门槛", Money(P("end.giant"))), ("股权", RoundJs(equity)), ("涉罪", RoundJs(Snapshot.N("exposedCrime"))));
            string choice = "";
            var trigger = journal?["trigger"];
            if (trigger != null && tables.Events.TryGetValue(trigger.Str("event"), out var ev) && ev["options"] is JsonArray options)
            {
                int index = (int)trigger.N("choice", -1);
                if (index >= 0 && index < options.Count) choice = ev.Str("title") + " · " + options[index].Str("label");
            }
            var history = new JsonArray();
            int limit = (int)spec.N("historyLimit");
            var caseFiles = over.Str("id")=="jail" ? Facts("scandals").Concat(Rows("dirt"))
                .OrderByDescending(d=>d.N("sev")).Take(limit).ToArray() : null;
            var order = spec.Str("historyOrder").Split(' ');
            var templates = spec.Str("historyText").Split('\n');
            for (int i = 0; i < order.Length && history.Count < limit; i++)
            {
                void Line(params (string, object)[] vars)
                {
                    if (history.Count < limit) history.Add(tables.FillRuntime(templates[i], null, vars));
                }
                string key = order[i];
                switch (key)
                {
                    case "expense":
                        var expenses = Facts("expenses").ToList();
                        if (expenses.Count == 0) expenses.Add(Obj(("t", Math.Max(1,t-1)), ("cs", Snapshot["last"]?["cs"])));
                        var bills = from row in expenses from part in row["cs"].Entries()
                                    where part.Key != "total" && (double)part.Value! > 0
                                    orderby (double)part.Value! descending
                                    select (date: row.N("t"), kind: part.Key, cost: (double)part.Value!);
                        foreach (var bill in bills.Take(limit)) Line(("日期", DateText(bill.date)), ("项目", Tx("ui.fin."+(bill.kind=="api"?"upstream":bill.kind))), ("金额", Money(bill.cost)));
                        break;
                    case "balance":
                        if (history.Count == 0) Line(("日期",DateText(month)), ("金额",Money(cash)));
                        break;
                    case "round": case "dilution":
                        foreach (var row in Facts("rounds").Reverse().Take(limit))
                            Line(("日期",DateText(row.N("t"))), ("轮次",D("STAGES")[(int)row.N("stage")].Str("name")),
                                ("金额",Money(row.N("val"))), ("股权",RoundJs(row.N("equity"))));
                        break;
                    case "profit": Line(("月数",Snapshot["streak"].N("profit"))); break;
                    case "stake": if (history.Count == 0) Line(("士气",RoundJs(morale))); break;
                    case "exposure": if (history.Count == 0) Line(("曝光",RoundJs(exposed))); break;
                    case "pending": case "scandal":
                        var dirt = key == "pending" ? Rows("dirt") : Facts("scandals");
                        if (caseFiles != null) dirt = dirt.Where(d => caseFiles.Contains(d));
                        foreach (var row in dirt.OrderByDescending(d => d.N("sev")).Take(limit))
                            Line(("日期",DateText(row.N("t"))), ("黑料",D("DIRT")[row.Str("type")].Str("name",row.Str("type"))), ("严重度",RoundJs(row.N("sev"))));
                        break;
                    case "pivot":
                        var curve = Rows("hist").Select(h => (double)h[2]!).ToArray();
                        var turns = Enumerable.Range(1, Math.Max(0,curve.Length-1))
                            .OrderByDescending(n => Math.Abs(curve[n]-2*curve[n-1]+curve[Math.Max(0,n-2)]))
                            .Take(limit).OrderBy(n=>n);
                        foreach (int n in turns) Line(("日期", DateText(n+1)), ("前值", Money(curve[n-1])), ("金额", Money(curve[n])));
                        break;
                    default: throw new InvalidOperationException("Unknown ending history selector " + key);
                }
            }
            return Obj(("title",spec["title"]), ("intro",intro), ("choice",choice), ("history",history));
        }
    }
}
