using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Liandan.Kernel.Js;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        public JsonObject? CurrentCeoMonth => Snapshot["ceoMonths"]?[MonthKey((int)t)] as JsonObject;
        public string RulingId => "month-" + MonthKey((int)t);
        public int CeoLimit(string name) => (int)P("ceo." + name);
        private JsonNode? RivalById(string id) => Rows("rivals").FirstOrDefault(r => r.Str("id") == id);

        // Only external play opts in. A tree-only save retains the original snapshot shape.
        public JsonObject OpenCeoMonth(IEnumerable<string> connected)
        {
            if (CurrentCeoMonth != null) return CurrentCeoMonth;
            var ceos = new JsonObject();
            var ids = new HashSet<string>(connected);
            foreach (var rival in Rows("rivals"))
            {
                string id = rival.Str("id");
                ceos[id] = Obj(("connected", ids.Contains(id)), ("talks", new JsonArray()));
            }
            var month = Obj(("month", t), ("ceos", ceos), ("playerActions", new JsonArray()));
            (Snapshot["ceoMonths"] ??= new JsonObject())[MonthKey((int)t)] = month;
            return month;
        }

        public void SetCeoProposal(string id, string? action)
        {
            var row = CurrentCeoMonth?["ceos"]?[id];
            if (row.On("connected") && !row.On("action"))
            {
                string? choice=action!=null && action.Length<=64 ? FictionText(action) : null;
                row!["proposal"]=choice;
                ((JsonArray)(row["proposals"] ??= new JsonArray())).Add(choice);
            }
        }

        private static bool Shape(JsonNode? n, params string[] fields) =>
            n is JsonObject obj && obj.Count == fields.Length && fields.All(obj.ContainsKey);
        private static string? StringField(JsonNode? n, string key) =>
            n is JsonObject && n[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        private static bool IntegerField(JsonNode n, string key, double min, double max)
        {
            if (!(n[key] is JsonValue v)) return false;
            if (v.TryGetValue<int>(out var i)) return i >= min && i <= max;
            return v.TryGetValue<double>(out var d) && d >= min && d <= max && d == Math.Truncate(d);
        }

        public string FictionText(string s)
        {
            foreach (var alias in tables.RivalCeo["ALIASES"]!.AsArray().OrderByDescending(a => a.Str("alias").Length))
            {
                string name=alias.Str("alias");
                string replacement=alias.Str("replacement");
                if (replacement=="") replacement=RivalById(alias.Str("rival")).Str(alias.Str("field"));
                string pattern=Regex.Escape(name);
                if (name[0]<128) pattern=@"(?<![a-z0-9])"+pattern;
                if (name[name.Length-1]<128) pattern+=@"(?![a-z0-9])";
                s=Regex.Replace(s,pattern,_=>replacement,RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            return s;
        }

        public bool ValidTerms(JsonNode? offer)
        {
            if (!Shape(offer, "kind", "value", "months", "quantity")) return false;
            string kind = StringField(offer, "kind") ?? "";
            var rule = tables.RivalCeo["AGREEMENTS"]![kind];
            if (rule == null) return false;
            string prefix = rule.Str("limits") + ".";
            return IntegerField(offer!, "value", P(prefix+"min"), P(prefix+"max"))
                && IntegerField(offer!, "months", CeoLimit("minMonths"), P(prefix+"months"))
                && IntegerField(offer!, "quantity", CeoLimit("minQuantity"), P(prefix+"quantity"));
        }

        public JsonObject AgreementLimits()
        {
            var result = new JsonObject();
            foreach (var row in tables.RivalCeo["AGREEMENTS"]!.AsObject())
            {
                var limits = new JsonObject();
                foreach (var key in new[] {"min","max","months","quantity"})
                    limits[key] = P(row.Value.Str("limits") + "." + key);
                limits["minMonths"]=CeoLimit("minMonths"); limits["minQuantity"]=CeoLimit("minQuantity");
                result[row.Key] = limits;
            }
            return result;
        }

        public JsonObject? BeginTalk(string id, string message)
        {
            var record = CurrentCeoMonth?["ceos"]?[id];
            if (!record.On("connected") || !(record!["talks"] is JsonArray talks) || talks.Count >= CeoLimit("rounds")
                || string.IsNullOrWhiteSpace(message) || message.Length > CeoLimit("message")) return null;
            var row=Obj(("id", RulingId + "/" + id + "/" + (talks.Count+1)), ("player", FictionText(message)),
                ("reply",""),("hidden",false),("accepted",false),("status","net"));
            talks.Add(row);
            return row;
        }

        public bool RecordTalk(string id,string message,JsonObject? reply)
        {
            var row=BeginTalk(id,message);
            if (row==null) return false;
            CompleteTalk(row,reply);
            return true;
        }

        public void CompleteTalk(JsonObject row, JsonObject? reply)
        {
            string? answer = StringField(reply, "reply");
            bool ok = answer != null && answer.Length > 0 && answer.Length <= CeoLimit("message") && Shape(reply, "reply","offer");
            row["reply"]=ok ? FictionText(answer!) : "";
            row.Remove("status");
            if (ok && ValidTerms(reply!["offer"])) row["offer"] = reply["offer"]!.DeepClone();
            else row["status"] = !ok ? "net" : reply!["offer"] != null ? "invalid" : "empty";
        }

        public bool AcceptOffer(string id, int index)
        {
            var talks = CurrentCeoMonth?["ceos"]?[id]?["talks"] as JsonArray;
            if (talks == null || index < 0 || index >= talks.Count) return false;
            var talk = talks[index]!;
            if (talk.On("accepted") || talk.Str("status")=="rejected" || !ValidTerms(talk["offer"])) return false;
            talk["accepted"] = true;
            return true;
        }

        public JsonObject PreviewRivalTurn()
        {
            var copy = new GameState(Snapshot.DeepClone().AsObject(), tables);
            var record = copy.CurrentCeoMonth!;
            copy.RunRivalTurn(record);
            return Obj(("id", RulingId), ("ceos", record["ceos"]), ("playerActions", record["playerActions"]),
                ("pending",new JsonArray(Rows("rivals").SelectMany(r => PendingOffers(r.Str("id"))).Select(p=>p!.DeepClone()).ToArray())),
                ("cash",copy.cash), ("gpu",copy.gpu), ("rep",copy.rep), ("hype",copy.hype), ("upstream",copy.Snapshot["upstream"]));
        }

        private IEnumerable<JsonNode> ActiveContracts(string kind) =>
            Snapshot["ceoContracts"] is JsonArray rows ? rows.Where(c => c.Str("kind") == kind && c.N("from") <= t && t < c.N("until")).Select(c => c!) : Enumerable.Empty<JsonNode>();
        private double LeaseCapacity => Snapshot["ceoContracts"] == null ? 0 : ActiveContracts("lease").Sum(c => c.N("quantity"));
        private bool NoPoach(string id) => Snapshot["ceoContracts"] != null && ActiveContracts("truce").Any(c => c.Str("ceo") == id);

        private void ExecuteAgreement(string id, JsonNode terms)
        {
            string kind = terms.Str("kind");
            double value = terms.N("value");
            switch (kind)
            {
                case "pr": hype = Clamp(hype + value,0,100); rep = Clamp(rep + value,0,100); break;
                case "secret": hype = Clamp(hype + value,0,100); AddDirt("hush"); break;
                case "intent": QueueEvent(value==0 ? "acq_offer" : "circular_funding", Obj(("rival",id))); break;
                case "lease": case "api": case "truce":
                    var contract = terms.DeepClone();
                    double from = kind == "truce" ? t+1 : t;
                    contract["ceo"] = id; contract["from"] = from; contract["until"] = from + terms.N("months");
                    ((JsonArray)(Snapshot["ceoContracts"] ??= new JsonArray())).Add(contract);
                    if (kind == "api") Snapshot["upstream"] = id;
                    break;
            }
        }

        public JsonObject? CleanCeoRuling(JsonObject? bill)
        {
            if (!Shape(bill,"id","items","memory","summary") || StringField(bill,"id") != RulingId ||
                bill!["items"] is not JsonArray items || bill["memory"] is not JsonArray memory ||
                StringField(bill,"summary") is not string summary || summary.Length > CeoLimit("chars")) return null;
            // Preserve a rejection marker for malformed rows without persisting arbitrary model payloads.
            JsonArray Clean(JsonArray rows, string prose, params string[] fields)
            {
                var result=new JsonArray();
                foreach (var row in rows)
                {
                    if (!Shape(row,fields) || StringField(row,prose) is not string message || message.Length>CeoLimit("chars") ||
                        row!.AsObject().Any(p=>p.Value is not JsonValue || (p.Key!=prose && p.Value.ToString().Length>80)))
                    {result.Add(new JsonObject()); continue;}
                    var safe=row.DeepClone(); safe[prose]=FictionText(message);
                    result.Add(safe);
                }
                return result;
            }
            return Obj(("id",RulingId),("summary",FictionText(summary)),
                ("items",Clean(items,"reason","agreement","status","reason")),
                ("memory",Clean(memory,"text","ceo","target","rel","trust","tag","text")));
        }

        // Judgment data never enters the general-purpose effects interpreter.
        public void ApplyCeoRuling(JsonObject record)
        {
            if (!ReferenceEquals(record, CurrentCeoMonth) || record["receipt"] != null) return;
            var report = new JsonArray();
            void Line(string status, string reference = "", string reason = "") =>
                report.Add(Obj(("status",status),("ref",reference),("reason",reason)));
            var talks = record["ceos"]!.AsObject().SelectMany(pair => pair.Value!["talks"]!.AsArray()
                .Select(talk => (ceo:pair.Key, talk:talk!))).ToDictionary(x=>x.talk.Str("id"));
            var current = talks.Keys.ToArray();
            foreach (var month in Snapshot["ceoMonths"]!.AsObject().Where(p=>p.Value!.N("month") < t))
                foreach (var pair in month.Value!["ceos"]!.AsObject())
                    foreach (var prior in pair.Value!["talks"]!.AsArray().Where(n=>n.On("accepted")))
                        talks[prior.Str("id")] = (pair.Key,prior!);
            var used = new HashSet<string>();
            var bill = record["ruling"];
            if (Shape(bill,"id","items","memory","summary") && StringField(bill,"id") == RulingId &&
                bill!["items"] is JsonArray items && bill["memory"] is JsonArray updates &&
                StringField(bill,"summary") is string summary && summary.Length <= CeoLimit("chars"))
            {
                record["summary"] = FictionText(summary);
                foreach (var item in items)
                {
                    if (!Shape(item,"agreement","status","reason") || StringField(item,"agreement") is not string reference ||
                        StringField(item,"reason") is not string reason || reason.Length > CeoLimit("chars") ||
                        !(StringField(item,"status") is "applied" or "breach"))
                    { Line("invalid"); continue; }
                    if (!talks.TryGetValue(reference,out var entry) || !entry.talk.On("accepted"))
                    { Line("rejected"); continue; }
                    if (!ValidTerms(entry.talk["offer"])) { Line("invalid",reference); continue; }
                    if (Snapshot["ceoSettled"]?[reference] != null || !used.Add(reference)) { Line("duplicate",reference); continue; }
                    string status = item!.Str("status");
                    if (status == "applied") ExecuteAgreement(entry.ceo,entry.talk["offer"]!);
                    (Snapshot["ceoSettled"] ??= new JsonObject())[reference] = RulingId;
                    Line(status,reference,FictionText(reason));
                    report[report.Count-1]!["terms"]=entry.talk["offer"]!.DeepClone();
                }
                ApplyMemoryUpdates(updates, record, () => Line("invalid"));
            }
            else Line("noJudge");
            foreach (var pair in talks.Where(p => current.Contains(p.Key) && !used.Contains(p.Key)))
                Line(pair.Value.talk.Str("status",pair.Value.talk.On("accepted") ? "pending" : "empty"),pair.Key);
            record["report"] = report;
            record["receipt"] = RulingId;
        }

        private void ReplayRivalActions(JsonObject month)
        {
            foreach (var rival in Rows("rivals"))
            {
                string id=rival.Str("id");
                var record=month["ceos"]?[id] ?? throw new ArgumentException("Missing CEO in replay: "+id);
                string? action=StringField(record,"action");
                if(action==null || rival["moves"].Str(MonthKey((int)t))==action) continue;
                if(!ExecuteRivalAction(id,action,(int)t)) throw new ArgumentException("Recorded action is unavailable: "+id);
            }
        }

        // Restore the recorded actions on the same player-turn snapshot. Validate on a copy so a
        // mismatched replay cannot leave half a rival turn or part of a settlement on the live game.
        public void ReplayCeoMonth(JsonObject journal)
        {
            if (journal.N("month") != t || journal.Str("receipt") != RulingId) throw new ArgumentException("Wrong replay month");
            var input = journal.DeepClone().AsObject();
            foreach (string field in new[] {"receipt","report","summary"}) input.Remove(field);
            var replay=new GameState(Snapshot.DeepClone().AsObject(),tables);
            (replay.Snapshot["ceoMonths"] ??= new JsonObject())[MonthKey((int)t)] = input;
            replay.AdvanceMonth(true);
            Snapshot.Clear();
            foreach(var pair in replay.Snapshot) Snapshot.Add(pair.Key,pair.Value?.DeepClone());
        }
    }
}
