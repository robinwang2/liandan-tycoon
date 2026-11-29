using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using UnityEngine;
using UnityEngine.UIElements;
using Liandan.Kernel;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        private readonly GameShell game;
        private readonly string shots;
        internal string Shots => shots;
        internal bool SlotShots { get; }
        internal bool LanguageShots { get; }
        internal bool UiAudit { get; }
        private readonly bool auditEnglish;
        private string? chineseScreen;
        internal readonly string SaveDirectory;
        private readonly HashSet<string> captured = new HashSet<string>();
        private readonly int limit;
        private int currentMonth, attempts, selectedStep = -1;
        private static bool failed;
        private bool employeeVisible, hiredVisible, hiring, inspectAction;
        private GameState? realState;
        private int fixture;
#nullable enable
        private IEnumerator? fxFixture;
#nullable restore
        private void ThemeShot(string name){if(!game.Root.ClassListContains("theme-"+name))throw new InvalidOperationException("主题未切换："+name);Shot("theme-"+name);}
        private bool ThemeFixtures(){
            if(fixture>4)return false;
            if(fixture==0){ThemeShot("default");realState=game.State;game.State=new GameState(realState.Snapshot.DeepClone().AsObject(),game.Tables);game.State.Snapshot["tut"]=new JsonObject{["on"]=true,["open"]=new JsonObject(),["queue"]=new JsonArray(),["dirt0"]=game.State.Snapshot["dirt"]!.AsArray().Count};}
            else if(fixture==1){if(!game.Controls.ContainsKey("tip"))throw new InvalidOperationException("教学气泡未出现");Shot("tutorial-tip");game.State.Snapshot.Remove("tut");game.State.Snapshot["ideo"]=new JsonObject{["v"]="cn",["result"]="red"};}
            else if(fixture==2){ThemeShot("soviet");game.State.Snapshot["ideo"]!["v"]="us";}
            else if(fixture==3){ThemeShot("rose");game.State.Snapshot["ideo"]!["result"]="cap";}
            else {ThemeShot("cold");game.State=realState!;game.Tab="rd";game.Side="board";fxFixture=ThemeFxFixtures();}
            fixture++;game.Draw();return true;
        }
        // 每次 MoveNext 都由 Run 在帧末调用；yield 后才截，避免读到 Pin 前的画面。
        private IEnumerator ThemeFxFixtures(){
            var focus = FocusFixtures(); while(focus.MoveNext()) yield return focus.Current;
            var root=game.Root;var fx=game.Transition;var original=root.GetClasses().Single(name=>name.StartsWith("theme-"));
            foreach(var (kind,target) in new[]{("burn","theme-soviet"),("frost","theme-cold"),("bloom","theme-rose")}){
                try {
                    for(int pass=0;pass<2;pass++){
                        var shot=ScreenCapture.CaptureScreenshotAsTexture();root.RemoveFromClassList(original);root.AddToClassList(target);
                        fx.Play(kind,shot);
                        if(pass==0){
                            int sample=0;foreach(float fraction in new[]{.25f,.55f,.85f}){
                                float expected=fx.Total*fraction;fx.Pin(expected);yield return null;
                                if(!Mathf.Approximately(fx.PaintedTime,expected))throw new InvalidOperationException($"过场未画到指定时刻：{kind} {expected}");
                                Shot($"theme-fx-{kind}-{++sample}");
                            }
                        }else while(fx.Playing)yield return null;
                        fx.Stop();root.RemoveFromClassList(target);root.AddToClassList(original);yield return null;
                    }
                }finally{fx.Stop();root.RemoveFromClassList(target);root.AddToClassList(original);}
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void WatchStartup()
        {
            Application.logMessageReceived -= OnLog;
            failed = false;
            if (Environment.GetCommandLineArgs().Contains("-autoplay"))
                Application.logMessageReceived += OnLog;
        }
        internal Autoplay(GameShell game,string[] args)
        {
            this.game=game; SlotShots=args.Contains("-save-shots"); LanguageShots=args.Contains("-i18n-shots");
            UiAudit=args.Contains("-ui-audit") || args.Contains("-visual-scenes");
            auditEnglish=args.Contains("-audit-en");
            Live=args.Contains("-ceo-live");
            string Arg(string key) { int at=Array.IndexOf(args,key); if(at<0 || at+1>=args.Length) throw new ArgumentException("缺少参数："+key); return args[at+1]; }
            if(args.Contains("-visual-scenes"))visualManifest=Arg("-visual-scenes");
            if (UiAudit) AuditSize = new Vector2Int(int.Parse(Arg("-audit-width")), int.Parse(Arg("-audit-height")));
            game.Seed=int.Parse(Arg("-autoplay")); shots=Path.GetFullPath(Arg("-shots")); limit=args.Contains("-months")?int.Parse(Arg("-months")):int.MaxValue;
            if(limit<=0 || args.Contains("-nographics")) throw new ArgumentException("试玩需要图形输出，月数必须为正数");
            if(Live && (limit<3 || !args.Contains("-months") || args.Contains("-ceo-mock") || LanguageShots))
                throw new ArgumentException("真实联调需要至少三个月，且独立于 mock 和双语试玩");
            Directory.CreateDirectory(shots); SaveDirectory=Path.Combine(Application.temporaryCachePath,"autoplay",Guid.NewGuid().ToString("N"));
        }
        private static void OnLog(string message, string trace, LogType type)
        {
            if (failed || (type != LogType.Exception && type != LogType.Error && type != LogType.Assert)) return;
            failed = true;
            Debug.Log($"Liandan autoplay FAILED: {type}: {message}\n{trace}");
            Application.Quit(1);
        }
        private void Shot(string name)
        {
            if(!captured.Add(name)) return;
            var texture=ScreenCapture.CaptureScreenshotAsTexture(); try { File.WriteAllBytes(Path.Combine(shots,name+".png"),texture.EncodeToPNG()); } finally { UnityEngine.Object.Destroy(texture); }
        }
        private void Click(string id) => game.Controls[id]();
        private void CheckHudLayout()
        {
            void CheckRow(VisualElement row)
            {
                var bounds=row.worldBound;
                var prior=new List<Rect>();
                foreach(var item in row.Children()){
                    var rect=item.worldBound;
                    bool Outside(Rect inner,Rect outer)=>inner.xMin<outer.xMin-1 || inner.yMin<outer.yMin-1 || inner.xMax>outer.xMax+1 || inner.yMax>outer.yMax+1;
                    if(rect.width<=0 || rect.height<=0 || Outside(rect,bounds) || prior.Any(other=>Math.Min(other.xMax,rect.xMax)-Math.Max(other.xMin,rect.xMin)>1 && Math.Min(other.yMax,rect.yMax)-Math.Max(other.yMin,rect.yMin)>1))
                        throw new InvalidOperationException($"顶栏或页签越界/重叠：{item.name} {rect}，容器 {bounds}");
                    prior.Add(rect);
                    if(item.Q<Label>(className:"button-caption") is Label caption && caption.resolvedStyle.display!=DisplayStyle.None){
                        var size=caption.MeasureTextSize(caption.text,0,VisualElement.MeasureMode.Undefined,0,VisualElement.MeasureMode.Undefined);
                        if(Outside(caption.worldBound,rect) || caption.contentRect.width+1<size.x)
                            throw new InvalidOperationException($"页签文字被挤压：{caption.text}，需要 {size.x}，实际 {caption.contentRect.width}");
                    }
                }
            }
            CheckRow(game.Root.Q(className:"bar"));
            game.Root.Query(className:"tab-strip").ForEach(CheckRow);
            var icons=game.Root.Q(className:"side-tabs");
            if(icons!=null)
            {
                foreach(var button in icons.Children())
                    if(!icons.worldBound.Contains(button.worldBound.center) ||
                       button.worldBound.xMax>icons.worldBound.xMax+1 ||
                       Mathf.Abs(button.worldBound.yMin-icons[0].worldBound.yMin)>1)
                        throw new InvalidOperationException("Side tab outside single row: "+button.name);
            }
        }
        private string Pick(IEnumerable<string> items) { var choices=items.ToArray(); return choices[(int)(game.RandomValue()*choices.Length)]; }
        private bool TickLanguageShots()
        {
            string screen = game.ScreenId;
            if ((screen is "title" or "main" or "event" or "end") && !captured.Contains(screen+"-en"))
            {
                bool english = game.Language.English;
                string content = screen=="main"
                    ? string.Join("\n",game.Root.Q(className:"bar").Query<Label>().ToList().Select(label=>label.text))
                    : game.Root.Q<Label>(className:"heading").text;
                if (!english) chineseScreen=content;
                else if (content==chineseScreen) throw new InvalidOperationException("切换后界面文字相同：" + screen);
                if (screen=="main") CheckHudLayout();
                Shot(screen+(english?"-en":"-zh"));
                string? before=game.State?.ToSnapshotJson();
                bool menu=screen is "title" or "main";
                if (menu) Click("menu");
                Click("settings"); Click(english?"lang:zh":"lang:en");
                var prefs = JsonNode.Parse(File.ReadAllText(Path.Combine(SaveDirectory,"ldt_settings.json")))!;
                if ((int)prefs["language"]! != (english?0:1)) throw new InvalidDataException("语言偏好未写入");
                Click("back");
                if (menu) Click(screen=="main"?"resume":"title");
                if (game.ScreenId!=screen || game.State?.ToSnapshotJson()!=before)
                    throw new InvalidOperationException("切换后页面或存档发生变化：" + screen);
                return false;
            }
            switch (screen)
            {
                case "title": Click("new"); break;
                case "wizard": game.Wizard.Tutorial=false; Click("forward"); break;
                case "main": Click("month"); break;
                case "event": Click(game.Controls.Keys.FirstOrDefault(id=>id.StartsWith("option:")) ?? "close"); break;
                case "result": Click("advance"); break;
                case "prelude": case "endingMovie": Click("advance"); break;
                case "end": return true;
                default: throw new InvalidOperationException(screen);
            }
            return false;
        }
        private bool TickCeo()
        {
            switch(game.ScreenId)
            {
                case "title": Click("menu"); break;
                case "menu": Click(captured.Contains("ai-settings")?"new":"settings"); break;
                case "settings": Click(captured.Contains("ai-settings")?"back":"ai-settings"); break;
                case "ai-settings": Shot("ai-settings"); Click("back"); break;
                case "wizard": game.Wizard.Tutorial=false; Click("forward"); break;
                case "event": Click(game.Controls.Keys.FirstOrDefault(k=>k.StartsWith("option:"))??"close"); break;
                case "result": Click("advance"); break;
                case "ceo-wait": break;
                case "local":
                    if(game.LocalId=="ceo:openbi"){Click("talk:openbi");break;}
                    if(game.LocalId=="talk:openbi")
                    {
                        if(game.State.CurrentCeoMonth!["ceos"]!["openbi"]!["talks"]!.AsArray().Count==0)
                        {
                            game.Root.Q<TextField>("ceo-input").value="这月一起开发布会？"; Click("send:openbi"); break;
                        }
                        if(game.Controls.ContainsKey("accept:0")) {Click("accept:0");break;}
                        int rounds=game.State.CurrentCeoMonth!["ceos"]!["openbi"]!["talks"]!.AsArray().Count;
                        if(rounds<3)
                        {
                            game.Root.Q<TextField>("ceo-input").value=rounds==1?"你可以拒绝这个条件。":"今天只闲聊。";
                            Click("send:openbi"); break;
                        }
                        Shot("ceo-negotiation"); Click("back"); break;
                    }
                    Shot("ceo-report"); Click("back"); break;
                case "main":
                    int month=(int)GameShell.Number(game.State.Snapshot["t"]!);
                    if(month==1 && !captured.Contains("ceo-negotiation"))
                    { if(game.Side!="board") Click("side:board"); else Click("ceo:openbi"); break; }
                    if(month>1 && !captured.Contains("ceo-report"))
                    { if(game.Side!="log") Click("side:log"); else Click("ceo-report"); break; }
                    if(month>limit) return true;
                    Click("month"); break;
                case "end": case "prelude": throw new InvalidOperationException("CEO autoplay ended before its month limit");
                default: throw new InvalidOperationException(game.ScreenId);
            }
            return false;
        }
        private bool Tick()
        {
            if(fxFixture!=null){if(fxFixture.MoveNext())return false;fxFixture=null;}
            switch(game.ScreenId)
            {
                case "title": Shot("01-title");Click("menu");break;
                case "menu":Shot("menu");Click(captured.Contains("settings")?"new":"settings");break;
                case "settings":Shot("settings");Click("back");break;
                case "wizard":
                    Shot("02-wizard"); int step=game.Wizard.Step;
                    if(step==1 && game.Controls.Keys.Any(key=>key.StartsWith("plus:"))) Click(Pick(game.Controls.Keys.Where(key=>key.StartsWith("plus:"))));
                    else if(selectedStep!=step && (step==0||step==2||step==3||step==4))
                    { selectedStep=step; string prefix=step==0?"region:":step==2?"bg:":step==3?"track:":"mission:"; Click(Pick(game.Controls.Keys.Where(key=>key.StartsWith(prefix)))); }
                    else {if(step==4)game.Wizard.Tutorial=false;Click("forward");} break;
                case "event":
                    if(game.Root.Q<Image>("art-slot")?.image!=null)Shot("illustrated-event");
                    if(game.Dialog!.View["closable"]!=null && game.ActionId!="")Shot("dialog-"+game.ActionId);
                    if(inspectAction){inspectAction=false;Click("close");break;}
                    Shot("04-event"); var options=game.Controls.Keys.Where(key=>key.StartsWith("option:")).ToArray();
                    Click(options.Length>0?Pick(options):"close"); break;
                case "local":
                    Shot("dialog-"+game.LocalId);
                    if(game.LocalId=="recruit") {
                        if(employeeVisible){Shot("employee-hover");employeeVisible=false;}
                        if(!captured.Contains("employee-hover")){var who=game.Controls.Keys.FirstOrDefault(key=>key.StartsWith("who:"));if(who!=null){Click(who);employeeVisible=true;break;}}
                        if(hiring){hiring=false;var candidate=game.State.Snapshot["cands"]!.AsArray().Where(person=>game.Controls.ContainsKey("hire:"+person!["uid"])).OrderByDescending(person=>GameShell.Number(person!["skill"]!)).FirstOrDefault();if(candidate!=null){Click("hire:"+candidate["uid"]);break;}}
                    }
                    Click("back");break;
                case "result": Shot("05-result"); Click("advance"); break;
                case "prelude": Shot("06-ending-prelude"); Click("advance"); break;
                case "endingMovie": Click("advance"); break;
                case "end": Shot("07-ending"); return true;
                case "main":
                    try { CheckHudLayout(); } catch { Shot("layout-failure"); throw; }
                    if(ThemeFixtures())break;
                    var state=game.State; int month=int.Parse(state.Snapshot["t"]!.ToString());
                    if(month>limit) return true;
                    if(month==1) Shot("03-month-1");
                    if(month>1 && !captured.Contains("rival-ceos") && game.Controls.ContainsKey("side:board")){
                        if(game.Side!="board"){Click("side:board");break;}
                        Shot("rival-ceos");
                    }
                    if(hiredVisible){Shot("staff-hover");hiredVisible=false;}
                    if(game.Controls.Keys.Any(key=>key.StartsWith("hint:")))Shot("advice");
                    Shot("side-"+game.Side);Shot("action-"+game.Tab);
                    if(game.Tab=="ideo" && state.Snapshot["ideo"] is JsonObject)Shot("ideology-active");
                    var missing=game.Controls.Keys.FirstOrDefault(key=>key.StartsWith("side:")&&!captured.Contains("side-"+key.Substring(5)) || key.StartsWith("tab:")&&!captured.Contains("action-"+key.Substring(4)));
                    if(missing!=null){Click(missing);break;}
                    if(!captured.Contains("dialog-recruit")){Click("tab:team");Click("recruit");break;}
                    if(!captured.Contains("dialog-policy-work")){Click("tab:ops");Click("policy:work");break;}
                    if(!captured.Contains("dialog-gpu") && (bool)state.Snapshot["ownModel"]!){Click("tab:ops");Click("gpu");break;}
                    if(!captured.Contains("staff-hover") && state.Staff.Any()){
                        if(game.Side!="team"){Click("side:team");break;}
                        Click("who:"+state.Staff.First().Uid);hiredVisible=true;break;
                    }
                    if(!captured.Contains("ideology-active") && state.Snapshot["ideo"] is JsonObject){Click("tab:ideo");break;}
                    // 短局也留下一张较晚的经营截图；到第十二月后固定，不再覆盖。
                    if(month!=currentMonth && (month==2 || month==Math.Min(12,limit))) { captured.Remove("06-midgame"); Shot("06-midgame"); }
                    if(currentMonth!=month) {currentMonth=month; attempts=0;}
                    var allowed=game.Menu.Where(row=>row!["name"]!=null && string.IsNullOrEmpty(row["why"]?.ToString())).Select(row=>row!["id"]!.ToString()).ToArray();
                    var inspect=new[]{"sprint","raise"}.FirstOrDefault(key=>!captured.Contains("dialog-"+key)&&allowed.Contains(key));
                    if(inspect!=null){Click("tab:"+game.Rows[inspect]["tab"]);Click("act:"+inspect);inspectAction=game.ScreenId=="event";if(inspectAction)break;if(game.ScreenId!="main")break;}
                    if(attempts++<9 && allowed.Length>0 && GameShell.Number(state.Snapshot["ap"]!)>0)
                    {
                        // 先保现金流，再尝试发布和上市，其余从界面可用行动抽取。
                        var best=state.Snapshot["cands"]!.AsArray().Where(person=>state.HireReason(person!)==null).OrderByDescending(person=>GameShell.Number(person!["skill"]!)).FirstOrDefault();
                        if(state.ReadBotValue("runway")>7 && best!=null && game.Controls.ContainsKey("tab:team")) { if(game.Tab!="team")Click("tab:team"); hiring=true; Click("recruit"); break; }
                        string act=state.ReadBotValue("runway")<9 && allowed.Contains("raise")?"raise":allowed.Contains("release")?"release":allowed.Contains("ipo")?"ipo":Pick(allowed);
                        var tab=game.Rows[act]["tab"]!.ToString(); if(game.Tab!=tab) Click("tab:"+tab); Click("act:"+act);
                    }
                    else Click("month"); break;
                default: throw new InvalidOperationException("未知试玩页面："+game.ScreenId);
            }
            return false;
        }
        internal IEnumerator Run()
        {
            Application.runInBackground=true;
            var audit=visualManifest!=null?VisualScreens():UiAudit?AuditScreens():null;
            int exit=1;
            for(int tick=0;Live || tick<30000;tick++)
            {
                yield return null; yield return new WaitForEndOfFrame();
                try { if(failed) break; if(audit!=null ? !audit.MoveNext() : SlotShots ? TickSlots() : Live ? TickLive() : game.MockCeos ? TickCeo() : LanguageShots ? TickLanguageShots() : Tick()) { exit=failed?1:0; break; } }
                catch(Exception error) { Debug.LogException(error); break; }
            }
            // 留出一个前瞻窗口，让最后一次界面操作产生的声部开始发声。
            yield return new WaitForSecondsRealtime(.4f);
            try { if (Live) WriteStats(); else if (!LanguageShots && !SlotShots && !game.MockCeos) game.FinishRecording(); } catch(Exception error) { Debug.LogException(error); exit=1; }
            if (failed) exit = 1;
            if(exit==0) Debug.Log("Liandan autoplay OK: "+game.ScreenId); Application.Quit(exit);
        }
    }
}
