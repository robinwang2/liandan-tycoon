#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.UIElements;

namespace Liandan.Shell
{
    // 员工长相：逐行翻自网页 src/scene/looks.js，同一个 uid 在两边得到同一张脸。
    internal readonly struct Look
    {
        internal static readonly string[] Skins = { "#f7d6b8", "#efc49c", "#dba878", "#bb8257", "#8e5b3d" };
        internal static readonly string[] Hairs = { "#1f1a17", "#3b2a20", "#5a3b22", "#7a5a35", "#a9a39b", "#c8553d", "#2d3a5a" };
        internal static readonly string[] Styles = { "short", "side", "bun", "long", "spiky", "bob", "buzz" };
        private static readonly Dictionary<string, (string outfit, string trim)> Roles = new Dictionary<string, (string, string)> {
            ["res"] = ("#f4f4f8", "#8e6bff"), ["eng"] = ("#3d8bff", "#2a5fb8"), ["ops"] = ("#ff9736", "#d9701a"),
            ["biz"] = ("#2f3a55", "#c9a24a"), ["legal"] = ("#8a93a6", "#d1495b"),
        };
        internal static readonly Dictionary<string, string> FounderOutfits = new Dictionary<string, string> {
            ["turtleneck"] = "#1d2026", ["hoodie"] = "#8b929c", ["plaid"] = "#c8402f", ["suit"] = "#27324d",
        };
        // 创始人共用同一张脸，衣着决定岗位配色和模型。
        internal static readonly Dictionary<string, string> FounderRoles = new Dictionary<string, string> {
            ["suit"] = "biz", ["hoodie"] = "eng", ["plaid"] = "ops", ["turtleneck"] = "legal",
        };

        internal readonly string Role, Skin, Hair, Style, Outfit, Trim;
        internal readonly bool Glasses, Headphones;

        internal readonly string ModelKey;
        private Look(string id, string role, string? outfit)
        {
            uint h = Hash(outfit==null?id:"founder"); int Pick(int n, int shift) => (int)((h >> shift) % (uint)n);
            var colors = Roles.TryGetValue(role, out var found) ? found : Roles["eng"];
            Role = role; Skin = Skins[Pick(5, 0)]; Hair = Hairs[Pick(7, 3)]; Style = Styles[Pick(7, 7)];
            Glasses = Pick(10, 11) < 3; Headphones = role == "eng" && Pick(10, 15) < 4;
            Outfit = outfit ?? colors.outfit; Trim = colors.trim;
            ModelKey=id=="longhair"?"longhair":outfit!=null?"founder-"+id:$"{role}-{Style}-{(Glasses?1:0)}-{(Headphones?1:0)}";
        }
        internal static Look Of(string id, string role) => new Look(id, role, null);
        internal static Look Founder(string outfit)
        {
            if (!FounderRoles.TryGetValue(outfit, out var role)) { outfit = "turtleneck"; role = FounderRoles[outfit]; }
            return new Look(outfit, role, FounderOutfits[outfit]);
        }

        // FNV-1a，按 UTF-16 码元逐个处理，和 JS 的 charCodeAt + Math.imul 一致。
        internal static uint Hash(string text)
        {
            uint h = 2166136261;
            foreach (char c in text) { h ^= c; h = unchecked(h * 16777619); }
            return h;
        }

        // -avatar-test：和网页 looks.js 的结果逐项对照（期望值由 node 现场算出后写死）。
        internal static void SelfTest()
        {
            var cases = new (string id, uint hash, int skin, int hair, int style, bool glasses, bool phones)[] {
                ("e1", 2216349443, 3, 4, 2, true, false), ("e2", 2233127062, 2, 6, 2, false, false), ("e7", 2317015157, 2, 4, 2, false, false),
                ("e13", 640952464, 4, 5, 5, false, true), ("e42", 1027278986, 1, 4, 5, true, true), ("e99", 810008582, 2, 6, 3, true, false),
                ("e123", 3340646192, 2, 2, 5, false, false), ("founder", 2949884596, 1, 4, 6, false, true), ("suit", 774867328, 3, 4, 2, false, false),
                ("hoodie", 2352208337, 2, 2, 3, false, true),
            };
            int bad = 0;
            foreach (var c in cases)
            {
                var k = Of(c.id, "eng");
                bool ok = Hash(c.id) == c.hash && k.Skin == Skins[c.skin] && k.Hair == Hairs[c.hair] && k.Style == Styles[c.style] && k.Glasses == c.glasses && k.Headphones == c.phones;
                if (!ok) { bad++; Debug.LogError("头像长相与网页不一致：" + c.id); }
            }
            Debug.Log($"头像长相对照 {cases.Length - bad}/{cases.Length}");
            if (bad > 0) throw new InvalidOperationException("头像长相对照失败");
        }
    }

    public sealed partial class Office
    {
        readonly Dictionary<Look,Texture2D> portraits=new();
        const int PortraitLayer=30;
        internal Texture2D Portrait(Look look)
        {
            if(portraits.TryGetValue(look,out var cached))return cached;
            var rig=new GameObject("Portrait studio");
            var target=RenderTexture.GetTemporary(160,160,24,RenderTextureFormat.ARGB32);
            Texture2D? portrait=null;
            Camera? camera=null;
            var previous=RenderTexture.active;
            try
            {
                rig.transform.position=new Vector3(0,-5000,0);
                var key=look.ModelKey=="longhair" && !actorModels.ContainsKey("longhair")?"biz-long-1-0":look.ModelKey;
                var actor=AddModel(actorModels[key], "Subject",rig.transform,look.ModelKey=="longhair"?null:look);
                actor.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                foreach(var node in actor.GetComponentsInChildren<Transform>())node.gameObject.layer=PortraitLayer;
                var bounds=actor.GetComponentsInChildren<Renderer>()[0].bounds;
                foreach(var r in actor.GetComponentsInChildren<Renderer>())bounds.Encapsulate(r.bounds);
                var focus=bounds.center+Vector3.up*bounds.size.y*.20f;
                camera=Child("Portrait camera",rig.transform).AddComponent<Camera>();
                camera.enabled=false; camera.orthographic=true;
                camera.orthographicSize=bounds.size.y*.34f; camera.aspect=1;
                camera.transform.position=focus+new Vector3(.65f,.22f,-3f)*bounds.size.y;
                camera.transform.LookAt(focus); camera.cullingMask=1<<PortraitLayer;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.22f,.28f,.35f);
                camera.allowHDR=false;
                camera.allowMSAA=false;
                camera.useOcclusionCulling=false;
                camera.targetTexture=target;
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=target};
#else
                var request=new RenderPipeline.StandardRequest{destination=target};
#endif
                RenderPipeline.SubmitRenderRequest(camera,request);
                // The UI displays an opaque thumbnail. Keep it independent of the render
                // target's alpha channel and lifetime, including across panel redraws.
                RenderTexture.active=target;
                portrait=new Texture2D(target.width,target.height,TextureFormat.RGB24,false){name="Portrait "+key};
                portrait.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                portrait.Apply(false,true);
                portraits.Add(look,portrait);
                return portrait;
            }
            catch { if(portrait!=null)Release(portrait); throw; }
            finally
            {
                if(camera!=null)camera.targetTexture=null;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
                Remove(rig);
            }
        }

        void ClearPortraits()
        {
            foreach(var image in portraits.Values)Release(image);
            portraits.Clear();
        }

        GameObject? previewRig,previewActor;
        Camera? previewCamera;
        RenderTexture? previewTarget;
        string? previewOutfit;
        float previewYaw=22f;

        internal Texture? FounderPreview(string outfit)
        {
            if(!Look.FounderOutfits.ContainsKey(outfit))outfit="turtleneck";
            if(previewTarget==null)
            {
                previewTarget=new RenderTexture(256,300,24,RenderTextureFormat.ARGB32){name="FounderPreview",hideFlags=HideFlags.DontSave};
                previewTarget.Create();
            }
            // Room rebuilds release the shared mesh cache, which leaves the studio actor without geometry; rebuild it then.
            bool previewBroken=previewActor!=null && previewActor.GetComponentsInChildren<MeshFilter>(true).Any(filter=>!filter.sharedMesh);
            if(previewRig==null || previewOutfit!=outfit || previewBroken)
            {
                if(previewCamera!=null)previewCamera.targetTexture=null;
                Remove(previewRig);
                previewRig=new GameObject("Founder preview studio");
                previewRig.transform.position=new Vector3(0,-5000,0);
                var look=Look.Founder(outfit);
                var key=actorModels.ContainsKey(look.ModelKey)?look.ModelKey:actorModels.Keys.First();
                previewActor=AddModel(actorModels[key],"FounderSubject",previewRig.transform,look);
                previewActor.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                foreach(var node in previewActor.GetComponentsInChildren<Transform>())node.gameObject.layer=PortraitLayer;
                var renderers=previewActor.GetComponentsInChildren<Renderer>();
                var bounds=renderers[0].bounds;
                foreach(var r in renderers)bounds.Encapsulate(r.bounds);
                var focus=bounds.center+Vector3.up*(bounds.size.y*.03f);
                var keyLight=Child("Preview key light",previewRig.transform).AddComponent<Light>();
                keyLight.type=LightType.Point;
                keyLight.color=new Color(1f,.96f,.90f);
                keyLight.intensity=2.4f;
                keyLight.range=10f;
                keyLight.shadows=LightShadows.None;
                keyLight.transform.position=focus+new Vector3(-.85f,.65f,-1.9f)*bounds.size.y;
                var rimLight=Child("Preview rim light",previewRig.transform).AddComponent<Light>();
                rimLight.type=LightType.Point;
                rimLight.color=new Color(.68f,.84f,1f);
                rimLight.intensity=1.1f;
                rimLight.range=10f;
                rimLight.shadows=LightShadows.None;
                rimLight.transform.position=focus+new Vector3(1.05f,.45f,1.4f)*bounds.size.y;
                previewCamera=Child("Founder preview camera",previewRig.transform).AddComponent<Camera>();
                previewCamera.enabled=false;
                previewCamera.orthographic=false;
                previewCamera.fieldOfView=26f;
                previewCamera.aspect=previewTarget.width/(float)previewTarget.height;
                previewCamera.nearClipPlane=.1f;
                previewCamera.farClipPlane=20f;
                float halfH=bounds.size.y*.60f;
                float dist=halfH/Mathf.Tan(previewCamera.fieldOfView*Mathf.Deg2Rad*.5f);
                previewCamera.transform.position=focus+new Vector3(0f,bounds.size.y*.14f,-dist);
                previewCamera.transform.LookAt(focus);
                previewCamera.cullingMask=1<<PortraitLayer;
                previewCamera.clearFlags=CameraClearFlags.SolidColor;
                previewCamera.backgroundColor=new Color(14f/255f,19f/255f,29f/255f,1f);
                previewCamera.allowHDR=false;
                previewCamera.allowMSAA=false;
                previewCamera.useOcclusionCulling=false;
                // Keep the studio camera out of the backdrop depth-of-field and other global volumes used behind the wizard.
                var previewData=previewCamera.GetUniversalAdditionalCameraData();
                previewData.renderPostProcessing=false;
                previewData.volumeLayerMask=0;
                previewData.renderShadows=false;
                previewOutfit=outfit;
            }
            if(previewActor!=null)previewActor.transform.localRotation=Quaternion.Euler(0f,previewYaw,0f);
            RenderFounderPreview();
            return previewTarget;
        }

        void RenderFounderPreview()
        {
            if(previewCamera==null || previewTarget==null || !previewTarget.IsCreated())return;
            previewCamera.targetTexture=previewTarget;
            try
            {
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                var request=new UnityEngine.Rendering.Universal.UniversalRenderPipeline.SingleCameraRequest{destination=previewTarget};
#else
                var request=new RenderPipeline.StandardRequest{destination=previewTarget};
#endif
                RenderPipeline.SubmitRenderRequest(previewCamera,request);
            }
            finally { previewCamera.targetTexture=null; }
        }

        void UpdateFounderPreview(float dt)
        {
            if(previewActor==null || previewCamera==null || previewTarget==null || dt<=0f)return;
            previewYaw=(previewYaw+dt*28f)%360f;
            previewActor.transform.localRotation=Quaternion.Euler(0f,previewYaw,0f);
            RenderFounderPreview();
        }

        internal void ResetFounderPreviewAngle(float yaw=22f)
        {
            previewYaw=yaw;
            if(previewActor!=null)
            {
                previewActor.transform.localRotation=Quaternion.Euler(0f,previewYaw,0f);
                RenderFounderPreview();
            }
        }

        internal void HideFounderPreview()
        {
            if(previewCamera!=null)previewCamera.targetTexture=null;
            Remove(previewRig);
            previewRig=previewActor=null;
            previewCamera=null;
            previewOutfit=null;
            if(previewTarget!=null)
            {
                previewTarget.Release();
                Release(previewTarget);
                previewTarget=null;
            }
        }
    }

    public sealed partial class GameShell
    {
        internal VisualElement Avatar(VisualElement parent,Look look,float size)
        {
            var image=new Image{image=office?.Portrait(look),scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};
            image.AddToClassList("avatar");
            image.style.width=size; image.style.height=size; image.style.flexShrink=0;
            parent.Add(image);
            return image;
        }

        internal Image FounderPreviewImage(VisualElement parent,string outfit)
        {
            var image=new Image{image=office?.FounderPreview(outfit),scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};
            image.AddToClassList("wizard-avatar-image");
            parent.Add(image);
            // The preview texture can be released when the shell redraws between wizard steps; re-acquire it while visible.
            image.schedule.Execute(()=>{ if(image.panel==null || ScreenId!="wizard")return; var tex=office?.FounderPreview(outfit); if(image.image!=tex)image.image=tex; }).Every(200);
            return image;
        }
    }
}
