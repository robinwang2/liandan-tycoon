using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        string? visualManifest;
        JsonArray ScreenBox(Rect rect)
        {
            var root=game.Root.worldBound;
            float sx=AuditSize.x/root.width,sy=AuditSize.y/root.height;
            return new JsonArray((rect.x-root.x)*sx,(rect.y-root.y)*sy,rect.width*sx,rect.height*sy);
        }

        JsonObject HeadingSample(TextElement label)
        {
            var size=label.MeasureTextSize(label.text,0,VisualElement.MeasureMode.Undefined,0,VisualElement.MeasureMode.Undefined);
            var rect=label.contentRect;
            var align=label.resolvedStyle.unityTextAlign;
            float width=Mathf.Min(rect.width,size.x),height=Mathf.Min(rect.height,size.y);
            if(align is TextAnchor.MiddleCenter or TextAnchor.UpperCenter or TextAnchor.LowerCenter) rect.x+=(rect.width-width)/2;
            if(align is TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight) rect.y+=(rect.height-height)/2;
            rect.size=new Vector2(width,height);
            bool bold=label.resolvedStyle.unityFontStyleAndWeight is FontStyle.Bold or FontStyle.BoldAndItalic;
            return new JsonObject{["box"]=ScreenBox(label.LocalToWorld(rect)),["weight"]=bold?700:400};
        }
        float VisibleScene(int maxUiAlpha)
        {
            var previous=RenderTexture.active;
            var pixels=new Texture2D(uiTarget.width,uiTarget.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=uiTarget;
                pixels.ReadPixels(new Rect(0,0,pixels.width,pixels.height),0,0,false);
                var data=pixels.GetRawTextureData<Color32>();
                int visible=0;
                for(int i=0;i<data.Length;i++) if(data[i].a<=maxUiAlpha) visible++;
                return (float)visible/data.Length;
            }
            finally { RenderTexture.active=previous; UnityEngine.Object.Destroy(pixels); }
        }
        static void MergePatch(JsonObject dst, JsonObject src)
        {
            foreach (var pair in src)
            {
                if (pair.Value is JsonObject childSrc && dst[pair.Key] is JsonObject childDst)
                    MergePatch(childDst, childSrc);
                else
                    dst[pair.Key] = pair.Value?.DeepClone();
            }
        }
        IEnumerator VisualScreens()
        {
            var file=Path.GetFullPath(visualManifest!);
            var manifest=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            var limits=JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!,"thresholds.json")))!;
            var retiredTerm=new Regex(JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!,"rebrand-pattern.json")))!.ToString(),RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            game.SetVisualGraphics();
            game.SetLanguage(auditEnglish);
            var office=auditCamera.GetComponent<Office>();
            office.enabled=false; // The capture clock is fixed at the first office frame.
            foreach(var entry in manifest["scenes"]!.AsArray())
            {
                var scene=entry!;
                string id=scene["id"]!.ToString();
                string screenType=scene["screen"]?.ToString()??"";
                bool isTitle=screenType=="title";
                bool isWizard=screenType=="wizard";
                bool isMeta=screenType=="meta";
                bool isEnding=screenType is "prelude" or "end";
                int wizardStep=scene["step"]!=null?(int)scene["step"]!:1;
                var saveName=scene["save"]?.ToString()??"";
                var action=scene["action"]?.ToString()??"";
                var hook=scene["hook"]?.ToString()??"";
                var ltab=scene["ltab"]?.ToString()??"";
                var rtab=scene["rtab"]?.ToString()??"";
                var who=scene["who"]?.ToString()??"";
                var evId=scene["event"]?.ToString()??"";
                bool hasDraft=scene["draft"]?.GetValue<bool>()==true;
                bool isCards=action=="sprint" || hasDraft;
                bool isLocalPdx=hook is "menu" or "next" or "focus-prompt" || hook.StartsWith("fire:",StringComparison.Ordinal);
                bool isSettingsOrSlots=hook is "settings" or "slots";
                bool isDiplomacy=hook=="diplomacy";
                bool hasDialog=action!="" || evId!="" || hasDraft;
                bool hasModal=hasDialog || isLocalPdx || isSettingsOrSlots || isDiplomacy || isEnding;
                bool hasHud=!isTitle && !isWizard && !isMeta && !isEnding && hook!="slots";
                bool isBoardHud=hasHud && !hasModal && (rtab=="" || rtab=="board");
                bool hasFocusOcc=hasHud && !hasModal && who=="" && hook!="tutor-tip" && id!="office-lift";
                game.Seed=(int)manifest["seed"]!;
                game.ClearVisualTransient();
                if(isTitle)
                {
                    if(saveName!="")
                    {
                        var save=Path.Combine(Path.GetDirectoryName(file)!,saveName);
                        var stored=new GameState(JsonNode.Parse(File.ReadAllText(save))!.AsObject(),game.Tables);
                        game.Store.SaveGame(stored);
                    }
                    game.Title();
                    if(game.ScreenId!="title") throw new InvalidDataException("Unexpected capture state: "+id);
                }
                else if(isMeta)
                {
                    game.Title();
                    game.metaReturn="title";
                    game.ScreenId="meta";
                    game.Draw();
                    if(game.ScreenId!="meta") throw new InvalidDataException("Unexpected capture state: "+id);
                }
                else if(isWizard)
                {
                    game.NewWizard();
                    game.Wizard.ResetForVisual(wizardStep-1);
                    office.ResetFounderPreviewAngle(22f);
                    game.Draw();
                    if(game.ScreenId!="wizard" || game.Wizard.Step!=wizardStep-1)
                        throw new InvalidDataException("Unexpected capture state: "+id);
                }
                else
                {
                    var save=Path.Combine(Path.GetDirectoryName(file)!,saveName);
                    var snap=JsonNode.Parse(File.ReadAllText(save))!.AsObject();
                    if(scene["patch"] is JsonObject patch) MergePatch(snap,patch);
                    game.State=new GameState(snap,game.Tables);
                    game.Tab=ltab!=""?ltab:"rd";
                    game.Side=rtab!=""?rtab:"board";
                    game.Summary=null!; game.Result=null!; game.Dialog=null;
                    if(evId!="") game.State.Snapshot["q"]!.AsArray().Add(new JsonObject{["type"]="event",["id"]=evId,["ctx"]=new JsonObject()});
                    if(hasDraft) game.State.Snapshot["q"]!.AsArray().Add(new JsonObject{["type"]="draft"});
                    game.Pump();
                    if(action!="") game.Act(action);
                    if(scene["choose"] is JsonNode ch) game.Choose((int)ch);
                    if(who!="") game.Controls["who:"+who]();
                    if(hook=="toast-change") game.Act("code");
                    else if(hook=="toast-month") { game.TriggerMonthToast(); game.Draw(); }
                    else if(hook=="menu") game.OpenMenu();
                    else if(hook.StartsWith("fire:",StringComparison.Ordinal)) game.OpenFireDialog(hook.Substring(5));
                    else if(hook=="focus-prompt")
                    {
                        game.State.Snapshot["tut"]=new JsonObject{["on"]=false,["open"]=new JsonObject(),["queue"]=new JsonArray(),["focusPrompt"]=true};
                        game.Draw();
                    }
                    else if(hook=="next") game.OpenNextConfirm();
                    else if(hook=="slots") game.OpenSlots();
                    else if(hook=="settings") game.OpenSettings();
                    else if(hook=="diplomacy") game.OpenDiplomacy(scene["target"]?.ToString());
                    if((action!="" && game.ScreenId!="event" && game.ScreenId!="result") ||
                        game.State.Snapshot["t"]!.ToString()!=scene["month"]!.ToString())
                        throw new InvalidDataException("Unexpected capture state: "+id);
                }
                yield return null;
                yield return null;
                var c=scene["camera"]!;
                float F(JsonNode n)=>(float)GameShell.Number(n);
                Vector3 Point(string key)
                {
                    var v=c[key]!;
                    return new Vector3(F(v[0]!),F(v[1]!),-F(v[2]!));
                }
                if(c["projection"]!.ToString()!="perspective")throw new InvalidDataException("Unsupported projection");
                var target=Point("target");
                office.SetCamera(target+(Point("position")-target)/F(c["zoom"]!),target,F(c["fov"]!),F(c["near"]!),F(c["far"]!),
                    new Vector2(F(c["center"]![0]!),F(c["center"]![1]!)));
                yield return null;
                var errors=office.AuditView(id);
                foreach(var label in game.Root.Query<TextElement>().ToList())
                    if(!string.IsNullOrEmpty(label.text) && retiredTerm.IsMatch(label.text))
                        errors.Add("Retired term in HUD: "+label.text);
                var boxes=new JsonObject();
                if(auditCamera.rect!=new Rect(0,0,1,1)) errors.Add("Office camera does not cover the screen");
                foreach(var (key,cls) in new[]{("top","bar"),("left","left"),("right","right"),("focus","tutorial"),
                    ("ticker","ticker"),("furnace","furnace-widget"),("product","product-widget"),("save","save-corner"),("modal","panel"),
                    ("pop","pop-card"),("lift","lift-panel"),
                    ("titleHeading","title-heading"),("titleButtons","title-buttons"),("titlePrimary","title-primary"),("titleFine","title-fine"),
                    ("wizardPanel","wizard-panel"),("wizardSteps","wizard-steps"),("wizardFoot","wizard-foot")})
                {
                    if(key=="modal" && (isWizard || isTitle || isMeta)){boxes[key]=null;continue;}
                    if(key=="focus" && (hasModal || hook=="tutor-tip")){boxes[key]=null;continue;}
                    var element=game.Root.Q(className:cls);
                    if(element==null){boxes[key]=null;continue;}
                    boxes[key]=ScreenBox(element.worldBound);
                }
                var toastEl=game.Root.Q(className:"change-notice") ?? game.Root.Q(className:"toast-card");
                boxes["toast"]=toastEl==null?null:ScreenBox(toastEl.worldBound);
                var wizardNext=isWizard?game.Root.Q<Button>("forward"):null;
                boxes["wizardNext"]=wizardNext==null?null:ScreenBox(wizardNext.worldBound);
                var fonts=new JsonObject();
                foreach(var (key,cls) in new[]{("action","action-desc"),("rank","rank-model"),("focus","focus-body"),("ticker","ticker"),("choice","choice-note"),("titleFine","title-fine-text"),("wizardStep","wizard-step-label"),("wizardCard","wizard-card-desc")})
                {
                    var label=game.Root.Q<TextElement>(className:cls);
                    fonts[key]=label==null?null:JsonValue.Create(label.resolvedStyle.fontSize*AuditSize.y/game.Root.worldBound.height);
                }
                var dlgLabel=game.Root.Q<TextElement>(className:"sprint-copy") ?? game.Root.Q<TextElement>(className:"pdx-copy");
                fonts["dialog"]=dlgLabel==null?null:JsonValue.Create(dlgLabel.resolvedStyle.fontSize*AuditSize.y/game.Root.worldBound.height);
                var titleSlot=isTitle?game.Root.Q<Button>("slots"):null;
                fonts["titleButton"]=titleSlot==null?null:JsonValue.Create(titleSlot.resolvedStyle.fontSize*AuditSize.y/game.Root.worldBound.height);
                var anchors=new JsonArray();
                var headings=new JsonObject();
                var portraits=new JsonObject();
                if(isTitle)
                {
                    headings["title"]=HeadingSample(game.Root.Q<Label>(className:"title-heading"));
                    headings["start"]=HeadingSample(game.Root.Q<Button>("new"));
                }
                else if(isWizard)
                {
                    headings["heading"]=HeadingSample(game.Root.Q<Label>(className:"wizard-h2"));
                    headings[wizardStep==5?"start":"next"]=HeadingSample(game.Root.Q<Button>("forward"));
                }
                else if(isMeta)
                {
                    headings["heading"]=HeadingSample(game.Root.Q<Label>(className:"wizard-h2"));
                    headings["points"]=HeadingSample(game.Root.Q<Label>(className:"meta-points"));
                }
                else if(isEnding)
                {
                    headings["title"]=HeadingSample(game.Root.Q<Label>(className:"endc-title"));
                }
                else if(isCards)
                {
                    headings["choice"]=HeadingSample(game.Root.Q<Label>(className:"choice-name"));
                }
                else if(hasDialog || isLocalPdx)
                {
                    var ttl=game.Root.Q<Label>(className:"pdx-art-title") ?? game.Root.Q<Label>(className:"pdx-title");
                    headings["title"]=HeadingSample(ttl!);
                }
                else if(isSettingsOrSlots)
                {
                    headings["title"]=HeadingSample(game.Root.Q<Label>(className:"heading"));
                }
                else if(isDiplomacy)
                {
                    headings["title"]=HeadingSample(game.Root.Q<Label>(className:"dip-title"));
                }
                else
                {
                    if(game.Root.Q<Button>("side:diplomacy")==null)errors.Add("Missing diplomacy tab");
                    headings["cash"]=HeadingSample(game.Root.Q<Label>(className:"metric-value"));
                    headings["month"]=HeadingSample(game.Root.Q<Button>("month").Q<Label>(className:"button-caption"));
                    if(ltab!="ideo") headings["action"]=HeadingSample(game.Root.Q<Label>(className:"action-name"));
                    if(rtab=="" || rtab=="board") headings["company"]=HeadingSample(game.Root.Q<Label>(className:"rank-company"));
                    if(game.Root.Q<Label>(className:"brand-date").isElided) errors.Add("Company date is truncated");
                    if(isBoardHud)
                    {
                        var viewport=game.Root.Q(className:"right").Q<ScrollView>().contentViewport.worldBound;
                        foreach(var row in game.View.Leaderboard(includeCeo:true))
                        {
                            if(row?["ceo"] is not JsonObject ceo)continue;
                            var rival=ceo["id"]!.ToString();
                            var image=game.Root.Q<Button>("ceo:"+rival)?.Q<Image>(className:"avatar");
                            if(image?.image==null){errors.Add("Missing CEO portrait: "+rival);continue;}
                            var rect=image.worldBound;
                            if(viewport.Contains(rect.center) && rect.yMax<=viewport.yMax && rect.yMin>=viewport.yMin)
                                portraits[rival]=ScreenBox(rect);
                        }
                        if(portraits.Count==0)errors.Add("No visible CEO portraits");
                    }
                }
                foreach(var world in new[]{Vector3.zero,new Vector3(4,2,0),new Vector3(0,2,-4)})
                {
                    var p=auditCamera.WorldToViewportPoint(world);
                    anchors.Add(new JsonArray(p.x,1-p.y));
                }
                SaveAuditPng(id);
                float? focusOcclusion=hasFocusOcc ? office.MeasureFocusOcclusion() : (float?)null;
                bool noSaveMonth=(isTitle || isWizard || isMeta);
                File.WriteAllText(Path.Combine(shots,id+".json"),new JsonObject{
                    ["anchors"]=anchors,["boxes"]=boxes,["fonts"]=fonts,["headings"]=headings,["portraits"]=portraits,["sceneVisible"]=VisibleScene((int)limits["maxUiAlpha"]!),
                    ["focusOcclusion"]=focusOcclusion.HasValue?JsonValue.Create(focusOcclusion.Value):null,
                    ["month"]=noSaveMonth?0:game.State.Snapshot["t"]!.DeepClone(),["rng"]=noSaveMonth?0:game.State.Snapshot["rs"]!.DeepClone(),
                    ["errors"]=new JsonArray(errors.Select(msg=>(JsonNode)JsonValue.Create(msg)!).ToArray())
                }.ToJsonString());
                if(errors.Count!=0)throw new InvalidOperationException(string.Join("\n",errors));
                if(id==manifest["scenes"]![0]!["id"]!.ToString())
                {
                    var sweep=AuditOrbit();while(sweep.MoveNext())yield return sweep.Current;
                }
            }
        }
    }
}
