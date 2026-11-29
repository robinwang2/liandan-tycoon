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
                int wizardStep=scene["step"]!=null?(int)scene["step"]!:1;
                var saveName=scene["save"]?.ToString()??"";
                var action=scene["action"]!.ToString();
                game.Seed=(int)manifest["seed"]!;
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
                    game.State=new GameState(JsonNode.Parse(File.ReadAllText(save))!.AsObject(),game.Tables);
                    game.Tab="rd";game.Side="board";
                    game.Pump();
                    if(action!="")game.Act(action);
                    if(game.ScreenId!=(action==""?"main":"event") || game.State.Snapshot["t"]!.ToString()!=scene["month"]!.ToString())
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
                    ("titleHeading","title-heading"),("titleButtons","title-buttons"),("titlePrimary","title-primary"),("titleFine","title-fine"),
                    ("wizardPanel","wizard-panel"),("wizardSteps","wizard-steps"),("wizardFoot","wizard-foot")})
                {
                    var element=key=="modal" && isWizard ? null : game.Root.Q(className:cls);
                    if(element==null){boxes[key]=null;continue;}
                    boxes[key]=ScreenBox(element.worldBound);
                }
                var wizardNext=isWizard?game.Root.Q<Button>("forward"):null;
                boxes["wizardNext"]=wizardNext==null?null:ScreenBox(wizardNext.worldBound);
                var fonts=new JsonObject();
                foreach(var (key,cls) in new[]{("action","action-desc"),("rank","rank-model"),("focus","focus-body"),("ticker","ticker"),("dialog","sprint-copy"),("choice","choice-note"),("titleFine","title-fine-text"),("wizardStep","wizard-step-label"),("wizardCard","wizard-card-desc")})
                {
                    var label=game.Root.Q<TextElement>(className:cls);
                    fonts[key]=label==null?null:JsonValue.Create(label.resolvedStyle.fontSize*AuditSize.y/game.Root.worldBound.height);
                }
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
                else if(action=="")
                {
                    if(game.Root.Q<Button>("side:diplomacy")==null)errors.Add("Missing diplomacy tab");
                    foreach(var (key,cls) in new[]{("action","action-name"),("cash","metric-value"),("company","rank-company")})
                        headings[key]=HeadingSample(game.Root.Q<Label>(className:cls));
                    headings["month"]=HeadingSample(game.Root.Q<Button>("month").Q<Label>(className:"button-caption"));
                    if(game.Root.Q<Label>(className:"brand-date").isElided) errors.Add("Company date is truncated");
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
                else headings["choice"]=HeadingSample(game.Root.Q<Label>(className:"choice-name"));
                foreach(var world in new[]{Vector3.zero,new Vector3(4,2,0),new Vector3(0,2,-4)})
                {
                    var p=auditCamera.WorldToViewportPoint(world);
                    anchors.Add(new JsonArray(p.x,1-p.y));
                }
                SaveAuditPng(id);
                float? focusOcclusion=(!isTitle && !isWizard && action=="") ? office.MeasureFocusOcclusion() : (float?)null;
                File.WriteAllText(Path.Combine(shots,id+".json"),new JsonObject{
                    ["anchors"]=anchors,["boxes"]=boxes,["fonts"]=fonts,["headings"]=headings,["portraits"]=portraits,["sceneVisible"]=VisibleScene((int)limits["maxUiAlpha"]!),
                    ["focusOcclusion"]=focusOcclusion.HasValue?JsonValue.Create(focusOcclusion.Value):null,
                    ["month"]=(isTitle || isWizard)?0:game.State.Snapshot["t"]!.DeepClone(),["rng"]=(isTitle || isWizard)?0:game.State.Snapshot["rs"]!.DeepClone(),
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
