using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        string[] endingRoles=Array.Empty<string>();
        string[]? endingIds;
        string endingOutfit="turtleneck";
        EndingFilm? endingFilm;
        public bool EndingFinished => endingFilm==null || endingFilm.Finished;
        public void BeginEnding(string id,float seconds)
        {
            StopEnding();
            endingFilm=new EndingFilm(this,id,seconds);
            endingFilm.Advance(0);
        }
        public void StopEnding()
        {
            if(endingFilm==null)return;
            endingFilm.Close(); endingFilm=null; Frame();
        }

        sealed class EndingFilm
        {
            readonly Office office;
            readonly Transform set;
            readonly Vector3 stage;
            readonly float duration;
            readonly Action<float> pose;
            readonly List<Lamp> darken;
            readonly Material surface,glowSurface;
            readonly Color ink=new Color(.055f,.085f,.12f),gold=new Color(1,.64f,.12f),aqua=new Color(.07f,.82f,.72f);
            readonly Color warmGold=new Color(1,.84f,.38f),crimson=new Color(.95f,.12f,.14f),paper=new Color(.95f,.94f,.90f);
            float elapsed;
            public bool Finished => elapsed>=duration;

            public EndingFilm(Office office,string id,float seconds)
            {
                this.office=office; duration=seconds;
                set=Child("Ending "+id,office.room.transform).transform;
                surface=GameShell.Required<Material>("Whitebox");
                glowSurface=new Material(surface);
                glowSurface.EnableKeyword("_EMISSION");
                var layout=office.active;
                float y=layout.groundY+Mathf.Max(0,layout.floor)*layout.floorHeight;
                stage=new Vector3(0,y,-layout.d*.36f);
                darken=office.lamps.Where(l=>l.kind is LampKind.Rack or LampKind.Screen or LampKind.Pixels)
                    .OrderBy(l=>l.renderer.transform.position.x).ToList();
                office.team.SetActive(false);
                pose=id switch {
                    "bankrupt"=>Liquidation(), "ipo"=>OpeningBell(), "ousted"=>BoardVote(),
                    "jail"=>Investigation(), "giant"=>Tower(),
                    "agi_good"=>AlignmentDawn(), "agi_bad"=>OptimizedOut(),
                    "acquired"=>BuyoutContract(), "sellout"=>BackdoorExit(),
                    _=>throw new ArgumentOutOfRangeException(nameof(id))
                };
            }
            public void Advance(float dt)
            {
                elapsed=Mathf.Min(elapsed+dt,duration);
                pose(Mathf.Clamp01(elapsed/duration));
            }
            public void Close()
            {
                foreach(var lamp in darken)lamp.Step(office.motionTime,office.block);
                office.props.RemoveAll(p=>!p || p.transform.IsChildOf(set));
                office.team.SetActive(true); Remove(set.gameObject); Release(glowSurface);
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
            Transform Shape(string name,Vector3 at,Vector3 size,Color color,PrimitiveType mesh=PrimitiveType.Cube,Transform? parent=null)
            {
                var node=GameObject.CreatePrimitive(mesh);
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
                node.name=name;
                node.transform.SetParent(parent??set,false);
                node.transform.localPosition=at; node.transform.localScale=size;
                var renderer=node.GetComponent<Renderer>(); renderer.sharedMaterial=glowSurface;
                SetGlow(renderer,color,power);
                return renderer;
            }
            void SetGlow(Renderer renderer,Color color,float power)
            {
                office.block.Clear();
                office.block.SetColor(BaseColor,color);
                office.block.SetColor(Emission,color*power);
                renderer.SetPropertyBlock(office.block);
            }
            void TintLamps(Color color,float power)
            {
                foreach(var lamp in darken)
                {
                    office.block.Clear();
                    office.block.SetColor(BaseColor,color);
                    office.block.SetColor(Emission,color*power);
                    lamp.renderer.SetPropertyBlock(office.block,lamp.slot);
                }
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
            Transform? Prop(string id,Transform parent,Vector3 at,Quaternion rot,float scale=1)
            {
                var item=office.catalog.layouts.SelectMany(l=>l.instances).FirstOrDefault(x=>x.id==id);
                if(item==null)return null;
                var obj=office.AddItem(item,parent);
                obj.transform.localPosition=at;
                obj.transform.localRotation=rot;
                obj.transform.localScale=Vector3.one*scale;
                return obj.transform;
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
            Transform[] Crowd()=>Enumerable.Range(0,Math.Min(office.endingRoles.Length,8)).Select(i=>Actor(i,stage)).ToArray();
            static void Walk(Transform actor,Vector3 start,Vector3 end,float travel,float time)
            {
                actor.localPosition=Vector3.Lerp(start,end,travel);
                if(start!=end)actor.localRotation=Quaternion.LookRotation(start-end);
                float swing=travel>0 && travel<1?Mathf.Sin(time*11)*27:0;
                actor.Find("rig/leg_l").localRotation=Quaternion.Euler(swing,0,0);
                actor.Find("rig/leg_r").localRotation=Quaternion.Euler(-swing,0,0);
            }
            void Blackout(float progress)
            {
                int count=Mathf.FloorToInt(progress*darken.Count);
                for(int i=0;i<count;i++)
                {
                    var lamp=darken[i];office.block.Clear();
                    office.block.SetColor(BaseColor,Color.black);office.block.SetColor(Emission,Color.black);
                    lamp.renderer.SetPropertyBlock(office.block,lamp.slot);
                }
            }
            Action<float> Liquidation()
            {
                var boss=Actor(-1,stage);
                var plant=office.catalog.layouts.SelectMany(l=>l.instances).First(item=>item.id=="money_tree");
                var tree=office.AddItem(plant,boss);
                tree.transform.localPosition=new Vector3(0,.65f,-.34f);
                tree.transform.localScale=Vector3.one*.48f;
                boss.Find("rig/arm_l").localRotation=Quaternion.Euler(65,12,0);
                boss.Find("rig/arm_r").localRotation=Quaternion.Euler(65,-12,0);
                var exit=stage+Vector3.left*(office.active.w*.50f+1);
                var rack=office.racks.FirstOrDefault(r=>r.obj.activeSelf).obj;
                var first=rack?rack.transform.position+Vector3.up:stage+Vector3.up;
                return p=>{
                    Walk(boss,stage,exit,Beat(p,.29f,.98f),elapsed);
                    Blackout(Beat(p,0,.58f));
                    var focus=Vector3.Lerp(first,boss.position+Vector3.up,Beat(p,.14f,.50f));
                    CameraAt(focus,Mathf.Lerp(2.7f,3.6f,p));
                };
            }
            Action<float> OpeningBell()
            {
                var screen=stage+new Vector3(0,2.3f,1.7f);
                Shape("Exchange board",screen,new Vector3(4.2f,2.1f,.13f),ink);
                var bars=Enumerable.Range(0,12).Select(i=>Shape("Quote",screen+new Vector3(-1.65f+i*.30f,-.68f,-.11f),new Vector3(.18f,.1f,.08f),aqua)).ToArray();
                var crowd=Crowd(); var boss=Actor(-1,stage+Vector3.left);
                var bell=Shape("Brass bell",stage+new Vector3(-1,.95f,-.6f),new Vector3(.58f,.3f,.58f),gold,PrimitiveType.Cylinder);
                var chips=Enumerable.Range(0,42).Select(i=>Shape("Paper",stage,new Vector3(.11f,.16f,.04f),i%2==0?gold:aqua)).ToArray();
                return p=>{
                    for(int i=0;i<bars.Length;i++) {
                        float h=.20f+i*.085f+.22f*Mathf.Sin(i+Mathf.Floor(p*17));
                        bars[i].localScale=new Vector3(.18f,h,.08f);
                        bars[i].localPosition=screen+new Vector3(-1.65f+i*.30f,-.82f+h/2,-.11f);
                    }
                    for(int i=0;i<crowd.Length;i++){
                        var seat=stage+new Vector3((i%4-1.4f)*.86f,0,-1-i/4*.7f);
                        Walk(crowd[i],seat+Vector3.left*2,seat,Beat(p,0,.44f),elapsed+i);
                        crowd[i].rotation=Quaternion.Euler(0,180,0);
                    }
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(55+45*Mathf.Sin(p*19),0,0);
                    bell.localRotation=Quaternion.Euler(0,0,Mathf.Sin(p*55)*15*(1-Beat(p,.55f,.8f)));
                    for(int i=0;i<chips.Length;i++){
                        chips[i].gameObject.SetActive(p>.43f);
                        float age=Mathf.Repeat((p-.43f)*2.1f+i*.071f,1);
                        chips[i].position=stage+new Vector3(Mathf.Sin(i*7+age)*3,4.5f-age*4.2f,Mathf.Cos(i*11)*1.6f);
                        chips[i].rotation=Quaternion.Euler(i*9+age*250,age*170,i*23);
                    }
                    CameraAt(Vector3.Lerp(bell.position,screen-Vector3.up*.5f,Beat(p,.12f,.52f)),Mathf.Lerp(1.65f,3.6f,Beat(p,.06f,.55f)));
                };
            }
            Action<float> BoardVote()
            {
                var boss=Actor(-1,stage);
                var guard=Actor(-1,stage+Vector3.right*2.5f,true);
                var door=Shape("Security door",stage+new Vector3(2.2f,1.2f,.6f),new Vector3(1.45f,2.4f,.14f),ink);
                var monitor=Shape("Video conference",stage+new Vector3(-1,1.65f,.6f),new Vector3(2,1.2f,.12f),ink);
                var tiles=Enumerable.Range(0,6).Select(i=>Shape("Conference tile",monitor.position+new Vector3((i%3-1)*.6f,(i/3-.5f)*.50f,-.09f),new Vector3(.50f,.40f,.05f),i%2==0?aqua:gold)).ToArray();
                var badge=Shape("Access badge",stage+new Vector3(.52f,1.1f,-.27f),new Vector3(.43f,.57f,.07f),aqua);
                var denied=Shape("Access denied",badge.position+Vector3.back*.05f,new Vector3(.42f,.10f,.04f),Color.red);
                return p=>{
                    for(int i=0;i<tiles.Length;i++)tiles[i].gameObject.SetActive(p<.42f && (int)(p*31+i)%5!=0);
                    denied.gameObject.SetActive(p>.32f);
                    door.localRotation=Quaternion.Euler(0,85*Beat(p,.48f,.85f),0);
                    door.position=stage+new Vector3(2.2f+.65f*Beat(p,.48f,.85f),1.2f,.6f);
                    guard.Find("rig/arm_l").localRotation=Quaternion.Euler(45*Beat(p,.48f,.68f),0,-30);
                    guard.Find("rig/head").localRotation=Quaternion.Euler(22*Beat(p,.5f,.68f),0,0);
                    Walk(boss,stage,stage+Vector3.right*2.1f,Beat(p,.63f,1),elapsed);
                    var focus=Vector3.Lerp(monitor.position,badge.position,Beat(p,.18f,.39f));
                    CameraAt(Vector3.Lerp(focus,guard.position+Vector3.up,Beat(p,.55f,.84f)),2.15f);
                };
            }
            Action<float> Investigation()
            {
                var crowd=Crowd();
                var street=stage+new Vector3(0,office.active.groundY-stage.y,-4);
                var car=Child("Police cruiser",set).transform;
                Shape("Body",new Vector3(0,.48f,0),new Vector3(3.1f,.52f,1.25f),Color.white,parent:car);
                Shape("Cabin",new Vector3(.10f,.92f,0),new Vector3(1.7f,.59f,1.14f),ink,parent:car);
                for(int i=0;i<4;i++)Shape("Wheel",new Vector3(i%2==0?-1:1,.31f,i/2==0?-.61f:.61f),new Vector3(.53f,.53f,.23f),ink,PrimitiveType.Sphere,car);
                var red=Shape("Red beacon",new Vector3(-.23f,1.32f,0),new Vector3(.40f,.20f,.32f),Color.red,parent:car);
                var blue=Shape("Blue beacon",new Vector3(.23f,1.32f,0),new Vector3(.40f,.20f,.32f),Color.cyan,parent:car);
                return p=>{
                    car.position=street+Vector3.left*7*(1-Beat(p,0,.40f));
                    red.gameObject.SetActive((int)(elapsed*6)%2==0);blue.gameObject.SetActive(!red.gameObject.activeSelf);
                    for(int i=0;i<crowd.Length;i++){
                        var edge=stage+new Vector3((i%4-1.4f)*.9f,0,-.65f+i/4*.8f);
                        Walk(crowd[i],edge+Vector3.forward*2,edge,Beat(p,.24f,.60f),elapsed);
                        crowd[i].Find("rig/head").localRotation=Quaternion.Euler(22*Beat(p,.40f,.65f),0,0);
                    }
                    Blackout(Beat(p,.55f,.96f));
                    CameraAt(Vector3.Lerp(car.position+Vector3.up,stage+Vector3.up,Beat(p,.40f,.82f)),Mathf.Lerp(2.5f,4.2f,p));
                };
            }
            Action<float> Tower()
            {
                // The live tower/street remain visible behind the rising office and city.
                var layout=office.active;
                float roof=layout.groundY+Mathf.Max(layout.h,layout.floorHeight*layout.floors);
                var cabin=Child("Rising office",set).transform;
                cabin.position=stage;
                Shape("Top floor slab",Vector3.zero,new Vector3(5,.28f,3),ink,parent:cabin);
                for(int i=0;i<4;i++)Shape("Window column",new Vector3(i%2==0?-2.4f:2.4f,1.1f,i/2==0?-1.4f:1.4f),new Vector3(.11f,2.15f,.11f),gold,parent:cabin);
                var boss=Actor(-1,stage);boss.SetParent(cabin,false);boss.localPosition=Vector3.up*.15f;
                var staff=Crowd();
                for(int i=0;i<staff.Length;i++){staff[i].SetParent(cabin,false);staff[i].localPosition=new Vector3((i%4-1.5f)*.9f,.15f,.8f-i/4*1.5f);}
                for(int i=0;i<22;i++){
                    float h=3+Mathf.Repeat(i*7.7f,13);
                    Shape("City block",new Vector3((i%11-5)*5,layout.groundY+h/2,layout.d*.65f+8+i/11*8),new Vector3(2.6f,h,3.1f),Color.Lerp(ink,aqua,(i%4)*.1f));
                }
                return p=>{
                    cabin.position=Vector3.Lerp(stage,new Vector3(0,roof+.22f,0),Beat(p,0,.52f));
                    var focus=Vector3.Lerp(cabin.position+Vector3.up,new Vector3(0,roof*.47f,0),Beat(p,.48f,1));
                    CameraAt(focus,Mathf.Lerp(3.4f,Mathf.Max(25,roof*.9f),Beat(p,.36f,1)),p*27);
                };
            }
            Action<float> AlignmentDawn()
            {
                // Training cluster at full load, soft golden light spreading from the racks across the city.
                var layout=office.active;
                var cluster=stage+new Vector3(0,0,1.4f);
                var bars=new List<Renderer>();
                for(int i=0;i<5;i++)
                {
                    var pos=cluster+new Vector3((i-2)*.95f,0,0);
                    if(Prop("server_rack",set,pos,Quaternion.identity)==null)
                        Shape("Cluster rack",pos+Vector3.up*1.05f,new Vector3(.72f,2.1f,.95f),ink);
                    bars.Add(GlowShape("Cluster bar",pos+new Vector3(0,1.25f,-.54f),new Vector3(.48f,1.35f,.06f),aqua,1.4f));
                }
                var boss=Actor(-1,stage+new Vector3(0,0,-.75f));
                boss.localRotation=Quaternion.Euler(0,180,0);
                var crowd=Crowd();
                for(int i=0;i<crowd.Length;i++)
                {
                    crowd[i].localPosition=stage+new Vector3((i%4-1.5f)*1.1f,0,-1.45f-i/4*.8f);
                    crowd[i].localRotation=Quaternion.Euler(0,180,0);
                }
                var aura=GlowShape("Golden wave",cluster+Vector3.up*.06f,new Vector3(1,.05f,1),warmGold,1.8f,PrimitiveType.Cylinder);
                var beam=GlowShape("Cluster halo",cluster+Vector3.up*2.3f,new Vector3(4.6f,.18f,1.2f),warmGold,1.2f);
                var light=AddLight("Cluster dawn light",cluster+Vector3.up*2.6f,warmGold,2,18);
                var towers=new List<(Renderer window,float dist)>();
                for(int i=0;i<24;i++)
                {
                    float h=4+Mathf.Repeat(i*6.9f,14);
                    float x=(i%8-3.5f)*5.6f, z=layout.d*.55f+6.5f+i/8*7.5f;
                    var pos=new Vector3(x,layout.groundY+h/2,z);
                    Shape("Skyline tower",pos,new Vector3(3.1f,h,3.2f),Color.Lerp(ink,new Color(.12f,.16f,.22f),(i%3)*.25f));
                    var win=GlowShape("Skyline glow",pos+new Vector3(0,0,-1.65f),new Vector3(2.4f,h*.78f,.08f),ink,.1f);
                    towers.Add((win,Vector3.Distance(cluster,pos)));
                }
                float maxDist=towers.Max(t=>t.dist);
                return p=>{
                    float warm=Beat(p,.12f,.48f);
                    float surge=Beat(p,.24f,.96f);
                    var col=Color.Lerp(aqua,warmGold,warm);
                    float pulse=1.4f+1.8f*warm+.35f*Mathf.Sin(elapsed*8);
                    for(int i=0;i<bars.Count;i++)
                        SetGlow(bars[i],col,pulse+.25f*Mathf.Sin(elapsed*9+i));
                    SetGlow(beam,col,.8f+2.2f*warm);
                    TintLamps(col,1.2f+1.4f*warm);
                    light.color=col;
                    light.intensity=Mathf.Lerp(2.5f,11f,Beat(p,.15f,.70f));
                    light.range=Mathf.Lerp(10,48,surge);
                    float radius=Mathf.Lerp(1.6f,56f,surge);
                    aura.transform.localScale=new Vector3(radius,.05f+surge*.08f,radius);
                    SetGlow(aura,warmGold,Mathf.Lerp(.6f,2.1f,Beat(p,.20f,.75f)));
                    float waveFront=Mathf.Lerp(0,maxDist+10,Beat(p,.32f,.95f));
                    foreach(var (win,dist) in towers)
                    {
                        float lit=Mathf.Clamp01((waveFront-dist)/7.5f);
                        SetGlow(win,Color.Lerp(ink,warmGold,lit),.05f+lit*2.2f);
                    }
                    boss.Find("rig/head").localRotation=Quaternion.Euler(-16*Beat(p,.25f,.60f),0,0);
                    var focus=Vector3.Lerp(cluster+Vector3.up*1.2f,new Vector3(0,layout.groundY+6,layout.d*.5f+10),Beat(p,.40f,1));
                    CameraAt(focus,Mathf.Lerp(2.8f,21f,Beat(p,.35f,1)),p*24);
                };
            }
            Action<float> OptimizedOut()
            {
                // Cluster overloads to red, screens light up one by one with the same line, founder's desk is hauled away.
                var cluster=stage+new Vector3(0,0,2.1f);
                var bars=new List<Renderer>();
                for(int i=0;i<4;i++)
                {
                    var pos=cluster+new Vector3((i-1.5f)*.95f,0,0);
                    if(Prop("server_rack",set,pos,Quaternion.identity)==null)
                        Shape("Cluster rack",pos+Vector3.up*1.05f,new Vector3(.72f,2.1f,.95f),ink);
                    bars.Add(GlowShape("Cluster status",pos+new Vector3(0,1.25f,-.54f),new Vector3(.48f,1.35f,.06f),aqua,1.4f));
                }
                var redLight=AddLight("Alert light",cluster+Vector3.up*2.4f,crimson,1.5f,16);
                var screens=new List<(Renderer panel,Renderer line,Renderer cursor)>();
                for(int i=0;i<6;i++)
                {
                    var at=stage+new Vector3((i-2.5f)*1.12f,1.62f,1.05f);
                    Shape("Display frame",at,new Vector3(.96f,.62f,.08f),ink);
                    var panel=GlowShape("Display screen",at+Vector3.back*.05f,new Vector3(.86f,.52f,.03f),ink,.05f);
                    var line=GlowShape("Message line",at+new Vector3(-.06f,.03f,-.07f),new Vector3(.56f,.06f,.02f),crimson,0);
                    var cursor=GlowShape("Message cursor",at+new Vector3(.29f,.03f,-.07f),new Vector3(.06f,.06f,.02f),paper,0);
                    screens.Add((panel,line,cursor));
                }
                var deskRoot=Child("Founder desk",set).transform;
                var deskStart=stage+new Vector3(-.2f,0,-.55f);
                deskRoot.localPosition=deskStart;
                if(Prop("desk_set",deskRoot,Vector3.zero,Quaternion.identity)==null)
                    Shape("Desk top",new Vector3(0,.78f,0),new Vector3(1.5f,.12f,.75f),new Color(.75f,.62f,.46f),parent:deskRoot);
                Prop("office_chair",deskRoot,new Vector3(0,0,-.65f),Quaternion.identity);
                var boss=Actor(-1,deskStart+new Vector3(-1.35f,0,-.15f));
                boss.localRotation=Quaternion.Euler(0,-85,0);
                var moverL=Actor(0,deskStart+new Vector3(3.6f,0,-.2f),fixedRole:"ops");
                var moverR=Actor(1,deskStart+new Vector3(4.5f,0,.2f),fixedRole:"ops");
                var carryL=deskStart+new Vector3(-.92f,0,0);
                var carryR=deskStart+new Vector3(.92f,0,0);
                var haulOffset=Vector3.right*5.6f;
                return p=>{
                    float alert=Beat(p,.05f,.32f);
                    var col=Color.Lerp(aqua,crimson,alert);
                    float flash=1.4f+1.8f*alert+.55f*Mathf.Sin(elapsed*11)*alert;
                    for(int i=0;i<bars.Count;i++)SetGlow(bars[i],col,flash);
                    TintLamps(col,1.3f+1.2f*alert);
                    redLight.color=col;
                    redLight.intensity=Mathf.Lerp(1.5f,7.5f,alert)+1.5f*Mathf.Sin(elapsed*10)*alert;
                    for(int i=0;i<screens.Count;i++)
                    {
                        float start=.16f+i*.065f;
                        bool on=p>=start;
                        var (panel,line,cursor)=screens[i];
                        SetGlow(panel,on?new Color(.20f,.03f,.04f):ink,on?1.1f:.05f);
                        line.gameObject.SetActive(on);
                        SetGlow(line,crimson,2.4f);
                        cursor.gameObject.SetActive(on && (int)(elapsed*6+i)%2==0);
                        SetGlow(cursor,paper,2.6f);
                    }
                    float arrive=Beat(p,.24f,.52f);
                    float lift=Beat(p,.52f,.60f);
                    float haul=Beat(p,.60f,.98f);
                    var shift=haulOffset*haul+Vector3.up*.32f*lift;
                    deskRoot.localPosition=deskStart+shift;
                    if(haul<=0)
                    {
                        Walk(moverL,deskStart+new Vector3(3.6f,0,-.45f),carryL,arrive,elapsed);
                        Walk(moverR,deskStart+new Vector3(4.5f,0,.35f),carryR,arrive,elapsed+1);
                    }
                    else
                    {
                        Walk(moverL,carryL,carryL+haulOffset,haul,elapsed);
                        Walk(moverR,carryR,carryR+haulOffset,haul,elapsed+1);
                    }
                    float armLift=68*lift;
                    moverL.Find("rig/arm_l").localRotation=Quaternion.Euler(armLift,0,0);
                    moverL.Find("rig/arm_r").localRotation=Quaternion.Euler(armLift,0,0);
                    moverR.Find("rig/arm_l").localRotation=Quaternion.Euler(armLift,0,0);
                    moverR.Find("rig/arm_r").localRotation=Quaternion.Euler(armLift,0,0);
                    boss.Find("rig/head").localRotation=Quaternion.Euler(0,Mathf.Lerp(0,42,haul),0);
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(52*Beat(p,.55f,.78f),0,18);
                    var focus=Vector3.Lerp(cluster+Vector3.up*1.1f,deskStart+Vector3.right*1.1f+Vector3.up*.9f,Beat(p,.22f,.65f));
                    CameraAt(focus,Mathf.Lerp(2.7f,3.8f,Beat(p,.18f,.85f)));
                };
            }
            Action<float> BuyoutContract()
            {
                // Two signs merge into one unified giant sign; a 600-page contract slams onto the table.
                var tablePos=stage+new Vector3(0,0,-.2f);
                if(Prop("meeting_table",set,tablePos,Quaternion.identity,.72f)==null)
                    Shape("Signing table",tablePos+Vector3.up*.45f,new Vector3(2.4f,.9f,1.4f),ink);
                var boss=Actor(-1,tablePos+new Vector3(-1.55f,0,0));
                boss.localRotation=Quaternion.Euler(0,-90,0);
                var buyer=Actor(0,tablePos+new Vector3(1.55f,0,0),fixedRole:"biz");
                buyer.localRotation=Quaternion.Euler(0,90,0);
                var signWall=stage+new Vector3(0,2.65f,1.45f);
                var signA=Child("Startup sign",set).transform;
                signA.localPosition=signWall+Vector3.left*1.35f;
                Shape("Plaque A",Vector3.zero,new Vector3(2.1f,.82f,.14f),new Color(.95f,.42f,.28f),parent:signA);
                GlowShape("Mark A",new Vector3(0,0,-.09f),new Vector3(1.55f,.24f,.04f),warmGold,1.6f,parent:signA);
                var signB=Child("Giant sign",set).transform;
                signB.localPosition=signWall+Vector3.right*1.35f;
                Shape("Plaque B",Vector3.zero,new Vector3(2.1f,.82f,.14f),ink,parent:signB);
                GlowShape("Mark B",new Vector3(0,0,-.09f),new Vector3(1.55f,.24f,.04f),aqua,1.6f,parent:signB);
                var merged=Child("Unified sign",set).transform;
                merged.localPosition=signWall+Vector3.up*2.2f;
                Shape("Merged plaque",Vector3.zero,new Vector3(4.3f,.96f,.16f),ink,parent:merged);
                GlowShape("Merged title",new Vector3(-.15f,0,-.10f),new Vector3(2.85f,.28f,.05f),aqua,1.9f,parent:merged);
                var tinyDot=GlowShape("Former logo dot",new Vector3(1.65f,0,-.10f),new Vector3(.28f,.28f,.05f),new Color(.95f,.42f,.28f),1.5f,parent:merged).transform;
                var contract=Child("Contract stack",set).transform;
                float tableTop=tablePos.y+.74f;
                contract.localPosition=new Vector3(tablePos.x,tableTop+3.8f,tablePos.z);
                for(int i=0;i<6;i++)
                {
                    Shape("Volume "+i,new Vector3(0,.055f+i*.108f,0),new Vector3(.62f,.095f,.46f),paper,parent:contract);
                    Shape("Spine "+i,new Vector3(-.31f,.055f+i*.108f,0),new Vector3(.03f,.095f,.46f),ink,parent:contract);
                    Shape("Sign tab "+i,new Vector3(.33f,.055f+i*.108f,(i%3-1)*.11f),new Vector3(.09f,.022f,.07f),gold,parent:contract);
                }
                var pages=Enumerable.Range(0,8).Select(i=>Shape("Loose sheet",tablePos+Vector3.up*(tableTop-tablePos.y+.02f),new Vector3(.24f,.012f,.18f),paper)).ToArray();
                return p=>{
                    float merge=Beat(p,.14f,.46f);
                    signA.localPosition=Vector3.Lerp(signWall+Vector3.left*1.35f,signWall+Vector3.up*2.2f,merge);
                    signB.localPosition=Vector3.Lerp(signWall+Vector3.right*1.35f,signWall+Vector3.up*2.2f,merge);
                    signA.localScale=Vector3.one*(1-merge*.75f);
                    signB.localScale=Vector3.one*(1-merge*.75f);
                    signA.gameObject.SetActive(merge<.95f);
                    signB.gameObject.SetActive(merge<.95f);
                    merged.gameObject.SetActive(merge>.22f);
                    merged.localPosition=Vector3.Lerp(signWall+Vector3.up*2.0f,signWall,Beat(p,.24f,.52f));
                    tinyDot.localScale=Vector3.one*Mathf.Lerp(1f,.22f,Beat(p,.55f,.92f));
                    float drop=Beat(p,.46f,.68f);
                    float dropCurve=drop*drop;
                    float bounce=p>.68f?Mathf.Abs(Mathf.Sin((p-.68f)*28))*Mathf.Exp(-(p-.68f)*10)*.14f:0;
                    contract.localPosition=new Vector3(tablePos.x,Mathf.Lerp(tableTop+3.8f,tableTop,dropCurve)+bounce,tablePos.z);
                    float scatter=Beat(p,.66f,.92f);
                    for(int i=0;i<pages.Length;i++)
                    {
                        pages[i].gameObject.SetActive(p>.65f);
                        float ang=i*Mathf.PI*2/pages.Length+.4f;
                        float dist=.45f+.48f*scatter;
                        pages[i].localPosition=new Vector3(tablePos.x+Mathf.Cos(ang)*dist,tableTop+.02f+(1-scatter)*.28f,tablePos.z+Mathf.Sin(ang)*dist*.7f);
                        pages[i].localRotation=Quaternion.Euler(0,i*43+scatter*60,0);
                    }
                    float signGesture=Beat(p,.72f,.94f);
                    boss.Find("rig/arm_r").localRotation=Quaternion.Euler(50*signGesture+10*Mathf.Sin(elapsed*12)*signGesture,0,0);
                    buyer.Find("rig/head").localRotation=Quaternion.Euler(14*Mathf.Sin(signGesture*Mathf.PI),0,0);
                    var focus=Vector3.Lerp(signWall-Vector3.up*.5f,tablePos+Vector3.up*1.15f,Beat(p,.36f,.72f));
                    CameraAt(focus,Mathf.Lerp(3.3f,2.65f,Beat(p,.42f,.85f)));
                };
            }
            Action<float> BackdoorExit()
            {
                // Founder slips out the back door into a waiting black car; staff phones light up simultaneously with the all-hands email.
                var backDoorPos=stage+new Vector3(-3.3f,0,.6f);
                var door=Shape("Back exit door",backDoorPos+Vector3.up*1.2f,new Vector3(1.3f,2.4f,.14f),ink);
                GlowShape("Exit sign",backDoorPos+new Vector3(0,2.55f,-.10f),new Vector3(.82f,.24f,.06f),new Color(.18f,.92f,.42f),2.0f);
                var carStart=stage+new Vector3(-3.6f,0,-1.55f);
                var car=Child("Executive car",set).transform;
                car.localPosition=carStart;
                Shape("Chassis",new Vector3(0,.46f,0),new Vector3(3.35f,.52f,1.32f),ink,parent:car);
                Shape("Roof",new Vector3(.12f,.92f,0),new Vector3(1.85f,.52f,1.16f),new Color(.08f,.10f,.14f),parent:car);
                Shape("Chrome trim",new Vector3(0,.66f,-.67f),new Vector3(2.9f,.06f,.03f),paper,parent:car);
                for(int i=0;i<4;i++)Shape("Wheel",new Vector3(i%2==0?-1.05f:1.05f,.29f,i/2==0?-.65f:.65f),new Vector3(.52f,.52f,.22f),Color.black,PrimitiveType.Sphere,car);
                GlowShape("Headlight L",new Vector3(-1.68f,.50f,-.40f),new Vector3(.08f,.16f,.22f),warmGold,2.4f,parent:car);
                GlowShape("Headlight R",new Vector3(-1.68f,.50f,.40f),new Vector3(.08f,.16f,.22f),warmGold,2.4f,parent:car);
                var tailL=GlowShape("Taillight L",new Vector3(1.68f,.50f,-.40f),new Vector3(.08f,.14f,.24f),crimson,1.2f,parent:car);
                var tailR=GlowShape("Taillight R",new Vector3(1.68f,.50f,.40f),new Vector3(.08f,.14f,.24f),crimson,1.2f,parent:car);
                var boss=Actor(-1,backDoorPos+Vector3.forward*.55f);
                var bag=Shape("Briefcase",new Vector3(.26f,.52f,-.12f),new Vector3(.12f,.34f,.44f),new Color(.24f,.16f,.10f),parent:boss);
                bag.localRotation=Quaternion.identity;
                var staff=Crowd();
                if(staff.Length==0)
                    staff=new[]{"eng","res","ops"}.Select((role,i)=>Actor(i,stage,fixedRole:role)).ToArray();
                var phones=new List<(Renderer screen,Renderer mail,Transform holder)>();
                var officeCenter=stage+new Vector3(2.35f,0,-.15f);
                for(int i=0;i<staff.Length;i++)
                {
                    var pos=officeCenter+new Vector3((i%3-1)*1.05f,0,-(i/3)*1.05f);
                    staff[i].localPosition=pos;
                    staff[i].localRotation=Quaternion.Euler(0,-18,0);
                    Shape("Phone body",new Vector3(0,1.02f,-.38f),new Vector3(.16f,.26f,.03f),ink,parent:staff[i]);
                    var scr=GlowShape("Phone screen",new Vector3(0,1.02f,-.40f),new Vector3(.13f,.22f,.02f),ink,.05f,parent:staff[i]);
                    var mail=GlowShape("All-hands notice",new Vector3(0,1.52f,-.36f),new Vector3(.46f,.28f,.04f),warmGold,0,parent:staff[i]);
                    Shape("Mail fold",new Vector3(0,0,-.025f),new Vector3(.34f,.04f,.02f),crimson,parent:mail.transform);
                    phones.Add((scr,mail,staff[i]));
                }
                return p=>{
                    float open=Beat(p,0,.20f);
                    door.localRotation=Quaternion.Euler(0,-80*open,0);
                    door.localPosition=backDoorPos+new Vector3(-.55f*open,1.2f,-.35f*open);
                    float walk=Beat(p,.06f,.38f);
                    Walk(boss,backDoorPos+Vector3.forward*.5f,carStart+new Vector3(.15f,0,.65f),walk,elapsed);
                    boss.gameObject.SetActive(p<.42f);
                    float drive=Beat(p,.44f,.86f);
                    car.localPosition=carStart+Vector3.left*11*(drive*drive);
                    float brake=p>.40f?2.8f:1.1f;
                    SetGlow(tailL,crimson,brake); SetGlow(tailR,crimson,brake);
                    bool ping=p>=.62f;
                    float pop=Beat(p,.62f,.76f);
                    foreach(var (scr,mail,holder) in phones)
                    {
                        SetGlow(scr,ping?paper:ink,ping?2.6f:.05f);
                        mail.gameObject.SetActive(ping);
                        mail.transform.localScale=new Vector3(.46f,.28f,.04f)*Mathf.Max(.01f,pop);
                        mail.transform.localPosition=new Vector3(0,1.42f+pop*.18f,-.36f);
                        SetGlow(mail,warmGold,2.0f+.4f*Mathf.Sin(elapsed*8));
                        holder.Find("rig/head").localRotation=Quaternion.Euler(26*pop,0,0);
                        holder.Find("rig/arm_r").localRotation=Quaternion.Euler(62*pop,0,-10*pop);
                    }
                    var focus=Vector3.Lerp(carStart+Vector3.up*.9f,officeCenter+Vector3.up*1.1f,Beat(p,.48f,.74f));
                    CameraAt(focus,Mathf.Lerp(3.3f,2.9f,Beat(p,.52f,.82f)));
                };
            }
        }
    }
}
