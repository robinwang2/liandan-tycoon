using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        readonly Dictionary<string,Worker> staff=new();
        readonly List<Worker> workers=new();
        readonly List<Chair> chairs=new();
        static readonly int BaseColor=Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock block=null!;

        // Must match src/scene3a/office.js workstation chair parameters exactly.
        const float ChairOccupiedPush=.04f,ChairEmptyPushMin=.15f,ChairEmptyPushSpan=.06f;
        const float ChairEmptyYawMin=16f,ChairEmptyYawSpan=18f,ChairSmoothK=8f;

        static float ChairHash(int seed,int salt)
        {
            uint n=(uint)seed^unchecked((uint)(salt+1)*0x9e3779b1u);
            n=unchecked((n^(n>>16))*0x21f0aaadu);
            n=unchecked((n^(n>>15))*0x735a2d97u);
            return (n^(n>>15))/4294967296f;
        }

        // Backrest/headrest vertices (y > 0.70m) must sit on +Z (away from the desk at -Z).
        // If their average local Z is negative, the imported chair mesh is reversed 180 deg.
        static bool NeedsChairFlip(GameObject root,bool fallbackWhenUnreadable)
        {
            float sumZ=0f;
            int count=0;
            var rootToLocal=root.transform.worldToLocalMatrix;
            foreach(var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if(mf.name.Contains("_LOD1") || mf.name.Contains("_LOD2"))continue;
                var mesh=mf.sharedMesh;
                if(!mesh || !mesh.isReadable)continue;
                var m=rootToLocal*mf.transform.localToWorldMatrix;
                var verts=mesh.vertices;
                for(int i=0;i<verts.Length;i++)
                {
                    var pt=m.MultiplyPoint3x4(verts[i]);
                    if(pt.y<=.70f)continue;
                    sumZ+=pt.z;
                    count++;
                }
            }
            return count>0?sumZ<0f:fallbackWhenUnreadable;
        }

        sealed class Chair
        {
            public readonly Transform Root;
            public readonly Vector3 RestPosition,BackDir;
            public readonly Quaternion RestRotation;
            public readonly float EmptyPush,EmptyYawDeg;
            public readonly int Seed;
            public float ExtraBack;
            public Transform? Desk;
            public bool Occupied,EndingOverride;
            public float Open { get; private set; }
            public Chair(Transform root,int seed)
            {
                Root=root; Seed=seed;
                RestPosition=root.localPosition;
                RestRotation=root.localRotation;
                BackDir=RestRotation*Vector3.forward;
                float dir=ChairHash(seed,0)<.5f?-1f:1f;
                EmptyYawDeg=dir*(ChairEmptyYawMin+ChairHash(seed,1)*ChairEmptyYawSpan);
                EmptyPush=ChairEmptyPushMin+ChairHash(seed,2)*ChairEmptyPushSpan;
                Open=1f;
            }
            public void SetOpen(float value)
            {
                Open=Mathf.Clamp01(value);
                float push=ExtraBack+Mathf.Lerp(ChairOccupiedPush,EmptyPush,Open);
                Root.localPosition=RestPosition+BackDir*push;
                // Web +Y rotation maps to Unity -Y rotation under Z-flip.
                Root.localRotation=RestRotation*Quaternion.Euler(0,-EmptyYawDeg*Open,0);
            }
            public void Step(float dt)
            {
                float target=Occupied?0f:1f;
                float next=dt>0f?Mathf.Lerp(Open,target,1f-Mathf.Exp(-dt*ChairSmoothK)):Open;
                SetOpen(next);
            }
        }

        void RegisterChair(Transform root,int seed) => chairs.Add(new Chair(root,seed));

        void BindChairsToDesks()
        {
            var deskList=props.Where(p=>p && p.name=="desk_set").ToArray();
            foreach(var chair in chairs)
            {
                Transform? best=null;
                float bestDist=1.4f;
                foreach(var desk in deskList)
                {
                    var dp=desk.transform.localPosition;
                    if(Mathf.Abs(dp.y-chair.RestPosition.y)>.5f)continue;
                    float dist=Vector2.Distance(new Vector2(dp.x,dp.z),new Vector2(chair.RestPosition.x,chair.RestPosition.z));
                    if(dist<bestDist){bestDist=dist;best=desk.transform;}
                }
                chair.Desk=best;
                if(best!=null)
                {
                    float along=Vector3.Dot(chair.RestPosition-best.localPosition,chair.BackDir);
                    if(along>.2f && along<.68f)chair.ExtraBack=.70f-along;
                }
            }
        }

        Chair? FindChairNear(Vector3 seatPos)
        {
            Chair? best=null;
            float bestDist=.35f;
            foreach(var chair in chairs)
            {
                if(Mathf.Abs(chair.RestPosition.y-seatPos.y)>.25f)continue;
                float dist=Vector2.Distance(new Vector2(chair.RestPosition.x,chair.RestPosition.z),new Vector2(seatPos.x,seatPos.z));
                if(dist<bestDist){bestDist=dist;best=chair;}
            }
            return best;
        }

        Chair? FindChairFor(Transform root) => chairs.FirstOrDefault(c=>c.Root==root);

        Chair? FindChairForSlot(int slot)
        {
            if(active==null)return null;
            var seat=active.actors.FirstOrDefault(s=>s.pose=="sit" && s.slot==slot);
            if(seat==null)return null;
            return FindChairNear(new Vector3(seat.p[0],seat.p[1],seat.p[2]));
        }

        public Transform? ChairAtSlot(int slot) => FindChairForSlot(slot)?.Root;
        public Transform? DeskAtSlot(int slot) => FindChairForSlot(slot)?.Desk;
        public Transform? StaffAtSlot(int slot) => workers.FirstOrDefault(w=>w.Slot==slot && w.Group!="founder")?.Root;
        public float ChairOpenAtSlot(int slot) => FindChairForSlot(slot)?.Open??-1f;

        void UpdateChairs(float dt,bool snap)
        {
            if(chairs.Count==0)return;
            if(endingFilm==null)
            {
                for(int i=0;i<chairs.Count;i++)chairs[i].Occupied=false;
                for(int i=0;i<workers.Count;i++)
                {
                    var w=workers[i];
                    if(w.IsSeatedNow && w.AssignedChair!=null)w.AssignedChair.Occupied=true;
                }
            }
            for(int i=0;i<chairs.Count;i++)
            {
                var c=chairs[i];
                if(c.EndingOverride)continue;
                if(snap)c.SetOpen(c.Occupied?0f:1f);
                else c.Step(dt);
            }
        }

        void TintActor(Renderer renderer,string hex,Look look)
        {
            string sample="#"+hex;
            string? tint=Array.IndexOf(Look.Skins,sample)>=0?look.Skin:
                Array.IndexOf(Look.Hairs,sample)>=0?look.Hair:null;
            if(tint==null)return;
            ColorUtility.TryParseHtmlString(tint,out var color);
            block.Clear(); block.SetColor(BaseColor,color); renderer.SetPropertyBlock(block);
        }

        void SyncStaff(string[] roles,string[]? ids,float[]? moods,string outfit,bool arrivals)
        {
            if(!Look.FounderOutfits.ContainsKey(outfit))outfit="turtleneck";
            var keys=ids??Enumerable.Range(0,roles.Length).Select(i=>"e"+i).ToArray();
            var wanted=new HashSet<string>(keys){"founder-"+outfit};
            for(int i=workers.Count-1;i>=0;i--)
            {
                var w=workers[i];
                if(wanted.Contains(w.Id))continue;
                staff.Remove(w.Id); workers.RemoveAt(i); Remove(w.Root.gameObject);
            }
            foreach(var group in active.actors.GroupBy(s=>s.role=="founder" || active.level>=5?s.role:"staff"))
            {
                var seats=group.OrderBy(s=>s.slot).ToArray();
                bool boss=group.Key=="founder";
                for(int i=0;i<(boss?1:roles.Length);i++)
                {
                    if(!boss && active.level>=5 && group.Key!=roles[i])continue;
                    string id=boss?"founder-"+outfit:keys[i];
                    if(!staff.TryGetValue(id,out var w))
                    {
                        int slot=0;
                        while(workers.Exists(other=>other.Group==group.Key && other.Slot==slot))slot++;
                        var seat=seats[slot<seats.Length?slot:active.level<5?0:slot%seats.Length];
                        var look=boss?Look.Founder(outfit):Look.Of(id,roles[i]);
                        string key=look.ModelKey;
                        var actor=AddModel(actorModels[key],id,team.transform,look);
                        seat.Apply(actor.transform);
                        bool sitSeat=seat.pose=="sit" && (slot<seats.Length || active.level<5);
                        var assignedChair=sitSeat?FindChairNear(actor.transform.localPosition):null;
                        w=new Worker(actor.transform,id,group.Key,slot,sitSeat,boss,arrivals && !boss,active,assignedChair);
                        staff.Add(id,w); workers.Add(w);
                    }
                    w.Tired=!boss && moods!=null && moods[i]<30;
                }
            }
            UpdateChairs(0f,snap:!arrivals);
        }

        sealed class Worker
        {
            public readonly string Id,Group;
            public readonly int Slot;
            public bool Tired;
            public Vector3 HomePosition=>home;
            public bool IsSeated=>seated;
            public bool IsBoss=>boss;
            public readonly Transform Root;
            public readonly Chair? AssignedChair;
            public Transform? AssignedDesk => AssignedChair?.Desk;
            public bool IsSeatedNow => seated && waypoint>=entry.Length && excursion==0;
            readonly Transform rig,head,leftArm,rightArm,leftLeg,rightLeg;
            readonly Vector3 home,aisle,paceEnd;
            readonly Vector3[] entry;
            readonly bool seated,boss;
            readonly float phase,interval;
            int waypoint,excursion;
            bool returning;
            float wait;
            public Worker(Transform root,string id,string group,int slot,bool seated,bool boss,bool arrive,Layout layout,Chair? chair)
            {
                Root=root; Id=id; Group=group; Slot=slot; AssignedChair=chair;
                this.seated=seated; this.boss=boss;
                rig=root.Find("rig"); head=rig.Find("head"); leftArm=rig.Find("arm_l"); rightArm=rig.Find("arm_r");
                leftLeg=rig.Find("leg_l"); rightLeg=rig.Find("leg_r");
                home=root.localPosition; aisle=home+Vector3.left*.95f;
                paceEnd=new Vector3(home.x,home.y,-Mathf.Min(layout.d/2-3.4f,1.4f));
                uint hash=Look.Hash(id);
                phase=boss?0:int.TryParse(id.AsSpan(1),out int n)?n*1.7f:hash%1000*.017f;
                interval=32+hash%29;
                wait=boss?1:12+hash%31;
                bool tower=layout.level>=5;
                float doorX=tower?layout.w/2+.4f:-layout.w/2;
                float doorZ=-layout.d/2+(tower?3.2f:1.8f);
                entry=arrive?new[]{new Vector3(tower?doorX:doorX+1,home.y,doorZ),
                    new Vector3(aisle.x,home.y,doorZ),aisle,home}:Array.Empty<Vector3>();
                if(arrive)root.localPosition=new Vector3(tower?doorX:doorX-1.4f,home.y,doorZ);
                Step(0,0);
            }
            bool Move(Vector3 target,float distance)
            {
                var delta=target-Root.localPosition;
                if(delta.sqrMagnitude>.00001f)Root.localRotation=Quaternion.LookRotation(-delta);
                Root.localPosition=Vector3.MoveTowards(Root.localPosition,target,distance);
                return Root.localPosition==target;
            }
            public void Step(float time,float dt)
            {
                float t=time+phase;
                bool walking=false;
                if(waypoint<entry.Length)
                {
                    walking=true;
                    if(Move(entry[waypoint],3.2f*dt) && ++waypoint==entry.Length)Root.localRotation=Quaternion.identity;
                }
                else if(boss)
                {
                    if((wait-=dt)<=0)
                    {
                        walking=true;
                        if(Move(returning?home:paceEnd,1.1f*dt)){returning=!returning;wait=2+Mathf.Repeat(t,3);}
                    }
                }
                else if(seated)
                {
                    // A short walk in the same side aisle the web uses for arrivals.
                    if(excursion==0 && (wait-=dt)<=0)excursion=1;
                    if(excursion!=0)
                    {
                        walking=true;
                        Vector3 target=excursion==2?aisle+Vector3.forward*.55f:excursion==4?home:aisle;
                        if(Move(target,1.1f*dt) && ++excursion==5)
                        {excursion=0;wait=interval;Root.localRotation=Quaternion.identity;}
                    }
                }
                bool sit=seated && !walking;
                float swing=walking?Mathf.Sin(t*11)*.7f:0;
                bool stretch=sit && Mathf.Sin(t*.21f)>.93f;
                float amp=Tired?.025f:.10f;
                float left=sit?(stretch?-2.9f:-1.28f+Mathf.Sin(t*10)*amp):-swing*.8f;
                float right=sit?(stretch?-2.9f:-1.28f+Mathf.Cos(t*10.5f)*amp):swing*.8f;
                RotateX(leftArm,left); RotateX(rightArm,right);
                RotateX(leftLeg,sit?-1.5f:swing); RotateX(rightLeg,sit?-1.5f:-swing);
                float pitch=sit?(stretch?-.35f:(Tired?.32f:.06f)+Mathf.Sin(t*.8f)*.05f):0;
                float yaw=walking?0:sit?Mathf.Sin(t*.55f)*.28f:Mathf.Sin(t*.7f)*.5f;
                head.localRotation=Quaternion.Euler(-pitch*Mathf.Rad2Deg,-yaw*Mathf.Rad2Deg,0);
                float y=sit?.14f+Mathf.Sin(t*2.2f)*.006f:Mathf.Abs(Mathf.Sin(t*(walking?11:1.6f)))*(walking?.05f:.02f);
                rig.localPosition=Vector3.up*y;
            }
            static void RotateX(Transform node,float radians) =>
                node.localRotation=Quaternion.AngleAxis(-radians*Mathf.Rad2Deg,Vector3.right);
        }
    }
}
