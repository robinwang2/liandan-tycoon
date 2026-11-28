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
        CeoTurn? ceoTurn;
        GameState? ceoOwner;
        int ceoMonth;
        readonly Dictionary<string,string> testResults=new Dictionary<string,string>();
        bool restoredTurn;
        internal bool MockCeos {get;private set;}
        int WaitSeconds => Mathf.Clamp((int?)aiSettings["wait"]??(int)Tables.Parameter("ceo.wait"),(int)Tables.Parameter("ceo.waitMin"),(int)Tables.Parameter("ceo.waitMax"));
        string Ai(string key) => Text("ceo."+key);

        void InitCeos(bool auto,bool mock)
        {
            MockCeos=auto && mock;
            if (!auto)
            {
                aiPath=Path.Combine(Application.persistentDataPath,"ldt_ai_local.json");
                try { if (File.Exists(aiPath)) aiSettings=JsonNode.Parse(File.ReadAllText(aiPath))!.AsObject(); }
                catch { aiSettings=new JsonObject(); }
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
        ICeoProvider? ProviderFor(string? key)
        {
            if (key==null || Connections[key] is not JsonObject c) return null;
            if (MockCeos) return new MockCeoProvider();
            try {return new RemoteCeoProvider((string)c["type"]!,(string)c["address"]!,(string)c["model"]!,(string)c["cipher"]!);}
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
                var api=ProviderFor((string?)Bindings[id]); if (api!=null) providers[id]=api;
            }
            ceoTurn=new CeoTurn(State,providers,restoredTurn); restoredTurn=false;
        }
        void CaptureCeo()
        {
            if (ScreenId=="main" && ceoOwner==State && ceoTurn?.Capture()==true) Store.SaveGame(State);
        }
        internal async void NextCeoMonth()
        {
            if (ScreenId!="main") return;
            EnsureCeoTurn();
            var session=ceoTurn!;
            if (State.CurrentCeoMonth!=null) Page("ceo-wait");
            await session.Finish(TimeSpan.FromSeconds(WaitSeconds));
            if (ceoTurn!=session) return;
            if (State.Snapshot["over"]==null) Cue("toast");
            Pump();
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
            Label(panel,aiStatus); Button(panel,"back",Text("ui.back"),()=>Page("settings"));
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
        internal void CeoDetail(VisualElement card,string id)
        {
            Button(card,"ceo:"+id,Ai("opinion"),()=>Local("ceo:"+id,parent=>DrawCeoDetail(parent,id)));
        }
        void DrawCeoDetail(VisualElement parent,string id)
        {
            var c=View.CeoContext(id,"player","");
            Label(parent,c["company"]+" · "+Ai("opinion"),"heading");
            var opinion=View.Leaderboard(true).First(row=>row?["ceo"]?["id"]?.ToString()==id)!["ceo"]!["opinion"];
            Label(parent,opinion!.ToString());
            foreach(var entry in c["memories"]!.AsArray()) Label(parent,entry!["month"]+" · "+entry["text"]);
            foreach(var promise in c["pending"]!.AsArray()) Label(parent,Ai("pending")+" · "+DescribeTerms(promise!["offer"]!));
            if (ceoTurn?.CanTalk(id)==true || State.CurrentCeoMonth?["ceos"]?[id]?["talks"]?.AsArray().Count>0)
                Button(parent,"talk:"+id,Ai("talk"),()=>Local("talk:"+id,target=>DrawTalk(target,id)));
        }
        string DescribeTerms(JsonNode terms)
        {
            string kind=terms["kind"]!.ToString();
            if(kind=="intent") return Ai((int)terms["value"]! == 0 ? "intent":"invest");
            return Ai(kind)+" · "+Text("ceo."+kind+"Terms",("月",terms["months"]!),("值",terms["value"]!),("量",terms["quantity"]!));
        }
        void DrawTalk(VisualElement parent,string id)
        {
            var record=State.CurrentCeoMonth!["ceos"]![id]!;
            var talks=record["talks"]!.AsArray(); int max=State.CeoLimit("rounds");
            Label(parent,Ai("talk")+" · "+View.CeoContext(id,"player","")["company"],"heading");
            Label(parent,Text("ceo.rounds",("次数",talks.Count),("上限",max)));
            foreach(var (talk,index) in talks.Select((row,i)=>(row!,i)))
            {
                Label(parent,talk["player"]!.ToString());
                if (!(bool)talk["hidden"]!)
                {
                    Label(parent,talk["reply"]?.ToString() is string reply && reply!=""?reply:Ai("net"));
                    Button(parent,"hide:"+index,Ai("hide"),()=>{talk["hidden"]=true; Store.SaveGame(State); Draw();});
                }
                if(talk["offer"]!=null)
                {
                    Label(parent,DescribeTerms(talk["offer"]!));
                    Button(parent,"accept:"+index,Ai((bool)talk["accepted"]!?"accepted":"accept"),()=>{ceoTurn!.Accept(id,index);Store.SaveGame(State);Draw();},
                        (bool?)talk["accepted"]!=true && ceoTurn!.CanTalk(id));
                }
            }
            var input=new TextField(Ai("input")) {name="ceo-input",maxLength=State.CeoLimit("message")}; parent.Add(input);
            bool ready=ceoTurn!.CanTalk(id);
            Button(parent,"send:"+id,ready?Ai("send"):Ai("thinking"),async ()=>{
                var session=ceoTurn; var task=session.Talk(id,input.value,TimeSpan.FromSeconds(WaitSeconds)); Store.SaveGame(State); Draw();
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
                        Label(parent,line!["ref"]+" "+Ai((string)line["status"]!)+" "+(line["terms"]!=null ? DescribeTerms(line["terms"]!)+" " : "")+line["reason"]);
                }
            }));
        }
    }
}
