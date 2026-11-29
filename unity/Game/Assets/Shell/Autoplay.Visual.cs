using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Liandan.Kernel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    internal sealed partial class Autoplay
    {
        string? visualManifest;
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
            game.SetVisualGraphics();
            game.SetLanguage(auditEnglish);
            var office=auditCamera.GetComponent<Office>();
            office.enabled=false; // The capture clock is fixed at the first office frame.
            foreach(var entry in manifest["scenes"]!.AsArray())
            {
                var scene=entry!;
                string id=scene["id"]!.ToString();
                var save=Path.Combine(Path.GetDirectoryName(file)!,scene["save"]!.ToString());
                game.State=new GameState(JsonNode.Parse(File.ReadAllText(save))!.AsObject(),game.Tables);
                game.Seed=(int)manifest["seed"]!;
                game.Tab="rd";game.Side="board";
                game.Pump();
                var action=scene["action"]!.ToString();
                if(action!="")game.Act(action);
                if(game.ScreenId!=(action==""?"main":"event") || game.State.Snapshot["t"]!.ToString()!=scene["month"]!.ToString())
                    throw new InvalidDataException("Unexpected capture state: "+id);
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
                var boxes=new JsonObject();
                if(auditCamera.rect!=new Rect(0,0,1,1)) errors.Add("Office camera does not cover the screen");
                foreach(var (key,cls) in new[]{("top","bar"),("left","left"),("right","right"),("focus","tutorial"),
                    ("ticker","ticker"),("furnace","furnace-widget"),("product","product-widget"),("save","save-corner"),("modal","panel")})
                {
                    var element=game.Root.Q(className:cls);
                    if(element==null){boxes[key]=null;continue;}
                    var rect=element.worldBound;var root=game.Root.worldBound;
                    float sx=AuditSize.x/root.width,sy=AuditSize.y/root.height;
                    boxes[key]=new JsonArray((rect.x-root.x)*sx,(rect.y-root.y)*sy,rect.width*sx,rect.height*sy);
                }
                var fonts=new JsonObject();
                foreach(var (key,cls) in new[]{("action","action-desc"),("rank","rank-model"),("focus","focus-body"),("ticker","ticker"),("dialog","sprint-copy"),("choice","choice-note")})
                {
                    var label=game.Root.Q<TextElement>(className:cls);
                    fonts[key]=label==null?null:JsonValue.Create(label.resolvedStyle.fontSize*AuditSize.y/game.Root.worldBound.height);
                }
                var anchors=new JsonArray();
                foreach(var world in new[]{Vector3.zero,new Vector3(4,2,0),new Vector3(0,2,-4)})
                {
                    var p=auditCamera.WorldToViewportPoint(world);
                    anchors.Add(new JsonArray(p.x,1-p.y));
                }
                SaveAuditPng(id);
                File.WriteAllText(Path.Combine(shots,id+".json"),new JsonObject{
                    ["anchors"]=anchors,["boxes"]=boxes,["fonts"]=fonts,["sceneVisible"]=VisibleScene((int)limits["maxUiAlpha"]!),["month"]=game.State.Snapshot["t"]!.DeepClone(),["rng"]=game.State.Snapshot["rs"]!.DeepClone(),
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
