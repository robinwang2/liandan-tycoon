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
        private static IEnumerable<string> Keywords(string query)
        {
            foreach (Match match in Regex.Matches(query.ToLowerInvariant(), @"[a-z0-9]+|[\u3400-\u9fff]+"))
            {
                string word = match.Value;
                if (word[0] < 128 || word.Length == 1) yield return word;
                else for (int i = 1; i < word.Length; i++) yield return word.Substring(i-1,2);
            }
        }

        public JsonArray RecallCeo(string id, string target, int since, string query)
        {
            var entries = Snapshot["ceoMemory"]?[id]?["entries"] as JsonArray;
            var memories=(entries ?? new JsonArray()).AsEnumerable();
            if (Snapshot["diplomacy"] is JsonObject diplomacy && diplomacy["memory"] is JsonArray journal)
                memories=memories.Concat(journal.Where(x=>x.Str("actor")==id || x.Str("target")==id).Select(x=>(JsonNode?)Obj(
                    ("month",x!["t"]),("target",x.Str("actor")==id?x["target"]:x["actor"]),("tag",x["kind"]),("text",Describe(x.Str("action"))))));
            var keywords = Keywords(query).Distinct().ToArray();
            var selected = memories.Where(e => (target == "" || e.Str("target") == target) && e.N("month") >= since && e.N("month") <= t)
                .OrderByDescending(e => keywords.Count(k => e.Str("text").IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0))
                .ThenByDescending(e => e.N("month")).Take(CeoLimit("recall"));
            return new JsonArray(selected.Select(e=>e!.DeepClone()).ToArray());
        }

        private JsonArray PendingOffers(string id)
        {
            var pending = new JsonArray();
            if (Snapshot["ceoMonths"] is JsonObject months)
                foreach (var month in months)
                    if (month.Value?["ceos"]?[id]?["talks"] is JsonArray talks)
                        foreach (var talk in talks.Where(n=>n.On("accepted") && Snapshot["ceoSettled"]?[n.Str("id")]==null))
                            pending.Add(Obj(("id",talk!["id"]),("offer",talk["offer"])));
            return pending;
        }

        public JsonObject CeoContext(string id, string target, string query)
        {
            var rival = RivalById(id) ?? throw new ArgumentException(nameof(id));
            var profile = D("RIVALS").AsArray().First(r => r.Str("id") == id);
            var menu=new JsonArray(RivalActionMenu(id).Select(m=>Obj(("id",m!["id"]),("name",m["name"]))).Cast<JsonNode>().ToArray());
            if (string.IsNullOrWhiteSpace(query)) query=string.Join(" ",menu.Select(m=>m.Str("name")));
            return Obj(("id",id),("company",rival["name"]),("persona",profile!["style"]),("boss",rival["boss"]),("month",t),
                ("budget",RivalBudget(rival)),("companyHype",rival["hype"]),("playerHype",hype),("playerReputation",rep),("marketRent",ReadBotValue("gpuPrice")),
                ("attitude",rival.N("rel")),("trust",RivalTrust(rival)),("relationships",Snapshot["ceoMemory"]?[id]?["relationships"]),
                ("pending",PendingOffers(id)),("memories",RecallCeo(id,target,(int)t-CeoLimit("lookback"),query)),
                ("talks",CurrentCeoMonth?["ceos"]?[id]?["talks"]),("menu",menu),
                ("limits",AgreementLimits()));
        }

        private void ApplyMemoryUpdates(JsonArray updates, JsonObject record, Action reject)
        {
            var counts = new Dictionary<string,int>();
            var budgets = new Dictionary<string,(int rel,int trust)>();
            int bound = CeoLimit("relation"), chars = CeoLimit("chars");
            foreach (var update in updates)
            {
                if (!Shape(update,"ceo","target","rel","trust","tag","text") || StringField(update,"ceo") is not string id ||
                    record["ceos"]?[id]?.On("connected") != true || RivalById(id) == null ||
                    StringField(update,"target") is not string target || (target != "player" && (target == id || RivalById(target) == null)) ||
                    !(StringField(update,"tag") is "event" or "grudge" or "favor") ||
                    StringField(update,"text") is not string text || string.IsNullOrWhiteSpace(text) || text.Length > chars ||
                    !IntegerField(update!, "rel",-bound,bound) || !IntegerField(update!, "trust",-bound,bound))
                { reject(); continue; }
                counts.TryGetValue(id,out int count);
                budgets.TryGetValue(id,out var spent);
                int relDelta=(int)update!.N("rel"), trustDelta=(int)update.N("trust");
                spent=(spent.rel+Math.Abs(relDelta),spent.trust+Math.Abs(trustDelta));
                if (count >= CeoLimit("updates") || spent.rel>bound || spent.trust>bound) { reject(); continue; }
                counts[id]=count+1; budgets[id]=spent;
                var banks = Snapshot["ceoMemory"] ??= new JsonObject();
                var bank = banks[id] ??= Obj(("relationships",new JsonObject()),("entries",new JsonArray()));
                var relationship = bank["relationships"]![target] ??= new JsonObject();
                var owner = RivalById(id)!;
                var scores = target=="player" ? owner : relationship;
                double limit = CeoRule("relationLimit");
                scores["rel"]=Clamp(scores.N("rel")+relDelta,-limit,limit);
                scores["trust"]=Clamp((target=="player"?RivalTrust(owner):scores.N("trust"))+trustDelta,-limit,limit);
                var clean = FictionText(text);
                var tag = update.Str("tag");
                if (tag != "event") relationship[tag] = clean;
                var entries = bank["entries"]!.AsArray();
                entries.Add(Obj(("month",t),("target",target),("tag",tag),("text",clean)));
                CompactCeoEntries(entries);
            }
        }

        private void CompactCeoEntries(JsonArray entries)
        {
            while (entries.Count > 1)
            {
                bool full=entries.Count>CeoLimit("entries");
                var group = entries.Select((entry,index)=>(entry,index))
                    .Where(e=>full || e.entry.N("month") < t-CeoLimit("lookback"))
                    .GroupBy(e=>e.entry.Str("target")).Where(g=>g.Count()>1)
                    .OrderBy(g=>g.Min(e=>e.entry.N("month"))).FirstOrDefault();
                if (group==null)
                {
                    if (!full) break;
                    entries.RemoveAt(0);
                    continue;
                }
                var oldest = group.OrderBy(e=>e.entry.N("month")).Take(2).ToArray();
                var first=oldest[0]; var next=oldest[1].entry!;
                int half=CeoLimit("chars")/2-2;
                string Clip(string value) => value.Length>half ? value.Substring(0,half) : value;
                next["text"] = Clip(first.entry.Str("text")) + " / " + Clip(next.Str("text"));
                next["tag"] = "summary";
                entries.RemoveAt(first.index);
            }
        }
    }
}
