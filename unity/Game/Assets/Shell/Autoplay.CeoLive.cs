using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Liandan.Ceo;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        internal bool Live {get;}
        internal int MonthLimit => limit;
        internal readonly CeoRequestStats Stats=new CeoRequestStats();
        CeoLiveReplay replay=null!;
        string[] connected=Array.Empty<string>();
        readonly List<string> issues=new List<string>();
        int timeouts,fallbacks;
        static string Prefix(int month) => $"month-{month:D2}";
        static readonly JsonSerializerOptions logFormat=new JsonSerializerOptions(JsonSerializerOptions.Default) {
            WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
        void LogJson(string name,JsonNode value) =>
            File.WriteAllText(Path.Combine(shots,name+".json"),value.ToJsonString(logFormat));
        internal void RecordBindings(string[] rivals,string[] pair,string model)
        {
            connected=pair;
            var sources=new JsonObject();
            foreach(string id in rivals) sources[id]=pair.Contains(id)?"external":"tree";
            LogJson("bindings",new JsonObject {["model"]=model,["speaker"]=pair[0],["rivals"]=sources});
            replay=new CeoLiveReplay(shots,game.Tables);
        }
        void WriteStats()
        {
            var stats=Stats.Summary();
            stats["timeouts"]=timeouts; stats["decisionFallbacks"]=fallbacks;
            stats["issues"]=new JsonArray(issues.Select(s=>(JsonNode)s).ToArray());
            LogJson("requests",stats);
        }
        internal void Settled(int month,int expired)
        {
            var state=game.State;
            replay.After(month,state);
            var record=state.Snapshot["ceoMonths"]![month.ToString()]!.AsObject();
            LogJson(Prefix(month)+"-journal",record);
            timeouts+=expired;
            void Check(bool condition,string message) {if(!condition) issues.Add($"第 {month} 月{message}");}
            foreach(var pair in record["ceos"]!.AsObject())
            {
                string? source=(string?)pair.Value!["decision"];
                if(source=="fallback") fallbacks++;
                Check(source==(connected.Contains(pair.Key)?"external":"treeAction"),pair.Key+" 行动来源为 "+source);
            }
            Check(record["ruling"]?["id"]?.ToString()==(string?)record["receipt"],"缺少有效裁定");
            var talk=record["ceos"]![game.LiveSpeaker]!["talks"]!.AsArray().Single()!;
            string reference=(string)talk["id"]!;
            var lines=record["report"]!.AsArray().Where(row=>(string?)row!["ref"]==reference).ToArray();
            bool accepted=(bool)talk["accepted"]!;
            Check(!string.IsNullOrWhiteSpace((string?)talk["reply"]),"没有收到有效对话");
            if(month==1)
                Check(accepted && state.ValidTerms(talk["offer"]) && lines.Length==1 && (string?)lines[0]!["status"]=="applied" &&
                    JsonNode.DeepEquals(talk["offer"],lines[0]!["terms"]) && state.Snapshot["ceoSettled"]?[reference]?.ToString()==(string?)record["receipt"],"谈成的条款未在本月按原条款入账");
            else
            {
                string status=month==2 && talk["offer"]!=null?"rejected":"empty";
                Check(!accepted && (string?)talk["status"]==status && lines.Length==1 &&
                    (string?)lines[0]!["status"]==status && state.Snapshot["ceoSettled"]?[reference]==null,
                    month==2?"谈崩记录或月报不符":"闲聊产生了条款或月报不符");
            }
            WriteStats();
        }
        bool TickLive()
        {
            switch(game.ScreenId)
            {
                case "title": Click("new"); return false;
                case "wizard": game.Wizard.Tutorial=false; Click("forward"); return false;
                case "event": Click(game.Controls.Keys.FirstOrDefault(k=>k.StartsWith("option:"))??"close"); return false;
                case "result": Click("advance"); return false;
                case "ceo-wait": return false;
                case "main": case "local": break;
                default: throw new InvalidOperationException("真实联调提前进入 "+game.ScreenId);
            }
            int month=(int)GameShell.Number(game.State.Snapshot["t"]!);
            string id=game.LiveSpeaker, negotiation=Prefix(month)+"-negotiation";
            string report=Prefix(month-1)+"-report", detail=Prefix(month-1)+"-ceo";
            if(game.ScreenId=="local")
            {
                if(game.LocalId=="ceo-report") {Shot(report); Click("back"); return false;}
                if(game.LocalId=="ceo:"+id)
                {
                    if(month>1 && !captured.Contains(detail)) {Shot(detail); Click("back");}
                    else Click("talk:"+id);
                    return false;
                }
                if(game.LocalId!="talk:"+id) throw new InvalidOperationException("谈判页面不符");
                var talks=game.State.CurrentCeoMonth!["ceos"]![id]!["talks"]!.AsArray();
                if(!game.CeoReady(id)) return false; // BeginTalk reserves a row before the HTTP response.
                if(talks.Count==0)
                {
                    game.Root.Q<TextField>("ceo-input").value=month==1
                        ?"本月我提议双方联合办一场发布会，各得 2 点公关收益，只办一次。请给出可签署的联合公关条款，我愿意接受。"
                        :month==2?"这次合作要求我方独占全部收益。如果你不同意，我们就终止谈判。我拒绝其他条件，本月不签约。"
                        :"今天只闲聊，不谈合作。你最近怎样放松？";
                    Click("send:"+id); return false;
                }
                if(month==1 && game.Controls.ContainsKey("accept:0")) {Click("accept:0");return false;}
                if(month==2 && game.Controls.ContainsKey("decline:0")) {Click("decline:0");return false;}
                Shot(negotiation); LogJson(Prefix(month)+"-talks",talks); Click("back"); return false;
            }
            if(month>1 && !captured.Contains(report))
                Click(game.Side=="log"?"ceo-report":"side:log");
            else if((month>1 && !captured.Contains(detail)) || (month<=limit && !captured.Contains(negotiation)))
                Click(game.Side=="board"?"ceo:"+id:"side:board");
            else if(month<=limit)
            {
                replay.Before(month,game.State); Click("month");
            }
            else
            {
                var verification=replay.Verify(limit,id);
                LogJson("verification",verification);
                if((bool?)verification["retryUnchanged"]!=true) issues.Add("首月缺少实际履约的裁定，未通过同单号重试验收");
                if(issues.Count>0) throw new InvalidDataException(string.Join("；",issues));
                return true;
            }
            return false;
        }
    }
}
