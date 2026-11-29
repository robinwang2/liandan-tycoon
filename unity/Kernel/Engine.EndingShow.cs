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
            var journal = (JsonObject)(Snapshot["endingJournal"] ??= Obj(
                ("expenses", new JsonArray()), ("rounds", new JsonArray()), ("scandals", new JsonArray()),
                ("releases", new JsonArray()), ("profits", new JsonArray()), ("press", new JsonArray()),
                ("safety", Obj(("strict", 0), ("std", 0), ("loose", 0)))));
            journal["releases"] ??= new JsonArray();
            journal["profits"] ??= new JsonArray();
            journal["press"] ??= new JsonArray();
            journal["safety"] ??= Obj(("strict", 0), ("std", 0), ("loose", 0));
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
            double agiCap = P("AGI_CAP");
            var releases = Facts("releases").ToList();
            JsonNode? agiRel = releases.LastOrDefault(r => r.N("cap") >= agiCap) ?? releases.LastOrDefault();
            if (agiRel == null && Model != null)
            {
                double lastRel = Snapshot.N("lastReleaseT");
                agiRel = Obj(("t", Math.Max(1, lastRel > 0 ? lastRel : month)), ("ver", Model.N("ver")), ("cap", Model.N("cap")), ("bench", Model.N("bench")));
            }
            string relModel = agiRel != null ? Company.ModelName + "-" + agiRel.N("ver") : Model != null ? Model.Str("name", Company.ModelName) : Company.ModelName;
            var safety = journal?["safety"];
            int strictMonths = (int)safety.N("strict");
            int safetyTotal = strictMonths + (int)safety.N("std") + (int)safety.N("loose");
            string safetyKey = Map("policies").Str("safety", "std");
            string safetyTier = D("POLICIES")["safety"]!["opts"]![safetyKey].Str("name", safetyKey);
            var deal = journal?["deal"];
            double dealPay = deal?["pay"] != null ? deal.N("pay") : over.N("pay");
            double dealOffer = deal?["offer"] != null ? deal.N("offer") : equity > 0 && dealPay > 0 ? dealPay / (equity / 100) : over.N("val");
            var trigger = journal?["trigger"];
            bool isProbe = trigger != null && trigger.Str("event") == "probe";
            var profitRows = Facts("profits").ToList();
            var profitTail = new List<JsonNode>();
            if (profitRows.Count > 0)
            {
                double expectT = profitRows[profitRows.Count - 1].N("t");
                for (int idx = profitRows.Count - 1; idx >= 0; idx--)
                {
                    var row = profitRows[idx];
                    if (row.N("t") != expectT) break;
                    profitTail.Insert(0, row);
                    expectT--;
                }
            }
            int profitStreak = (int)Snapshot["streak"].N("profit");
            int profitBaseIdx = Math.Max(0, profitStreak - profitTail.Count);
            var roundRows = Facts("rounds").ToList();
            var pressRows = Facts("press").ToList();
            var pressCandidates = new List<(double t, string kind, JsonNode? data)>();
            if (releases.Count > 0) pressCandidates.Add((releases[releases.Count - 1].N("t"), "release", releases[releases.Count - 1]));
            if (roundRows.Count > 0) pressCandidates.Add((roundRows[roundRows.Count - 1].N("t"), "raise", roundRows[roundRows.Count - 1]));
            var featDone = Snapshot["featDone"];
            if (featDone != null && featDone.On("id") && featDone.On("t")) pressCandidates.Add((featDone.N("t"), "feature", featDone));
            if (pressRows.Count > 0) pressCandidates.Add((pressRows[pressRows.Count - 1].N("t"), pressRows[pressRows.Count - 1].Str("kind"), pressRows[pressRows.Count - 1]));
            pressCandidates.Add((1, "founded", null));
            var lastPress = pressCandidates[0];
            for (int i = 1; i < pressCandidates.Count; i++) if (pressCandidates[i].t > lastPress.t) lastPress = pressCandidates[i];
            double lastPressT = Math.Min(month, Math.Max(1, lastPress.t));
            double quietMonths = Math.Max(0, month - lastPressT);
            string intro = tables.FillRuntime(spec.Str("intro"), null, ("现金", Money(cash)), ("估值", Money(over.N("val"))),
                ("月数", month), ("门槛", Money(P("end.giant"))), ("独角兽线", Money(P("end.unicorn"))), ("连盈", profitStreak),
                ("末闻日期", DateText(lastPressT)), ("沉寂月数", quietMonths), ("公司", Company.Name), ("监管", RoundJs(reg)),
                ("股权", RoundJs(equity)), ("涉罪", RoundJs(Snapshot.N("exposedCrime"))),
                ("日期", DateText(month)), ("模型", relModel), ("跑分", agiRel != null ? Fixed(agiRel.N("bench"), 1) : "0.0"),
                ("能力", agiRel != null ? Fixed(agiRel.N("cap"), 1) : "0.0"), ("阈值", agiCap), ("报价", Money(dealOffer)), ("到手", Money(dealPay)));
            string choice = "";
            if (trigger != null && tables.Events.TryGetValue(trigger.Str("event"), out var ev) && ev["options"] is JsonArray options)
            {
                int index = (int)trigger.N("choice", -1);
                if (index >= 0 && index < options.Count) choice = ev.Str("title") + " · " + options[index].Str("label");
            }
            var history = new JsonArray();
            int limit = (int)spec.N("historyLimit");
            var caseFiles = over.Str("id")=="jail" ? Facts("scandals").Concat(Rows("dirt"))
                .OrderByDescending(d=>d.N("sev")).Take(limit).ToArray() : null;
            var rounds = roundRows.AsEnumerable().Reverse().ToList();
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
                        foreach (var row in rounds.Take(limit))
                            Line(("日期",DateText(row.N("t"))), ("轮次",D("STAGES")[(int)row.N("stage")].Str("name")),
                                ("金额",Money(row.N("val"))), ("股权",RoundJs(row.N("equity"))));
                        break;
                    case "profit": Line(("月数", profitStreak)); break;
                    case "profitMonth":
                        int startIdx = Math.Max(0, profitTail.Count - limit);
                        for (int pIdx = startIdx; pIdx < profitTail.Count; pIdx++)
                        {
                            var row = profitTail[pIdx];
                            Line(("日期", DateText(row.N("t"))), ("净利", Money(row.N("net"))), ("连盈序", profitBaseIdx + pIdx + 1));
                        }
                        break;
                    case "profitFallback":
                        if (history.Count == 0) Line(("月数", profitStreak), ("现金", Money(cash)));
                        break;
                    case "pressRelease":
                        if (lastPress.kind == "release" && lastPress.data != null)
                            Line(("日期", DateText(lastPressT)), ("模型", Company.ModelName + "-" + lastPress.data.N("ver")), ("沉寂月数", quietMonths));
                        break;
                    case "pressRaise":
                        if (lastPress.kind == "raise" && lastPress.data != null)
                            Line(("日期", DateText(lastPressT)), ("轮次", D("STAGES")[(int)lastPress.data.N("stage")].Str("name")),
                                ("金额", Money(lastPress.data.N("val"))), ("沉寂月数", quietMonths));
                        break;
                    case "pressFeature":
                        if (lastPress.kind == "feature" && lastPress.data != null)
                        {
                            string fid = lastPress.data.Str("id");
                            string fname = tables.Features.TryGetValue(fid, out var frow) ? frow.Str("name", fid) : fid;
                            Line(("日期", DateText(lastPressT)), ("功能", fname), ("沉寂月数", quietMonths));
                        }
                        break;
                    case "pressOffice":
                        if (lastPress.kind == "office") Line(("日期", DateText(lastPressT)), ("沉寂月数", quietMonths));
                        break;
                    case "pressSelfdev":
                        if (lastPress.kind == "selfdev") Line(("日期", DateText(lastPressT)), ("沉寂月数", quietMonths));
                        break;
                    case "pressFounded":
                        if (lastPress.kind == "founded") Line(("日期", DateText(lastPressT)), ("沉寂月数", quietMonths));
                        break;
                    case "zombieTeam":
                        Line(("热度", RoundJs(hype)), ("人数", List("staff").Count), ("士气", RoundJs(morale)));
                        break;
                    case "zombieCash":
                        Line(("日期", DateText(month)), ("估值", Money(over.N("val"))), ("现金", Money(cash)));
                        break;
                    case "banNoticeSz":
                        if (Company.Region != "bay") Line(("日期", DateText(month)), ("公司", Company.Name), ("监管", RoundJs(reg)));
                        break;
                    case "banNoticeBay":
                        if (Company.Region == "bay") Line(("日期", DateText(month)), ("公司", Company.Name), ("监管", RoundJs(reg)));
                        break;
                    case "banScandal":
                        foreach (var row in Facts("scandals").OrderByDescending(d => d.N("sev")).Take(1))
                            Line(("日期", DateText(row.N("t"))), ("黑料", D("DIRT")[row.Str("type")].Str("name", row.Str("type"))), ("严重度", RoundJs(row.N("sev"))));
                        break;
                    case "banImpact":
                        Line(("用户", UsersText(users)), ("安全档位", safetyTier));
                        break;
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
                    case "release":
                        if (agiRel != null) Line(("日期", DateText(agiRel.N("t"))), ("模型", relModel),
                            ("能力", Fixed(agiRel.N("cap"), 1)), ("跑分", Fixed(agiRel.N("bench"), 1)));
                        break;
                    case "safety":
                        if (safetyTotal > 0) Line(("占比", RoundJs((double)strictMonths / safetyTotal * 100)),
                            ("严审月数", strictMonths), ("总月数", safetyTotal), ("安全档位", safetyTier));
                        break;
                    case "safetyNow":
                        if (safetyTotal == 0) Line(("安全档位", safetyTier));
                        break;
                    case "sandbox":
                        if (Flag("aligned")) Line();
                        break;
                    case "cluster":
                        Line(("显卡", RoundJs(gpu)), ("月数", Snapshot["furnace"].N("months")));
                        break;
                    case "deal":
                        var r = deal != null ? Rows("rivals").FirstOrDefault(x => x.Str("id") == deal.Str("rival")) : null;
                        Line(("日期", DateText(deal?["t"] != null ? deal.N("t") : month)),
                            ("对手", r != null ? r.Str("name") : Tx("fmt.rival")),
                            ("老板", r != null ? r.Str("boss") : Tx("fmt.boss")),
                            ("报价", Money(dealOffer)));
                        break;
                    case "dealStake":
                        if (rounds.Count == 0) Line(("估值", Money(over.N("val"))),
                            ("股权", RoundJs(deal?["equity"] != null ? deal.N("equity") : equity)),
                            ("到手", Money(dealPay)));
                        break;
                    case "flight":
                        if (isProbe) Line(("日期", DateText(month)), ("涉罪", RoundJs(Snapshot.N("exposedCrime"))));
                        break;
                    case "poachDeal":
                        if (!isProbe) Line(("日期", DateText(month)), ("估值", Money(over.N("val"))));
                        break;
                    case "teamLeft":
                        Line(("人数", List("staff").Count), ("士气", RoundJs(morale)));
                        break;
                    case "flightScandal":
                        if (isProbe)
                            foreach (var row in Facts("scandals").OrderByDescending(d => d.N("sev")).Take(1))
                                Line(("日期", DateText(row.N("t"))), ("黑料", D("DIRT")[row.Str("type")].Str("name", row.Str("type"))), ("严重度", RoundJs(row.N("sev"))));
                        break;
                    case "cashLeft":
                        if (history.Count < limit) Line(("日期", DateText(month)), ("金额", Money(cash)));
                        break;
                    default: throw new InvalidOperationException("Unknown ending history selector " + key);
                }
            }
            return Obj(("title",spec["title"]), ("intro",intro), ("choice",choice), ("history",history));
        }
    }
}
