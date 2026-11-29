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
                string? choice=null;
                if (action!=null && action.Length<=64)
                    choice=RivalActionMenu(id).Any(m=>m.Str("id")==action) ? action : FictionText(action);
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
            if (rule == null || !(rule.Str("fulfillment") is "automatic" or "event")) return false;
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
                limits["fulfillment"]=row.Value!["fulfillment"]!.DeepClone();
                limits["minMonths"]=CeoLimit("minMonths"); limits["minQuantity"]=CeoLimit("minQuantity");
                result[row.Key] = limits;
            }
            return result;
        }

        public JsonObject? BeginTalk(string id, string message)
        {
            var record = CurrentCeoMonth?["ceos"]?[id];
            if (Snapshot["diplomacy"]!=null && RivalById(id)!=null && Hostile("player",id)) return null;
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
            if (Snapshot["diplomacy"]!=null && RivalById(id)!=null && Hostile("player",id)) return false;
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
            copy.LinkLegacyContracts();
            var evidence = copy.AgreementEvidence(record);
            return Obj(("id", RulingId), ("ceos", record["ceos"]), ("playerActions", record["playerActions"]),
                ("pending",new JsonArray(Rows("rivals").SelectMany(r => PendingOffers(r.Str("id"))).Select(p=>p!.DeepClone()).ToArray())),
                ("activeContracts",new JsonArray(copy.CurrentContracts().Select(c=>c.DeepClone()).ToArray())),
                ("evidence",evidence), ("cash",copy.cash), ("gpu",copy.gpu), ("rep",copy.rep), ("hype",copy.hype), ("upstream",copy.Snapshot["upstream"]));
        }

        private IEnumerable<JsonNode> CurrentContracts() => Snapshot["ceoContracts"] is JsonArray contracts
            ? contracts.Where(c=>c.N("from")<=t && t<c.N("until")).Select(c=>c!) : Enumerable.Empty<JsonNode>();
        private IEnumerable<JsonNode> ActiveContracts(string kind) => CurrentContracts().Where(c=>c.Str("kind")==kind);

        private void LinkLegacyContracts()
        {
            // Old contracts recorded exactly these terms and an applied report in insertion order,
            // but no agreement ID. Keep their original settlement receipt and expiry.
            var active = CurrentContracts().ToArray();
            var linked = new HashSet<string>(active.Select(c=>c.Str("agreement")));
            foreach (var contract in active.Where(c=>!c.On("agreement")))
            {
                int start = (int)contract.N("from") - (contract.Str("kind")=="truce" ? 1 : 0);
                string month = MonthKey(start);
                if (Snapshot["ceoMonths"]?[month]?["report"] is not JsonArray report) continue;
                foreach (var row in report)
                {
                    string reference = row.Str("ref");
                    if (row.Str("status")!="applied" || reference.Split('/').ElementAtOrDefault(1)!=contract.Str("ceo") ||
                        row!["terms"] is not JsonObject terms || terms.Str("kind")!=contract.Str("kind") ||
                        terms.N("months")!=contract.N("months") || terms.N("value")!=contract.N("value") ||
                        terms.N("quantity")!=contract.N("quantity") || !linked.Add(reference)) continue;
                    contract["agreement"] = reference;
                    break;
                }
            }
        }
        private double LeaseCapacity => Snapshot["ceoContracts"] == null ? 0 : ActiveContracts("lease").Sum(c => c.N("quantity"));
        private bool NoPoach(string id) => Snapshot["ceoContracts"] != null && ActiveContracts("truce").Any(c => c.Str("ceo") == id);

        private void ExecuteAgreement(string reference, string id, JsonNode terms)
        {
            string kind = terms.Str("kind");
            if (Snapshot["diplomacy"]!=null && (kind is "api" or "lease" or "secret")) {
                foreach(string member in new[]{"player",id}) {
                    var pact=PactOf(member);string partner=member=="player"?id:"player";
                    if(pact.Str("target")==partner) Betray(member,Members(pact!).First(m=>m!=member));
                }
            }
            double value = terms.N("value");
            if (tables.RivalCeo["AGREEMENTS"]![kind].Str("fulfillment")=="event")
            {
                if (kind=="intent") QueueEvent(value==0 ? "acq_offer" : "circular_funding", Obj(("rival",id)));
                else if (kind=="secret") { hype=Clamp(hype+value,0,100); AddDirt("hush"); }
                else throw new InvalidOperationException("Unknown event agreement: "+kind);
                return;
            }
            switch (kind)
            {
                case "pr":
                    hype = Clamp(hype + value,0,100);
                    rep = Clamp(rep + value,0,100);
                    var partner = RivalById(id)!;
                    partner["hype"] = Clamp(partner.N("hype") + value,0,100);
                    break;
                case "lease": case "api": case "truce":
                    var contract = terms.DeepClone();
                    double from = kind == "truce" ? t+1 : t;
                    contract["agreement"] = reference; contract["ceo"] = id; contract["from"] = from; contract["until"] = from + terms.N("months");
                    ((JsonArray)(Snapshot["ceoContracts"] ??= new JsonArray())).Add(contract);
                    if (kind == "api") Snapshot["upstream"] = id;
                    break;
                default: throw new InvalidOperationException("Unknown automatic agreement: "+kind);
            }
        }

        // The preview and the real settlement independently build the same journal entries after
        // rival actions. Model prose and evidence copied from a replay never create a fact.
        private JsonObject AgreementEvidence(JsonObject record)
        {
            var facts = new JsonObject();
            void Fact(string path, string agreement, JsonObject action)
            {
                action["agreement"] = agreement;
                facts[RulingId + "/" + path + "/" + agreement] = action;
            }
            double available = cash;
            void CheckRent(string agreement, JsonNode terms)
            {
                double due = LeaseRent(terms) * OperatingCostMultiplier;
                if (available >= due) available -= due;
                else if (agreement != "")
                    Fact("payment", agreement, Obj(("action","leasePayment"),("payer","player"),("available",available),("due",due)));
            }
            foreach (var contract in ActiveContracts("lease"))
                CheckRent(contract.Str("agreement"), contract);
            foreach (var rival in Rows("rivals"))
                foreach (var offer in PendingOffers(rival.Str("id")))
                    if (ValidTerms(offer!["offer"]) && offer["offer"].Str("kind") == "lease")
                        CheckRent(offer.Str("id"), offer["offer"]!);

            foreach (var contract in ActiveContracts("truce"))
            {
                string agreement = contract.Str("agreement"), ceo = contract.Str("ceo");
                if (agreement == "") continue;
                if (record["ceos"]?[ceo].Str("action") == "poach" &&
                    RivalById(ceo)?["moves"].Str(MonthKey((int)t)) == "poach")
                    Fact("ceos/"+ceo, agreement, Obj(("action","poach"),("actor",ceo)));
                var actions = record["playerActions"]!.AsArray();
                for (int i=0; i<actions.Count; i++)
                    if (actions[i] is JsonValue v && v.TryGetValue<string>(out var id) && (id=="headhunt" || id.StartsWith("dip/poach/"+ceo+"/",StringComparison.Ordinal)))
                        Fact("playerActions/"+i, agreement, Obj(("action",id),("actor","player")));
            }
            return facts;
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
                ("items",new JsonArray(items.Select(item =>
                {
                    bool cited = Shape(item,"agreement","status","reason","evidence");
                    if ((!cited && !Shape(item,"agreement","status","reason")) ||
                        StringField(item,"agreement") is not string reference || reference.Length>80 ||
                        StringField(item,"status")!="breach" || StringField(item,"reason") is not string reason ||
                        reason.Length>CeoLimit("chars")) return new JsonObject();
                    var row=Obj(("agreement",reference),("status","breach"),("reason",FictionText(reason)));
                    if (cited && StringField(item,"evidence") is string evidence && evidence.Length<=160)
                        row["evidence"]=evidence;
                    return row;
                }).Cast<JsonNode>().ToArray())),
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
            var current = new HashSet<string>(talks.Keys);
            foreach (var month in Snapshot["ceoMonths"]!.AsObject().Where(p=>p.Value!.N("month") < t))
                foreach (var pair in month.Value!["ceos"]!.AsObject())
                    foreach (var prior in pair.Value!["talks"]!.AsArray().Where(n=>n.On("accepted")))
                        talks[prior.Str("id")] = (pair.Key,prior!);
            LinkLegacyContracts();
            var evidence = AgreementEvidence(record);
            record["evidence"] = evidence;
            var active = CurrentContracts()
                .Where(c=>c.On("agreement")).ToDictionary(c=>c.Str("agreement"));
            var claims = new Dictionary<string,JsonNode>();
            var disputed = new HashSet<string>();
            var bill = CleanCeoRuling(record["ruling"] as JsonObject);
            if (bill != null)
            {
                foreach (var item in bill["items"]!.AsArray())
                {
                    if (StringField(item,"agreement") is not string reference) { Line("invalid"); continue; }
                    if (!talks.TryGetValue(reference,out var entry) || !entry.talk.On("accepted"))
                    { Line("rejected"); continue; }
                    if (Snapshot["ceoSettled"]?[reference]!=null && !active.ContainsKey(reference))
                    { Line("duplicate",reference); continue; }
                    disputed.Add(reference);
                    string? citation = StringField(item,"evidence");
                    if (citation==null || evidence[citation].Str("agreement")!=reference) continue;
                    if (claims.ContainsKey(reference)) { Line("duplicate",reference); continue; }
                    claims.Add(reference,item!);
                }
                // A free-text summary or relationship penalty can repeat a discarded accusation.
                var unproven = disputed.Where(id=>!claims.ContainsKey(id)).Select(id=>talks[id].ceo).ToHashSet();
                if (unproven.Count==0) record["summary"] = bill["summary"]!.DeepClone();
                var memory = bill["memory"]!.AsArray().Where(m=>!unproven.Contains(m.Str("ceo")) || m.Str("target")!="player");
                ApplyMemoryUpdates(new JsonArray(memory.Select(m=>m!.DeepClone()).ToArray()),record,()=>Line("invalid"));
            }
            else Line("noJudge");

            foreach (var pair in talks)
            {
                string reference = pair.Key;
                var (ceo,talk) = pair.Value;
                if (!talk.On("accepted"))
                {
                    if (current.Contains(reference)) Line(talk.Str("status","empty"),reference);
                    continue;
                }
                bool settled = Snapshot["ceoSettled"]?[reference]!=null;
                if (settled && !disputed.Contains(reference)) continue;
                if (!ValidTerms(talk["offer"])) { Line("invalid",reference); continue; }
                if (claims.TryGetValue(reference,out var claim))
                {
                    if (settled) active[reference]["until"]=t;
                    Line("breach",reference,claim.Str("reason"));
                    report[report.Count-1]!["evidence"]=claim["evidence"]!.DeepClone();
                }
                else
                {
                    if (!settled) ExecuteAgreement(reference,ceo,talk["offer"]!);
                    Line("applied",reference,"无违约证据");
                }
                if (!settled) (Snapshot["ceoSettled"] ??= new JsonObject())[reference] = RulingId;
                report[report.Count-1]!["terms"]=talk["offer"]!.DeepClone();
            }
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
