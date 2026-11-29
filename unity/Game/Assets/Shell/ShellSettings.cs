using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    public sealed partial class GameShell
    {
        private JsonObject prefs=null!,audio=null!;
        internal JsonObject BrandData=null!;
        private string prefPath="",theme="";
        internal ThemeFx Transition = null!;
        internal bool SuppressThemeFx;
#nullable enable
        private string? pendingTheme;
        private Coroutine? themeCapture;
#nullable restore
        private readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        private int effectiveTier,frames;
        private float elapsed,slowTime;
        private Label? fpsLabel;
        internal event Action<string>? ThemeChanged;
        internal event Action<string,float>? AudioLevelChanged;
        private static string ArtPath(string file)=>Path.Combine(Application.streamingAssetsPath,"shell-art",file);
        internal void Picture(VisualElement parent,string key,int width,int height,string name="") {
            if(!textures.TryGetValue(key,out var texture)) {
                var path=ArtPath(key+(key.StartsWith("art-")?".jpg":".png"));if(!File.Exists(path))return;
                texture=new Texture2D(2,2);if(!texture.LoadImage(File.ReadAllBytes(path),true)){Destroy(texture);throw new IOException("无法解码："+path);}textures[key]=texture;
            }
            var image=new Image {image=texture,name=name,scaleMode=width==0?ScaleMode.ScaleAndCrop:ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore}; image.style.height=height; if(width>0)image.style.width=width;else image.style.flexGrow=1;parent.Add(image);
            if(parent is Button button){
                var caption=new Label(button.text){enableRichText=false,pickingMode=PickingMode.Ignore};
                button.text=string.Empty;button.AddToClassList("icon-button");image.AddToClassList("button-glyph");
                caption.AddToClassList("button-caption");button.Add(caption);
            }
        }
        private void InitSettings(bool autoplay, string? testDirectory) {
            BrandData=JsonNode.Parse(File.ReadAllText(ArtPath("brand.json")))!.AsObject();
            string path = testDirectory != null ? Path.Combine(testDirectory,"ldt_settings.json") :
                autoplay ? "" : Path.Combine(PlayerDataDirectory,"ldt_settings.json");
            LoadAudioSettings(path);
            Language.English = Pref("language", !autoplay && Application.systemLanguage == SystemLanguage.English ? 1 : 0) == 1;
            InitSound();ApplyGraphics();ApplyVolume();
        }
        private void LoadAudioSettings(string path) {
            audio=JsonNode.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath,"tables/audio.json")))!.AsObject();
            prefPath=path;prefs=new JsonObject();
            if(File.Exists(prefPath)){try{prefs=JsonNode.Parse(File.ReadAllText(prefPath))!.AsObject();}catch(Exception error){Debug.LogWarning("设置读取失败，使用默认值："+error.Message);}}
        }
        private int Pref(string key,int fallback)=>prefs[key] is JsonValue value && value.TryGetValue<int>(out var count)?count:fallback;
        private void SetPref(string key,int value){prefs[key]=value;if(prefPath!=""){Directory.CreateDirectory(Path.GetDirectoryName(prefPath)!);File.WriteAllText(prefPath,prefs.ToJsonString());}}
        private int Volume(string id)=>Pref(id,(int)Math.Round(Number(audio["VOLUMES"]![id]!)*100));
        private void ApplyVolume(){
            bool muted=Pref("mute",0)!=0;
            foreach(var pair in audio["VOLUMES"]!.AsObject()){
                string bus=pair.Key; float value=Volume(bus)/100f;
                SendSound(s=>s.SetVolume(bus,value)); AudioLevelChanged?.Invoke(bus,muted?0:value);
            }
            SendSound(s=>s.SetMuted(muted));
        }
        internal void SetVisualGraphics()
        {
            // Match the web capture's low tier in this test player's in-memory settings.
            prefs["auto"]=0;
            prefs["tier"]=2;
            prefs["scale"]=100;
            ApplyGraphics();
        }
        private void ApplyGraphics(int? adaptive=null){effectiveTier=Mathf.Clamp(adaptive??Pref("tier",3),0,6);QualitySettings.SetQualityLevel(Mathf.RoundToInt(effectiveTier*(QualitySettings.names.Length-1)/6f),true);
            int cap=Pref("cap",-1);QualitySettings.vSyncCount=0;Application.targetFrameRate=cap<0?(effectiveTier==0?30:-1):cap==0?-1:cap;
            // 使用当前 URP 实例的渲染比例，不改变窗口和 UI 的分辨率。
            var pipeline=GraphicsSettings.currentRenderPipeline; if(pipeline!=null)pipeline.GetType().GetProperty("renderScale")?.SetValue(pipeline,Mathf.Clamp(Pref("scale",100),50,150)/100f);
        }
        private void Update(){PumpRecording();if(Root==null)return;UpdatePanelScale();CaptureCeo();Transition.Tick();if(Input.anyKeyDown)UnlockSound();if(Time.unscaledTimeAsDouble>=sceneAt)UpdateSoundScene();HandleKeys();elapsed+=Time.unscaledDeltaTime;frames++;if(elapsed<1)return;float fps=frames/elapsed;
            if(fpsLabel?.panel!=null)fpsLabel.text=Mathf.RoundToInt(fps)+" FPS";
            if(ScreenId=="main" && Pref("auto",1)!=0 && fps<23)slowTime+=elapsed;else slowTime=0;
            if(slowTime>=5 && effectiveTier>0){ApplyGraphics(effectiveTier-1);slowTime=0;}frames=0;elapsed=0;
        }
        internal void DrawFps(VisualElement bar){fpsLabel=Pref("fps",0)!=0?Label(bar,"— FPS"):null;}
        private void Page(string page){ScreenId=page;Draw();}
        internal void OpenMenu()=>Page("menu");
        private void PrepareResume(GameState save)
        {
            ceoTurn?.Dispose(); ceoTurn=null; ceoOwner=null; restoredTurn=true; State=save;
            Tab="rd"; Side="board"; floorOffice=-1; lastTip=null; heardHints=null; crisis=0; quietTheme=true; Summary=null!;
        }
        private void Resume(GameState save) { PrepareResume(save); Pump(); }
        private string settingsReturn = "menu";
        internal void OpenSettings() { settingsReturn = ScreenId; Page("settings"); }
        private void CloseSettings() => Page(settingsReturn);
        internal void SetLanguage(bool english)
        {
            Language.English = english;
            SetPref("language", english ? 1 : 0);
            Draw();
        }
        private void DrawMenu(VisualElement panel){Label(panel,Text("ui.menu.title"),"heading");var slot=State==null?Store.Inspect(0):null;
            Button(panel,"resume",Language.Tr("继续"),()=>{if(State!=null)Page("main");else LoadSlot(slot!);},State!=null || slot?.State!=null);
            Button(panel,"new",Text("ui.title.new"),NewWizard); Button(panel,"meta",Text("ui.meta.shop"),()=>{metaReturn="menu";Page("meta");}); Button(panel,"ach",Text("ui.meta.ach"),()=>Page("ach"));Button(panel,"ends",Text("ui.meta.ends"),()=>Page("ends"));
            Button(panel,"settings",Text("ui.set.h"),OpenSettings);Button(panel,"title",Text("ui.end.title"),Title);Button(panel,"quit",Language.Tr("退出游戏"),()=>Application.Quit());}
        private void DrawCatalogue(VisualElement panel){var ends=ScreenId=="ends";var catalogue=DisplayTables.Definition(ends?"ENDINGS":"ACHIEVEMENTS").AsObject();var known=Meta[ScreenId]!.AsObject();Label(panel,Text("ui.meta."+ScreenId)+"   "+known.Count+" / "+catalogue.Count,"heading");var body=Scroll(panel);
            foreach(var pair in catalogue){bool unlocked=known.ContainsKey(pair.Key);var row=pair.Value!;
                Label(body,ends&&!unlocked?Text("ui.meta.unknown"):(unlocked?row["icon"]?.ToString():"🔒")+"  "+row["name"]+"   "+(ends?Text("ui.meta.endCount",("次数",known[pair.Key]!)):row["desc"]?.ToString()));}
            Button(panel,"back",Text("ui.back"),OpenMenu);}
        private void DrawSettings(VisualElement panel){Picture(panel,"icon-settings",28,28);Label(panel,Text("ui.set.h"),"heading");var body=Scroll(panel);
#if !LIANDAN_TRIAL
            Button(body,"ai-settings",Ai("settings"),()=>Page("ai-settings"));
#endif
            void TogglePref(string key,string title,int fallback,Action? apply=null){var field=new Toggle(title){value=Pref(key,fallback)!=0};body.Add(field);field.RegisterValueChangedCallback(change=>{SetPref(key,change.newValue?1:0);apply?.Invoke();});}
            void SliderPref(string key,string title,int min,int max,int value,Action apply,int step=1){var field=new SliderInt(title,min,max){value=value,showInputField=true};body.Add(field);field.RegisterValueChangedCallback(change=>{int next=Mathf.Clamp(Mathf.RoundToInt(change.newValue/(float)step)*step,min,max);field.SetValueWithoutNotify(next);SetPref(key,next);apply();});}
            Label(body,Language.Tr("语言"),"section");
            var languages=Box(body,"row");
            Button(languages,"lang:zh","中文",()=>SetLanguage(false),true,!Language.English);
            Button(languages,"lang:en","English",()=>SetLanguage(true),true,Language.English);
            Label(body,Text("ui.set.gfx"),"section");string[] levels={"手机","极简","流畅","均衡","高","电影","极致"};var tiers=Box(body,"row");for(int index=0;index<levels.Length;index++){int tier=index;Button(tiers,"tier:"+tier,Language.Tr(levels[tier]),()=>{SetPref("tier",tier);SetPref("auto",0);ApplyGraphics();Draw();},true,tier==effectiveTier);}
            SliderPref("scale",Text("ui.set.scale")+" %",50,150,Pref("scale",100),()=>ApplyGraphics(),10);Label(body,Text("ui.set.fps"));var caps=Box(body,"row");foreach(int cap in new[]{-1,30,60,0})Button(caps,"cap:"+cap,cap==-1?Text("ui.set.fps.auto"):cap==0?Text("ui.set.fps.none"):cap.ToString(),()=>{SetPref("cap",cap);ApplyGraphics();Draw();},true,Pref("cap",-1)==cap);
            var resolution = auditDriver?.AuditSize ?? new Vector2Int(Screen.width,Screen.height);
            TogglePref("auto",Text("ui.set.auto"),1,()=>ApplyGraphics());Label(body,SystemInfo.graphicsDeviceName+" · "+resolution.x+" × "+resolution.y);
            Label(body,Text("ui.set.sound"),"section");foreach(var pair in audio["VOLUMES"]!.AsObject())SliderPref(pair.Key,Text("ui.set.vol."+pair.Key)+" %",0,100,Volume(pair.Key),ApplyVolume);
            TogglePref("mute",Text("ui.set.mute"),0,ApplyVolume);Label(body,Text("ui.set.display"),"section");TogglePref("monthlyFocus",Text("focus.setting"),1);TogglePref("fps",Text("ui.set.showFps"),0);
            TogglePref("themefx",Text("ui.set.themefx"),1,ApplyTheme);Button(panel,"back",Text("ui.set.done"),CloseSettings);}
        private void ApplyTheme(){var next=State==null || ScreenId=="wizard" || ScreenId=="title"?"default":ScreenId=="result" && theme!=""?(pendingTheme??theme):State.InterfaceTheme;
            bool effect=!quietTheme;quietTheme=false;
            bool audible=theme!="" && effect && State!=null && AudioPlayPage(ScreenId) && next!="default";
            bool animate=audible && !SuppressThemeFx && Pref("themefx",1)!=0;
            if(!animate || next==theme){
                if(themeCapture!=null){StopCoroutine(themeCapture);themeCapture=null;pendingTheme=null;}
                if(!animate)Transition.Stop();
                if(next!=theme)CommitTheme(next,audible);
                return;
            }
            pendingTheme=next;
            if(themeCapture==null){Transition.Stop();themeCapture=StartCoroutine(CaptureTheme());}
        }
        private IEnumerator CaptureTheme(){
            // Draw 只清子元素，旧主题类留在文档根上，直到这一帧真正画完。
            yield return new WaitForEndOfFrame();
            var next=pendingTheme!;themeCapture=null;pendingTheme=null;
            var shot=ScreenCapture.CaptureScreenshotAsTexture();
            CommitTheme(next,true);SendSound(s=>s.SetFlavor(next));
            if(shot!=null)Transition.Play(FxKind(next),shot);
        }
        private static string FxKind(string name)=>name=="soviet"?"burn":name=="cold"?"frost":"bloom";
        private void CommitTheme(string next,bool audible){
            if(theme!="")Root.RemoveFromClassList("theme-"+theme);
            theme=next;Root.AddToClassList("theme-"+next);ThemeChanged?.Invoke(next);
            if(audible)Cue(next=="cold"?"freeze":FxKind(next));
        }
        private void OnDestroy(){ClearSlotImages();if(titleScrim!=null)Destroy(titleScrim);ceoTurn?.Dispose();ceoTurn=null;Transition?.Stop();auditDriver?.ReleaseAuditTargets();audit?.Dispose();if(soundSource!=null)soundSource.Stop();if(soundClip!=null)Destroy(soundClip);foreach(var texture in textures.Values)Destroy(texture);}
        private bool NavigateBack(){
            if(Controls.TryGetValue("back",out var back)) back();
            else if(Controls.TryGetValue("close",out var close)) close();
            else if(ScreenId=="main" || ScreenId=="title") OpenMenu();
            else if(ScreenId=="menu") Page(State==null?"title":"main");
            else if(ScreenId=="result" || ScreenId=="endingMovie") Controls["advance"]();
            else if(ScreenId=="end") Title();
            else return false;
            return true;
        }
        private void HandleKeys(){
            if(ScreenId!="main")return;bool up=Input.GetKeyDown(KeyCode.PageUp),down=Input.GetKeyDown(KeyCode.PageDown),all=Input.GetKeyDown(KeyCode.Home);
            if(!(up||down||all) || Tables.Definition("FLOOR_PLANS")[floorOffice.ToString()] is not JsonArray plan)return;
            int next=all?plan.Count:Mathf.Clamp((floor<0?plan.Count:floor)+(up?1:-1),0,plan.Count);MoveFloor(next==plan.Count?-1:next,plan.Count);Draw();}
    }
}
