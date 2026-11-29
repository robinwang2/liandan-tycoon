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
            readonly Material surface;
            readonly Color ink=new Color(.055f,.085f,.12f),gold=new Color(1,.64f,.12f),aqua=new Color(.07f,.82f,.72f);
            float elapsed;
            public bool Finished => elapsed>=duration;

            public EndingFilm(Office office,string id,float seconds)
            {
                this.office=office; duration=seconds;
                set=Child("Ending "+id,office.room.transform).transform;
                surface=GameShell.Required<Material>("Whitebox");
                var layout=office.active;
                float y=layout.groundY+Mathf.Max(0,layout.floor)*layout.floorHeight;
                stage=new Vector3(0,y,-layout.d*.36f);
                darken=office.lamps.Where(l=>l.kind is LampKind.Rack or LampKind.Screen or LampKind.Pixels)
                    .OrderBy(l=>l.renderer.transform.position.x).ToList();
                office.team.SetActive(false);
                pose=id switch {
                    "bankrupt"=>Liquidation(), "ipo"=>OpeningBell(), "ousted"=>BoardVote(),
                    "jail"=>Investigation(), "giant"=>Tower(), _=>throw new ArgumentOutOfRangeException(nameof(id))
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
                office.team.SetActive(true); Remove(set.gameObject);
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
            Transform Actor(int i,Vector3 at,bool security=false)
            {
                bool boss=i<0 && !security;
                string role=security?"legal":boss?"eng":office.endingRoles[i];
                string id=security?"guard":boss?"founder":office.endingIds?[i]??"e"+i;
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
        }
    }
}
