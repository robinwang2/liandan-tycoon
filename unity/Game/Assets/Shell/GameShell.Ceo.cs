using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Liandan.Ceo;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        JsonObject aiSettings=new JsonObject();
        JsonObject Connections => (JsonObject)(aiSettings["connections"] ??= new JsonObject());
        JsonObject Bindings => (JsonObject)(aiSettings["bindings"] ??= new JsonObject());
        string aiPath="", aiStatus="", editingKey="";
        string talkDraft="";
        CeoTurn? ceoTurn;
        GameState? ceoOwner;
        int ceoMonth;
        readonly Dictionary<string,string> testResults=new Dictionary<string,string>();
        bool restoredTurn;
        internal bool MockCeos {get;private set;}
        Autoplay? live;
        Autoplay? auditDriver;
        internal string LiveSpeaker {get;private set;}="";
        internal bool CeoReady(string id) => ceoTurn?.CanTalk(id)==true;
        int WaitSeconds => Mathf.Clamp((int?)aiSettings["wait"]??(int)Tables.Parameter("ceo.wait"),(int)Tables.Parameter("ceo.waitMin"),(int)Tables.Parameter("ceo.waitMax"));
        string Ai(string key) => Text("ceo."+key);

        void InitCeos(bool auto,bool mock,Autoplay? liveDriver)
        {
            live=liveDriver;
            MockCeos=auto && mock;
            if (!auto || live!=null)
            {
                string source=Path.Combine(PlayerDataDirectory,"ldt_ai_local.json");
                if (!auto) aiPath=source;
                try { if (File.Exists(source)) aiSettings=JsonNode.Parse(File.ReadAllText(source))!.AsObject(); }
                catch { aiSettings=new JsonObject(); }
            }
            if(live!=null)
            {
                var ids=Tables.Definition("RIVALS").AsArray().Select(r=>(string)r!["id"]!).ToArray();
                var usable=Connections.Where(c=>ProviderFor(c.Key) is RemoteCeoProvider api && api.CanReadLocalKey()).Select(c=>c.Key).ToList();
                if(usable.Count==0) throw new InvalidOperationException("设置中没有可用的 AI 对手接口");
                var bound=ids.Where(id=>usable.Contains((string?)Bindings[id]??"")).ToArray();
                string[] pair;
                if(bound.Length<2)
                {
                    pair=ids.Take(2).ToArray();
                    Bindings.Clear();
                    foreach(string id in pair) Bindings[id]=usable[0];
                }
                else
                {
                    var shared=bound.GroupBy(id=>{
                        var c=Connections[(string)Bindings[id]!]!;
                        return ((string?)c["type"],((string)c["address"]!).TrimEnd('/'),(string?)c["model"]);
                    }).FirstOrDefault(g=>g.Count()>=2);
                    if(shared==null) throw new InvalidOperationException("已绑定的对手中没有两位使用同一接口地址和模型");
                    pair=shared.Take(2).ToArray();
                    foreach(string id in ids.Except(pair)) Bindings.Remove(id);
                }
                LiveSpeaker=pair[0];
                live.RecordBindings(ids,pair,(string)Connections[(string)Bindings[pair[0]]!]!["model"]!);
            }
            if (MockCeos)
                foreach (var id in new[]{"openbi","misan"})
                {
                    Connections[id]=new JsonObject {["model"]="Mock "+id,["type"]="mock",["tail"]="MOCK"};
                    Bindings[id]=id;
                }
        }
        void SaveAiSettings()
        {
            if (aiPath=="") return;
            Directory.CreateDirectory(Path.GetDirectoryName(aiPath)!);
            string temp=aiPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,aiSettings.ToJsonString());
            if(File.Exists(aiPath)) File.Replace(temp,aiPath,null); else File.Move(temp,aiPath);
        }
        ICeoProvider? ProviderFor(string? key,string id="",int month=0)
        {
            if (key==null || Connections[key] is not JsonObject c) return null;
            if (MockCeos) return auditDriver?.MockProvider() ?? new MockCeoProvider();
            try {return new RemoteCeoProvider((string)c["type"]!,(string)c["address"]!,(string)c["model"]!,(string)c["cipher"]!,live?.Stats,id,month);}
            catch {return null;}
        }
        void EnsureCeoTurn()
        {
            int month=(int)Number(State.Snapshot["t"]!);
            if (ceoOwner==State && ceoMonth==month) return;
            ceoTurn?.Dispose(); ceoOwner=State; ceoMonth=month;
            var providers=new Dictionary<string,ICeoProvider>();
            foreach (var rival in State.Snapshot["rivals"]!.AsArray())
            {
                string id=(string)rival!["id"]!;
                if(live!=null && month>live.MonthLimit) break;
                var api=ProviderFor((string?)Bindings[id],id,month); if (api!=null) providers[id]=api;
            }
            ceoTurn=new CeoTurn(State,providers,restoredTurn); restoredTurn=false;
        }
        void CaptureCeo()
        {
            if (ScreenId=="main" && ceoOwner==State && ceoTurn?.Capture()==true) Store.SaveGame(State);
        }
        internal bool HasAutoplayDriver => Environment.GetCommandLineArgs().Contains("-autoplay");
        internal void OpenNextConfirm()
        {
            double ap = Number(State.Snapshot["ap"]!);
            int sugCount = (int)Tables.Parameter("ui.nextSug");
            var options = new List<(string id, string label, string? hint, Action click, bool enabled)>();
            if (Advice.Count > 0)
            {
                foreach (var row in Advice)
                {
                    if (options.Count >= sugCount) break;
                    string? actId = row!["act"]?.ToString();
                    if (string.IsNullOrEmpty(actId) || row["later"]?.GetValue<bool>() == true) continue;
                    if (View.ActionState(actId!)["why"] != null) continue;
                    string label = Text("ui.next.go", ("行动", View.ActName(actId!)));
                    string? hint = row["title"]?.ToString();
                    string chosen = actId!;
                    options.Add(("next:act:" + chosen, label, hint, () => { ScreenId = "main"; Act(chosen); }, true));
                }
            }
            string bodyText = Text("ui.next.text", ("行动点", ap)) + (options.Count > 0 ? Text("ui.next.sug") : "");
            options.Add(("next:ok", Text("ui.next.ok"), null, () => { ScreenId = "main"; AdvanceMonthCore(); }, true));
            options.Add(("back", Text("ui.next.no"), null, CloseLocal, true));
            Local("next-confirm", parent => DrawPdxLocal(parent, "sys", Text("ui.next.icon") + " " + Text("ui.next.title"), bodyText, options, true, "back", CloseLocal), scroll: false, footerBack: false);
        }
        internal void NextCeoMonth()
        {
            if (ScreenId != "main") return;
            if (!HasAutoplayDriver && Number(State.Snapshot["ap"]!) > 0 && Number(State.Snapshot["t"]!) > 1)
            {
                OpenNextConfirm();
                return;
            }
            AdvanceMonthCore();
        }
        internal async void AdvanceMonthCore()
        {
            if (ScreenId!="main") return;
            EnsureCeoTurn();
            var session=ceoTurn!;
            if (State.CurrentCeoMonth!=null) Page("ceo-wait");
            await session.Finish(TimeSpan.FromSeconds(WaitSeconds));
            if (ceoTurn!=session) return;
            live?.Settled(ceoMonth,session.Timeouts);
            if (State.Snapshot["over"]==null) { Cue("toast"); TriggerMonthToast(); }
            bool viewingSlots = ScreenId=="slots" && slotReturn=="ceo-wait";
            Pump();
            if (viewingSlots) OpenSlots();
        }
        void DrawAiSettings(VisualElement panel)
        {
            Label(panel,Ai("settings"),"heading");
            var body=Scroll(panel);
            var wait=new SliderInt(Ai("timeout"),(int)Tables.Parameter("ceo.waitMin"),(int)Tables.Parameter("ceo.waitMax")){value=WaitSeconds,showInputField=true};
            body.Add(wait); wait.RegisterValueChangedCallback(e=>{aiSettings["wait"]=e.newValue;SaveAiSettings();});
            foreach(var pair in Connections.ToArray())
            {
                var key=pair.Key; var c=pair.Value!; var card=Box(body,"card");
                Label(card,c["type"]+" · "+c["model"]+" · ••••"+c["tail"]);
                Label(card,c["address"]?.ToString()??"");
                Button(card,"ai-test:"+key,Ai("test"),()=>TestCeo(key));
                if(testResults.TryGetValue(key,out var status)) Label(card,status);
                Button(card,"ai-edit:"+key,Ai("edit"),()=>{editingKey=key;Draw();},!MockCeos);
                Button(card,"ai-remove:"+key,Ai("remove"),()=>{
                    Connections.Remove(key); testResults.Remove(key); if(editingKey==key) editingKey="";
                    foreach(var binding in Bindings.Where(b=>b.Value?.ToString()==key).ToArray())
                    { Bindings.Remove(binding.Key); ceoTurn?.Bind(binding.Key,null); }
                    SaveAiSettings(); Draw();
                });
            }
            var editing=Connections[editingKey];
            var type=new DropdownField(Ai("provider"),new List<string>{Ai("openai"),Ai("anthropic")},editing?["type"]?.ToString()=="anthropic"?1:0);
            var address=new TextField(Ai("endpoint")){value=editing?["address"]?.ToString()??"https://api.openai.com/v1"};
            type.RegisterValueChangedCallback(e=>address.value=type.index==1?"https://api.anthropic.com/v1":"https://api.openai.com/v1");
            var model=new TextField(Ai("model")){value=editing?["model"]?.ToString()??""}; var secret=new TextField(Ai("key")){isPasswordField=true,maskChar='•'};
            body.Add(type); body.Add(address); body.Add(model); body.Add(secret);
            if(editing!=null) Label(body,Ai("keepKey"));
            Button(body,"ai-add",editing==null?Ai("add"):Text("ui.set.done"),()=>{
                try
                {
                    string value=secret.value.Trim(); secret.value="";
                    bool keep=value.Length==0 && editing!=null;
                    if (!keep && value.Length==0) throw new ArgumentException();
                    string protocol=type.index==1?"anthropic":"openai", endpoint=address.value.Trim(), name=model.value.Trim();
                    string cipher=keep?(string)editing!["cipher"]!:LocalKey.Protect(value);
                    _=new RemoteCeoProvider(protocol,endpoint,name,cipher);
                    string key=editing==null?Guid.NewGuid().ToString("N"):editingKey;
                    Connections[key]=new JsonObject {["type"]=protocol,["address"]=endpoint,["model"]=name,
                        ["cipher"]=cipher,["tail"]=keep?(string)editing!["tail"]!:value.Length>4?value.Substring(value.Length-4):""};
                    SaveAiSettings(); editingKey=""; aiStatus="";
                    foreach(var binding in Bindings.Where(b=>b.Value?.ToString()==key)) ceoTurn?.Bind(binding.Key,ProviderFor(key));
                }
                catch(System.ComponentModel.Win32Exception) {aiStatus=Ai("failed")+" · DPAPI";}
                catch {aiStatus=Ai("badConfig");}
                Draw();
            },!MockCeos);
            foreach(var rival in DisplayTables.Definition("RIVALS").AsArray())
            {
                string id=(string)rival!["id"]!;
                var keys=new List<string>{""}; keys.AddRange(Connections.Select(p=>p.Key));
                var labels=keys.Select(k=>k==""?Ai("tree"):Connections[k]!["model"]+" · ••••"+Connections[k]!["tail"]+" · "+k.Substring(0,Math.Min(6,k.Length))).ToList();
                var field=new DropdownField((string)rival["name"]!,labels,Math.Max(0,keys.IndexOf((string?)Bindings[id]??"")));
                body.Add(field); field.RegisterValueChangedCallback(e=>{
                    string k=keys[labels.IndexOf(e.newValue)];
                    if(k=="") Bindings.Remove(id); else Bindings[id]=k;
                    ceoTurn?.Bind(id,ProviderFor(k)); SaveAiSettings();
                });
            }
            if(aiStatus != "") Label(panel,aiStatus,"slot-status");
            var aiFoot=Box(panel,"modal-footer");
            Button(aiFoot,"back",Text("ui.back"),()=>Page("settings")).AddToClassList("modal-back-btn");
        }

        async void TestCeo(string key)
        {
            var watch=Stopwatch.StartNew();
            using var timer=new CancellationTokenSource();
            var probe=ProbeCeo(key,timer.Token);
            var deadline=Task.Delay(TimeSpan.FromSeconds(Math.Max(WaitSeconds,60)),timer.Token); // 测试连接给足时间，大模型首包可能较慢
            string result=await Task.WhenAny(probe,deadline)==probe ? await probe : Ai("expired");
            timer.Cancel();
            testResults[key]=result+" · "+watch.ElapsedMilliseconds+" ms";
            if(this && ScreenId=="ai-settings") Draw();
        }
        async Task<string> ProbeCeo(string key,CancellationToken token)
        {
            try
            {
                var api=ProviderFor(key)??throw new InvalidOperationException();
                var raw=await api.Send("test",new JsonObject(),token);
                return CeoProtocol.Parse(raw)?["ok"]?.GetValue<bool>()==true?Ai("success"):Ai("failed")+" · JSON";
            }
            catch(OperationCanceledException) {return Ai("expired");}
            catch(System.ComponentModel.Win32Exception) {return Ai("failed")+" · DPAPI";}
            catch(System.Text.Json.JsonException) {return Ai("failed")+" · JSON";}
            catch(RemoteCeoProvider.ProviderFailure error) {return Ai("failed")+" · "+error.Message;}
            catch {return Ai("failed")+" · "+Ai("net");}
        }
        internal void CeoDetail(VisualElement card,JsonObject ceo)
        {
            string id=ceo["id"]!.ToString();
            var button=Button(card,"ceo:"+id,"",()=>Local("ceo:"+id,parent=>DrawCeoDetail(parent,id)));
            button.AddToClassList("ceo-detail");
            button.tooltip=Ai("opinion");
            var head=Box(button,"ceo-head");
            Avatar(head,Look.Of(id,"biz"),36);
            Label(head,ceo["style"]+" · "+ceo["opinion"],"ceo-opinion");
            Label(button,ceo["recent"]!.ToString(),"ceo-recent");
        }
        void DrawCeoDetail(VisualElement parent,string id)
        {
            var c=View.CeoContext(id,"player","");
            Avatar(parent,Look.Of(id,"biz"),68);
            Label(parent,c["company"]+" · "+Ai("opinion"),"heading");
            var opinion=View.Leaderboard(true).First(row=>row?["ceo"]?["id"]?.ToString()==id)!["ceo"]!["opinion"];
            Label(parent,opinion!.ToString());
            foreach(var entry in c["memories"]!.AsArray()) Label(parent,entry!["month"]+" · "+entry["text"]);
            foreach(var promise in c["pending"]!.AsArray()) Label(parent,Ai("pending")+" · "+DescribeTerms(promise!["offer"]!));
            if (ceoTurn?.CanTalk(id)==true || State.CurrentCeoMonth?["ceos"]?[id]?["talks"]?.AsArray().Count>0)
                Button(parent,"talk:"+id,Ai("talk"),()=>{
                    talkDraft="";
                    Local("talk:"+id,target=>DrawTalk(target,id),scroll:false);
                });
        }
        string TermTitle(JsonNode terms) => (string?)terms["kind"]=="intent"
            ? Ai((int)terms["value"]! == 0 ? "intent":"invest") : Ai(terms["kind"]!.ToString());
        string DescribeTerms(JsonNode terms)
        {
            string kind=terms["kind"]!.ToString();
            if(kind=="intent") return TermTitle(terms);
            return TermTitle(terms)+" · "+Text("ceo."+kind+"Terms",("月",terms["months"]!),("值",terms["value"]!),("量",terms["quantity"]!));
        }
        void DrawTalk(VisualElement panel,string id)
        {
            var record=State.CurrentCeoMonth!["ceos"]![id]!;
            var talks=record["talks"]!.AsArray(); int max=State.CeoLimit("rounds");
            Avatar(panel,Look.Of(id,"biz"),48);
            Label(panel,Ai("talk")+" · "+View.CeoContext(id,"player","")["company"],"heading");
            Label(panel,Text("ceo.rounds",("次数",talks.Count),("上限",max)));
            var history=Scroll(panel);
            foreach(var (talk,index) in talks.Select((row,i)=>(row!,i)))
            {
                var parent=Box(history,"card");
                Label(parent,talk["player"]!.ToString());
                if (!(bool)talk["hidden"]!)
                {
                    Label(parent,talk["reply"]?.ToString() is string reply && reply!=""?reply:Ai("net"));
                    Button(parent,"hide:"+index,Ai("hide"),()=>{talk["hidden"]=true; Store.SaveGame(State); Draw();});
                }
                if(talk["offer"]!=null)
                {
                    Label(parent,DescribeTerms(talk["offer"]!));
                    bool declined=(string?)talk["status"]=="rejected";
                    bool open=(bool?)talk["accepted"]!=true && !declined && ceoTurn!.CanTalk(id);
                    Button(parent,"accept:"+index,Ai(declined?"rejected":(bool)talk["accepted"]!?"accepted":"accept"),()=>{ceoTurn!.Accept(id,index);Store.SaveGame(State);Draw();},open);
                    if(open) Button(parent,"decline:"+index,UiCopy("decline"),()=>{
                        talk["status"]="rejected"; Store.SaveGame(State); Draw();
                    });
                }
            }
            var composer=Box(panel,"composer");
            var input=new TextField(Ai("input")) {name="ceo-input",maxLength=State.CeoLimit("message"),value=talkDraft}; composer.Add(input);
            input.RegisterValueChangedCallback(e=>talkDraft=e.newValue);
            bool ready=ceoTurn!.CanTalk(id);
            Button(composer,"send:"+id,ready?Ai("send"):Ai("thinking"),async ()=>{
                if(string.IsNullOrWhiteSpace(input.value)) return;
                var session=ceoTurn; var task=session.Talk(id,input.value,TimeSpan.FromSeconds(WaitSeconds)); talkDraft=""; Store.SaveGame(State); Draw();
                if (await task && ceoTurn==session) Store.SaveGame(State);
                if(this && ScreenId=="local" && LocalId=="talk:"+id) Draw();
            },ready && talks.Count<max);
        }
        internal void CeoReports(VisualElement list)
        {
            if (State.Snapshot["ceoMonths"] is not JsonObject months || !months.Any(p=>p.Value?["receipt"]!=null)) return;
            Button(list,"ceo-report",Ai("report"),()=>Local("ceo-report",parent=>{
                foreach(var month in months.Reverse().Where(p=>p.Value?["receipt"]!=null))
                {
                    var r=month.Value!; Label(parent,Ai("report")+" · "+month.Key,"heading");
                    Label(parent,r["summary"]?.ToString()??"");
                    foreach(var p in r["ceos"]!.AsObject())
                    {
                        var name=View.Snapshot["rivals"]!.AsArray().First(c=>c!["id"]?.ToString()==p.Key)!["name"];
                        Label(parent,name+" · "+Ai(p.Value!["decision"]!.ToString())+" · "+DisplayTables.CeoActionName(p.Value["action"]?.ToString()??""));
                    }
                    foreach(var line in r["report"]!.AsArray())
                    {
                        string reference=(string)line!["ref"]!;
                        string[] parts=reference.Split('/');
                        string sourceMonth=parts.Length==3 && parts[0].StartsWith("month-")?parts[0].Substring(6):"";
                        var talk=sourceMonth!="" ? months[sourceMonth]?["ceos"]?[parts[1]]?["talks"]?.AsArray().FirstOrDefault(t=>(string?)t!["id"]==reference) : null;
                        var card=Box(parent,"card");
                        if(talk!=null)
                        {
                            var company=View.Snapshot["rivals"]!.AsArray().FirstOrDefault(c=>c!["id"]?.ToString()==parts[1])?["name"];
                            var offer=talk["offer"];
                            string topic=offer==null?Ai("talk"):TermTitle(offer);
                            Label(card,UiCopy("agreement",company?.ToString()??Ai("talk"),topic,sourceMonth),"section");
                            Label(card,talk["player"]!.ToString());
                        }
                        Label(card,Ai((string)line["status"]!));
                        if(line["terms"]!=null) Label(card,DescribeTerms(line["terms"]!));
                        string reason=(string?)line["reason"]??"";
                        if(reason!="") Label(card,reason=="无违约证据"?UiCopy("noBreach"):reason);
                        if(line["evidence"] is JsonValue citation && r["evidence"]?[citation.ToString()] is JsonObject fact)
                        {
                            string key=fact["action"]?.ToString() switch {"leasePayment"=>"rent","headhunt"=>"playerHire","poach"=>"rivalHire",_=>""};
                            if(key!="") Label(card,UiCopy(key));
                        }
                    }
                }
            }));
        }
    }
}
