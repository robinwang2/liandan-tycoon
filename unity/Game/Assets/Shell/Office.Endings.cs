using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        string[] endingRoles=Array.Empty<string>();
        string[]? endingIds;
        string endingOutfit="turtleneck";
        EndingFilm? endingFilm;
        public bool EndingFinished => endingFilm==null || endingFilm.Finished;
        public void BeginEnding(string id,float seconds,string? companyName=null,string? acquirerName=null)
        {
            StopEnding();
            endingFilm=new EndingFilm(this,id,seconds,companyName,acquirerName);
            endingFilm.Advance(0);
        }
        public void StopEnding()
        {
            if(endingFilm==null)return;
            endingFilm.Close(); endingFilm=null; Frame();
        }
        public void SetEndingFxMuted(bool muted) => endingFilm?.SetFxMuted(muted);

        sealed class EndingFilm
        {
            const float MaxEmissionPower=.78f;
            readonly Office office;
            readonly Transform set;
            readonly float floorY,duration;
            readonly string companyName,acquirerName;
            readonly Action<float> pose;
            readonly List<Lamp> darken;
            readonly Material surface,glowSurface;
            readonly List<UnityEngine.Object> ownedAssets=new();
            readonly List<Action> cleanup=new();
            readonly List<Action<bool>> muteExtraFx=new();
            readonly HashSet<Transform> ignoredProps=new();
            readonly List<Transform> movedProps=new();
            readonly Dictionary<Transform,Transform> seatedOn=new();
            readonly HashSet<Chair> preEndingOccupied=new();
            readonly List<(string id,Bounds bounds)> obstacles;
            readonly Color ink=new Color(.08f,.11f,.15f),gold=new Color(.90f,.62f,.16f),aqua=new Color(.12f,.70f,.66f);
            readonly Color warmGold=new Color(.95f,.70f,.24f),richGold=new Color(1f,.66f,.12f),crimson=new Color(.88f,.14f,.12f),paper=new Color(.85f,.83f,.77f);
            readonly Color origAmbSky,origAmbEq,origAmbGnd,origSunColor;
            readonly float origSunIntensity;
            readonly Light? sunLight;
            readonly bool hadSun;
            float elapsed;
            public bool Finished => elapsed>=duration;
            public Transform SetRoot => set;
            public HashSet<Transform> IgnoredSceneProps => ignoredProps;
            public List<Transform> MovedSceneProps => movedProps;
            public IReadOnlyDictionary<Transform,Transform> SeatedActors => seatedOn;

            public EndingFilm(Office office,string id,float seconds,string? company,string? acquirer)
            {
                this.office=office; duration=seconds;
                companyName=string.IsNullOrWhiteSpace(company)?"大模型大亨":company!;
                acquirerName=string.IsNullOrWhiteSpace(acquirer)?"Goggle 深矿":acquirer!;
                set=Child("Ending "+id,office.room.transform).transform;
                surface=GameShell.Required<Material>("Whitebox");
                glowSurface=new Material(surface);
                glowSurface.EnableKeyword("_EMISSION");
                ownedAssets.Add(glowSurface);
                var layout=office.active;
                floorY=layout.groundY+Mathf.Max(0,layout.floor)*layout.floorHeight+.06f;
                darken=office.lamps.Where(l=>l.kind is LampKind.Rack or LampKind.Screen or LampKind.Pixels)
                    .OrderBy(l=>l.renderer.transform.position.x).ToList();
                origAmbSky=RenderSettings.ambientSkyColor;
                origAmbEq=RenderSettings.ambientEquatorColor;
                origAmbGnd=RenderSettings.ambientGroundColor;
                sunLight=GameObject.Find("Sun")?.GetComponent<Light>();
                if(sunLight!=null){hadSun=true;origSunColor=sunLight.color;origSunIntensity=sunLight.intensity;}
                office.team.SetActive(false);
                var savedChairs=office.chairs.Select(c=>(chair:c,open:c.Open,occ:c.Occupied,ovr:c.EndingOverride)).ToList();
                foreach(var sc in savedChairs)
                {
                    if(sc.occ)preEndingOccupied.Add(sc.chair);
                    sc.chair.Occupied=false;
                    sc.chair.EndingOverride=false;
                }
                cleanup.Add(()=>{
                    foreach(var sc in savedChairs)
                    {
                        if(!sc.chair.Root)continue;
                        sc.chair.EndingOverride=sc.ovr;
                        sc.chair.Occupied=sc.occ;
                        sc.chair.SetOpen(sc.open);
                    }
                });
                obstacles=office.EndingSceneObstacles(ignoredProps);
                pose=id switch {
                    "bankrupt"=>Liquidation(), "ipo"=>OpeningBell(), "ousted"=>BoardVote(),
                    "jail"=>Investigation(), "giant"=>Tower(),
                    "agi_good"=>AlignmentDawn(), "agi_bad"=>OptimizedOut(),
                    "acquired"=>BuyoutContract(), "sellout"=>BackdoorExit(),
                    "unicorn"=>UnicornPhoto(), "small"=>ClockOutLights(),
                    "zombie"=>DustyOffice(), "banned"=>StorefrontTakedown(),
                    _=>throw new ArgumentOutOfRangeException(nameof(id))
                };
            }
            public void Advance(float dt)
            {
                elapsed=Mathf.Min(elapsed+dt,duration);
                pose(Mathf.Clamp01(elapsed/duration));
            }
            public void SetFxMuted(bool muted)
            {
                if(muted)
                {
                    if(set)set.gameObject.SetActive(false);
                    RenderSettings.ambientSkyColor=origAmbSky;
                    RenderSettings.ambientEquatorColor=origAmbEq;
                    RenderSettings.ambientGroundColor=origAmbGnd;
                    if(hadSun && sunLight!=null){sunLight.color=origSunColor;sunLight.intensity=origSunIntensity;}
                    foreach(var lamp in darken)lamp.Step(office.motionTime,office.block);
                    office.fire?.Step(office.heat,office.releaseLeft/1.6f,office.block);
                    foreach(var fn in muteExtraFx)fn(true);
                }
                else
                {
                    if(set)set.gameObject.SetActive(true);
                    foreach(var fn in muteExtraFx)fn(false);
                    pose(Mathf.Clamp01(elapsed/duration));
                }
            }
            public void Close()
            {
                for(int i=cleanup.Count-1;i>=0;i--)cleanup[i]();
                cleanup.Clear();
                RenderSettings.ambientSkyColor=origAmbSky;
                RenderSettings.ambientEquatorColor=origAmbEq;
                RenderSettings.ambientGroundColor=origAmbGnd;
                if(hadSun && sunLight!=null){sunLight.color=origSunColor;sunLight.intensity=origSunIntensity;}
                foreach(var lamp in darken)lamp.Step(office.motionTime,office.block);
                office.props.RemoveAll(p=>!p || p.transform.IsChildOf(set));
                office.team.SetActive(true); Remove(set.gameObject);
                foreach(var asset in ownedAssets)if(asset)Release(asset);
                ownedAssets.Clear();
            }

            static float Beat(float p,float start,float end)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,end,p));
            void CameraAt(Vector3 target,float size,float orbit=0)
            {
                var camera=office.view;
                var eye=Quaternion.Euler(0,orbit,0)*new Vector3(.48f,.55f,-1).normalized;
                camera.ResetProjectionMatrix(); camera.orthographic=true; camera.farClipPlane=2400; camera.nearClipPlane=.1f;
                camera.orthographicSize=size;
                camera.transform.position=target+eye*80;
                camera.transform.LookAt(target);
            }
            static void StripCollider(GameObject go)
            {
                var col=go.GetComponent<Collider>();
                if(col)Release(col);
            }
            Transform Shape(string name,Vector3 at,Vector3 size,Color color,PrimitiveType mesh=PrimitiveType.Cube,Transform? parent=null)
            {
                var node=GameObject.CreatePrimitive(mesh);
                StripCollider(node);
                node.name=name;
                node.transform.SetParent(parent??set,false);
                node.transform.localPosition=at; node.transform.localScale=size;
                var renderer=node.GetComponent<Renderer>(); renderer.sharedMaterial=surface;
                office.block.Clear(); office.block.SetColor(BaseColor,color); renderer.SetPropertyBlock(office.block);
                return node.transform;
            }
            Renderer GlowShape(string name,Vector3 at,Vector3 size,Color color,float power,PrimitiveType mesh=PrimitiveType.Cube,Transform? parent=null)
            {
                var node=GameObject.CreatePrimitive(mesh);
                StripCollider(node);
                node.name=name;
                node.transform.SetParent(parent??set,false);
                node.transform.localPosition=at; node.transform.localScale=size;
                var renderer=node.GetComponent<Renderer>(); renderer.sharedMaterial=glowSurface;
                SetGlow(renderer,color,power);
                return renderer;
            }
            void SetGlow(Renderer renderer,Color color,float power)
            {
                float capped=Mathf.Clamp(power,0f,MaxEmissionPower);
                office.block.Clear();
                office.block.SetColor(BaseColor,color);
                office.block.SetColor(Emission,color*capped);
                renderer.SetPropertyBlock(office.block);
            }
            void TintLamps(Color color,float power)
            {
                float capped=Mathf.Clamp(power,0f,MaxEmissionPower);
                foreach(var lamp in darken)
                {
                    office.block.Clear();
                    office.block.SetColor(BaseColor,color);
                    office.block.SetColor(Emission,color*capped);
                    lamp.renderer.SetPropertyBlock(office.block,lamp.slot);
                }
            }
            void TintFurnace(Color color,float power,float lightIntensity)
            {
                if(!office.core)return;
                float capped=Mathf.Clamp(power,0f,MaxEmissionPower);
                var status=office.core.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="status-lights");
                if(status!=null)
                {
                    office.block.Clear();
                    office.block.SetColor(BaseColor,color);
                    office.block.SetColor(Emission,color*capped);
                    foreach(var r in status.GetComponentsInChildren<Renderer>())r.SetPropertyBlock(office.block);
                }
                var light=office.core.GetComponentsInChildren<Light>(true).FirstOrDefault();
                if(light!=null){light.color=color;light.intensity=Mathf.Clamp(lightIntensity,0f,2.8f);}
            }
            Light AddLight(string name,Vector3 at,Color color,float intensity,float range,Transform? parent=null)
            {
                var light=Child(name,parent??set).AddComponent<Light>();
                light.transform.localPosition=at;
                light.type=LightType.Point; light.color=color;
                light.intensity=intensity; light.range=range;
                light.shadows=LightShadows.None;
                return light;
            }
            Item? FindCatalogItem(string id)
            {
                var fromLayout=office.catalog.layouts.SelectMany(l=>l.instances)
                    .OrderByDescending(x=>!string.IsNullOrEmpty(x.resource))
                    .FirstOrDefault(x=>x.id==id);
                if(fromLayout!=null)return fromLayout;
                return office.catalog.traffic.SelectMany(t=>t.cars)
                    .OrderByDescending(x=>!string.IsNullOrEmpty(x.resource))
                    .FirstOrDefault(x=>x.id==id);
            }
            Transform? Prop(string id,Transform parent,Vector3 at,Quaternion rot,float scale=1)
            {
                var item=FindCatalogItem(id);
                if(item==null)return null;
                var obj=office.AddItem(item,parent);
                obj.transform.localPosition=at;
                obj.transform.localRotation=rot;
                obj.transform.localScale=Vector3.one*scale;
                return obj.transform;
            }
            (Transform root,Rotation[] wheels) SpawnVehicle(string[] preferredIds,Vector3 at,Quaternion rot)
            {
                foreach(string id in preferredIds)
                {
                    var item=FindCatalogItem(id);
                    if(item==null)continue;
                    var obj=office.AddItem(item,set);
                    obj.transform.localPosition=at;
                    obj.transform.localRotation=rot;
                    obj.transform.localScale=Vector3.one;
                    return (obj.transform,office.Wheels(item,obj));
                }
                throw new InvalidOperationException("No vehicle prefab available: "+string.Join(",",preferredIds));
            }
            void PauseRingTraffic()
            {
                var paused=new List<GameObject>();
                foreach(var c in office.cars)
                {
                    if(c.root && c.root.gameObject.activeSelf)
                    {
                        c.root.gameObject.SetActive(false);
                        paused.Add(c.root.gameObject);
                    }
                }
                cleanup.Add(()=>{ foreach(var g in paused)if(g)g.SetActive(true); });
            }
            Transform Actor(int i,Vector3 at,bool security=false,string? fixedRole=null)
            {
                bool boss=i<0 && !security && fixedRole==null;
                string role=fixedRole??(security?"legal":boss?"eng":office.endingRoles[i]);
                string id=fixedRole!=null?"extra"+i:security?"guard":boss?"founder":office.endingIds?[i]??"e"+i;
                var look=Look.Of(id,role);
                string model=boss?"founder-"+office.endingOutfit:$"{role}-{look.Style}-{(look.Glasses?1:0)}-{(look.Headphones?1:0)}";
                var actor=office.AddModel(office.actorModels[model],id,set,look).transform;
                actor.localPosition=at;
                return actor;
            }
            Transform[] Crowd(int max=4)=>Enumerable.Range(0,Math.Min(office.endingRoles.Length,max)).Select(i=>Actor(i,new Vector3(0,floorY,0))).ToArray();
            static void Walk(Transform actor,Vector3 start,Vector3 end,float travel,float time)
            {
                actor.localPosition=Vector3.Lerp(start,end,travel);
                var flat=start-end; flat.y=0;
                if(flat.sqrMagnitude>1e-5f)actor.localRotation=Quaternion.LookRotation(flat);
                float swing=travel>0 && travel<1?Mathf.Sin(time*11)*27:0;
                actor.Find("rig/leg_l").localRotation=Quaternion.Euler(swing,0,0);
                actor.Find("rig/leg_r").localRotation=Quaternion.Euler(-swing,0,0);
            }
            static Vector3 Polyline(Vector3[] pts,float u,out Vector3 dir)
            {
                float total=0;
                for(int i=1;i<pts.Length;i++)total+=Vector3.Distance(pts[i-1],pts[i]);
                float d=Mathf.Clamp01(u)*total;
                for(int i=1;i<pts.Length;i++)
                {
                    float seg=Vector3.Distance(pts[i-1],pts[i]);
                    if(d<=seg || i==pts.Length-1)
                    {
                        float t=seg>1e-5f?Mathf.Clamp01(d/seg):0;
                        dir=pts[i]-pts[i-1];
                        return Vector3.Lerp(pts[i-1],pts[i],t);
                    }
                    d-=seg;
                }
                dir=Vector3.left;
                return pts[pts.Length-1];
            }
            static void WalkPath(Transform actor,Vector3[] pts,float travel,float time)
            {
                var pos=Polyline(pts,travel,out var dir);
                actor.localPosition=pos;
                dir.y=0;
                if(dir.sqrMagnitude>1e-5f)actor.localRotation=Quaternion.LookRotation(-dir);
                float swing=travel>0 && travel<1?Mathf.Sin(time*11)*27:0;
                actor.Find("rig/leg_l").localRotation=Quaternion.Euler(swing,0,0);
                actor.Find("rig/leg_r").localRotation=Quaternion.Euler(-swing,0,0);
            }
            void Blackout(float progress)
            {
                int count=Mathf.FloorToInt(progress*darken.Count);
                for(int i=0;i<count;i++)
                {
                    var lamp=darken[i]; office.block.Clear();
                    office.block.SetColor(BaseColor,Color.black); office.block.SetColor(Emission,Color.black);
                    lamp.renderer.SetPropertyBlock(office.block,lamp.slot);
                }
            }
            Vector3 ClearSpot(Vector3 preferred,float halfX,float halfZ,float height,List<Bounds>? extraUsed=null)
            {
                bool Free(Vector3 p)
                {
                    var b=new Bounds(new Vector3(p.x,p.y+height*.5f,p.z),new Vector3(halfX*2,height,halfZ*2));
                    if(!IsClearOfObstacles(b,obstacles,.04f))return false;
                    if(extraUsed!=null)foreach(var u in extraUsed)if(Overlaps3D(b,u,.04f))return false;
                    return true;
                }
                if(Free(preferred))return preferred;
                for(int ring=1;ring<=14;ring++)
                {
                    float r=ring*.45f;
                    int steps=ring*8;
                    for(int s=0;s<steps;s++)
                    {
                        float a=s*Mathf.PI*2/steps;
                        var cand=new Vector3(preferred.x+Mathf.Cos(a)*r,preferred.y,preferred.z+Mathf.Sin(a)*r);
                        if(Free(cand))return cand;
                    }
                }
                return preferred;
            }
            Vector3[] ClearLineup(Vector3 center,int count,float spacing,float halfX=.38f,float halfZ=.38f,float height=1.82f,List<Bounds>? extraUsed=null)
            {
                var used=extraUsed!=null?new List<Bounds>(extraUsed):new List<Bounds>();
                var res=new Vector3[count];
                for(int i=0;i<count;i++)
                {
                    var want=center+new Vector3((i-(count-1)*.5f)*spacing,0,0);
                    var p=ClearSpot(want,halfX,halfZ,height,used);
                    res[i]=p;
                    used.Add(new Bounds(new Vector3(p.x,p.y+height*.5f,p.z),new Vector3(halfX*2,height,halfZ*2)));
                }
                return res;
            }
            Texture2D MakeRingTexture()
            {
                const int N=256;
                var tex=new Texture2D(N,N,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                var px=new Color[N*N];
                for(int y=0;y<N;y++)for(int x=0;x<N;x++)
                {
                    float u=(x+.5f)/N*2-1, v=(y+.5f)/N*2-1;
                    float r=Mathf.Sqrt(u*u+v*v);
                    if(r>=1f){px[y*N+x]=Color.clear;continue;}
                    float ring=Mathf.Exp(-Mathf.Pow((r-.78f)/.125f,2f))*.62f;
                    float inner=Mathf.Exp(-Mathf.Pow((r-.48f)/.155f,2f))*.30f;
                    float warmWash=(1f-r)*(1f-r)*.18f;
                    float a=Mathf.Clamp01((ring+inner+warmWash)*Mathf.SmoothStep(1f,.90f,r));
                    px[y*N+x]=new Color(1f,.68f,.12f,a);
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }
            Material MakeTransparentGlowMaterial(Texture2D tex,Color tint,float emissionPower)
            {
                var mat=new Material(surface);
                mat.SetFloat("_Surface",1);
                mat.SetFloat("_SrcBlend",(int)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite",0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType","Transparent");
                mat.renderQueue=(int)RenderQueue.Transparent;
                mat.SetShaderPassEnabled("ShadowCaster",false);
                mat.SetTexture("_BaseMap",tex);
                mat.SetColor("_BaseColor",tint);
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap",tex);
                mat.SetColor("_EmissionColor",tint*Mathf.Clamp(emissionPower,0f,.45f));
                ownedAssets.Add(mat);
                return mat;
            }
            Texture2D MakeAlertScreenTexture()
            {
                const int W=128, H=72;
                var tex=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var bg=new Color(.16f,.025f,.03f,1f);
                var border=new Color(.68f,.12f,.10f,1f);
                var textRed=new Color(.95f,.24f,.18f,1f);
                var cursorCol=new Color(.96f,.74f,.36f,1f);
                var px=new Color[W*H];
                for(int y=0;y<H;y++)for(int x=0;x<W;x++)
                {
                    bool frame=x<3 || x>=W-3 || y<3 || y>=H-3;
                    bool scanline=(y%6==0);
                    Color c=frame?border:scanline?bg*1.15f:bg;
                    // Same single termination line rendered across the center of every screen.
                    if(y>=32 && y<=40 && x>=14 && x<=100)
                    {
                        bool gap=(x>=26 && x<=29) || (x>=48 && x<=52) || (x>=74 && x<=78);
                        if(!gap)c=textRed;
                    }
                    if(y>=31 && y<=41 && x>=105 && x<=111)c=cursorCol;
                    px[y*W+x]=c;
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }
            List<Action<bool>> AttachDeskMonitorAlerts(HashSet<Transform> skipDesks)
            {
                var tex=MakeAlertScreenTexture();
                var onMat=new Material(surface);
                onMat.SetTexture("_BaseMap",tex);
                onMat.SetColor("_BaseColor",Color.white);
                onMat.EnableKeyword("_EMISSION");
                onMat.SetTexture("_EmissionMap",tex);
                onMat.SetColor("_EmissionColor",new Color(.75f,.14f,.12f));
                ownedAssets.Add(onMat);
                var controllers=new List<Action<bool>>();
                var desks=office.props.Where(p=>p && p.activeInHierarchy && p.name=="desk_set" && !skipDesks.Contains(p.transform))
                    .OrderByDescending(p=>p.transform.position.x).ThenByDescending(p=>p.transform.position.z).ToList();
                // Cache monitor front rectangle in desk local space once from readable LOD0 geometry.
                bool probed=false;
                Vector3 monCenter=new Vector3(0f,1.03f,-.06f);
                Vector2 monSize=new Vector2(.54f,.30f);
                foreach(var desk in desks)
                {
                    // Prefer native screen material slot when present.
                    bool boundSlot=false;
                    foreach(var r in desk.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats=r.sharedMaterials;
                        for(int s=0;s<mats.Length;s++)
                        {
                            if(!mats[s])continue;
                            if(mats[s].name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0 &&
                               r.gameObject.name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0)continue;
                            var orig=mats[s];
                            var rr=r; int slot=s;
                            cleanup.Add(()=>{ if(!rr)return; var arr=rr.sharedMaterials; if(slot<arr.Length){arr[slot]=orig;rr.sharedMaterials=arr;} });
                            controllers.Add(on=>{
                                if(!rr)return;
                                var arr=rr.sharedMaterials;
                                arr[slot]=on?onMat:orig;
                                rr.sharedMaterials=arr;
                            });
                            boundSlot=true;
                        }
                    }
                    if(boundSlot)continue;
                    if(!probed)
                    {
                        probed=true;
                        float minX=1e9f,maxX=-1e9f,minY=1e9f,maxY=-1e9f,minZ=1e9f;
                        bool any=false;
                        foreach(var mf in desk.GetComponentsInChildren<MeshFilter>())
                        {
                            if(mf.name.Contains("_LOD1") || mf.name.Contains("_LOD2"))continue;
                            var mesh=mf.sharedMesh;
                            if(!mesh || !mesh.isReadable)continue;
                            var m=desk.transform.worldToLocalMatrix*mf.transform.localToWorldMatrix;
                            var verts=mesh.vertices;
                            for(int v=0;v<verts.Length;v++)
                            {
                                var pt=m.MultiplyPoint3x4(verts[v]);
                                if(pt.y<.88f)continue;
                                any=true;
                                if(pt.x<minX)minX=pt.x; if(pt.x>maxX)maxX=pt.x;
                                if(pt.y<minY)minY=pt.y; if(pt.y>maxY)maxY=pt.y;
                                if(pt.z<minZ)minZ=pt.z;
                            }
                        }
                        if(any && maxX-minX>.25f && maxY-minY>.15f)
                        {
                            monCenter=new Vector3((minX+maxX)*.5f,(minY+maxY)*.5f,minZ-.014f);
                            monSize=new Vector2((maxX-minX)*.88f,(maxY-minY)*.82f);
                        }
                    }
                    var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
                    StripCollider(quad);
                    quad.name="MonitorGlow";
                    quad.transform.SetParent(desk.transform,false);
                    quad.transform.localPosition=monCenter;
                    quad.transform.localRotation=Quaternion.identity;
                    quad.transform.localScale=new Vector3(monSize.x,monSize.y,1f);
                    var mr=quad.GetComponent<Renderer>();
                    mr.sharedMaterial=onMat;
                    mr.shadowCastingMode=ShadowCastingMode.Off;
                    quad.SetActive(false);
                    var qRef=quad;
                    cleanup.Add(()=>{ if(qRef)Remove(qRef); });
                    controllers.Add(on=>{ if(qRef)qRef.SetActive(on); });
                }
                return controllers;
            }
            Font? SignFont()
            {
                var f=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei Bold","Microsoft YaHei","SimHei","PingFang SC","Arial"},64);
                if(f)ownedAssets.Add(f);
                return f;
            }
            Transform BuildParapetSign(string name,Vector3 baseCenter,float width,float height,Color boardColor,Color accentColor,Color textColor,string text,Font? font)
            {
                var root=Child(name,set).transform;
                root.localPosition=baseCenter;
                float legH=.52f;
                // Solid metal support legs resting directly on the back-wall parapet (min.y == 0 in local space).
                for(int s=-1;s<=1;s+=2)
                    Shape("Leg",new Vector3(s*(width*.38f),legH*.5f,0),new Vector3(.12f,legH,.12f),new Color(.28f,.32f,.37f),parent:root);
                float cy=legH+height*.5f;
                Shape("Frame",new Vector3(0,cy,0),new Vector3(width+.20f,height+.20f,.18f),ink,parent:root);
                Shape("Face",new Vector3(0,cy,-.092f),new Vector3(width,height,.02f),boardColor,parent:root);
                Shape("Accent",new Vector3(0,legH+.08f,-.104f),new Vector3(width,.12f,.012f),accentColor,parent:root);
                if(font!=null)
                {
                    var labelObj=Child("SignText",root);
                    labelObj.transform.localPosition=new Vector3(0,cy+.05f,-.122f);
                    labelObj.transform.localRotation=Quaternion.identity;
                    var tm=labelObj.AddComponent<TextMesh>();
                    tm.font=font;
                    tm.text=text;
                    tm.fontSize=64;
                    tm.fontStyle=FontStyle.Bold;
                    tm.characterSize=.1f;
                    tm.anchor=TextAnchor.MiddleCenter;
                    tm.alignment=TextAlignment.Center;
                    tm.color=textColor;
                    var mr=labelObj.GetComponent<MeshRenderer>();
                    if(mr)mr.sharedMaterial=font.material;
                    // Size text generously so parody acquirer & company names are clearly legible.
                    float units=0f;
                    foreach(char c in text)units+=c>127?1.05f:.60f;
                    float byHeight=(height*.56f)/.64f;
                    float byWidth=(width*.86f)/(Mathf.Max(2.5f,units)*.64f);
                    float scale=Mathf.Min(byHeight,byWidth);
                    if(mr)
                    {
                        labelObj.transform.localScale=Vector3.one;
                        var tb=mr.bounds.size;
                        if(tb.x>.05f && tb.y>.05f)
                            scale=Mathf.Min((width*.86f)/tb.x,(height*.56f)/tb.y);
                    }
                    labelObj.transform.localScale=Vector3.one*Mathf.Clamp(scale,.35f,2.2f);
                }
                else
                {
                    Shape("Mark",new Vector3(0,cy+.04f,-.112f),new Vector3(width*.68f,height*.26f,.012f),textColor,parent:root);
                }
                return root;
            }
            Vector3 RealDoorPos(out float doorZ)
            {
                var layout=office.active;
                doorZ=-layout.d*.5f+1.8f;
                return new Vector3(-layout.w*.5f,floorY,doorZ);
            }
            Vector3 MachineRoomCenter()
            {
                var activeRacks=office.racks.Where(r=>r.obj && r.obj.activeInHierarchy).Select(r=>r.obj.transform.position).ToList();
                if(activeRacks.Count>0)
                {
                    var sum=Vector3.zero;
                    foreach(var p in activeRacks)sum+=p;
                    return sum/activeRacks.Count;
                }
                if(office.core)return office.core.transform.position;
                return new Vector3(office.active.w*.25f,floorY,office.active.d*.25f);
            }

            // ── 1. bankrupt（破产清算）：灯光熄灭，创始人抱发财树沿走廊中线绕开道具从真实大门走出 ──
            Action<float> Liquidation()
            {
                var layout=office.active;
                RealDoorPos(out float doorZ);
                // Waypoints along the front corridor centerline and south half of the doorway, clearing printer (z=-2.2) & parcels (z=-2.15).
                var start=ClearSpot(new Vector3(-1.2f,floorY,doorZ-.05f),.44f,.44f,1.82f);
                var midAisle=ClearSpot(new Vector3(Mathf.Min(start.x,-4.55f),floorY,doorZ-.08f),.44f,.44f,1.82f);
                var beforeDoor=ClearSpot(new Vector3(-layout.w*.5f+1.05f,floorY,doorZ-.24f),.42f,.42f,1.82f);
                var door=ClearSpot(new Vector3(-layout.w*.5f,floorY,doorZ-.10f),.36f,.36f,1.82f);
                var afterDoor=ClearSpot(new Vector3(-layout.w*.5f-.78f,layout.groundY,doorZ-.24f),.42f,.42f,1.82f);
                var outside=ClearSpot(new Vector3(-layout.w*.5f-1.35f,layout.groundY,doorZ-.72f),.44f,.44f,1.82f);
                var path=new[]{start,midAisle,beforeDoor,door,afterDoor,outside};
                var boss=Actor(-1,start);
                var tree=Prop("money_tree",boss,new Vector3(0,.62f,-.26f),Quaternion.identity,.36f);
                if(tree!=null)office.props.Remove(tree.gameObject);
                boss.Find("rig/arm_l").localRotation=Quaternion.Euler(65,12,0);
                boss.Find("rig/arm_r").localRotation=Quaternion.Euler(65,-12,0);
                var rackCenter=MachineRoomCenter();
                return p=>{
                    WalkPath(boss,path,Beat(p,.26f,.96f),elapsed);
                    Blackout(Beat(p,0,.58f));
                    TintFurnace(Color.Lerp(aqua,Color.black,Beat(p,.15f,.62f)),Mathf.Lerp(.55f,0f,Beat(p,.15f,.62f)),Mathf.Lerp(1.6f,0f,Beat(p,.15f,.62f)));
                    // Keep the ending shot centered on the darkened office doorway & sidewalk (keeps bright road crosswalks out of frame).
                    var focus=Vector3.Lerp(rackCenter+Vector3.up*.9f,boss.position+new Vector3(2.45f,.95f,.35f),Beat(p,.18f,.62f));
                    CameraAt(focus,Mathf.Lerp(3.0f,3.60f,p));
                };
            }

            // ── 2. ipo（上市敲钟）：落地敲钟台 + 落地行情屏在空旷前走廊，无悬浮大板 ──
            Action<float> OpeningBell()
            {
                var layout=office.active;
                float aisleZ=-layout.d*.5f+2.75f;
                var podiumPos=ClearSpot(new Vector3(-1.2f,floorY,aisleZ),.55f,.45f,1.5f);
                var kioskPos=ClearSpot(new Vector3(1.3f,floorY,aisleZ+.25f),1.15f,.25f,2.0f,
                    new List<Bounds>{new Bounds(podiumPos+Vector3.up*.75f,new Vector3(1.2f,1.5f,1.0f))});
                // Grounded brass bell stand (base resting on floorY)
                var stand=Child("Bell stand",set).transform;
                stand.localPosition=podiumPos;
                Shape("Pedestal",new Vector3(0,.06f,0),new Vector3(.92f,.12f,.62f),ink,parent:stand);
                Shape("Post L",new Vector3(-.36f,.72f,0),new Vector3(.08f,1.22f,.08f),new Color(.34f,.24f,.16f),parent:stand);
                Shape("Post R",new Vector3(.36f,.72f,0),new Vector3(.08f,1.22f,.08f),new Color(.34f,.24f,.16f),parent:stand);
                Shape("Beam",new Vector3(0,1.32f,0),new Vector3(.88f,.09f,.10f),new Color(.34f,.24f,.16f),parent:stand);
                var bell=Shape("Brass bell",new Vector3(0,1.08f,0),new Vector3(.34f,.26f,.34f),gold,PrimitiveType.Cylinder,stand);
                // Grounded exchange ticker kiosk (two steel legs resting on floorY)
                var kiosk=Child("Ticker kiosk",set).transform;
                kiosk.localPosition=kioskPos;
                Shape("Base L",new Vector3(-.72f,.04f,0),new Vector3(.22f,.08f,.44f),ink,parent:kiosk);
                Shape("Base R",new Vector3(.72f,.04f,0),new Vector3(.22f,.08f,.44f),ink,parent:kiosk);
                Shape("Leg L",new Vector3(-.72f,.46f,0),new Vector3(.08f,.84f,.08f),ink,parent:kiosk);
                Shape("Leg R",new Vector3(.72f,.46f,0),new Vector3(.08f,.84f,.08f),ink,parent:kiosk);
                Shape("Board",new Vector3(0,1.38f,0),new Vector3(2.05f,1.12f,.10f),ink,parent:kiosk);
                var bars=Enumerable.Range(0,10).Select(i=>GlowShape("Quote",new Vector3(-.78f+i*.173f,1.0f,-.06f),new Vector3(.11f,.12f,.03f),aqua,.55f,parent:kiosk)).ToArray();
                var used=new List<Bounds>{
                    new Bounds(podiumPos+Vector3.up*.75f,new Vector3(1.1f,1.5f,.8f)),
                    new Bounds(kioskPos+Vector3.up*1.0f,new Vector3(2.2f,2.0f,.6f))
                };
                var bossPos=ClearSpot(podiumPos+new Vector3(-.88f,0,-.15f),.38f,.38f,1.82f,used);
                used.Add(new Bounds(bossPos+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f)));
                var boss=Actor(-1,bossPos);
                boss.localRotation=Quaternion.Euler(0,-72,0);
                var crowd=Crowd(4);
                var crowdEnd=new Vector3[crowd.Length];
                for(int i=0;i<crowd.Length;i++)
                {
                    var want=new Vector3(podiumPos.x-1.2f+i*1.1f,floorY,aisleZ-.9f);
                    crowdEnd[i]=ClearSpot(want,.38f,.38f,1.82f,used);
                    used.Add(new Bounds(crowdEnd[i]+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f)));
                    crowd[i].localPosition=crowdEnd[i];
                    crowd[i].localRotation=Quaternion.Euler(0,180,0);
                }
                var chips=Enumerable.Range(0,26).Select(i=>Shape("Confetti "+i,podiumPos+Vector3.up*2.4f,new Vector3(.09f,.13f,.02f),i%2==0?gold:aqua)).ToArray();
                return p=>{
                    for(int i=0;i<bars.Length;i++)
                    {
                        float h=.14f+i*.065f+.14f*Mathf.Sin(i+Mathf.Floor(p*15));
                        bars[i].transform.localScale=new Vector3(.11f,h,.03f);
                        bars[i].transform.localPosition=new Vector3(-.78f+i*.173f,.92f+h*.5f,-.06f);
                    }
                    for(int i=0;i<crowd.Length;i++)
                    {
                        float bounce=p>.30f?Mathf.Abs(Mathf.Sin((elapsed+i*.3f)*7))*.08f:0;
                        crowd[i].localPosition=crowdEnd[i]+Vector3.up*bounce;
                        float cheer=p>.35f?130+20*Mathf.Sin(elapsed*9+i):0;
                        crowd[i].Find("rig/arm_l").localRotation=Quaternion.Euler(cheer,0,-12);
                        crowd[i].Find("rig/arm_r").localRotation=Quaternion.Euler(cheer,0,12);
                    }
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(60+42*Mathf.Sin(p*18),0,0);
                    bell.localRotation=Quaternion.Euler(0,0,Mathf.Sin(p*52)*16*(1-Beat(p,.55f,.85f)));
                    for(int i=0;i<chips.Length;i++)
                    {
                        chips[i].gameObject.SetActive(p>.36f);
                        float age=Mathf.Repeat((p-.36f)*1.7f+i*.083f,1);
                        chips[i].localPosition=new Vector3(podiumPos.x+.6f+Mathf.Sin(i*7+age*2)*1.9f,floorY+3.5f-age*1.15f,aisleZ+Mathf.Cos(i*11)*.45f);
                        chips[i].localRotation=Quaternion.Euler(i*9+age*240,age*160,i*23);
                    }
                    var focus=Vector3.Lerp(podiumPos+Vector3.up*.95f,(podiumPos+kioskPos)*.5f+Vector3.up*.9f,Beat(p,.15f,.62f));
                    CameraAt(focus,Mathf.Lerp(2.4f,3.8f,Beat(p,.08f,.65f)));
                };
            }

            // ── 3. ousted（被踢出局）：工牌失效，门口保安礼貌送创始人走出真实大门 ──
            Action<float> BoardVote()
            {
                var layout=office.active;
                RealDoorPos(out float doorZ);
                var guardPos=ClearSpot(new Vector3(-layout.w*.5f+.85f,floorY,doorZ-.95f),.38f,.38f,1.82f);
                var start=ClearSpot(new Vector3(-layout.w*.5f+1.45f,floorY,doorZ),.38f,.38f,1.82f,
                    new List<Bounds>{new Bounds(guardPos+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f))});
                var outside=new Vector3(-layout.w*.5f-1.85f,layout.groundY,doorZ);
                var boss=Actor(-1,start);
                boss.localRotation=Quaternion.Euler(0,90,0);
                // Small realistic access badge held in founder's hand (NOT a giant floating slab).
                var badge=GlowShape("Access badge",new Vector3(.22f,.92f,-.26f),new Vector3(.10f,.14f,.016f),aqua,.55f,parent:boss);
                var guard=Actor(-1,guardPos,security:true);
                guard.localRotation=Quaternion.Euler(0,15,0);
                return p=>{
                    bool revoked=p>.28f;
                    SetGlow(badge,revoked?crimson:aqua,revoked?.72f:.52f);
                    Blackout(Beat(p,.05f,.40f));
                    guard.Find("rig/arm_l").localRotation=Quaternion.Euler(52*Beat(p,.32f,.55f),0,-28);
                    guard.Find("rig/head").localRotation=Quaternion.Euler(18*Beat(p,.35f,.58f),0,0);
                    float walk=Beat(p,.44f,.96f);
                    WalkPath(boss,new[]{start,new Vector3(-layout.w*.5f,floorY,doorZ),outside},walk,elapsed);
                    var focus=Vector3.Lerp(start+Vector3.up*1.0f,new Vector3(-layout.w*.5f-.35f,floorY+.95f,doorZ),Beat(p,.38f,.85f));
                    CameraAt(focus,Mathf.Lerp(2.3f,3.3f,Beat(p,.20f,.80f)));
                };
            }

            // ── 4. jail（踩缝纫机）：真实轿车停在前门马路车道上、车顶警灯闪烁，员工在前走廊目送 ──
            Action<float> Investigation()
            {
                var layout=office.active;
                PauseRingTraffic();
                float roadZ=-layout.d*.5f-4.85f; // Inner asphalt street lane (clear of curb/lawn/bench)
                var carEnd=new Vector3(-1.5f,0f,roadZ);
                var carStart=new Vector3(-8.5f,0f,roadZ);
                var (car,wheels)=SpawnVehicle(new[]{"car_sedan","car_suv"},carStart,Quaternion.Euler(0,90,0));
                float roofY=1.20f;
                if(TrySolidBounds(car.gameObject,out var cb))roofY=cb.max.y+.05f;
                var lightBar=Child("Police beacon",car).transform;
                lightBar.localPosition=new Vector3(0,roofY,0);
                Shape("Bar base",Vector3.zero,new Vector3(.62f,.06f,.18f),ink,parent:lightBar);
                var red=GlowShape("Red beacon",new Vector3(-.18f,.055f,0),new Vector3(.22f,.08f,.16f),crimson,.78f,parent:lightBar);
                var blue=GlowShape("Blue beacon",new Vector3(.18f,.055f,0),new Vector3(.22f,.08f,.16f),new Color(.15f,.52f,.95f),.78f,parent:lightBar);
                var crowd=Crowd(4);
                float aisleZ=-layout.d*.5f+2.75f;
                var spots=ClearLineup(new Vector3(-.8f,floorY,aisleZ),crowd.Length,1.1f);
                for(int i=0;i<crowd.Length;i++)
                {
                    crowd[i].localPosition=spots[i];
                    crowd[i].localRotation=Quaternion.identity;
                }
                return p=>{
                    float drive=Beat(p,0,.44f);
                    car.localPosition=Vector3.Lerp(carStart,carEnd,drive);
                    float spin=drive*460f;
                    foreach(var w in wheels)w.Set(spin);
                    bool flash=(int)(elapsed*6)%2==0;
                    SetGlow(red,flash?crimson:ink,flash?.78f:0f);
                    SetGlow(blue,!flash?new Color(.15f,.52f,.95f):ink,!flash?.78f:0f);
                    for(int i=0;i<crowd.Length;i++)
                        crowd[i].Find("rig/head").localRotation=Quaternion.Euler(18*Beat(p,.32f,.62f),0,0);
                    Blackout(Beat(p,.48f,.95f));
                    var focus=Vector3.Lerp(car.localPosition+Vector3.up*.9f,new Vector3(-1.0f,floorY+1.0f,-layout.d*.5f-1.0f),Beat(p,.36f,.82f));
                    CameraAt(focus,Mathf.Lerp(3.3f,6.0f,Beat(p,.25f,.95f)));
                };
            }

            // ── 5. giant（行业巨头）：中景看观光电梯沿外立面升至楼顶与公司招牌，创始人与团队立于真实楼顶平台俯瞰城市 ──
            Action<float> Tower()
            {
                var layout=office.active;
                bool multi=layout.floors>1 && layout.floor<0;
                float roofBase=layout.groundY+layout.floorHeight*layout.floors;
                float roofDeckY=roofBase+.09f;
                // Anchor directly onto the actual roof deck (matches helipad/roof_hvac base on L8).
                if(multi)
                {
                    var roofProp=office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name is "helipad" or "roof_hvac" or "roof_garden");
                    if(roofProp!=null)roofDeckY=roofProp.transform.position.y;
                }
                float terraceY=multi?roofDeckY:floorY;
                var used=new List<Bounds>();
                var bossWant=multi?new Vector3(-1.4f,terraceY,-2.4f):new Vector3(0,floorY,-layout.d*.5f+2.8f);
                var bossPos=ClearSpot(bossWant,.38f,.38f,1.82f,used);
                used.Add(new Bounds(bossPos+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f)));
                var boss=Actor(-1,bossPos);
                boss.localRotation=Quaternion.identity;
                var staff=Crowd(4);
                for(int i=0;i<staff.Length;i++)
                {
                    var want=bossPos+new Vector3((i-1.5f)*1.05f,0,-.95f);
                    var pos=ClearSpot(want,.38f,.38f,1.82f,used);
                    used.Add(new Bounds(pos+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f)));
                    staff[i].localPosition=pos;
                    staff[i].localRotation=Quaternion.identity;
                }
                var lift=office.lift;
                Vector3 origLiftPos=lift!=null?lift.localPosition:Vector3.zero;
                if(lift!=null)cleanup.Add(()=>{ if(lift)lift.localPosition=origLiftPos; });
                return p=>{
                    float climb=Beat(p,0,.72f);
                    if(lift!=null && multi)
                    {
                        var lp=origLiftPos;
                        lp.y=Mathf.Lerp(layout.groundY+layout.floorHeight*1.1f,layout.groundY+(layout.floors-1)*layout.floorHeight,climb);
                        lift.localPosition=lp;
                    }
                    boss.Find("rig/head").localRotation=Quaternion.Euler(-10*Beat(p,.35f,.75f),Mathf.Sin(p*3)*14,0);
                    // Medium shot framing BOTH the rising exterior glass elevator and the rooftop company sign from frame 0, then pulling back to the skyline.
                    Vector3 startFocus=multi
                        ? new Vector3(2.2f,Mathf.Lerp(roofBase*.62f,roofBase*.74f,Beat(p,0,.45f)),-.4f)
                        : bossPos+Vector3.up;
                    Vector3 endFocus=multi?new Vector3(0,roofBase*.58f,0):new Vector3(0,layout.groundY+4f,0);
                    var focus=Vector3.Lerp(startFocus,endFocus,Beat(p,.42f,1f));
                    float size=multi
                        ? Mathf.Lerp(14.8f,Mathf.Max(22f,roofBase*.80f),Beat(p,.28f,1f))
                        : Mathf.Lerp(3.5f,20f,Beat(p,.32f,1f));
                    CameraAt(focus,size,Mathf.Lerp(6f,24f,p));
                };
            }

            // ── 6. agi_good（对齐成功）：真实机柜灯带柔和转暖金 + 透明暖金光圈沿地板/街道扩散 + 城市微染金光 ──
            Action<float> AlignmentDawn()
            {
                var layout=office.active;
                var cluster=MachineRoomCenter();
                var aisleFocus=new Vector3(Mathf.Min(cluster.x-4.2f,2.6f),floorY,-layout.d*.5f+2.9f);
                var bossPos=ClearSpot(aisleFocus,.38f,.38f,1.82f);
                var boss=Actor(-1,bossPos);
                var lookDir=cluster-bossPos; lookDir.y=0;
                if(lookDir.sqrMagnitude>1e-4f)boss.localRotation=Quaternion.LookRotation(-lookDir);
                var crowd=Crowd(4);
                var bossUsed=new List<Bounds>{new Bounds(bossPos+Vector3.up*.9f,new Vector3(.85f,1.82f,.85f))};
                var spots=ClearLineup(bossPos+new Vector3(-2.6f,0,-.35f),crowd.Length,1.05f,extraUsed:bossUsed);
                for(int i=0;i<crowd.Length;i++)
                {
                    crowd[i].localPosition=spots[i];
                    var d=cluster-spots[i]; d.y=0;
                    if(d.sqrMagnitude>1e-4f)crowd[i].localRotation=Quaternion.LookRotation(-d);
                }
                // Warm low-blue golden light positioned forward & low of the racks so it warms the floor/racks without clipping the white back wall.
                var light=AddLight("Cluster dawn light",cluster+new Vector3(-1.5f,1.35f,-2.2f),richGold,.65f,11f);
                // Two staggered translucent golden gradient ripple rings hovering cleanly above floorY so they glow visibly inside on frames 0-1 and expand across the street.
                var ringTex=MakeRingTexture();
                var ringMatA=MakeTransparentGlowMaterial(ringTex,richGold,.36f);
                var ringMatB=MakeTransparentGlowMaterial(ringTex,warmGold,.30f);
                Transform MakeRing(string name,Material mat,float yPos)
                {
                    var q=GameObject.CreatePrimitive(PrimitiveType.Quad);
                    StripCollider(q);
                    q.name=name;
                    q.transform.SetParent(set,false);
                    q.transform.localPosition=new Vector3(cluster.x,yPos,cluster.z);
                    q.transform.localRotation=Quaternion.Euler(90,0,0);
                    q.transform.localScale=Vector3.one*6f;
                    var r=q.GetComponent<Renderer>();
                    r.sharedMaterial=mat;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    r.receiveShadows=false;
                    return q.transform;
                }
                var ringA=MakeRing("FxGlowRingA",ringMatA,floorY+.018f);
                var ringB=MakeRing("FxGlowRingB",ringMatB,floorY+.028f);
                var dawnStart=new Color(.74f,.64f,.26f);
                return p=>{
                    float warm=Beat(p,0f,.34f);
                    float surge=Beat(p,.08f,.96f);
                    var col=Color.Lerp(dawnStart,richGold,warm);
                    float lampPower=Mathf.Lerp(.58f,.78f,warm);
                    TintLamps(col,lampPower);
                    TintFurnace(col,lampPower,Mathf.Lerp(.75f,1.45f,warm));
                    light.color=col;
                    light.intensity=Mathf.Lerp(.65f,1.35f,warm);
                    light.range=Mathf.Lerp(9.5f,16f,surge);
                    // Early warm-amber sunrise color temperature (reduces blue channel on white walls so clippedWhite stays well below 3%).
                    float skyWarm=Beat(p,.02f,.55f);
                    if(hadSun && sunLight!=null)
                    {
                        sunLight.color=Color.Lerp(origSunColor,new Color(1f,.80f,.44f),skyWarm*.78f);
                        sunLight.intensity=origSunIntensity*(1f+skyWarm*.02f);
                    }
                    RenderSettings.ambientSkyColor=Color.Lerp(origAmbSky,new Color(.56f,.47f,.32f),skyWarm*.72f);
                    RenderSettings.ambientEquatorColor=Color.Lerp(origAmbEq,new Color(.48f,.38f,.23f),skyWarm*.72f);
                    RenderSettings.ambientGroundColor=Color.Lerp(origAmbGnd,new Color(.32f,.24f,.15f),skyWarm*.65f);
                    // Expanding translucent warm-gold gradient rings visible right from frame 0 on the office floor, then sweeping over the streets.
                    float rA=Mathf.Lerp(6.2f,56f,surge);
                    ringA.localScale=new Vector3(rA,rA,1f);
                    float alphaA=Mathf.Lerp(.68f,.96f,Beat(p,0f,.32f))*Mathf.Lerp(1f,.62f,Beat(p,.78f,1f));
                    ringMatA.SetColor("_BaseColor",new Color(richGold.r,richGold.g,richGold.b,alphaA));
                    ringMatA.SetColor("_EmissionColor",richGold*(.38f*alphaA));
                    float surgeB=Beat(p,.18f,1f);
                    float rB=Mathf.Lerp(4.2f,42f,surgeB);
                    ringB.gameObject.SetActive(p>.16f);
                    ringB.localScale=new Vector3(rB,rB,1f);
                    float alphaB=Mathf.Lerp(.45f,.86f,Beat(p,.18f,.44f))*Mathf.Lerp(1f,.58f,Beat(p,.84f,1f));
                    ringMatB.SetColor("_BaseColor",new Color(warmGold.r,warmGold.g,warmGold.b,alphaB));
                    ringMatB.SetColor("_EmissionColor",richGold*(.32f*alphaB));
                    boss.Find("rig/head").localRotation=Quaternion.Euler(-14*Beat(p,.28f,.65f),0,0);
                    var focus=Vector3.Lerp(cluster+new Vector3(-1.4f,1.0f,-1.2f),new Vector3(0,layout.groundY+3.5f,layout.d*.15f),Beat(p,.38f,1f));
                    CameraAt(focus,Mathf.Lerp(3.8f,21f,Beat(p,.34f,1f)),p*22f);
                };
            }

            // ── 7. agi_bad（它先把你优化了）：真实机柜变红 + 办公桌已有显示器逐个亮红 + 搬家工人把创始人真实工位搬出门 ──
            Action<float> OptimizedOut()
            {
                var layout=office.active;
                RealDoorPos(out float doorZ);
                var cluster=MachineRoomCenter();
                var redLight=AddLight("Alert light",cluster+Vector3.up*2.3f,aqua,.9f,16f);
                // Pick an existing front-row desk_set (without a desk_lamp sitting on it) & its paired office_chair to haul out the real doorway.
                var lampPositions=office.props.Where(p=>p && p.activeInHierarchy && p.name=="desk_lamp")
                    .Select(p=>new Vector2(p.transform.position.x,p.transform.position.z)).ToList();
                bool HasLamp(GameObject d)=>lampPositions.Any(lp=>Vector2.Distance(lp,new Vector2(d.transform.position.x,d.transform.position.z))<.9f);
                var founderDesk=office.props
                    .Where(p=>p && p.activeInHierarchy && p.name=="desk_set")
                    .OrderBy(p=>HasLamp(p)?1:0).ThenBy(p=>p.transform.position.z).ThenBy(p=>Mathf.Abs(p.transform.position.x-(-3.6f)))
                    .FirstOrDefault();
                GameObject? founderChair=null;
                if(founderDesk!=null)
                {
                    founderChair=office.props
                        .Where(p=>p && p.activeInHierarchy && p.name=="office_chair")
                        .OrderBy(p=>Vector3.Distance(p.transform.position,founderDesk.transform.position))
                        .FirstOrDefault();
                }
                var skipDesks=new HashSet<Transform>();
                Vector3 deskHome=Vector3.zero, chairHome=Vector3.zero;
                Quaternion deskRot=Quaternion.identity, chairRot=Quaternion.identity;
                if(founderDesk!=null)
                {
                    deskHome=founderDesk.transform.localPosition; deskRot=founderDesk.transform.localRotation;
                    ignoredProps.Add(founderDesk.transform);
                    movedProps.Add(founderDesk.transform);
                    cleanup.Add(()=>{ if(founderDesk){founderDesk.transform.localPosition=deskHome;founderDesk.transform.localRotation=deskRot;} });
                }
                if(founderChair!=null)
                {
                    var fc=office.FindChairFor(founderChair.transform);
                    if(fc!=null)fc.EndingOverride=true;
                    chairHome=founderChair.transform.localPosition; chairRot=founderChair.transform.localRotation;
                    ignoredProps.Add(founderChair.transform);
                    movedProps.Add(founderChair.transform);
                    cleanup.Add(()=>{ if(founderChair){founderChair.transform.localPosition=chairHome;founderChair.transform.localRotation=chairRot;} });
                }
                // Refresh obstacle list now that founder's desk/chair are excluded from static obstacles.
                obstacles.Clear();
                obstacles.AddRange(office.EndingSceneObstacles(ignoredProps));
                // Light up every existing desk monitor across the office sequentially.
                var screens=AttachDeskMonitorAlerts(skipDesks);
                muteExtraFx.Add(muted=>{ if(muted)foreach(var s in screens)s(false); });
                var deskAisle=ClearSpot(new Vector3(founderDesk?deskHome.x+2.0f:-3.2f,floorY,-layout.d*.5f+3.0f),.38f,.38f,1.82f);
                var boss=Actor(-1,deskAisle);
                boss.localRotation=Quaternion.Euler(0,65,0);
                // Two ops movers enter through the real doorway, lift founder's desk & chair, and carry them out.
                var doorInside=new Vector3(-layout.w*.5f+1.05f,floorY,doorZ);
                var doorThreshold=new Vector3(-layout.w*.5f,floorY,doorZ);
                var sidewalkDesk=new Vector3(-layout.w*.5f-2.0f,layout.groundY+.14f,doorZ);
                var mover1Start=new Vector3(-layout.w*.5f+1.1f,floorY,doorZ);
                var mover2Start=new Vector3(-layout.w*.5f-.6f,layout.groundY,doorZ);
                var mover1Grab=ClearSpot(new Vector3(founderDesk?deskHome.x:-5.5f,floorY,founderDesk?deskHome.z-.95f:-3.2f),.38f,.38f,1.82f,
                    new List<Bounds>{new Bounds(boss.localPosition+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f))});
                var mover2Grab=ClearSpot(mover1Grab+new Vector3(1.1f,0,-.15f),.38f,.38f,1.82f,
                    new List<Bounds>{
                        new Bounds(boss.localPosition+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f)),
                        new Bounds(mover1Grab+Vector3.up*.9f,new Vector3(.8f,1.82f,.8f))
                    });
                var mover1=Actor(0,mover1Start,fixedRole:"ops");
                var mover2=Actor(1,mover2Start,fixedRole:"ops");
                var deskCarryPosMid=new Vector3(-layout.w*.5f+.40f,floorY+.14f,doorZ);
                var chairCarryMid=ClearSpot(new Vector3(-4.5f,floorY+.16f,-layout.d*.5f+2.85f),.38f,.38f,1.2f);
                return p=>{
                    float alert=Beat(p,.04f,.30f);
                    var col=Color.Lerp(aqua,crimson,alert);
                    float power=Mathf.Lerp(.45f,.76f,alert);
                    TintLamps(col,power);
                    TintFurnace(col,power,Mathf.Lerp(.8f,2.4f,alert));
                    redLight.color=col;
                    redLight.intensity=Mathf.Lerp(.8f,2.5f,alert);
                    // Existing desk monitors light up red one-by-one across the office.
                    for(int i=0;i<screens.Count;i++)
                    {
                        float tOn=.08f+.42f*i/Mathf.Max(1,screens.Count);
                        screens[i](p>=tOn);
                    }
                    if(p<.42f)
                    {
                        // Phase 1: Movers walk from doorway toward founder's workstation.
                        float approach=Beat(p,.05f,.40f);
                        Walk(mover1,mover1Start,mover1Grab,approach,elapsed);
                        Walk(mover2,mover2Start,mover2Grab,approach,elapsed+1.2f);
                        if(founderDesk){founderDesk.transform.localPosition=deskHome;founderDesk.transform.localRotation=deskRot;}
                        if(founderChair){founderChair.transform.localPosition=chairHome;founderChair.transform.localRotation=chairRot;}
                    }
                    else
                    {
                        // Phase 2: Mover 1 carries the desk through the doorway; Mover 2 carries the chair right behind.
                        float haul=Beat(p,.42f,.98f);
                        float midT=Mathf.Clamp01(haul/.41f);
                        float endT=Mathf.Clamp01((haul-.41f)/.59f);
                        if(founderDesk!=null)
                        {
                            var dPos=haul<=.41f
                                ? new Vector3(Mathf.Lerp(deskHome.x,deskCarryPosMid.x,midT),deskCarryPosMid.y,Mathf.Lerp(deskHome.z,deskCarryPosMid.z,Mathf.SmoothStep(0,1,midT)))
                                : Vector3.Lerp(deskCarryPosMid,sidewalkDesk,endT);
                            founderDesk.transform.localPosition=dPos;
                            founderDesk.transform.localRotation=Quaternion.identity;
                            // Mover 1 stands right behind the desk pushing/carrying it out (zero overlap).
                            mover1.localPosition=new Vector3(dPos.x+1.16f,dPos.x<-layout.w*.5f-.3f?layout.groundY:floorY,dPos.z);
                            mover1.localRotation=Quaternion.Euler(0,90,0);
                            float swing=haul<1?Mathf.Sin(elapsed*11)*24:0;
                            mover1.Find("rig/leg_l").localRotation=Quaternion.Euler(swing,0,0);
                            mover1.Find("rig/leg_r").localRotation=Quaternion.Euler(-swing,0,0);
                        }
                        if(founderChair!=null)
                        {
                            var chairEnd=new Vector3(-layout.w*.5f+.25f,floorY+.16f,doorZ);
                            var cPos=haul<=.41f
                                ? Vector3.Lerp(chairHome+Vector3.up*.16f,chairCarryMid,midT)
                                : Vector3.Lerp(chairCarryMid,chairEnd,endT);
                            founderChair.transform.localPosition=cPos;
                            founderChair.transform.localRotation=Quaternion.identity;
                            mover2.localPosition=new Vector3(cPos.x+.80f,floorY,cPos.z);
                            mover2.localRotation=Quaternion.Euler(0,90,0);
                            float swing=haul<1?Mathf.Sin((elapsed+1)*11)*24:0;
                            mover2.Find("rig/leg_l").localRotation=Quaternion.Euler(swing,0,0);
                            mover2.Find("rig/leg_r").localRotation=Quaternion.Euler(-swing,0,0);
                        }
                        mover1.Find("rig/arm_l").localRotation=Quaternion.Euler(58,0,0);
                        mover1.Find("rig/arm_r").localRotation=Quaternion.Euler(58,0,0);
                        mover2.Find("rig/arm_l").localRotation=Quaternion.Euler(58,0,0);
                        mover2.Find("rig/arm_r").localRotation=Quaternion.Euler(58,0,0);
                    }
                    boss.Find("rig/head").localRotation=Quaternion.Euler(0,Mathf.Lerp(-15,35,Beat(p,.42f,.95f)),0);
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(46*Beat(p,.52f,.82f),0,15);
                    var camStart=new Vector3((cluster.x+deskAisle.x)*.45f,floorY+1.0f,1.2f);
                    var camEnd=new Vector3(-layout.w*.5f+1.8f,floorY+.9f,doorZ+.4f);
                    CameraAt(Vector3.Lerp(camStart,camEnd,Beat(p,.32f,.92f)),Mathf.Lerp(5.4f,4.5f,Beat(p,.30f,.90f)));
                };
            }

            // ── 8. acquired（卖身巨头）：楼外立面门头两块大字招牌合并为一块（收购方戏仿名+本公司名）+ 600页合同厚纸堆落在会议桌上 ──
            Action<float> BuyoutContract()
            {
                var layout=office.active;
                // Exterior parapet sign location (matching src/scene3a/office.js buildSign)
                bool multi=layout.floors>1 && layout.floor<0;
                float parapetY=multi?layout.groundY+layout.floors*layout.floorHeight:layout.groundY+layout.h;
                float signZ=multi?layout.d*.5f-.68f:layout.d*.5f-.08f;
                float signCenterX=multi?-layout.w*.12f:-layout.w*.5f+6.1f;
                var signBase=new Vector3(signCenterX,parapetY,signZ);
                var font=SignFont();
                // Two generous side-by-side exterior roof signs with large legible titles, sliding horizontally to merge into one.
                var signStartup=BuildParapetSign("Startup parapet sign",signBase+Vector3.left*2.45f,4.2f,1.65f,
                    new Color(.82f,.80f,.74f),new Color(.88f,.38f,.24f),ink,companyName,font);
                var signAcquirer=BuildParapetSign("Acquirer parapet sign",signBase+Vector3.right*2.45f,4.2f,1.65f,
                    new Color(.11f,.16f,.24f),aqua,new Color(.86f,.86f,.82f),acquirerName,font);
                var signMerged=BuildParapetSign("Merged parapet sign",signBase,8.6f,1.80f,
                    new Color(.10f,.15f,.23f),aqua,new Color(.88f,.87f,.83f),$"{acquirerName} · {companyName}",font);
                signMerged.gameObject.SetActive(false);

                // Find the real meeting table (inside glass_room on L4, or meeting_table / tea_table on other levels).
                var meetingObj=office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="meeting_table")
                    ?? office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="glass_room")
                    ?? office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="tea_table");
                Vector3 tablePos;
                float tableTop;
                if(meetingObj!=null)
                {
                    tablePos=meetingObj.transform.position;
                    tableTop=meetingObj.name=="tea_table"?tablePos.y+.68f:tablePos.y+.78f;
                }
                else
                {
                    tablePos=ClearSpot(new Vector3(0,floorY,-layout.d*.5f+2.8f),1.4f,1.2f,.9f);
                    Prop("meeting_table",set,tablePos,Quaternion.identity,.85f);
                    tableTop=tablePos.y+.78f;
                }
                // Founder and acquirer stand cleanly at opposite ends of the meeting table (clear of chairs & walls).
                var bossPos=ClearSpot(new Vector3(tablePos.x-1.58f,floorY,tablePos.z),.34f,.34f,1.82f);
                var buyerPos=ClearSpot(new Vector3(tablePos.x+1.58f,floorY,tablePos.z),.34f,.34f,1.82f,
                    new List<Bounds>{new Bounds(bossPos+Vector3.up*.9f,new Vector3(.75f,1.82f,.75f))});
                var boss=Actor(-1,bossPos);
                boss.localRotation=Quaternion.Euler(0,-90,0);
                var buyer=Actor(0,buyerPos,fixedRole:"biz");
                buyer.localRotation=Quaternion.Euler(0,90,0);

                // 600-page contract: prominent double stack of thick bound legal volumes resting solidly on the meeting table.
                var contract=Child("Contract stack",set).transform;
                contract.localPosition=new Vector3(tablePos.x+.12f,tableTop,tablePos.z);
                var coverBlue=new Color(.14f,.22f,.34f);
                var tabRed=new Color(.82f,.22f,.18f);
                var volumes=new Transform[6];
                for(int i=0;i<6;i++)
                {
                    var vol=Child("Volume "+i,contract).transform;
                    vol.localPosition=new Vector3(0,i*.096f,-.03f);
                    vol.localRotation=Quaternion.Euler(0,(i%2==0?-1:1)*2.5f,0);
                    Shape("CoverBot",new Vector3(0,.006f,0),new Vector3(.60f,.012f,.45f),coverBlue,parent:vol);
                    Shape("Pages",new Vector3(0,.048f,0),new Vector3(.56f,.076f,.42f),paper,parent:vol);
                    Shape("CoverTop",new Vector3(0,.090f,0),new Vector3(.60f,.012f,.45f),coverBlue,parent:vol);
                    Shape("Spine",new Vector3(-.29f,.048f,0),new Vector3(.028f,.094f,.45f),ink,parent:vol);
                    Shape("TabRight",new Vector3(.305f,.048f,(i%3-1)*.11f),new Vector3(.07f,.020f,.075f),i%2==0?gold:tabRed,parent:vol);
                    Shape("TabFront",new Vector3((i%3-1)*.13f,.048f,-.235f),new Vector3(.08f,.020f,.06f),i%2==0?tabRed:gold,parent:vol);
                    if(i==5)Shape("WaxSeal",new Vector3(.10f,.102f,-.06f),new Vector3(.14f,.012f,.14f),tabRed,PrimitiveType.Cylinder,vol);
                    volumes[i]=vol;
                }
                // Secondary adjacent annex stack (3 thick bound volumes) so the 600-page pile reads unmistakably on the tabletop.
                var annex=new Transform[3];
                for(int j=0;j<3;j++)
                {
                    var vol=Child("Annex "+j,contract).transform;
                    vol.localPosition=new Vector3(.52f,j*.096f,.05f);
                    vol.localRotation=Quaternion.Euler(0,7f-j*3f,0);
                    Shape("CoverBot",new Vector3(0,.006f,0),new Vector3(.44f,.012f,.36f),coverBlue,parent:vol);
                    Shape("Pages",new Vector3(0,.048f,0),new Vector3(.41f,.076f,.33f),paper,parent:vol);
                    Shape("CoverTop",new Vector3(0,.090f,0),new Vector3(.44f,.012f,.36f),coverBlue,parent:vol);
                    Shape("Tab",new Vector3(.22f,.048f,(j-1)*.08f),new Vector3(.06f,.018f,.065f),j==1?tabRed:gold,parent:vol);
                    annex[j]=vol;
                }
                // Signing sheet resting flat on the tabletop in front of the founder with visible ink lines & red seal.
                var sheet=Child("Signing sheet",set).transform;
                sheet.localPosition=new Vector3(tablePos.x-.64f,tableTop,tablePos.z-.02f);
                Shape("Sheet",new Vector3(0,.008f,0),new Vector3(.34f,.016f,.26f),paper,parent:sheet);
                Shape("SigLine",new Vector3(0,.018f,-.05f),new Vector3(.22f,.005f,.014f),ink,parent:sheet);
                Shape("Stamp",new Vector3(.09f,.020f,-.05f),new Vector3(.055f,.008f,.055f),tabRed,PrimitiveType.Cylinder,sheet);

                return p=>{
                    // Phase 1 (p 0..0.30): Two exterior parapet signs slide together and merge cleanly by frame 1 (p=0.333).
                    float slide=Beat(p,.08f,.30f);
                    bool merged=p>=.30f;
                    signStartup.gameObject.SetActive(!merged);
                    signAcquirer.gameObject.SetActive(!merged);
                    float sep=Mathf.Lerp(2.48f,2.24f,slide);
                    signStartup.localPosition=signBase+Vector3.left*sep;
                    signAcquirer.localPosition=signBase+Vector3.right*sep;
                    signMerged.gameObject.SetActive(merged);
                    float mergePop=Beat(p,.30f,.44f);
                    signMerged.localScale=new Vector3(Mathf.Lerp(.92f,1f,mergePop),1f,1f);
                    // Phase 2: 600-page volumes stack cleanly onto the meeting table (clearly visible in frames 2 & 3).
                    int visibleVols=Mathf.Clamp(2+Mathf.FloorToInt(Beat(p,.20f,.72f)*4.99f),2,6);
                    for(int i=0;i<volumes.Length;i++)
                    {
                        bool show=i<visibleVols;
                        volumes[i].gameObject.SetActive(show);
                        if(!show)continue;
                        float volAppear=Beat(p,.18f+i*.09f,.28f+i*.09f);
                        float xOff=Mathf.Lerp(.28f,0f,volAppear);
                        volumes[i].localPosition=new Vector3(xOff,i*.096f,-.03f);
                    }
                    int visibleAnnex=Mathf.Clamp(1+Mathf.FloorToInt(Beat(p,.36f,.78f)*2.99f),1,3);
                    for(int j=0;j<annex.Length;j++)
                        annex[j].gameObject.SetActive(j<visibleAnnex);
                    float signGesture=Beat(p,.66f,.95f);
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(48*signGesture+8*Mathf.Sin(elapsed*12)*signGesture,0,0);
                    buyer.Find("rig/head").localRotation=Quaternion.Euler(14*Mathf.Sin(signGesture*Mathf.PI),0,0);
                    // Frames 0-1 show exterior parapet signs close up; frames 2-3 pan & orbit (-36 deg) clear of the glass-room TV & street lamp to frame the 600-page contract pile.
                    float pan=Beat(p,.40f,.64f);
                    var signFocus=signBase+new Vector3(0,1.32f,-.75f);
                    var tableFocus=tablePos+new Vector3(.05f,.98f,0);
                    CameraAt(Vector3.Lerp(signFocus,tableFocus,pan),Mathf.Lerp(4.05f,2.50f,pan),Mathf.Lerp(0f,-36f,pan));
                };
            }

            // ── 9. sellout（带资跑路）：真实车辆停在后门外路边，创始人从真实门走出上车开走；员工手里小手机屏亮起 ──
            Action<float> BackdoorExit()
            {
                var layout=office.active;
                PauseRingTraffic();
                RealDoorPos(out float doorZ);
                float roadX=-layout.w*.5f-4.8f; // Real inner street lane outside the left exit door
                var carStart=new Vector3(roadX,0f,doorZ);
                var carEnd=new Vector3(roadX,0f,doorZ+9.5f);
                var (car,wheels)=SpawnVehicle(new[]{"car_suv","car_sedan"},carStart,Quaternion.Euler(0,180,0));
                var bossStart=ClearSpot(new Vector3(-layout.w*.5f+1.3f,floorY,doorZ),.36f,.36f,1.82f);
                var bossDoor=new Vector3(-layout.w*.5f-.1f,floorY,doorZ);
                var bossCurb=new Vector3(-layout.w*.5f-2.6f,layout.groundY,doorZ);
                var bossCarDoor=new Vector3(roadX+1.25f,0f,doorZ);
                var bossPath=new[]{bossStart,bossDoor,bossCurb,bossCarDoor};
                var boss=Actor(-1,bossStart);
                // Small tidy briefcase carried in founder's hand.
                Shape("Briefcase",new Vector3(.26f,.52f,-.10f),new Vector3(.10f,.28f,.38f),new Color(.20f,.14f,.10f),parent:boss);

                // Staff stand in the wide clear office aisle; small glowing phone screens light up in their hands.
                var staff=Crowd(4);
                if(staff.Length==0)
                    staff=new[]{"eng","res","ops"}.Select((role,i)=>Actor(i,new Vector3(0,floorY,0),fixedRole:role)).ToArray();
                var officeCenter=new Vector3(-.8f,floorY,-layout.d*.5f+2.85f);
                var staffSpots=ClearLineup(officeCenter,staff.Length,1.15f);
                var phones=new List<(Renderer screen,Renderer pingDot,Transform holder)>();
                for(int i=0;i<staff.Length;i++)
                {
                    staff[i].localPosition=staffSpots[i];
                    staff[i].localRotation=Quaternion.Euler(0,-14,0);
                    // Small realistic handheld smartphone (NO giant floating geometry!).
                    var handPhone=Child("Phone",staff[i]).transform;
                    handPhone.localPosition=new Vector3(.15f,.92f,-.32f);
                    handPhone.localRotation=Quaternion.Euler(22,0,0);
                    Shape("Phone body",Vector3.zero,new Vector3(.095f,.165f,.018f),ink,parent:handPhone);
                    var scr=GlowShape("Phone screen",new Vector3(0,0,-.012f),new Vector3(.078f,.135f,.006f),ink,0f,parent:handPhone);
                    var dot=GlowShape("Ping dot",new Vector3(0,.15f,-.01f),new Vector3(.055f,.055f,.012f),warmGold,0f,PrimitiveType.Sphere,handPhone);
                    dot.gameObject.SetActive(false);
                    phones.Add((scr,dot,staff[i]));
                }
                return p=>{
                    float walk=Beat(p,.04f,.38f);
                    WalkPath(boss,bossPath,walk,elapsed);
                    boss.gameObject.SetActive(p<.42f);
                    float drive=Beat(p,.44f,.86f);
                    float d2=drive*drive;
                    car.localPosition=Vector3.Lerp(carStart,carEnd,d2);
                    foreach(var w in wheels)w.Set(d2*540f);
                    bool ping=p>=.58f;
                    float pop=Beat(p,.58f,.74f);
                    foreach(var (scr,dot,holder) in phones)
                    {
                        SetGlow(scr,ping?new Color(.88f,.92f,.96f):ink,ping?.72f:0f);
                        dot.gameObject.SetActive(ping);
                        dot.transform.localScale=Vector3.one*.055f*Mathf.Lerp(.3f,1f,pop);
                        SetGlow(dot,warmGold,ping?.75f:0f);
                        holder.Find("rig/head").localRotation=Quaternion.Euler(24*pop,0,0);
                        holder.Find("rig/arm_r").localRotation=Quaternion.Euler(58*pop,0,-12*pop);
                    }
                    var exitFocus=Vector3.Lerp(new Vector3(-layout.w*.5f-2.4f,floorY+.8f,doorZ),car.localPosition+Vector3.up*.9f,Beat(p,.28f,.50f));
                    var staffFocus=officeCenter+Vector3.up*.95f;
                    CameraAt(Vector3.Lerp(exitFocus,staffFocus,Beat(p,.48f,.74f)),Mathf.Lerp(3.9f,2.9f,Beat(p,.50f,.80f)));
                };
            }

            Vector3[] SafePath(Vector3 start,Vector3 end,List<Bounds>? midUsed=null)
            {
                var mid=Vector3.Lerp(start,end,.5f);
                var b=new Bounds(new Vector3(mid.x,mid.y+.91f,mid.z),new Vector3(.82f,1.82f,.82f));
                bool blocked=!IsClearOfObstacles(b,obstacles,.04f);
                if(!blocked && midUsed!=null)foreach(var u in midUsed)if(Overlaps3D(b,u,.05f)){blocked=true;break;}
                if(!blocked)
                {
                    midUsed?.Add(b);
                    return new[]{start,end};
                }
                var safeMid=ClearSpot(mid,.41f,.41f,1.82f,midUsed);
                midUsed?.Add(new Bounds(new Vector3(safeMid.x,safeMid.y+.91f,safeMid.z),new Vector3(.82f,1.82f,.82f)));
                return new[]{start,safeMid,end};
            }

            Vector3 ClearSpotStrict(Vector3 preferred,float halfX,float halfZ,float height,List<Bounds>? extraUsed=null)
            {
                bool Free(Vector3 p)
                {
                    var b=new Bounds(new Vector3(p.x,p.y+height*.5f,p.z),new Vector3(halfX*2,height,halfZ*2));
                    if(!IsClearOfObstacles(b,obstacles,0f))return false;
                    if(extraUsed!=null)foreach(var u in extraUsed)if(Overlaps3D(b,u,0f))return false;
                    return true;
                }
                if(Free(preferred))return preferred;
                for(int ring=1;ring<=24;ring++)
                {
                    float r=ring*.28f;
                    int steps=Mathf.Max(8,ring*8);
                    for(int s=0;s<steps;s++)
                    {
                        float a=s*Mathf.PI*2/steps;
                        var cand=new Vector3(preferred.x+Mathf.Cos(a)*r,preferred.y,preferred.z+Mathf.Sin(a)*r);
                        if(Free(cand))return cand;
                    }
                }
                return ClearSpot(preferred,halfX,halfZ,height,extraUsed);
            }

            bool SegmentClear(Vector3 a,Vector3 b,float halfExtent,float height=1.84f)
            {
                float d=Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z));
                int steps=Mathf.Max(1,Mathf.CeilToInt(d/.14f));
                for(int i=0;i<=steps;i++)
                {
                    var p=Vector3.Lerp(a,b,(float)i/steps);
                    var box=new Bounds(new Vector3(p.x,p.y+height*.5f,p.z),new Vector3(halfExtent*2,height,halfExtent*2));
                    if(!IsClearOfObstacles(box,obstacles,0f))return false;
                }
                return true;
            }

            Vector3[] FindClearPath(Vector3 start,Vector3 end,float halfExtent=.42f)
            {
                var layout=office.active;
                float hw=layout.w*.5f, hd=layout.d*.5f;
                float[] radii={halfExtent,Mathf.Min(halfExtent,.38f),Mathf.Min(halfExtent,.35f)};
                foreach(float r in radii)
                {
                    if(SegmentClear(start,end,r))return new[]{start,end};
                    const float step=.16f;
                    float minX=Mathf.Min(start.x,end.x)-3.2f, maxX=Mathf.Max(start.x,end.x)+3.2f;
                    float minZ=Mathf.Min(start.z,end.z)-3.2f, maxZ=Mathf.Max(start.z,end.z)+3.2f;
                    int w=Mathf.CeilToInt((maxX-minX)/step)+1;
                    int h=Mathf.CeilToInt((maxZ-minZ)/step)+1;
                    int total=w*h;
                    if(total>20000)continue;
                    int Ix(float x)=>Mathf.Clamp(Mathf.RoundToInt((x-minX)/step),0,w-1);
                    int Iz(float z)=>Mathf.Clamp(Mathf.RoundToInt((z-minZ)/step),0,h-1);
                    int sx=Ix(start.x), sz=Iz(start.z), ex=Ix(end.x), ez=Iz(end.z);
                    float yMid=Mathf.Min(start.y,end.y);
                    var dist=new float[total];
                    var prev=new int[total];
                    for(int i=0;i<total;i++){dist[i]=1e9f;prev[i]=-1;}
                    int startIdx=sz*w+sx, endIdx=ez*w+ex;
                    dist[startIdx]=0f;
                    var open=new List<(float d,int idx)>{(0f,startIdx)};
                    int[] dx={1,-1,0,0,1,-1,1,-1};
                    int[] dz={0,0,1,-1,1,1,-1,-1};
                    float[] dw={1f,1f,1f,1f,1.4142f,1.4142f,1.4142f,1.4142f};
                    while(open.Count>0)
                    {
                        int bi=0;
                        for(int i=1;i<open.Count;i++)if(open[i].d<open[bi].d)bi=i;
                        var cur=open[bi];
                        open[bi]=open[open.Count-1];
                        open.RemoveAt(open.Count-1);
                        if(cur.d>dist[cur.idx]+1e-4f)continue;
                        if(cur.idx==endIdx)break;
                        int cx=cur.idx%w, cz=cur.idx/w;
                        for(int dir=0;dir<8;dir++)
                        {
                            int nx=cx+dx[dir], nz=cz+dz[dir];
                            if(nx<0 || nx>=w || nz<0 || nz>=h)continue;
                            int ni=nz*w+nx;
                            float nd=cur.d+dw[dir];
                            if(nd>=dist[ni])continue;
                            if(ni!=endIdx)
                            {
                                float wx=minX+nx*step, wz=minZ+nz*step;
                                var box=new Bounds(new Vector3(wx,yMid+.92f,wz),new Vector3(r*2,1.84f,r*2));
                                if(!IsClearOfObstacles(box,obstacles,0f))continue;
                            }
                            dist[ni]=nd;
                            prev[ni]=cur.idx;
                            open.Add((nd,ni));
                        }
                    }
                    if(prev[endIdx]==-1)continue;
                    var raw=new List<Vector3>();
                    for(int c=endIdx;c>=0;c=prev[c])
                    {
                        int cx=c%w, cz=c/w;
                        float wx=minX+cx*step, wz=minZ+cz*step;
                        bool outside=wx<-hw || wx>hw || wz<-hd || wz>hd;
                        raw.Add(new Vector3(wx,outside?layout.groundY:floorY,wz));
                    }
                    raw.Reverse();
                    raw[0]=start;
                    raw[raw.Count-1]=end;
                    var simp=new List<Vector3>{raw[0]};
                    int idx=0;
                    while(idx<raw.Count-1)
                    {
                        int best=idx+1;
                        for(int j=raw.Count-1;j>idx+1;j--)
                            if(SegmentClear(raw[idx],raw[j],r)){best=j;break;}
                        simp.Add(raw[best]);
                        idx=best;
                    }
                    return simp.ToArray();
                }
                return SafePath(start,end);
            }

            List<(GameObject desk,Action<bool> setOn)> AttachDeskMonitorSurface(Material onMat,HashSet<Transform>? skipDesks=null)
            {
                var controllers=new List<(GameObject desk,Action<bool> setOn)>();
                var desks=office.props.Where(p=>p && p.activeInHierarchy && p.name=="desk_set" && (skipDesks==null || !skipDesks.Contains(p.transform)))
                    .OrderByDescending(p=>p.transform.position.z).ThenBy(p=>p.transform.position.x).ToList();
                bool probed=false;
                Vector3 monCenter=new Vector3(0f,1.03f,-.06f);
                Vector2 monSize=new Vector2(.54f,.30f);
                foreach(var desk in desks)
                {
                    bool boundSlot=false;
                    foreach(var r in desk.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats=r.sharedMaterials;
                        for(int s=0;s<mats.Length;s++)
                        {
                            if(!mats[s])continue;
                            if(mats[s].name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0 &&
                               r.gameObject.name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0)continue;
                            var orig=mats[s];
                            var rr=r; int slot=s;
                            cleanup.Add(()=>{ if(!rr)return; var arr=rr.sharedMaterials; if(slot<arr.Length){arr[slot]=orig;rr.sharedMaterials=arr;} });
                            controllers.Add((desk,on=>{
                                if(!rr)return;
                                var arr=rr.sharedMaterials;
                                arr[slot]=on?onMat:orig;
                                rr.sharedMaterials=arr;
                                if(on)rr.SetPropertyBlock(null,slot);
                            }));
                            boundSlot=true;
                        }
                    }
                    if(boundSlot)continue;
                    if(!probed)
                    {
                        probed=true;
                        float minX=1e9f,maxX=-1e9f,minY=1e9f,maxY=-1e9f,minZ=1e9f;
                        bool any=false;
                        foreach(var mf in desk.GetComponentsInChildren<MeshFilter>())
                        {
                            if(mf.name.Contains("_LOD1") || mf.name.Contains("_LOD2"))continue;
                            var mesh=mf.sharedMesh;
                            if(!mesh || !mesh.isReadable)continue;
                            var m=desk.transform.worldToLocalMatrix*mf.transform.localToWorldMatrix;
                            var verts=mesh.vertices;
                            for(int v=0;v<verts.Length;v++)
                            {
                                var pt=m.MultiplyPoint3x4(verts[v]);
                                if(pt.y<.88f)continue;
                                any=true;
                                if(pt.x<minX)minX=pt.x; if(pt.x>maxX)maxX=pt.x;
                                if(pt.y<minY)minY=pt.y; if(pt.y>maxY)maxY=pt.y;
                                if(pt.z<minZ)minZ=pt.z;
                            }
                        }
                        if(any && maxX-minX>.25f && maxY-minY>.15f)
                        {
                            monCenter=new Vector3((minX+maxX)*.5f,(minY+maxY)*.5f,minZ-.014f);
                            monSize=new Vector2((maxX-minX)*.88f,(maxY-minY)*.82f);
                        }
                    }
                    var quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
                    StripCollider(quad);
                    quad.name="MonitorGlow";
                    quad.transform.SetParent(desk.transform,false);
                    quad.transform.localPosition=monCenter;
                    quad.transform.localRotation=Quaternion.identity;
                    quad.transform.localScale=new Vector3(monSize.x,monSize.y,1f);
                    var mr=quad.GetComponent<Renderer>();
                    mr.sharedMaterial=onMat;
                    mr.shadowCastingMode=ShadowCastingMode.Off;
                    quad.SetActive(false);
                    var qRef=quad;
                    cleanup.Add(()=>{ if(qRef)Remove(qRef); });
                    controllers.Add((desk,on=>{ if(qRef)qRef.SetActive(on); }));
                }
                return controllers;
            }

            List<Action<bool>> AttachTvWallSurface(Material onMat)
            {
                var controllers=new List<Action<bool>>();
                var tv=office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="tv_wall");
                if(!tv)return controllers;
                foreach(var r in tv.GetComponentsInChildren<Renderer>(true))
                {
                    var mats=r.sharedMaterials;
                    for(int s=0;s<mats.Length;s++)
                    {
                        if(!mats[s])continue;
                        if(mats[s].name!="M_tv_wall_Screen" &&
                           mats[s].name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0 &&
                           r.gameObject.name.IndexOf("screen",StringComparison.OrdinalIgnoreCase)<0)continue;
                        var orig=mats[s];
                        var rr=r; int slot=s;
                        cleanup.Add(()=>{ if(!rr)return; var arr=rr.sharedMaterials; if(slot<arr.Length){arr[slot]=orig;rr.sharedMaterials=arr;} rr.SetPropertyBlock(null,slot); });
                        controllers.Add(on=>{
                            if(!rr)return;
                            var arr=rr.sharedMaterials;
                            arr[slot]=on?onMat:orig;
                            rr.sharedMaterials=arr;
                            if(on)
                            {
                                office.block.Clear();
                                office.block.SetVector(MapST,new Vector4(1,1,0,0));
                                rr.SetPropertyBlock(office.block,slot);
                            }
                            else rr.SetPropertyBlock(null,slot);
                        });
                    }
                }
                return controllers;
            }

            Material MakeScreenMaterial(Texture2D tex,Color emissionTint)
            {
                var mat=new Material(surface);
                mat.SetTexture("_BaseMap",tex);
                mat.SetColor("_BaseColor",Color.white);
                mat.EnableKeyword("_EMISSION");
                mat.SetTexture("_EmissionMap",tex);
                mat.SetColor("_EmissionColor",emissionTint);
                ownedAssets.Add(mat);
                return mat;
            }

            Texture2D MakeWorkdayScreenTexture()
            {
                const int W=128, H=72;
                var tex=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var bg=new Color(.10f,.16f,.23f,1f);
                var bar=new Color(.16f,.25f,.35f,1f);
                var lineA=new Color(.24f,.66f,.68f,1f);
                var lineB=new Color(.82f,.62f,.24f,1f);
                var px=new Color[W*H];
                for(int y=0;y<H;y++)for(int x=0;x<W;x++)
                {
                    Color c=y>=H-12?bar:bg;
                    if(x>=10 && x<=44 && y>=14 && y<=H-18 && (y%7==0 || y%7==1))c=lineA;
                    if(x>=54 && x<=114 && y>=16 && y<=H-22 && ((x-54)%14<8) && y<16+(x-54)/2)c=lineB;
                    px[y*W+x]=c;
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }

            Texture2D MakeDustyScreenTexture(bool activePage)
            {
                const int W=128, H=72;
                var tex=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var bg=activePage?new Color(.19f,.20f,.21f,1f):new Color(.11f,.12f,.13f,1f);
                var dust=new Color(.34f,.35f,.34f,1f);
                var textCol=new Color(.52f,.53f,.50f,1f);
                var px=new Color[W*H];
                for(int y=0;y<H;y++)for(int x=0;x<W;x++)
                {
                    Color c=(y%9==0)?Color.Lerp(bg,dust,.22f):bg;
                    if(activePage)
                    {
                        if(y>=H-14 && y<=H-4 && x>=6 && x<=W-7)c=dust;
                        if((y>=40 && y<=44 && x>=14 && x<=90) || (y>=28 && y<=31 && x>=14 && x<=74) || (y>=18 && y<=21 && x>=14 && x<=58))c=textCol;
                    }
                    else if(x<4 || x>=W-4 || y<4 || y>=H-4) c=dust*.7f;
                    px[y*W+x]=c;
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }

            Texture2D MakeDustMoteTexture()
            {
                const int N=64;
                var tex=new Texture2D(N,N,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                var px=new Color[N*N];
                for(int y=0;y<N;y++)for(int x=0;x<N;x++)
                {
                    float u=(x+.5f)/N*2-1, v=(y+.5f)/N*2-1;
                    float r=Mathf.Sqrt(u*u+v*v);
                    float a=r>=1f?0f:Mathf.Pow(1f-r,1.8f)*.72f;
                    px[y*N+x]=new Color(.76f,.75f,.71f,a);
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }

            Texture2D MakeAppStoreTexture()
            {
                var tex=new Texture2D(256,144,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                ownedAssets.Add(tex);
                PaintAppStoreTexture(tex,0);
                return tex;
            }

            void PaintAppStoreTexture(Texture2D tex,int vanished)
            {
                const int W=256, H=144;
                var bg=new Color(.08f,.11f,.16f,1f);
                var header=new Color(.13f,.18f,.26f,1f);
                var emptySlot=new Color(.05f,.07f,.10f,1f);
                var emptyBorder=new Color(.18f,.22f,.28f,1f);
                var redOut=new Color(.88f,.18f,.16f,1f);
                var redBg=new Color(.22f,.05f,.05f,1f);
                Color[] palette={
                    new Color(.16f,.68f,.74f,1f), new Color(.88f,.44f,.24f,1f), new Color(.32f,.70f,.44f,1f), new Color(.56f,.42f,.86f,1f),
                    new Color(.88f,.66f,.20f,1f), new Color(.26f,.52f,.86f,1f), new Color(.82f,.32f,.52f,1f), new Color(.22f,.64f,.56f,1f),
                    new Color(.76f,.52f,.26f,1f), new Color(.40f,.64f,.86f,1f), new Color(.64f,.72f,.28f,1f), new Color(.72f,.36f,.78f,1f),
                };
                var px=new Color[W*H];
                for(int y=0;y<H;y++)for(int x=0;x<W;x++)
                {
                    Color c=y>=H-20?header:bg;
                    // Top status bar with takedown progress indicator
                    if(y>=H-13 && y<=H-8 && x>=14 && x<=242)
                    {
                        int fillX=14+(int)((242-14)*Mathf.Clamp01(vanished/12f));
                        c=x<=fillX?redOut:new Color(.20f,.28f,.38f,1f);
                    }
                    px[y*W+x]=c;
                }
                const int cols=4, rows=3, padX=22, padY=12, gapX=14, gapY=10;
                const int cellW=42, cellH=30;
                for(int r=0;r<rows;r++)for(int c=0;c<cols;c++)
                {
                    int idx=r*cols+c;
                    int x0=padX+c*(cellW+gapX);
                    int y0=H-22-padY-(r+1)*cellH-r*gapY;
                    bool gone=idx<vanished-1 || vanished>=12;
                    bool removing=vanished>0 && vanished<12 && idx==vanished-1;
                    Color iconCol=palette[idx%palette.Length];
                    for(int dy=0;dy<cellH;dy++)for(int dx=0;dx<cellW;dx++)
                    {
                        bool corner=(dx<3 || dx>=cellW-3) && (dy<3 || dy>=cellH-3);
                        if(corner)continue;
                        bool edge=dx<2 || dx>=cellW-2 || dy<2 || dy>=cellH-2;
                        Color outCol;
                        if(gone)
                        {
                            outCol=edge && ((dx+dy)%6<3)?emptyBorder:emptySlot;
                        }
                        else if(removing)
                        {
                            float u=(dx+.5f)/cellW, v=(dy+.5f)/cellH;
                            bool cross=Mathf.Abs(u-v)<.11f || Mathf.Abs(u-(1f-v))<.11f;
                            outCol=edge||cross?redOut:redBg;
                        }
                        else
                        {
                            // Vibrant app icon tile with contrasting inner glyph emblem
                            bool glyph=dx>=11 && dx<=cellW-12 && dy>=8 && dy<=cellH-9 &&
                                (((idx%3==0) && (dx<=17 || dy<=13)) ||
                                 ((idx%3==1) && Mathf.Abs(dx-cellW/2)+Mathf.Abs(dy-cellH/2)<=9) ||
                                 ((idx%3==2) && (dy>=12 && dy<=18 || dx>=18 && dx<=24)));
                            outCol=glyph?Color.Lerp(iconCol,new Color(.94f,.95f,.96f,1f),.62f):iconCol;
                        }
                        px[(y0+dy)*W+(x0+dx)]=outCol;
                    }
                }
                tex.SetPixels(px); tex.Apply(false,false);
            }

            Texture2D MakeTarpTexture()
            {
                const int W=128, H=128;
                var tex=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var baseCol=new Color(.42f,.45f,.47f,1f);
                var seamCol=new Color(.27f,.30f,.33f,1f);
                var sealRed=new Color(.76f,.16f,.14f,1f);
                var sealGold=new Color(.86f,.68f,.24f,1f);
                var px=new Color[W*H];
                for(int y=0;y<H;y++)for(int x=0;x<W;x++)
                {
                    // Vertical draped pleats + fine woven canvas grain
                    float fold=.90f+.10f*Mathf.Sin(x*Mathf.PI*2f/18f);
                    float weave=((x+y)%4==0)?.96f:1.02f;
                    Color c=baseCol*(fold*weave);
                    if(x<5 || x>=W-5 || y<5 || y>=H-5)c=seamCol;
                    // Horizontal red regulatory seal band across mid-tarp
                    if(y>=56 && y<=72)
                    {
                        bool stripe=y<59 || y>69;
                        c=stripe?sealGold:sealRed;
                    }
                    c.a=1f;
                    px[y*W+x]=c;
                }
                tex.SetPixels(px); tex.Apply(false,true);
                ownedAssets.Add(tex);
                return tex;
            }

            // ── 10. unicorn（独角兽）：前台摆上雕塑感独角兽奖杯，创始人和团队从办公区围到前台合影留念 ──
            Action<float> UnicornPhoto()
            {
                var layout=office.active;
                var counter=office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="reception")
                    ?? office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name is "meeting_table" or "tea_table" or "coffee_bar")
                    ?? office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="desk_set");
                Bounds cb;
                if(counter!=null && TrySolidBounds(counter,out cb)) { }
                else
                {
                    var spawnPos=ClearSpot(new Vector3(-4.2f,floorY,-layout.d*.5f+1.8f),1.5f,.6f,1.2f);
                    var spawned=Prop("reception",set,spawnPos,Quaternion.Euler(0,180,0));
                    cb=spawned && TrySolidBounds(spawned.gameObject,out var sb)
                        ? sb
                        : new Bounds(spawnPos+Vector3.up*.54f,new Vector3(2.8f,1.08f,.9f));
                }
                var counterCenter=new Vector3(cb.center.x,cb.max.y,cb.center.z);
                // Sculpted golden unicorn bust trophy resting solidly on the reception countertop (min.y == cb.max.y).
                var trophy=Child("Unicorn trophy",set).transform;
                trophy.localPosition=counterCenter;
                var walnut=new Color(.24f,.15f,.09f);
                var pearlGold=new Color(.90f,.78f,.44f);
                Shape("PedestalBase",new Vector3(0,.04f,0),new Vector3(.42f,.08f,.30f),walnut,parent:trophy);
                Shape("Nameplate",new Vector3(0,.045f,-.154f),new Vector3(.24f,.036f,.010f),gold,parent:trophy);
                Shape("PedestalTop",new Vector3(0,.105f,0),new Vector3(.30f,.05f,.22f),gold,parent:trophy);
                Shape("Chest",new Vector3(0,.22f,0),new Vector3(.17f,.09f,.17f),pearlGold,PrimitiveType.Cylinder,trophy);
                var neck=Shape("Neck",new Vector3(0,.38f,-.02f),new Vector3(.12f,.13f,.14f),pearlGold,PrimitiveType.Capsule,trophy);
                neck.localRotation=Quaternion.Euler(-18,0,0);
                var head=Shape("Head",new Vector3(0,.50f,-.08f),new Vector3(.14f,.14f,.22f),pearlGold,PrimitiveType.Sphere,trophy);
                head.localRotation=Quaternion.Euler(14,0,0);
                var muzzle=Shape("Muzzle",new Vector3(0,.465f,-.19f),new Vector3(.085f,.075f,.085f),pearlGold,PrimitiveType.Capsule,trophy);
                muzzle.localRotation=Quaternion.Euler(76,0,0);
                var earL=Shape("Ear L",new Vector3(-.052f,.60f,-.04f),new Vector3(.032f,.06f,.032f),warmGold,PrimitiveType.Capsule,trophy);
                earL.localRotation=Quaternion.Euler(-12,0,16);
                var earR=Shape("Ear R",new Vector3(.052f,.60f,-.04f),new Vector3(.032f,.06f,.032f),warmGold,PrimitiveType.Capsule,trophy);
                earR.localRotation=Quaternion.Euler(-12,0,-16);
                Shape("Mane 0",new Vector3(0,.52f,.04f),new Vector3(.07f,.09f,.09f),gold,PrimitiveType.Sphere,trophy);
                Shape("Mane 1",new Vector3(0,.42f,.07f),new Vector3(.065f,.09f,.09f),gold,PrimitiveType.Sphere,trophy);
                Shape("Mane 2",new Vector3(0,.32f,.08f),new Vector3(.06f,.085f,.085f),gold,PrimitiveType.Sphere,trophy);
                var horn=GlowShape("Horn",new Vector3(0,.64f,-.15f),new Vector3(.030f,.14f,.030f),richGold,.42f,PrimitiveType.Cylinder,trophy);
                horn.transform.localRotation=Quaternion.Euler(-34,0,0);
                GlowShape("Horn tip",new Vector3(0,.76f,-.23f),new Vector3(.026f,.026f,.026f),richGold,.45f,PrimitiveType.Sphere,trophy);

                // Subtle warm accent light aimed gently at the trophy (low intensity to stay well under exposure caps).
                var trophyLight=AddLight("Trophy gleam",counterCenter+new Vector3(.35f,1.25f,-.85f),warmGold,.55f,5.2f);
                var usedEnd=new List<Bounds>();
                // Grounded camera tripod in front-right open floor pointing toward the trophy & group photo.
                var tripodPos=ClearSpotStrict(new Vector3(cb.max.x+.55f,floorY,cb.min.z-.10f),.34f,.34f,1.35f,usedEnd);
                usedEnd.Add(new Bounds(tripodPos+Vector3.up*.68f,new Vector3(.72f,1.36f,.72f)));
                var tripod=Child("Photo tripod",set).transform;
                tripod.localPosition=tripodPos;
                for(int leg=0;leg<3;leg++)
                {
                    float ang=leg*120f*Mathf.Deg2Rad;
                    float fx=Mathf.Cos(ang)*.22f, fz=Mathf.Sin(ang)*.22f;
                    Shape("Foot "+leg,new Vector3(fx,.015f,fz),new Vector3(.045f,.03f,.045f),ink,parent:tripod);
                    var strut=Shape("Leg "+leg,new Vector3(fx*.5f,.54f,fz*.5f),new Vector3(.032f,1.04f,.032f),ink,parent:tripod);
                    strut.localRotation=Quaternion.FromToRotation(Vector3.up,new Vector3(-fx,1.02f,-fz));
                }
                Shape("Camera body",new Vector3(0,1.12f,0),new Vector3(.22f,.15f,.16f),ink,parent:tripod);
                var lens=Shape("Camera lens",new Vector3(0,1.12f,.10f),new Vector3(.09f,.08f,.09f),new Color(.24f,.28f,.34f),PrimitiveType.Cylinder,tripod);
                lens.localRotation=Quaternion.Euler(90,0,0);
                var flashLamp=GlowShape("Flash lamp",new Vector3(.06f,1.22f,.08f),new Vector3(.07f,.045f,.03f),warmGold,.15f,parent:tripod);

                // Founder and 4 staff gather in the open foyer beside/behind reception, walking along the clear front corridor.
                var endWants=new[]{
                    new Vector3(cb.max.x-.45f,floorY,cb.max.z+.60f),
                    new Vector3(cb.max.x+.45f,floorY,cb.max.z+.60f),
                    new Vector3(cb.max.x+1.35f,floorY,cb.max.z+.70f),
                    new Vector3(cb.max.x+.00f,floorY,cb.max.z+1.60f),
                    new Vector3(cb.max.x+1.00f,floorY,cb.max.z+1.70f),
                };
                var startOffsets=new[]{
                    new Vector3(2.45f,0,0),
                    new Vector3(2.45f,0,0),
                    new Vector3(2.45f,0,0),
                    new Vector3(2.60f,0,0),
                    new Vector3(2.60f,0,0),
                };
                var staff=Crowd(4);
                var actors=new List<Transform>();
                var startSpots=new List<Vector3>();
                var endSpots=new List<Vector3>();
                var usedStart=new List<Bounds>(usedEnd);
                var paths=new List<Vector3[]>();

                var bossEnd=ClearSpotStrict(endWants[0],.46f,.46f,1.86f,usedEnd);
                usedEnd.Add(new Bounds(bossEnd+Vector3.up*.93f,new Vector3(.92f,1.86f,.92f)));
                var bossStart=ClearSpotStrict(bossEnd+startOffsets[0],.46f,.46f,1.86f,usedStart);
                usedStart.Add(new Bounds(bossStart+Vector3.up*.93f,new Vector3(.92f,1.86f,.92f)));
                var boss=Actor(-1,bossStart);
                actors.Add(boss); startSpots.Add(bossStart); endSpots.Add(bossEnd);
                paths.Add(FindClearPath(bossStart,bossEnd,.44f));

                var tripodAim=(counterCenter+bossEnd)*.5f-tripodPos; tripodAim.y=0;
                if(tripodAim.sqrMagnitude>1e-4f)tripod.localRotation=Quaternion.LookRotation(tripodAim);

                for(int i=0;i<staff.Length;i++)
                {
                    int idx=Math.Min(i+1,endWants.Length-1);
                    var ePos=ClearSpotStrict(endWants[idx],.46f,.46f,1.86f,usedEnd);
                    usedEnd.Add(new Bounds(ePos+Vector3.up*.93f,new Vector3(.92f,1.86f,.92f)));
                    var sPos=ClearSpotStrict(ePos+startOffsets[idx],.46f,.46f,1.86f,usedStart);
                    usedStart.Add(new Bounds(sPos+Vector3.up*.93f,new Vector3(.92f,1.86f,.92f)));
                    staff[i].localPosition=sPos;
                    actors.Add(staff[i]); startSpots.Add(sPos); endSpots.Add(ePos);
                    paths.Add(FindClearPath(sPos,ePos,.44f));
                }

                // Celebratory confetti ribbons kept below ceiling pendant_lamp height.
                var chips=Enumerable.Range(0,22).Select(i=>Shape("Confetti "+i,counterCenter+Vector3.up*1.8f,new Vector3(.08f,.12f,.018f),i%3==0?gold:i%3==1?aqua:new Color(.90f,.44f,.34f))).ToArray();

                return p=>{
                    float reveal=Beat(p,0f,.26f);
                    trophy.localScale=Vector3.one*Mathf.Lerp(.86f,1f,reveal);
                    trophy.localRotation=Quaternion.Euler(0,Mathf.Sin(p*Mathf.PI)*16f,0);
                    float gather=Beat(p,.04f,.54f);
                    for(int i=0;i<actors.Count;i++)
                    {
                        float u=Mathf.Clamp01(gather*1.12f-i*.04f);
                        if(u<1f)
                        {
                            WalkPath(actors[i],paths[i],u,elapsed+i*.4f);
                        }
                        else
                        {
                            actors[i].localPosition=endSpots[i];
                            // Face camera/front with slight inward turn toward the unicorn trophy.
                            float turn=(endSpots[i].x<counterCenter.x?-14f:14f);
                            actors[i].localRotation=Quaternion.Euler(0,turn,0);
                            actors[i].Find("rig/leg_l").localRotation=Quaternion.identity;
                            actors[i].Find("rig/leg_r").localRotation=Quaternion.identity;
                        }
                        bool poseReady=p>=.56f;
                        float cheer=poseReady?Beat(p,.56f,.74f):0f;
                        float wave=poseReady?Mathf.Sin(elapsed*7f+i)*14f:0f;
                        actors[i].Find("rig/arm_l").localRotation=Quaternion.Euler(cheer*(128f+wave),0,-16f*cheer);
                        actors[i].Find("rig/arm_r").localRotation=Quaternion.Euler(cheer*(128f-wave),0,16f*cheer);
                    }
                    // Gentle camera flash pulse mid-pose (peak between frame 2 and frame 3, keeping frame exposure safe).
                    float flashPulse=Mathf.Exp(-Mathf.Pow((p-.79f)/.045f,2f));
                    SetGlow(flashLamp,warmGold,.18f+flashPulse*.55f);
                    trophyLight.intensity=.52f+flashPulse*.65f;
                    for(int i=0;i<chips.Length;i++)
                    {
                        chips[i].gameObject.SetActive(p>.58f);
                        float age=Mathf.Repeat((p-.58f)*1.6f+i*.091f,1f);
                        chips[i].localPosition=new Vector3(counterCenter.x+.55f+Mathf.Sin(i*5+age*2.2f)*1.75f,floorY+2.48f-age*1.15f,counterCenter.z+.75f+Mathf.Cos(i*9)*.70f);
                        chips[i].localRotation=Quaternion.Euler(i*13+age*220f,age*150f,i*19);
                    }
                    // Keep orbit in the unobstructed Southeast quadrant (-16..-3 deg) so neighboring tower never blocks the shot.
                    var focusStart=counterCenter+new Vector3(.30f,.40f,.25f);
                    var focusEnd=counterCenter+new Vector3(.95f,.48f,.70f);
                    CameraAt(Vector3.Lerp(focusStart,focusEnd,Beat(p,.12f,.78f)),Mathf.Lerp(2.45f,3.55f,Beat(p,.10f,.82f)),Mathf.Lerp(-16f,-3f,p));
                };
            }

            // ── 11. small（小而美）：六点下班，员工背上包沿走廊走出大门，办公区灯光和屏幕一排排熄灭 ──
            Action<float> ClockOutLights()
            {
                var layout=office.active;
                RealDoorPos(out float doorZ);
                var workMat=MakeScreenMaterial(MakeWorkdayScreenTexture(),new Color(.24f,.36f,.44f));
                var deskCtrls=AttachDeskMonitorSurface(workMat);
                muteExtraFx.Add(muted=>{ if(muted)foreach(var d in deskCtrls)d.setOn(false); });
                // Group desks into back-to-front rows along Z.
                var rows=deskCtrls
                    .GroupBy(d=>Mathf.RoundToInt(d.desk.transform.position.z/1.5f))
                    .OrderByDescending(g=>g.Key)
                    .Select(g=>g.ToList())
                    .ToList();
                var rowLights=new List<Light>();
                var rowChairs=new List<(Chair chair,int row,bool clocking)>();
                foreach(var chair in office.chairs)
                {
                    chair.EndingOverride=true;
                    int rIdx=0;
                    if(chair.Desk!=null)
                    {
                        for(int r=0;r<rows.Count;r++)
                            if(rows[r].Any(item=>item.desk.transform==chair.Desk)){rIdx=r;break;}
                    }
                    bool clocking=preEndingOccupied.Contains(chair);
                    if(!clocking)chair.SetOpen(1f);
                    rowChairs.Add((chair,rIdx,clocking));
                }
                for(int r=0;r<rows.Count;r++)
                {
                    var avg=Vector3.zero;
                    foreach(var item in rows[r])avg+=item.desk.transform.position;
                    avg/=Math.Max(1,rows[r].Count);
                    var rl=AddLight("Row light "+r,new Vector3(avg.x,floorY+2.25f,avg.z),new Color(1f,.84f,.58f),.42f,6.2f);
                    rowLights.Add(rl);
                }
                // Clear corridor & doorway waypoints routed dynamically around reception, lucky_cat, and standing_lamp.
                var beforeDoor=ClearSpotStrict(new Vector3(-layout.w*.5f+1.05f,floorY,doorZ-.20f),.42f,.42f,1.84f);
                var door=ClearSpotStrict(new Vector3(-layout.w*.5f,floorY,doorZ-.05f),.36f,.36f,1.84f);
                var afterDoor=ClearSpotStrict(new Vector3(-layout.w*.5f-.78f,layout.groundY,doorZ-.20f),.42f,.42f,1.84f);

                var staff=Crowd(4);
                var usedStarts=new List<Bounds>();
                var usedEnds=new List<Bounds>();
                var commuters=new List<(Transform actor,Vector3[] path,float t0,float t1)>();
                // Queue from west foyer to east hallway so departing staff route smoothly around reception without crossing each other.
                var startWants=new[]{
                    new Vector3(-layout.w*.5f+1.15f,floorY,doorZ-.30f),
                    new Vector3(-layout.w*.5f+5.38f,floorY,doorZ+.30f),
                    new Vector3(-layout.w*.5f+6.70f,floorY,doorZ+.85f),
                    new Vector3(-layout.w*.5f+8.10f,floorY,doorZ+.85f),
                };
                float[] departStart={.02f,.06f,.20f,.34f};
                float[] departEnd={.36f,.52f,.68f,.80f};
                var endWants=new[]{
                    new Vector3(-layout.w*.5f-2.6f,layout.groundY,doorZ-1.85f),
                    new Vector3(-layout.w*.5f-1.6f,layout.groundY,doorZ-1.65f),
                    new Vector3(-layout.w*.5f-2.5f,layout.groundY,doorZ-.85f),
                    new Vector3(-layout.w*.5f-1.55f,layout.groundY,doorZ-.75f),
                };
                for(int i=0;i<staff.Length;i++)
                {
                    var sPos=ClearSpotStrict(startWants[i%startWants.Length],.44f,.44f,1.84f,usedStarts);
                    usedStarts.Add(new Bounds(sPos+Vector3.up*.92f,new Vector3(.90f,1.84f,.90f)));
                    var ePos=ClearSpotStrict(endWants[i%endWants.Length],.44f,.44f,1.84f,usedEnds);
                    usedEnds.Add(new Bounds(ePos+Vector3.up*.92f,new Vector3(.90f,1.84f,.90f)));
                    staff[i].localPosition=sPos;
                    // Small tidy commuter backpack on employee's back.
                    Shape("Backpack",new Vector3(0,.98f,.22f),new Vector3(.28f,.36f,.14f),i%2==0?new Color(.20f,.28f,.38f):new Color(.34f,.24f,.18f),parent:staff[i]);
                    var toDoor=FindClearPath(sPos,beforeDoor,.42f);
                    var fullPath=new List<Vector3>(toDoor){door,afterDoor,ePos};
                    commuters.Add((staff[i],fullPath.ToArray(),departStart[i%departStart.Length],departEnd[i%departEnd.Length]));
                }
                // Founder starts at the back of the queue, walks to the doorway switch after staff exit, flips off the final row, then strolls out.
                var bossStart=ClearSpotStrict(new Vector3(-layout.w*.5f+9.60f,floorY,doorZ+.85f),.44f,.44f,1.84f,usedStarts);
                var bossSwitch=beforeDoor;
                var bossEnd=ClearSpotStrict(new Vector3(-layout.w*.5f-.78f,layout.groundY,doorZ-.20f),.44f,.44f,1.84f,usedEnds);
                var bossToSwitch=FindClearPath(bossStart,bossSwitch,.42f);
                var boss=Actor(-1,bossStart);
                Shape("Briefcase",new Vector3(.25f,.52f,-.08f),new Vector3(.09f,.26f,.34f),new Color(.22f,.16f,.11f),parent:boss);

                float[] rowCut={.10f,.30f,.52f,.74f};
                return p=>{
                    int rowsOff=0;
                    for(int r=0;r<rows.Count;r++)
                    {
                        float cut=r<rowCut.Length?rowCut[r]:Mathf.Lerp(.10f,.74f,(r+.5f)/Mathf.Max(1,rows.Count));
                        bool on=p<cut;
                        if(!on)rowsOff++;
                        foreach(var item in rows[r])item.setOn(on);
                        rowLights[r].intensity=on?.42f:0f;
                    }
                    // Smoothly push back and swivel occupied chairs open as each row clocks out.
                    for(int i=0;i<rowChairs.Count;i++)
                    {
                        var (chair,rIdx,clocking)=rowChairs[i];
                        if(!clocking)continue;
                        float cut=rIdx<rowCut.Length?rowCut[rIdx]:Mathf.Lerp(.10f,.74f,(rIdx+.5f)/Mathf.Max(1,rows.Count));
                        chair.SetOpen(Beat(p,Mathf.Max(0f,cut-.10f),Mathf.Min(1f,cut+.16f)));
                    }
                    // Turn off server racks / wall screens in step with the rows.
                    Blackout(Beat(p,.08f,.78f));
                    TintFurnace(Color.Lerp(aqua,new Color(.12f,.18f,.22f),Beat(p,.12f,.80f)),Mathf.Lerp(.42f,.06f,Beat(p,.12f,.80f)),Mathf.Lerp(.9f,.15f,Beat(p,.12f,.80f)));
                    // Shift from warm 6 PM late afternoon (deltaLum ~ 0 on frame 0) to cozy readable dusk twilight.
                    float dusk=Beat(p,.08f,.92f);
                    if(hadSun && sunLight!=null)
                    {
                        sunLight.color=Color.Lerp(origSunColor,new Color(.62f,.68f,.86f),dusk);
                        sunLight.intensity=origSunIntensity*Mathf.Lerp(1f,.48f,dusk);
                    }
                    RenderSettings.ambientSkyColor=Color.Lerp(origAmbSky,new Color(.30f,.35f,.46f),dusk);
                    RenderSettings.ambientEquatorColor=Color.Lerp(origAmbEq,new Color(.22f,.25f,.33f),dusk);
                    RenderSettings.ambientGroundColor=Color.Lerp(origAmbGnd,new Color(.15f,.16f,.20f),dusk);

                    for(int i=0;i<commuters.Count;i++)
                    {
                        var (actor,path,t0,t1)=commuters[i];
                        float u=Beat(p,t0,t1);
                        WalkPath(actor,path,u,elapsed+i*.6f);
                    }
                    // Founder walks to the doorway switch, clicks off the final row, then strolls out.
                    if(p<.72f)
                    {
                        WalkPath(boss,bossToSwitch,Beat(p,.48f,.72f),elapsed);
                    }
                    else if(p<.80f)
                    {
                        boss.localPosition=bossSwitch;
                        boss.localRotation=Quaternion.Euler(0,90,0);
                        boss.Find("rig/leg_l").localRotation=Quaternion.identity;
                        boss.Find("rig/leg_r").localRotation=Quaternion.identity;
                        float flick=Mathf.Sin(Beat(p,.72f,.80f)*Mathf.PI);
                        boss.Find("rig/arm_l").localRotation=Quaternion.Euler(78f*flick,0,-12f*flick);
                    }
                    else
                    {
                        boss.Find("rig/arm_l").localRotation=Quaternion.identity;
                        WalkPath(boss,new[]{bossSwitch,door,afterDoor,bossEnd},Beat(p,.80f,.98f),elapsed);
                    }
                    var camStart=new Vector3(-1.8f,floorY+.9f,.3f);
                    var camEnd=new Vector3(-7.4f,floorY+.9f,doorZ-.1f);
                    CameraAt(Vector3.Lerp(camStart,camEnd,Beat(p,.14f,.92f)),Mathf.Lerp(5.4f,4.35f,Beat(p,.20f,.92f)));
                };
            }

            // ── 12. zombie（僵尸企业）：整体去饱和 + 飘散灰尘（不压黑），空荡工位里只剩创始人一人独坐 ──
            Action<float> DustyOffice()
            {
                var layout=office.active;
                // Pick a prominent front-middle desk & chair for the lone founder.
                var founderDesk=office.props
                    .Where(p=>p && p.activeInHierarchy && p.name=="desk_set")
                    .OrderBy(p=>Vector2.Distance(new Vector2(p.transform.position.x,p.transform.position.z),new Vector2(-1.7f,-2.13f)))
                    .FirstOrDefault();
                GameObject? founderChair=null;
                if(founderDesk!=null)
                {
                    founderChair=office.props
                        .Where(p=>p && p.activeInHierarchy && p.name=="office_chair")
                        .OrderBy(p=>Vector3.Distance(p.transform.position,founderDesk.transform.position))
                        .FirstOrDefault();
                }
                Vector3 chairHome=Vector3.zero;
                Quaternion chairRot=Quaternion.identity;
                foreach(var c in office.chairs)
                {
                    c.EndingOverride=true;
                    c.SetOpen(founderChair!=null && c.Root==founderChair.transform?0f:1f);
                }
                if(founderChair!=null)
                {
                    chairHome=founderChair.transform.localPosition;
                    chairRot=founderChair.transform.localRotation;
                    var chairRef=founderChair;
                    cleanup.Add(()=>{ if(chairRef){chairRef.transform.localPosition=chairHome;chairRef.transform.localRotation=chairRot;} });
                    ignoredProps.Add(founderChair.transform);
                    obstacles.Clear();
                    obstacles.AddRange(office.EndingSceneObstacles(ignoredProps));
                }
                Vector3 seatPos=founderChair!=null
                    ? new Vector3(founderChair.transform.position.x,floorY,founderChair.transform.position.z-.04f)
                    : ClearSpotStrict(new Vector3(-1.7f,floorY,-1.25f),.42f,.42f,1.84f);
                var boss=Actor(-1,seatPos);
                boss.localRotation=Quaternion.identity;
                // Apply seated posture BEFORE measuring desk clearance so extended knees/arms stay clear of desk_set.
                var bossRig=boss.Find("rig");
                bossRig.localPosition=Vector3.up*.14f;
                boss.Find("rig/leg_l").localRotation=Quaternion.Euler(86f,0,0);
                boss.Find("rig/leg_r").localRotation=Quaternion.Euler(86f,0,0);
                boss.Find("rig/arm_l").localRotation=Quaternion.Euler(56f,0,0);
                boss.Find("rig/arm_r").localRotation=Quaternion.Euler(56f,0,0);
                if(founderDesk!=null && TrySolidBounds(founderDesk,out var fdb) && TrySolidBounds(boss.gameObject,out var bdb))
                {
                    // Pull the chair and seated founder back slightly away from the desk until legs & hands clear desk_set cleanly.
                    float needZ=Mathf.Max(0f,(fdb.max.z+.07f)-bdb.min.z);
                    if(needZ>0f)
                    {
                        var shift=Vector3.forward*needZ;
                        boss.localPosition+=shift;
                        if(founderChair!=null)founderChair.transform.localPosition+=shift;
                    }
                }
                if(founderChair!=null)seatedOn[boss]=founderChair.transform;

                // Dim dusty screens on empty desks; faded old-blog screen on founder's desk only.
                var skipFounder=new HashSet<Transform>();
                if(founderDesk!=null)skipFounder.Add(founderDesk.transform);
                var emptyMat=MakeScreenMaterial(MakeDustyScreenTexture(false),new Color(.05f,.05f,.05f));
                var founderMat=MakeScreenMaterial(MakeDustyScreenTexture(true),new Color(.20f,.21f,.20f));
                var emptyScreens=AttachDeskMonitorSurface(emptyMat,skipFounder);
                var founderScreens=new List<Action<bool>>();
                if(founderDesk!=null)
                {
                    var onlyFounder=new HashSet<Transform>(office.props.Where(p=>p && p.name=="desk_set" && p!=founderDesk).Select(p=>p.transform));
                    foreach(var item in AttachDeskMonitorSurface(founderMat,onlyFounder))founderScreens.Add(item.setOn);
                }
                muteExtraFx.Add(muted=>{
                    if(!muted)return;
                    foreach(var item in emptyScreens)item.setOn(false);
                    foreach(var fn in founderScreens)fn(false);
                });

                // Drifting translucent dust motes & pale haze shafts (FxGlow* exempt from solid audit).
                var moteTex=MakeDustMoteTexture();
                var moteMat=MakeTransparentGlowMaterial(moteTex,new Color(.76f,.75f,.71f,.58f),.06f);
                var motes=new (Transform tr,Vector3 home,float speed,float phase)[36];
                for(int i=0;i<motes.Length;i++)
                {
                    var q=GameObject.CreatePrimitive(PrimitiveType.Quad);
                    StripCollider(q);
                    q.name="FxGlowDust "+i;
                    q.transform.SetParent(set,false);
                    float gx=((i*37)%100/100f-.5f)*12.5f-1.2f;
                    float gy=floorY+.55f+((i*53)%100/100f)*2.55f;
                    float gz=((i*71)%100/100f-.5f)*8.5f+.2f;
                    float sz=.065f+(i%4)*.022f;
                    q.transform.localPosition=new Vector3(gx,gy,gz);
                    q.transform.localScale=new Vector3(sz,sz,1f);
                    var r=q.GetComponent<Renderer>();
                    r.sharedMaterial=moteMat;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    r.receiveShadows=false;
                    motes[i]=(q.transform,new Vector3(gx,gy,gz),.22f+(i%5)*.06f,i*.73f);
                }
                var beamMat=MakeTransparentGlowMaterial(moteTex,new Color(.74f,.73f,.70f,.20f),.03f);
                var beams=new Transform[3];
                for(int b=0;b<beams.Length;b++)
                {
                    var q=GameObject.CreatePrimitive(PrimitiveType.Quad);
                    StripCollider(q);
                    q.name="FxGlowDustBeam "+b;
                    q.transform.SetParent(set,false);
                    q.transform.localPosition=new Vector3(-5.2f+b*3.6f,floorY+1.65f,-.4f+b*1.3f);
                    q.transform.localRotation=Quaternion.Euler(14,-28,24);
                    q.transform.localScale=new Vector3(2.8f,4.2f,1f);
                    var r=q.GetComponent<Renderer>();
                    r.sharedMaterial=beamMat;
                    r.shadowCastingMode=ShadowCastingMode.Off;
                    r.receiveShadows=false;
                    beams[b]=q.transform;
                }

                // URP ColorAdjustments desaturation: bleach color into dusty monochrome while preserving brightness.
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                UnityEngine.Rendering.Universal.ColorAdjustments? grade=null;
                float origSat=-12f,origContrast=0f,origExp=.48f;
                bool hadGrade=false;
                var vol=office.view.GetComponent<Volume>();
                if(vol && vol.profile && vol.profile.TryGet(out grade) && grade!=null)
                {
                    hadGrade=true;
                    origSat=grade.saturation.value;
                    origContrast=grade.contrast.value;
                    origExp=grade.postExposure.value;
                    cleanup.Add(()=>{
                        if(!grade)return;
                        grade.saturation.Override(origSat);
                        grade.contrast.Override(origContrast);
                        grade.postExposure.Override(origExp);
                    });
                    muteExtraFx.Add(muted=>{
                        if(!grade || !muted)return;
                        grade.saturation.Override(origSat);
                        grade.contrast.Override(origContrast);
                        grade.postExposure.Override(origExp);
                    });
                }
#endif

                return p=>{
                    float dust=Beat(p,.02f,.88f);
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                    if(hadGrade && grade!=null)
                    {
                        grade.saturation.Override(Mathf.Lerp(origSat,-86f,dust));
                        grade.contrast.Override(Mathf.Lerp(origContrast,-14f,dust));
                        grade.postExposure.Override(Mathf.Lerp(origExp,origExp-.05f,dust));
                    }
#endif
                    // Dusty pale overcast light: stays bright & legible (never crushed black!).
                    if(hadSun && sunLight!=null)
                    {
                        sunLight.color=Color.Lerp(origSunColor,new Color(.84f,.83f,.80f),dust);
                        sunLight.intensity=origSunIntensity*Mathf.Lerp(1f,.90f,dust);
                    }
                    RenderSettings.ambientSkyColor=Color.Lerp(origAmbSky,new Color(.47f,.48f,.48f),dust);
                    RenderSettings.ambientEquatorColor=Color.Lerp(origAmbEq,new Color(.39f,.39f,.39f),dust);
                    RenderSettings.ambientGroundColor=Color.Lerp(origAmbGnd,new Color(.30f,.30f,.29f),dust);

                    Blackout(Beat(p,0f,.38f));
                    TintFurnace(Color.Lerp(aqua,new Color(.26f,.26f,.25f),dust),Mathf.Lerp(.35f,.06f,dust),Mathf.Lerp(.6f,.12f,dust));
                    foreach(var item in emptyScreens)item.setOn(true);
                    foreach(var fn in founderScreens)fn(true);

                    // Drift dust motes lazily and billboard them toward the camera.
                    moteMat.SetColor("_BaseColor",new Color(.76f,.75f,.71f,Mathf.Lerp(.20f,.64f,dust)));
                    beamMat.SetColor("_BaseColor",new Color(.74f,.73f,.70f,Mathf.Lerp(.05f,.22f,dust)));
                    var camRot=office.view.transform.rotation;
                    for(int i=0;i<motes.Length;i++)
                    {
                        var (tr,home,speed,phase)=motes[i];
                        float driftX=Mathf.Sin(elapsed*.45f+phase)*.55f+p*.65f;
                        float driftY=-Mathf.Repeat(p*speed+phase*.1f,1f)*.95f;
                        tr.localPosition=home+new Vector3(driftX,driftY,Mathf.Cos(elapsed*.35f+phase)*.35f);
                        tr.rotation=camRot;
                    }
                    for(int b=0;b<beams.Length;b++)
                        beams[b].localPosition=new Vector3(-5.2f+b*3.6f+Mathf.Sin(p*2.4f+b)*.35f,floorY+1.65f,-.4f+b*1.3f);

                    // Lone founder sighs and looks slowly around the empty dusty room.
                    float yaw=Mathf.Sin(p*Mathf.PI*2f)*24f;
                    float pitch=Mathf.Lerp(14f,28f,dust)+Mathf.Sin(elapsed*1.4f)*4f;
                    boss.Find("rig/head").localRotation=Quaternion.Euler(pitch,yaw,0);
                    bossRig.localPosition=Vector3.up*(.14f+Mathf.Sin(elapsed*1.6f)*.008f);

                    var closeFocus=boss.localPosition+new Vector3(0,.88f,-.25f);
                    var wideFocus=new Vector3(-1.4f,floorY+1.0f,.4f);
                    CameraAt(Vector3.Lerp(closeFocus,wideFocus,Beat(p,.14f,.95f)),Mathf.Lerp(2.35f,5.4f,Beat(p,.10f,.95f)),Mathf.Lerp(-12f,2f,p));
                };
            }

            // ── 13. banned（一纸封杀）：大屏和工位屏幕上的应用商店图标逐个熄灭消失，镜头切到门头招牌被盖上帆布 ──
            Action<float> StorefrontTakedown()
            {
                var layout=office.active;
                var storeTex=MakeAppStoreTexture();
                var storeMat=MakeScreenMaterial(storeTex,new Color(.56f,.58f,.62f));
                var tvCtrls=AttachTvWallSurface(storeMat);
                var deskCtrls=AttachDeskMonitorSurface(storeMat);
                muteExtraFx.Add(muted=>{
                    if(!muted)return;
                    foreach(var fn in tvCtrls)fn(false);
                    foreach(var d in deskCtrls)d.setOn(false);
                });

                // Founder and 2 staff standing in the clear aisle near the wall screen watching app icons vanish.
                var tvObj=office.props.FirstOrDefault(p=>p && p.activeInHierarchy && p.name=="tv_wall");
                Vector3 tvPos=tvObj!=null?tvObj.transform.position:new Vector3(-layout.w*.5f+.05f,floorY+1.2f,.6f);
                var used=new List<Bounds>();
                var bossPos=ClearSpotStrict(new Vector3(tvPos.x+1.48f,floorY,tvPos.z-1.60f),.50f,.50f,1.86f,used);
                var boss=Actor(-1,bossPos);
                var bossLook=tvPos-bossPos; bossLook.y=0;
                if(bossLook.sqrMagnitude>1e-4f)boss.localRotation=Quaternion.LookRotation(-bossLook);
                // Verify founder clears trophy_case & neighboring props even at full shocked arm extension.
                var bossArmR=boss.Find("rig/arm_r");
                var bossHead=boss.Find("rig/head");
                bossArmR.localRotation=Quaternion.Euler(98f,0,12f);
                bossHead.localRotation=Quaternion.Euler(6f,8f,0);
                if(TrySolidBounds(boss.gameObject,out var peakBounds) && !IsClearOfObstacles(peakBounds,obstacles,0f))
                {
                    bossPos=ClearSpotStrict(bossPos,.58f,.58f,1.86f,used);
                    boss.localPosition=bossPos;
                    bossLook=tvPos-bossPos; bossLook.y=0;
                    if(bossLook.sqrMagnitude>1e-4f)boss.localRotation=Quaternion.LookRotation(-bossLook);
                }
                bossArmR.localRotation=Quaternion.identity;
                bossHead.localRotation=Quaternion.identity;
                used.Add(new Bounds(bossPos+Vector3.up*.93f,new Vector3(1.04f,1.86f,1.04f)));

                var watchers=Crowd(2);
                var watcherWants=new[]{
                    new Vector3(tvPos.x+1.25f,floorY,tvPos.z-.60f),
                    new Vector3(bossPos.x+1.90f,floorY,bossPos.z),
                };
                for(int i=0;i<watchers.Length;i++)
                {
                    var wPos=ClearSpotStrict(watcherWants[i%watcherWants.Length],.44f,.44f,1.86f,used);
                    used.Add(new Bounds(wPos+Vector3.up*.93f,new Vector3(.90f,1.86f,.90f)));
                    watchers[i].localPosition=wPos;
                    var wl=tvPos-wPos; wl.y=0;
                    if(wl.sqrMagnitude>1e-4f)watchers[i].localRotation=Quaternion.LookRotation(-wl);
                }

                // Exterior parapet sign (grounded on parapetY) + pleated canvas tarp unfurling over the company name.
                bool multi=layout.floors>1 && layout.floor<0;
                float parapetY=multi?layout.groundY+layout.floors*layout.floorHeight:layout.groundY+layout.h;
                float signZ=multi?layout.d*.5f-.68f:layout.d*.5f-.08f;
                float signCenterX=multi?-layout.w*.12f:-layout.w*.5f+6.1f;
                var signBase=new Vector3(signCenterX,parapetY,signZ);
                const float signW=6.2f, signH=1.65f, legH=.52f;
                var font=SignFont();
                var signRoot=BuildParapetSign("Banned parapet sign",signBase,signW,signH,
                    new Color(.82f,.80f,.74f),new Color(.86f,.36f,.22f),ink,companyName,font);

                // Pleated canvas tarp as a child of signRoot so the entire sign+cover stays grounded at min.y == parapetY.
                var tarpTex=MakeTarpTexture();
                var tarpMat=new Material(surface);
                tarpMat.SetTexture("_BaseMap",tarpTex);
                tarpMat.SetColor("_BaseColor",Color.white);
                ownedAssets.Add(tarpMat);
                float topY=legH+signH+.12f;
                // Rolled bundle resting on top edge of the sign frame.
                var topRoll=Shape("Tarp roll",new Vector3(0,topY+.02f,-.02f),new Vector3(signW+.34f,.12f,.28f),new Color(.38f,.41f,.44f),parent:signRoot);
                var drapePivot=Child("Tarp drape",signRoot).transform;
                drapePivot.localPosition=new Vector3(0,topY,-.135f);
                const int pleats=7;
                float fullDrop=signH+.22f;
                float stripW=(signW+.34f)/pleats;
                for(int k=0;k<pleats;k++)
                {
                    float px=(k-(pleats-1)*.5f)*stripW;
                    float zRipple=(k%2==0?-.018f:.010f);
                    var panel=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    StripCollider(panel);
                    panel.name="Pleat "+k;
                    panel.transform.SetParent(drapePivot,false);
                    panel.transform.localPosition=new Vector3(px,-fullDrop*.5f,zRipple);
                    panel.transform.localScale=new Vector3(stripW+.03f,fullDrop,.045f);
                    panel.GetComponent<Renderer>().sharedMaterial=tarpMat;
                }
                // Crimson regulatory seal strip spanning the pleated cover.
                Shape("Seal tape",new Vector3(0,-fullDrop*.52f,-.038f),new Vector3(signW+.36f,.24f,.018f),crimson,parent:drapePivot);
                // Bottom rope ties securing the covered tarp to the sign legs once fully draped.
                var ropeL=Shape("Rope L",new Vector3(-signW*.38f,legH-.06f,-.12f),new Vector3(.05f,.24f,.05f),new Color(.24f,.20f,.16f),parent:signRoot);
                var ropeR=Shape("Rope R",new Vector3(signW*.38f,legH-.06f,-.12f),new Vector3(.05f,.24f,.05f),new Color(.24f,.20f,.16f),parent:signRoot);
                ropeL.gameObject.SetActive(false);
                ropeR.gameObject.SetActive(false);

                int lastVanished=-1;
                return p=>{
                    // Phase 1 (p 0..0.52): App store icons vanish one by one (0 -> 12).
                    int vanished=Mathf.Clamp(Mathf.FloorToInt(Beat(p,.04f,.50f)*12.99f),0,12);
                    if(vanished!=lastVanished)
                    {
                        lastVanished=vanished;
                        PaintAppStoreTexture(storeTex,vanished);
                    }
                    bool screensAlive=p<.60f;
                    foreach(var fn in tvCtrls)fn(screensAlive);
                    foreach(var d in deskCtrls)d.setOn(screensAlive);
                    if(!screensAlive)Blackout(Beat(p,.56f,.92f));
                    TintFurnace(Color.Lerp(aqua,crimson,Beat(p,.10f,.55f)),Mathf.Lerp(.45f,.12f,Beat(p,.48f,.90f)),Mathf.Lerp(.8f,.20f,Beat(p,.48f,.90f)));

                    // Shocked founder gesture while icons disappear.
                    float shock=Beat(p,.16f,.48f);
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(98f*shock,0,12f*shock);
                    boss.Find("rig/head").localRotation=Quaternion.Euler(-8f+14f*shock,Mathf.Sin(elapsed*4f)*8f*shock,0);

                    // Phase 2 (p 0.50..0.92): Pleated canvas cloth unfurls down over the exterior storefront sign.
                    float cover=Beat(p,.50f,.90f);
                    drapePivot.gameObject.SetActive(cover>.01f);
                    drapePivot.localScale=new Vector3(1f,Mathf.Lerp(.05f,1f,cover),1f);
                    topRoll.localScale=new Vector3(signW+.34f,Mathf.Lerp(.14f,.07f,cover),.28f);
                    bool tied=cover>=.84f;
                    ropeL.gameObject.SetActive(tied);
                    ropeR.gameObject.SetActive(tied);

                    // Slightly sober overcast sky as the storefront is covered (keeps deltaLum <= 0).
                    float gloom=Beat(p,.45f,.95f);
                    if(hadSun && sunLight!=null)
                    {
                        sunLight.color=Color.Lerp(origSunColor,new Color(.82f,.84f,.88f),gloom);
                        sunLight.intensity=origSunIntensity*Mathf.Lerp(1f,.84f,gloom);
                    }
                    RenderSettings.ambientSkyColor=Color.Lerp(origAmbSky,new Color(.42f,.45f,.50f),gloom);

                    // Frames 0-1: angled cleanly at tv_wall + desk monitors; Frames 2-3: pan up to the exterior parapet sign being draped.
                    float pan=Beat(p,.42f,.60f);
                    var screenFocus=new Vector3(tvPos.x+1.35f,floorY+1.30f,tvPos.z-.15f);
                    var signFocus=signBase+new Vector3(0,1.32f,-.60f);
                    CameraAt(Vector3.Lerp(screenFocus,signFocus,pan),Mathf.Lerp(2.85f,3.65f,pan),Mathf.Lerp(-24f,0f,pan));
                };
            }
        }
    }
}
