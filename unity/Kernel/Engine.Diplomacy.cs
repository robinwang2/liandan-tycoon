using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using static Liandan.Kernel.Js;
using static System.Math;

namespace Liandan.Kernel
{
    public sealed partial class GameState
    {
        private JsonObject Dip => (JsonObject)Snapshot["diplomacy"]!;
        private JsonArray DipList(string key) => Dip[key]!.AsArray();
        private static readonly string[] TalentRoles = { "res", "biz" };
        private IEnumerable<string> Treaties(bool tree) => tables.RivalCeo["TREATIES"]!.AsObject()
            .Where(p => !tree || p.Value.On("tree")).Select(p => p.Key);
        private IEnumerable<string> Clauses(string term) => tables.RivalCeo["TREATIES"]![term]!["clauses"]!.AsArray()
            .Select(clause => clause!.ToString());
        private string TermsName(string term) => string.Join(" · ", Clauses(term).Select(DiplomacyText));
        public (int min, int max, int standard) TreatyDurations => ((int)CeoRule("pactShort"), (int)CeoRule("pactLong"), (int)CeoRule("pactTerm"));
        private string[] Votes(JsonNode p, string actor, string target) => Members(p).Where(m => m == actor || Hostile(m, target) ||
            Strength(target) >= Strength(m) || tables.RivalCeo["PROFILES"]![m].N("callout") > tables.RivalCeo["PROFILES"]![m].N("open")).ToArray();
        private JsonNode? Chief(string role) => Rows("staff").Where(e => e.Str("role") == role).OrderByDescending(e => e.N("skill")).FirstOrDefault();
        private string[] Companies() => new[] { "player" }.Concat(Rows("rivals").Select(r => r.Str("id"))).ToArray();
        private static string Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + "/" + b : b + "/" + a;
        private string CompanyLabel(string id) => id == "player" ? Co.Str("name") : RivalById(id).Str("name");
        private double Strength(string id) => (id == "player" ? Model : RivalById(id)).N("bench");
        private double Funds(string id) => id == "player" ? cash : RivalBudget(RivalById(id)!);
        private void Credit(string id, double n)
        {
            if (id == "player") cash += n;
            else RivalById(id)!["budget"] = Js.Clamp(Funds(id) + n, 0, CeoRule("budgetCap"));
        }
        private void InitDiplomacy()
        {
            if (Snapshot["diplomacy"] != null) return;
            var edges = new JsonObject();
            var rivals = Rows("rivals").Select(r => r.Str("id")).ToArray();
            for (int i = 0; i < rivals.Length; i++) foreach (string b in rivals.Skip(i + 1))
                    edges[Pair(rivals[i], b)] = Obj(("rel", 0), ("trust", 0));
            Snapshot["diplomacy"] = Obj(("edges", edges), ("pacts", new JsonArray()), ("invites", new JsonObject()), ("bids", new JsonArray()),
                ("people", new JsonObject()), ("guards", new JsonObject()), ("losses", new JsonArray()), ("betrayed", new JsonObject()),
                ("memory", new JsonArray()), ("counts", new JsonObject()), ("playerMonth", 0));
        }
        private JsonNode Edge(string a, string b) => a == "player" ? RivalById(b)! : b == "player" ? RivalById(a)! : Dip["edges"]![Pair(a, b)]!;
        private double EdgeTrust(JsonNode e) => e["trust"] != null ? e.N("trust") : RivalTrust(e);
        private static string[] Members(JsonNode p) => p["members"]!.AsArray().Select(m => m!.ToString()).ToArray();
        private JsonNode? PactOf(string id) => DipList("pacts").FirstOrDefault(p => p!.N("until") > t && Members(p!).Contains(id));
        private bool Hostile(string a, string b) => Edge(a, b).N("rel") <= CeoRule("hostileRel") || Dip["betrayed"].N(Pair(a, b), -1) == t;
        private bool Allied(string a, string b) => !Hostile(a, b) && PactOf(a) is JsonNode p && Members(p).Contains(b) && EdgeTrust(Edge(a, b)) >= CeoRule("allyTrust");
        private bool Consents(string a, string b)
        {
            var e = Edge(a, b);
            double scrutiny = Floor((b == "player" ? reg : RivalById(b).N("reg")) / CeoRule("influenceDiv"));
            return !Hostile(a, b) && (!e.On("signed") || EdgeTrust(e) >= CeoRule("allyTrust")) &&
                EdgeTrust(e) + e.N("rel") + tables.RivalCeo["PROFILES"]![a].N("open") - scrutiny >= CeoRule("consentLine");
        }
        private string Owner(string person) => Dip["people"].Str(person, person.Split('.')[0]);
        public string DiplomacyText(string key) => tables.RivalCeo["LABELS"]!["dip." + key].Str("text");
        private string PersonName(string person, string? savedName = null)
        {
            var parts = person.Split('.');
            string name = parts[0] == "player" ? savedName ?? (Dip["personnel"]?[person] ?? Chief(parts[1])).Str("name", Company.Name) : DiplomacyText(person);
            return name + " · " + DiplomacyText(parts[1]);
        }
        private string Describe(string id, string? savedName = null)
        {
            var parts = id.Split('/'); string kind = parts[1], target = parts.ElementAtOrDefault(2) ?? "", arg = parts.ElementAtOrDefault(3) ?? "";
            string label = DiplomacyText(kind);
            if (target == "") return label;
            if (kind is "counter" or "raise" or "train" or "equity") return label.Replace("{人选}", PersonName(target, savedName)).Replace("{金额}", arg).Replace("{股权}", Fixed(CeoRule("equityCost"), 0));
            label = label.Replace("{目标}", CompanyLabel(target));
            if (kind is "ally" or "invite") return label.Replace("{条款}", TermsName(arg)).Replace("{期限}", parts[4]);
            if (kind == "block") return label.Replace("{手段}", DiplomacyText(arg));
            if (kind == "poach") return label.Replace("{人选}", PersonName(arg, savedName));
            return label;
        }
        private void Remember(string kind, string actor, string target, string action)
        {
            var counts = Dip["counts"]!;
            counts[kind] = counts.N(kind) + 1;
            var memory = DipList("memory");
            var entry = Obj(("t", t), ("kind", kind), ("actor", actor), ("target", target), ("action", action));
            string? person = action.Split('/').FirstOrDefault(p => p.StartsWith("player.", StringComparison.Ordinal));
            if (person != null && (Dip["personnel"]?[person] ?? Chief(person.Split('.')[1])) is JsonNode employee)
                entry["name"] = employee["name"]!.DeepClone();
            memory.Insert(0, entry);
            if (memory.Count > CeoRule("newsDepth")) memory.RemoveAt(memory.Count - 1);
            News(DiplomaticNews(entry));
            List("log")[0]!["diplomatic"] = entry.DeepClone();
        }

        internal string DiplomaticNews(JsonNode entry) => DiplomacyText("record").Replace("{公司}", CompanyLabel(entry.Str("actor")))
            .Replace("{行动}", Describe(entry.Str("action"), (string?)entry["name"])).Replace("{对象}", CompanyLabel(entry.Str("target")));

        private IEnumerable<(string id, double cost)> DiplomaticChoices(string a, bool tree, int? durationFilter = null)
        {
            if (Snapshot["diplomacy"] == null || Snapshot.On("over") || t < CeoRule("dipStart")) yield break;
            var rival = RivalById(a);
            if (a == "player" ? Dip.N("playerMonth") == t : rival == null || rival["moves"]?[MonthKey((int)t)] != null) yield break;
            var companies = Companies(); var pact = PactOf(a); double funds = Funds(a);
            foreach (var bid in DipList("bids"))
            {
                if (bid.Str("next") != a || bid.N("at") >= t || bid.N("round") >= CeoRule("bidRounds")) continue;
                double amount = bid.N("price") + CeoRule("bidStep");
                if (funds >= amount) yield return ("dip/" + (a == bid.Str("from") ? "raise/" : "counter/") + bid.Str("person") + "/" + Fixed(amount, 0), amount);
            }
            foreach (string b in companies)
            {
                if (b == a) continue;
                var other = PactOf(b);
                var invitations = Dip["invites"]!;
                if (a == "player" && pact == null && other == null && invitations[b].N("until") > t && Consents(b, a) && funds >= 0)
                    yield return ("dip/accept/" + b, 0);
                bool Approved(JsonNode p, string member) => p["approved"] is JsonArray yes && yes.Any(x => x!.ToString() == member);
                if (pact != null && a == "player" && other == null && pact.Str("target") != b && Members(pact).Length < CeoRule("pactMax") &&
                    !Approved(pact, b) && Members(pact).All(m => Consents(m, b)) && funds >= 0) yield return ("dip/approve/" + b, 0);
                if (pact == null && (b != "player" || invitations[a].N("until") <= t) && other == null && Consents(b, a) && Consents(a, b) && funds >= 0)
                {
                    foreach (string term in Treaties(tree || a != "player"))
                    {
                        int lo = tree ? (int)CeoRule("pactTerm") : durationFilter ?? (int)CeoRule("pactShort"), hi = tree || durationFilter != null ? lo : (int)CeoRule("pactLong");
                        if (lo < CeoRule("pactShort") || hi > CeoRule("pactLong")) continue;
                        for (int duration = lo; duration <= hi; duration++) yield return ((b == "player" ? "dip/invite/" : "dip/ally/") + b + "/" + term + "/" + duration, 0);
                    }
                }
                if (pact == null && other != null && Members(other)[0] == b && other.Str("target") != a && Members(other).Length < CeoRule("pactMax")
                    && (!Members(other).Contains("player") || Approved(other, a)) && Members(other).All(m => Consents(m, a) && Consents(a, m)) && funds >= 0) yield return ("dip/join/" + b, 0);
                if (pact != null && !Members(pact).Contains(b) && Clauses(pact.Str("term")).Contains("embargo") && !pact.On("target") &&
                    (!Clauses(pact.Str("term")).Contains("vote") || Votes(pact, a, b).Length > Members(pact).Length / 2) &&
                    Members(pact).All(m => m == a || Allied(m, a)) && funds >= CeoRule("monthlyFee"))
                    foreach (string method in new[] { "gpu", "eco", "press" }) yield return ("dip/block/" + b + "/" + method, CeoRule("monthlyFee"));
                if (other.Str("target") == a && other != null)
                {
                    if (funds >= CeoRule("defectionPrice")) yield return ("dip/bribe/" + b, CeoRule("defectionPrice"));
                    if (b == Members(other)[0])
                    {
                        if (funds >= 0) yield return ("dip/report/" + b, 0);
                        if (Consents(b, a) && funds >= CeoRule("monthlyFee")) yield return ("dip/negotiate/" + b, CeoRule("monthlyFee"));
                    }
                }
                if (b == "player" && NoPoach(a)) continue;
                foreach (string origin in companies) foreach (string role in TalentRoles)
                    {
                        string person = origin + "." + role;
                        if (origin == "player" && b == "player" && Chief(role) == null) continue;
                        if (Owner(person) != b || DipList("bids").Any(x => x.Str("person") == person)) continue;
                        double price = CeoRule("openingBid") + (Dip["guards"].N(person) > t ? CeoRule("guardPremium") : 0);
                        if (funds >= price) yield return ("dip/poach/" + b + "/" + person, price);
                    }
            }
            if (pact != null && funds >= 0)
            {
                yield return ("dip/leave/" + Members(pact)[0], 0);
                if (pact.On("target")) yield return ("dip/trade/" + pact.Str("target"), 0);
            }
            if (a == "player") foreach (string origin in companies) foreach (string role in TalentRoles)
                    {
                        string person = origin + "." + role;
                        if (origin == "player" && Chief(role) == null) continue;
                        if (Owner(person) != a || Dip["guards"].N(person) > t) continue;
                        if (funds >= CeoRule("trainingCost")) yield return ("dip/train/" + person, CeoRule("trainingCost"));
                        if (funds >= 0 && equity >= CeoRule("equityCost")) yield return ("dip/equity/" + person, 0);
                    }
        }
        public JsonArray DiplomaticMenu(string a, int? duration = null) => new JsonArray(DiplomaticChoices(a, false, duration)
            .Select(m => (JsonNode)Obj(("id", m.id), ("cost", m.cost), ("name", Describe(m.id)))).ToArray());

        private string? TreeDiplomacy(JsonNode rival, double roll)
        {
            if (Snapshot["diplomacy"] == null || t < CeoRule("dipStart") || roll * 100 >= CeoRule("dipChance")) return null;
            var profile = CeoProfile(rival);
            string leader = Companies().Aggregate((a, b) => Strength(b) > Strength(a) ? b : a);
            double Weight(string id)
            {
                var parts = id.Split('/');
                return parts[1] switch
                {
                    "invite" or "ally" or "join" => profile.N("open") + profile.N("lobby"),
                    "block" => profile.N("callout") * (parts[2] == leader ? CeoRule("voteBonus") : 1),
                    "poach" => profile.N("poach"),
                    "counter" or "raise" => CeoRule("relationLimit"),
                    "trade" or "bribe" => profile.N("leak"),
                    _ => 1
                };
            }
            var moves = DiplomaticChoices(rival.Str("id"), true).Select(m => (m.id, w: Weight(m.id))).ToArray();
            double ticket = roll * 100 / CeoRule("dipChance") * moves.Sum(m => m.w);
            foreach (var m in moves) if ((ticket -= m.w) < 0) return m.id;
            return null;
        }
        private void LeavePact(JsonNode pact, string actor)
        {
            var members = pact["members"]!.AsArray(); members.RemoveAt(Array.IndexOf(Members(pact), actor));
            if (members.Count < CeoRule("pactMin")) pact["until"] = t;
        }
        private void Betray(string a, string b)
        {
            var pact = PactOf(a);
            if (pact == null || a == b || !Members(pact).Contains(b)) return;
            foreach (string m in Companies().Where(m => m != a))
            {
                var e = Edge(a, m);
                e["trust"] = Js.Clamp(EdgeTrust(e) - CeoRule("betrayalLoss"), -CeoRule("relationLimit"), CeoRule("relationLimit"));
            }
            Dip["betrayed"]![Pair(a, b)] = t;
            Edge(a, b)["rel"] = Js.Clamp(Edge(a, b).N("rel") - CeoRule("betrayalLoss"), -CeoRule("relationLimit"), CeoRule("relationLimit"));
            LeavePact(pact, a); RefreshDiplomacy(); Remember("breach", a, b, "dip/breach");
        }
        public bool ExecuteDiplomacy(string a, string id, int month)
        {
            if (month != t) return false;
            int? duration = null;
            if (id == null) return false;
            if (id.StartsWith("dip/ally/", StringComparison.Ordinal) || id.StartsWith("dip/invite/", StringComparison.Ordinal))
            {
                if (!int.TryParse(id.Split('/').ElementAtOrDefault(4), out int months)) return false; duration = months;
            }
            var move = DiplomaticChoices(a, false, duration).FirstOrDefault(m => m.id == id);
            if (move.id == null) return false;
            var parts = id.Split('/'); string kind = parts[1], b = parts[2], arg = parts.ElementAtOrDefault(3) ?? "", target = b;
            var pact = PactOf(a);
            Credit(a, -move.cost);
            if (a == "player")
            {
                Dip["playerMonth"] = t;
                if (CurrentCeoMonth?["playerActions"] is JsonArray actions) actions.Add(id);
            }
            else
            {
                var r = RivalById(a)!; (r["moves"] ??= new JsonObject())[MonthKey(month)] = id;
                Credit(a, CeoRule("monthlyIncome"));
            }
            void Sign(IEnumerable<string> members, string added)
            {
                foreach (string m in members)
                {
                    var e = Edge(m, added); if (!e.On("signed")) e["trust"] = Js.Clamp(EdgeTrust(e) + CeoRule("signatureTrust"), -CeoRule("relationLimit"), CeoRule("relationLimit"));
                    e["signed"] = true;
                }
            }
            switch (kind)
            {
                case "invite": Dip["invites"]![a] = Obj(("term", arg), ("months", int.Parse(parts[4])), ("until", t + CeoRule("inviteMonths"))); break;
                case "approve": (pact!["approved"] ??= new JsonArray()).AsArray().Add(b); break;
                case "accept":
                    var invitation = Dip["invites"]![b]!; Sign(new[] { b }, a);
                    DipList("pacts").Add(Obj(("members", new JsonArray(b, a)), ("term", invitation["term"]), ("until", t + invitation.N("months"))));
                    Dip["invites"]!.AsObject().Remove(b); break;
                case "ally":
                    Sign(new[] { a }, b); DipList("pacts").Add(Obj(("members", new JsonArray(a, b)), ("term", arg), ("until", t + int.Parse(parts[4])))); break;
                case "join":
                    var joined = PactOf(b)!; Sign(Members(joined), a); joined["members"]!.AsArray().Add(a); break;
                case "block":
                    pact!["target"] = b; pact["method"] = arg;
                    if (Clauses(pact.Str("term")).Contains("vote")) { pact["votes"] = new JsonArray(Votes(pact, a, b).Select(m => (JsonNode)m).ToArray()); pact["voters"] = Members(pact).Length; }
                    break;
                case "bribe":
                    string witness = Members(PactOf(b)!).First(m => m != b); Credit(b, move.cost); Betray(b, witness); break;
                case "report":
                case "negotiate":
                    var bloc = PactOf(b)!.AsObject();
                    if (kind == "report") foreach (string m in Members(bloc)) Pressure(m, CeoRule("regulatorLine"));
                    bloc.Remove("target"); bloc.Remove("method"); bloc.Remove("votes"); bloc.Remove("voters"); break;
                case "trade":
                case "leave":
                    target = Members(pact!).First(m => m != a);
                    if (kind == "trade") Credit(a, CeoRule("defectionPrice"));
                    if (pact.On("target")) Betray(a, target); else LeavePact(pact!, a); break;
                case "poach":
                    if (Allied(a, b)) Betray(a, b);
                    var opening = Obj(("person", arg), ("from", a), ("to", b), ("high", a), ("next", b), ("round", 1), ("price", move.cost), ("at", t));
                    if (b == "player" && arg.StartsWith("player.", StringComparison.Ordinal)) opening["uid"] = Chief(arg.Split('.')[1])!["uid"]!.DeepClone();
                    DipList("bids").Add(opening); break;
                case "counter":
                case "raise":
                    var bid = DipList("bids").First(x => x.Str("person") == b)!;
                    target = bid.Str("high"); bid["high"] = a; bid["next"] = target; bid["round"] = bid.N("round") + 1; bid["at"] = t; bid["price"] = move.cost; break;
                case "train":
                case "equity":
                    target = a; Dip["guards"]![b] = t + CeoRule("guardMonths");
                    if (kind == "equity") equity -= CeoRule("equityCost");
                    foreach (var offer in DipList("bids").Where(x => x.Str("person") == b)) { offer!["high"] = a; offer["round"] = CeoRule("bidRounds"); }
                    break;
            }
            RefreshDiplomacy(); Remember(kind, a, target, id); return true;
        }
        private void Pressure(string id, double n)
        {
            if (id == "player") reg = Js.Clamp(reg + n, 0, CeoRule("relationLimit"));
            else { var r = RivalById(id)!; r["reg"] = Js.Clamp(r.N("reg") + n, 0, CeoRule("relationLimit")); }
        }
        private string[] Participating(JsonNode pact)
        {
            var all = Members(pact);
            return all.Where(a => all.Any(b => a != b && Allied(a, b))).ToArray();
        }
        private double BlockPower(string[] members) => Min(CeoRule("blockCap"), members.Sum(m => CeoRule("memberPower") + Floor(Max(0, Strength(m)) / CeoRule("powerDiv"))));
        private double MarketRate(string id, string method) => 1 + (method == "eco" ? -1 : 1) * (Snapshot["diplomacy"]?["markets"]?[id]).N(method) / 100;
        private void RefreshDiplomacy()
        {
            if (Snapshot["diplomacy"] == null) return;
            var markets = new JsonObject(); Dip["markets"] = markets;
            JsonNode Market(string id) => markets[id] ??= Obj(("gpu", 0), ("eco", 0));
            foreach (var pact in DipList("pacts"))
            {
                if (pact.N("until") <= t) continue;
                var members = Participating(pact!); if (members.Length < CeoRule("pactMin")) continue;
                if (Clauses(pact.Str("term")).Contains("lease")) foreach (string m in members) Market(m)["gpu"] = Market(m).N("gpu") - CeoRule("leaseDiscount");
                string target = pact.Str("target"), method = pact.Str("method");
                if (target == "" || method == "press") continue;
                var row = Market(target); row[method] = Min(CeoRule("blockCap"), row.N(method) + BlockPower(members));
            }
        }
        private void SettleDiplomacy()
        {
            if (Snapshot["diplomacy"] == null) return;
            foreach (string key in new[] { "pacts", "losses" })
            {
                var rows = DipList(key);
                for (int i = rows.Count - 1; i >= 0; i--) if (rows[i].N("until") <= t) rows.RemoveAt(i);
            }
            foreach (var pact in DipList("pacts").Where(p => p.On("target"))) foreach (string member in Members(pact!))
                {
                    if (pact.N("until") <= t || Funds(member) >= CeoRule("monthlyFee")) continue;
                    Betray(member, Members(pact!).First(m => m != member));
                }
            RefreshDiplomacy();
            foreach (var pact in DipList("pacts"))
            {
                var members = Participating(pact!);
                if (members.Length < CeoRule("pactMin")) continue;
                if (Clauses(pact.Str("term")).Contains("pr"))
                {
                    foreach (string member in members)
                    {
                        var host = member == "player" ? Snapshot : RivalById(member)!;
                        host["hype"] = Js.Clamp(host.N("hype") + CeoRule("prGain"), 0, CeoRule("relationLimit"));
                    }
                }
                string target = pact.Str("target"), method = pact.Str("method");
                if (target == "") continue;
                foreach (string m in members) { Credit(m, -CeoRule("monthlyFee")); if (members.Length >= CeoRule("blocWatch")) Pressure(m, CeoRule("watchGain")); }
                if (method == "press")
                {
                    var company = target == "player" ? Snapshot : RivalById(target)!;
                    string gauge = target == "player" ? "rep" : "hype";
                    company[gauge] = Js.Clamp(company.N(gauge) - BlockPower(members), 0, CeoRule("relationLimit"));
                }
            }
            foreach (var bid in DipList("bids").ToArray())
            {
                if (bid.N("at") >= t && bid.N("round") < CeoRule("bidRounds")) continue;
                string from = bid.Str("from"), to = bid.Str("to"), person = bid.Str("person"); bool won = bid.Str("high") == from;
                var employee = bid.On("uid") ? Rows("staff").FirstOrDefault(e => e.Str("uid") == bid.Str("uid")) : null;
                if (won && bid.On("uid") && employee == null)
                {
                    Remember("cancelBid", from, to, "dip/cancelBid"); DipList("bids").Remove(bid); continue;
                }
                if (won)
                {
                    if (employee != null)
                    {
                        List("staff").Remove(employee); (Dip["personnel"] ??= new JsonObject())[person] = employee;
                    }
                    else if (from == "player" && Dip["personnel"]?[person] is JsonNode returning)
                    {
                        Dip["personnel"]!.AsObject().Remove(person); returning["since"] = t; List("staff").Add(returning);
                    }
                    Dip["people"]![person] = from;
                    DipList("losses").Add(Obj(("id", to), ("role", person.Split('.')[1]), ("until", t + CeoRule("lossMonths"))));
                    if (unchecked((uint)(int)rs) % 100 < CeoRule("secretChance"))
                    {
                        if (from == "player") AddDirt("nda"); else Pressure(from, CeoRule("watchGain"));
                        Remember("secret", from, to, "dip/secret");
                    }
                }
                string result = won ? "hired" : "retained"; Remember(result, bid.Str("high"), won ? to : from, "dip/" + result);
                DipList("bids").Remove(bid);
            }
            if (t % CeoRule("recoveryPeriod") == 0) foreach (var e in Dip["edges"]!.AsObject().Select(p => p.Value!).Concat(Rows("rivals")))
                    if (EdgeTrust(e) < (e.On("signed") ? CeoRule("allyTrust") : 0)) e["trust"] = EdgeTrust(e) + CeoRule("acceptRecovery");
        }
        private double TalentBonus(string id, string role)
        {
            if (Snapshot["diplomacy"] == null || !(role is "res" or "biz")) return 0;
            int gains = Dip["people"]!.AsObject().Count(p => p.Value!.ToString() == id && !p.Key.StartsWith(id + ".", StringComparison.Ordinal) && p.Key.EndsWith("." + role, StringComparison.Ordinal));
            int loss = DipList("losses").Count(x => x.Str("id") == id && x.Str("role") == role && x.N("until") > t);
            return CeoRule("talentPower") * (gains - loss);
        }
        public IEnumerable<string> DiplomacyLines()
        {
            var companies = Companies();
            foreach (var pact in DipList("pacts").Where(p => p.N("until") > t))
                yield return DiplomacyText("pact").Replace("{成员}", string.Join(" / ", Members(pact!).Select(CompanyLabel)))
                    .Replace("{条款}", TermsName(pact.Str("term")) + (pact!["votes"] is JsonArray votes ? " · " + DiplomacyText("ballot")
                        .Replace("{同意}", votes.Count.ToString()).Replace("{总数}", Fixed(pact.N("voters"), 0)) : "") + (pact.On("target") ? " · " + Describe("dip/block/" + pact.Str("target") + "/" + pact.Str("method")) : ""))
                    .Replace("{月份}", Fixed(pact.N("until") - 1, 0));
            foreach (var b in DipList("bids")) yield return DiplomacyText("pendingBid").Replace("{人选}", PersonName(b.Str("person"))).Replace("{回合}", Fixed(b.N("round"), 0))
                .Replace("{金额}", Fixed(b.N("price"), 0)).Replace("{公司}", CompanyLabel(b.Str("high")));
            foreach (var entry in Dip["people"]!.AsObject())
                yield return DiplomacyText("staffLine").Replace("{人选}", PersonName(entry.Key)).Replace("{公司}", CompanyLabel(entry.Value!.ToString()));
            for (int i = 0; i < companies.Length; i++) foreach (string b in companies.Skip(i + 1))
                {
                    string a = companies[i]; var e = Edge(a, b);
                    yield return DiplomacyText("relation").Replace("{公司}", CompanyLabel(a)).Replace("{对象}", CompanyLabel(b))
                        .Replace("{状态}", DiplomacyText(Hostile(a, b) ? "hostile" : Allied(a, b) ? "allied" : "neutral"))
                        .Replace("{好感}", Fixed(e.N("rel"), 0)).Replace("{信任}", Fixed(EdgeTrust(e), 0));
                }
        }
    }
}
