using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;

namespace Liandan.Ceo
{
    // Capture the exact settlement boundary. Pump() can consume events and open the next turn.
    public sealed class CeoLiveReplay
    {
        readonly string directory;
        readonly Tables tables;
        readonly GameStore store;
        public CeoLiveReplay(string directory,Tables tables)
        {
            this.directory=directory; this.tables=tables;
            store=new GameStore(Path.Combine(directory,"save"),tables);
        }
        string Checkpoint(int month,string side) => Path.Combine(directory,$"month-{month:D2}-{side}.json");
        public void Before(int month,GameState state) => File.WriteAllText(Checkpoint(month,"before"),state.ToSnapshotJson());
        public void After(int month,GameState state)
        {
            File.WriteAllText(Checkpoint(month,"after"),state.ToSnapshotJson());
            store.SaveGame(state);
        }
        public JsonObject Verify(int months,string speaker)
        {
            int starts=RemoteCeoProvider.NetworkRequests;
            var saved=store.LoadGame()??throw new InvalidDataException("无法读取联调存档");
            var verified=new JsonArray();
            string? retried=null;
            bool prApplied=false;
            for(int m=1;m<=months;m++)
            {
                var before=JsonNode.Parse(File.ReadAllText(Checkpoint(m,"before")))!.AsObject();
                var expected=JsonNode.Parse(File.ReadAllText(Checkpoint(m,"after")));
                var journal=saved.Snapshot["ceoMonths"]![m.ToString()]!.AsObject();
                var replay=new GameState(before.DeepClone().AsObject(),tables);
                replay.ReplayCeoMonth(journal);
                if(!JsonNode.DeepEquals(expected,JsonNode.Parse(replay.ToSnapshotJson())))
                    throw new InvalidDataException($"第 {m} 月回放与实际月结快照不符");
                if(m==months && !JsonNode.DeepEquals(JsonNode.Parse(replay.SaveJson()),JsonNode.Parse(saved.SaveJson())))
                    throw new InvalidDataException("最终读档与回放的完整存档字段不符");
                verified.Add(m);
                if(m!=1) continue;
                var talk=journal["ceos"]![speaker]!["talks"]!.AsArray().Single()!;
                string agreement=(string)talk["id"]!;
                if(!journal["report"]!.AsArray().Any(r=>(string?)r!["ref"]==agreement && (string?)r["status"]=="applied"))
                    continue;
                // Retry while the bill is still for the current month; a stale-month no-op proves nothing.
                var probe=new GameState(before,tables);
                var record=probe.CurrentCeoMonth!;
                record["ceos"]=journal["ceos"]!.DeepClone();
                foreach(var rival in probe.Snapshot["rivals"]!.AsArray())
                {
                    string id=(string)rival!["id"]!;
                    if(record["ceos"]![id]!["action"] is JsonValue action &&
                        !probe.ExecuteRivalAction(id,action.GetValue<string>(),m))
                        throw new InvalidDataException("重交裁定前无法还原对手行动 "+id);
                }
                var terms=talk["offer"];
                if ((bool?)talk["accepted"]!=true || !probe.ValidTerms(terms) || (string?)terms!["kind"]!="pr" ||
                    (double?)terms["value"]!=2 || (double?)terms["months"]!=1 || (double?)terms["quantity"]!=1)
                    throw new InvalidDataException("首月未签署各得两点、仅一次的联合公关条款");
                var partner=probe.Snapshot["rivals"]!.AsArray().Single(r=>(string?)r!["id"]==speaker)!;
                double Expected(JsonNode? value) => Math.Min(100,(double)value! + (double)terms["value"]!);
                double hype=Expected(probe.Snapshot["hype"]), rep=Expected(probe.Snapshot["rep"]), partnerHype=Expected(partner["hype"]);
                record["ruling"]=journal["ruling"]?.DeepClone();
                probe.ApplyCeoRuling(record);
                if(record["receipt"]?.ToString()!=probe.RulingId || probe.Snapshot["ceoSettled"]?[agreement]?.ToString()!=probe.RulingId ||
                    !record["report"]!.AsArray().Any(r=>(string?)r!["ref"]==agreement && (string?)r["status"]=="applied"))
                    throw new InvalidDataException("首月裁定未实际履约，无法验证重复入账");
                prApplied=(double)probe.Snapshot["hype"]! == hype && (double)probe.Snapshot["rep"]! == rep && (double)partner["hype"]! == partnerHype;
                if (!prApplied) throw new InvalidDataException("联合公关未按原条款计入双方数值");
                var once=JsonNode.Parse(probe.ToSnapshotJson());
                probe.ApplyCeoRuling(record);
                if(!JsonNode.DeepEquals(once,JsonNode.Parse(probe.ToSnapshotJson())))
                    throw new InvalidDataException("同单号重交后游戏状态发生变化");
                retried=probe.RulingId;
            }
            int requests=RemoteCeoProvider.NetworkRequests-starts;
            if(requests!=0) throw new InvalidDataException("回放期间发出了接口请求");
            return new JsonObject {["verifiedMonths"]=verified,["saveFieldsEqual"]=true,["replayNetworkRequests"]=requests,["prApplied"]=prApplied,["retryReceipt"]=retried,["retryUnchanged"]=retried!=null};
        }
    }
}
