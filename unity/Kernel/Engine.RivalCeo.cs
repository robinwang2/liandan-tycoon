using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        private JsonNode CeoProfile(JsonNode rival) => tables.RivalCeo["PROFILES"]![rival.Str("id")]!;
        private double CeoRule(string key) => tables.RivalCeo["RULES"]![key].N("value");
        private double RivalBudget(JsonNode r) => r.N("budget", CeoRule("initialBudget"));
        private double RivalTrust(JsonNode r) => r.N("trust", CeoProfile(r).N("trust"));
        private static string MonthKey(int month) => month.ToString(CultureInfo.InvariantCulture);

        private IEnumerable<JsonNode> AvailableRivalMoves(JsonNode? rival)
        {
            if (Snapshot.On("over") || rival == null || CeoProfile(rival) == null) yield break;
            var history = rival["moves"];
            int month = (int)t;
            if (history?[MonthKey(month)] != null) yield break;
            foreach (var pair in tables.RivalCeo["MOVES"]!.AsObject())
            {
                var move = pair.Value!;
                if (pair.Key == "poach" && NoPoach(rival.Str("id"))) continue;
                if (RivalBudget(rival) < move.N("cost") || !Condition(move["when"])) continue;
                bool cooling = false;
                for (int age = 1; age <= move.N("cd") && !cooling; age++)
                    cooling = history.Str(MonthKey(month - age)) == pair.Key;
                if (!cooling) yield return move;
            }
        }

        public JsonArray RivalActionMenu(string rivalId)
        {
            var rival = Rows("rivals").FirstOrDefault(r => r.Str("id") == rivalId);
            return new JsonArray(AvailableRivalMoves(rival).Select(move => move.DeepClone()).ToArray());
        }

        public bool ExecuteRivalAction(string rivalId, string actionId, int month)
        {
            if (month != t) return false;
            var rival = Rows("rivals").FirstOrDefault(r => r.Str("id") == rivalId);
            var move = AvailableRivalMoves(rival).FirstOrDefault(row => row.Str("id") == actionId);
            if (move == null || rival == null) return false;
            var ctx = Js.Obj(("rival", rivalId));
            ApplyEffects(move["fx"], ctx);
            if (Snapshot.Str("upstream") == rivalId) ApplyEffects(move["upstreamFx"], ctx);
            rival["budget"] = Math.Min(CeoRule("budgetCap"), RivalBudget(rival) - move.N("cost") + CeoRule("monthlyIncome"));
            double limit = CeoRule("relationLimit");
            rival["trust"] = Js.Clamp(RivalTrust(rival) + move.N("trust"), -limit, limit);
            (rival["moves"] ??= new JsonObject())[MonthKey(month)] = actionId;
            News(move.Str("text").Replace("{对手}", rival.Str("name")));
            List("log")[0]!["rivalId"] = rivalId;
            List("log")[0]!["actionId"] = actionId;
            return true;
        }

        private string DecideRivalMove(JsonNode r, JsonNode[] menu, double roll)
        {
            if (RivalBudget(r) <= CeoRule("reserveLine") && menu.Any(m => m.Str("id") == "contract")) return "contract";
            double opinion = r.N("rel") + RivalTrust(r), neutral = CeoRule("neutral");
            string? stance = opinion < neutral ? "hostile" : opinion > neutral ? "friendly" : null;
            var profile = CeoProfile(r);
            double Weight(JsonNode m) => profile.N(m.Str("id")) * (m.Str("stance") == stance ? CeoRule("stanceWeight") : 1);
            double ticket = roll * menu.Sum(Weight);
            foreach (var move in menu)
            {
                ticket -= Weight(move);
                if (ticket < 0) return move.Str("id");
            }
            return menu[menu.Length - 1].Str("id");
        }

        private void RunRivalTurn(JsonObject? month = null)
        {
            int stream = (int)rs;
            foreach (var rival in Rows("rivals"))
            {
                double roll = NextRandom(ref stream);
                var menu = AvailableRivalMoves(rival).ToArray();
                string id = rival.Str("id");
                var record = month?["ceos"]?[id];
                string proposed = record.Str("proposal");
                bool external = record.On("connected") && menu.Any(move => move.Str("id") == proposed);
                if (menu.Length > 0)
                    ExecuteRivalAction(id, external ? proposed : DecideRivalMove(rival, menu, roll), (int)t);
                if (record != null)
                {
                    record["action"] = rival["moves"]?[MonthKey((int)t)]?.DeepClone();
                    record["decision"] = external ? "external" : record.On("connected") ? "fallback" : "treeAction";
                }
            }
        }

        private JsonObject RivalCeoView(JsonNode rival)
        {
            var labels = tables.RivalCeo["LABELS"]!;
            var last = rival["moves"].Entries().LastOrDefault();
            var move = last.Value == null ? null : tables.RivalCeo["MOVES"]![last.Value.ToString()];
            var style = D("RIVALS").AsArray().First(row => row.Str("id") == rival.Str("id")).Str("style");
            string recent = move == null ? labels["pending"].Str("text") : labels["recent"].Str("text")
                .Replace("{月份}", last.Key).Replace("{行动}", move.Str("name"));
            string opinion = labels["opinion"].Str("text").Replace("{好感}", Js.Fixed(rival.N("rel"), 0))
                .Replace("{信任}", Js.Fixed(RivalTrust(rival), 0));
            return Js.Obj(("id", rival.Str("id")), ("style", style), ("recent", recent), ("opinion", opinion));
        }
    }
}
