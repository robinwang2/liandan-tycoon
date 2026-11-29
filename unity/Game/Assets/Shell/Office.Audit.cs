using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        [Serializable] public class Footprint
        {
            public string id="";
            public float x,z,w,d;
            public Rect Rect => new Rect(x-w/2,-z-d/2,w,d);
        }
        readonly List<GameObject> props=new();
        readonly HashSet<GameObject> excludedTrees=new();
        static bool Tree(string id)=>id.StartsWith("tree_") || id=="lemon_tree";
        static bool Vehicle(string id)=>id.StartsWith("car_") || id is "car" or "robotaxi" or "van_delivery" or "scooter_delivery" or "bus_city" or "food_truck";
        static Bounds BoundsOf(Renderer[] renderers)
        {
            var bounds=renderers[0].bounds;
            foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);
            return bounds;
        }
        static Rect GroundBounds(GameObject obj)
        {
            var b=BoundsOf(obj.GetComponentsInChildren<Renderer>());
            return Rect.MinMaxRect(b.min.x,b.min.z,b.max.x,b.max.z);
        }
        List<(string id,Rect rect)> Obstacles()
        {
            var result=(street.obstacles??Array.Empty<Footprint>()).Select(o=>(o.id,o.Rect)).ToList();
            foreach(var obj in props.Where(p=>p && p.name=="picket_fence"))
                result.Add((Id(obj),GroundBounds(obj)));
            return result;
        }
        static string Id(GameObject obj)=>obj.name+"@"+obj.transform.position.ToString("F1");

        // Imported crowns can exceed the footprint specified by the procedural prop.
        // Keep the tree on its strip of pavement and leave out sites with no clearance.
        void PlaceTrees()
        {
            var blocks=Obstacles();
            foreach(var tree in props.Where(p=>p && Tree(p.name)))
            {
                var original=tree.transform.position;
                var rect=GroundBounds(tree);
                if(!blocks.Any(b=>rect.Overlaps(b.rect)))continue;
                bool placed=false;
                foreach(var offset in new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down})
                {
                    var shifted=rect; shifted.position+=offset*.55f;
                    if(blocks.Any(b=>shifted.Overlaps(b.rect)))continue;
                    tree.transform.position=original+new Vector3(offset.x,0,offset.y)*.55f;
                    placed=true;break;
                }
                if(!placed){excludedTrees.Add(tree);tree.SetActive(false);}
            }
        }

        // Compare oriented vehicle bounds on all four horizontal separating axes.
        // Axis-aligned boxes grow across the adjacent lane as a bus turns.
        sealed class VehicleBounds
        {
            public readonly Transform root;
            readonly Bounds local;
            readonly float minY,maxY;
            public VehicleBounds(GameObject obj)
            {
                root=obj.transform;
                bool first=true;
                float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
                foreach(var r in obj.GetComponentsInChildren<Renderer>())
                {
                    if(!r || !r.enabled || !r.gameObject.activeInHierarchy)continue;
                    if(r.GetComponent<TextMesh>()!=null)continue;
                    string n=r.gameObject.name;
                    if(n.StartsWith("FxGlow",StringComparison.Ordinal) || n.StartsWith("MonitorGlow",StringComparison.Ordinal))continue;
                    var matrix=root.worldToLocalMatrix*r.localToWorldMatrix;
                    var b=r.localBounds;
                    for(int i=0;i<8;i++)
                    {
                        var p=matrix.MultiplyPoint3x4(new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z));
                        if(first){local=new Bounds(p,Vector3.zero);first=false;}
                        else local.Encapsulate(p);
                    }
                    if(r.bounds.min.y<lo)lo=r.bounds.min.y;
                    if(r.bounds.max.y>hi)hi=r.bounds.max.y;
                }
                minY=lo; maxY=hi;
            }
            float Extent(Vector3 axis)=>Mathf.Abs(Vector3.Dot(root.TransformVector(Vector3.right*local.extents.x),axis))
                +Mathf.Abs(Vector3.Dot(root.TransformVector(Vector3.forward*local.extents.z),axis));
            public bool Hits(VehicleBounds other,float tolerance=0f)
            {
                if(minY>=other.maxY || maxY<=other.minY)return false;
                var delta=root.TransformPoint(local.center)-other.root.TransformPoint(other.local.center);
                bool Apart(Vector3 axis)=>Mathf.Abs(Vector3.Dot(delta,axis))+tolerance>=Extent(axis)+other.Extent(axis);
                return !Apart(root.right) && !Apart(root.forward) && !Apart(other.root.right) && !Apart(other.root.forward);
            }
        }
        List<VehicleBounds> Vehicles()
        {
            var boxes=props.Where(p=>p && p.activeInHierarchy && Vehicle(p.name)).Select(p=>new VehicleBounds(p)).ToList();
            if(van && van!.activeInHierarchy)boxes.Add(new VehicleBounds(van));
            return boxes;
        }
        static IEnumerable<string> Contacts(List<VehicleBounds> boxes)
        {
            for(int i=0;i<boxes.Count;i++)for(int j=i+1;j<boxes.Count;j++)
                if(boxes[i].Hits(boxes[j]))yield return Id(boxes[i].root.gameObject)+" / "+Id(boxes[j].root.gameObject);
        }
        public void AuditTrafficLoop()
        {
            var boxes=Vehicles();
            var initial=cars.Select(c=>(c.distance,c.spin,c.distanceToStop,c.distanceToClear)).ToArray();
            float duration=cars.Select((c,i)=>street.lanes[i%2].length/Mathf.Abs(c.speed)).DefaultIfEmpty(0).Max();
            var hits=new HashSet<string>();
            try
            {
                for(float t=0;t<duration;t+=.1f)
                {
                    StepStreet(.1f);
                    foreach(var pair in Contacts(boxes))hits.Add(pair);
                }
            }
            finally
            {
                for(int i=0;i<cars.Length;i++)(cars[i].distance,cars[i].spin,cars[i].distanceToStop,cars[i].distanceToClear)=initial[i];
                StepStreet(0);
            }
            Debug.Log($"Office traffic loop {active.traffic}: intersections={hits.Count} "+string.Join(", ",hits));
            if(hits.Count!=0)throw new InvalidOperationException(string.Join("\n",hits));
        }
        public List<string> Intersections()
        {
            var pairs=new List<string>();
            var blocks=Obstacles();
            pairs.AddRange(Contacts(Vehicles()));
            foreach(var obj in props.Where(p=>p && p.activeInHierarchy))
            {
                if(Tree(obj.name)){
                    var rect=GroundBounds(obj);
                    foreach(var b in blocks)if(rect.Overlaps(b.rect))pairs.Add(Id(obj)+" / "+b.id);
                }

            }

            foreach(var tree in street.grove??Array.Empty<Footprint>())
                foreach(var b in blocks)if(tree.Rect.Overlaps(b.rect))pairs.Add($"{tree.id}@{tree.x},{tree.z} / {b.id}");

            AuditWorkstations(pairs);
            return pairs;
        }

        void AuditWorkstations(List<string> pairs)
        {
            var ignored=endingFilm?.IgnoredSceneProps;
            var moved=endingFilm?.MovedSceneProps;
            bool Skip(Transform tr)=>(ignored!=null && ignored.Contains(tr)) || (moved!=null && moved.Contains(tr));
            var chairBoxes=new List<VehicleBounds>();
            var deskBoxes=new List<VehicleBounds>();
            foreach(var obj in props)
            {
                if(!obj || !obj.activeInHierarchy || Skip(obj.transform))continue;
                if(obj.name=="office_chair")chairBoxes.Add(new VehicleBounds(obj));
                else if(obj.name=="desk_set")deskBoxes.Add(new VehicleBounds(obj));
            }
            for(int i=0;i<chairBoxes.Count;i++)
            {
                for(int j=0;j<deskBoxes.Count;j++)
                    if(chairBoxes[i].Hits(deskBoxes[j],.015f))
                        pairs.Add(Id(chairBoxes[i].root.gameObject)+" / "+Id(deskBoxes[j].root.gameObject));
                for(int j=i+1;j<chairBoxes.Count;j++)
                    if(chairBoxes[i].Hits(chairBoxes[j],.015f))
                        pairs.Add(Id(chairBoxes[i].root.gameObject)+" / "+Id(chairBoxes[j].root.gameObject));
            }
            if(endingFilm!=null || !team || !team.activeInHierarchy)return;
            foreach(var w in workers)
            {
                if(!w.IsSeatedNow || w.AssignedChair==null || w.AssignedDesk==null)continue;
                var chair=w.AssignedChair;
                var desk=w.AssignedDesk;
                if(!chair.Root || !chair.Root.gameObject.activeInHierarchy || !desk.gameObject.activeInHierarchy)continue;
                if(NeedsChairFlip(chair.Root.gameObject,fallbackWhenUnreadable:false))
                    pairs.Add($"chair-backwards:{w.Id}");
                var toDesk=desk.position-w.Root.position; toDesk.y=0f;
                var workerFace=-w.Root.forward; workerFace.y=0f;
                if(toDesk.sqrMagnitude>1e-4f && workerFace.sqrMagnitude>1e-4f &&
                   Vector3.Dot(workerFace.normalized,toDesk.normalized)<.95f)
                    pairs.Add($"workstation-facing:{w.Id}");
                if(chair.Open<.05f)
                {
                    var chairToDesk=desk.position-chair.Root.position; chairToDesk.y=0f;
                    var chairFace=-chair.Root.forward; chairFace.y=0f;
                    if(chairToDesk.sqrMagnitude>1e-4f && chairFace.sqrMagnitude>1e-4f &&
                       Vector3.Dot(chairFace.normalized,chairToDesk.normalized)<.95f)
                        pairs.Add($"chair-facing:{w.Id}");
                }
                if(TrySolidBounds(w.Root.gameObject,out var wb) && TrySolidBounds(chair.Root.gameObject,out var cb))
                {
                    // Seated staff are allowed to rest on their assigned chair's seat surface.
                    float seatY=cb.min.y+cb.size.y*.43f;
                    bool overChair=wb.center.x>=cb.min.x-.18f && wb.center.x<=cb.max.x+.18f &&
                                   wb.center.z>=cb.min.z-.18f && wb.center.z<=cb.max.z+.18f;
                    if(!overChair || Mathf.Abs(wb.min.y-seatY)>.14f)
                        pairs.Add($"seated-support:{w.Id}@y={wb.min.y:F2}");
                }
                var torso=w.Root.Find("rig/torso");
                if(torso && TrySolidBounds(torso.gameObject,out var tb))
                {
                    if(TrySolidBounds(desk.gameObject,out var db) && Overlaps3D(tb,db,.02f))
                        pairs.Add($"seated-desk:{w.Id} / desk_set");
                    if(chair.Open<.05f)
                    {
                        float centerZ=chair.Root.InverseTransformPoint(tb.center).z;
                        if(centerZ>.08f || centerZ<-.16f)
                            pairs.Add($"seated-chair:{w.Id}@z={centerZ:F2}");
                    }
                }
            }
        }

        static bool Overlaps3D(Bounds a,Bounds b,float margin=.03f) =>
            a.min.x+margin<b.max.x && a.max.x-margin>b.min.x &&
            a.min.y+margin<b.max.y && a.max.y-margin>b.min.y &&
            a.min.z+margin<b.max.z && a.max.z-margin>b.min.z;

        static bool TrySolidBounds(GameObject obj,out Bounds bounds)
        {
            bounds=default;
            bool any=false;
            foreach(var r in obj.GetComponentsInChildren<Renderer>())
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy)continue;
                if(r.GetComponent<TextMesh>()!=null)continue;
                string n=r.gameObject.name;
                if(n.StartsWith("FxGlow",StringComparison.Ordinal) || n.StartsWith("MonitorGlow",StringComparison.Ordinal))continue;
                var mat=r.sharedMaterial;
                if(mat && mat.HasProperty("_Surface") && mat.GetFloat("_Surface")>0.5f && r.bounds.size.y<.08f)continue;
                if(!any){bounds=r.bounds;any=true;}
                else bounds.Encapsulate(r.bounds);
            }
            return any && bounds.size.sqrMagnitude>1e-6f;
        }

        internal List<(string id,Bounds bounds)> EndingSceneObstacles(HashSet<Transform>? ignored=null)
        {
            var result=new List<(string id,Bounds bounds)>();
            var setRoot=endingFilm?.SetRoot;
            foreach(var obj in props)
            {
                if(!obj || !obj.activeInHierarchy)continue;
                if(setRoot && obj.transform.IsChildOf(setRoot))continue;
                if(ignored!=null && ignored.Contains(obj.transform))continue;
                if(obj.name is "rug" or "helipad")continue;
                if(obj.name=="glass_room")
                {
                    // Hollow conference room: decompose into 4 perimeter walls + inner meeting table.
                    var p=obj.transform.position;
                    result.Add(("glass_room_table",new Bounds(p+new Vector3(0,.39f,0),new Vector3(2.36f,.78f,1.06f))));
                    result.Add(("glass_room_wall_n",new Bounds(p+new Vector3(0,1.3f,1.57f),new Vector3(4.2f,2.6f,.12f))));
                    result.Add(("glass_room_wall_s",new Bounds(p+new Vector3(0,1.3f,-1.57f),new Vector3(4.2f,2.6f,.12f))));
                    result.Add(("glass_room_wall_w",new Bounds(p+new Vector3(-2.07f,1.3f,0),new Vector3(.12f,2.6f,3.14f))));
                    result.Add(("glass_room_wall_e",new Bounds(p+new Vector3(2.07f,1.3f,0),new Vector3(.12f,2.6f,3.14f))));
                    continue;
                }
                if(!TrySolidBounds(obj,out var b))continue;
                if(b.size.y<.04f)continue;
                result.Add((Id(obj),b));
            }
            if(active!=null)
            {
                float hw=active.w*.5f, hd=active.d*.5f;
                if(active.floors>1 && active.floor<0)
                {
                    float top=active.groundY+active.floors*active.floorHeight;
                    result.Add(("tower_body",new Bounds(new Vector3(0,(active.groundY+top)*.5f,0),new Vector3(active.w,top-active.groundY,active.d))));
                }
                else
                {
                    float fy=active.groundY+Mathf.Max(0,active.floor)*active.floorHeight;
                    float h=active.h;
                    // Back wall (+Z)
                    result.Add(("wall_back",new Bounds(new Vector3(-.15f,fy+h*.5f,hd+.15f),new Vector3(active.w+.3f,h,.3f))));
                    // Left wall (-X) split around the real doorway [z = -hd+1.1 .. -hd+2.5, y = fy .. fy+2.25]
                    float doorMinZ=-hd+1.1f, doorMaxZ=-hd+2.5f;
                    float backLen=(hd+.3f)-doorMaxZ;
                    if(backLen>.05f)
                        result.Add(("wall_left_back",new Bounds(new Vector3(-hw-.15f,fy+h*.5f,(doorMaxZ+hd+.3f)*.5f),new Vector3(.3f,h,backLen))));
                    float frontLen=doorMinZ-(-hd-.3f);
                    if(frontLen>.05f)
                        result.Add(("wall_left_front",new Bounds(new Vector3(-hw-.15f,fy+h*.5f,(-hd-.3f+doorMinZ)*.5f),new Vector3(.3f,h,frontLen))));
                    if(h>2.28f)
                        result.Add(("wall_left_transom",new Bounds(new Vector3(-hw-.15f,fy+2.25f+(h-2.25f)*.5f,(doorMinZ+doorMaxZ)*.5f),new Vector3(.3f,h-2.25f,doorMaxZ-doorMinZ))));
                }
            }
            foreach(var obs in street.obstacles??Array.Empty<Footprint>())
            {
                if(obs.id=="office")continue;
                var r=obs.Rect;
                result.Add((obs.id,new Bounds(new Vector3(r.center.x,30f,r.center.y),new Vector3(r.width,60f,r.height))));
            }
            return result;
        }

        internal static bool IsClearOfObstacles(Bounds test,List<(string id,Bounds bounds)> obstacles,float margin=.03f)
        {
            for(int i=0;i<obstacles.Count;i++)
                if(Overlaps3D(test,obstacles[i].bounds,margin))return false;
            return true;
        }

        bool IsSupportedSurface(Bounds item,Transform itemRoot,List<(string id,Bounds bounds)> obstacles)
        {
            const float tol=.14f;
            var setRoot=endingFilm?.SetRoot;
            // 1. Downward physics raycast against any standable collider below the item's footprint.
            float probeY=item.min.y+.30f;
            float rx=Mathf.Min(item.extents.x*.6f,.25f), rz=Mathf.Min(item.extents.z*.6f,.25f);
            Vector3[] probes={
                new Vector3(item.center.x,probeY,item.center.z),
                new Vector3(item.center.x-rx,probeY,item.center.z-rz),
                new Vector3(item.center.x+rx,probeY,item.center.z-rz),
                new Vector3(item.center.x-rx,probeY,item.center.z+rz),
                new Vector3(item.center.x+rx,probeY,item.center.z+rz),
            };
            for(int p=0;p<probes.Length;p++)
            {
                var hits=Physics.RaycastAll(probes[p],Vector3.down,.50f);
                for(int h=0;h<hits.Length;h++)
                {
                    var tr=hits[h].transform;
                    if(!tr || tr.IsChildOf(itemRoot))continue;
                    if(setRoot && tr.IsChildOf(setRoot))continue;
                    if(Mathf.Abs(item.min.y-hits[h].point.y)<=tol)return true;
                }
            }
            // 2. Ground, sidewalk, interior floor slabs, and multi-story roof deck platform.
            float floorY=active!=null?active.groundY+Mathf.Max(0,active.floor)*active.floorHeight+.06f:.26f;
            if(Mathf.Abs(item.min.y-0f)<=tol || Mathf.Abs(item.min.y-floorY)<=tol)return true;
            if(active!=null)
            {
                if(Mathf.Abs(item.min.y-active.groundY)<=tol)return true;
                float hw=active.w*.5f+.45f, hd=active.d*.5f+.45f;
                bool overFootprint=item.max.x>=-hw && item.min.x<=hw && item.max.z>=-hd && item.min.z<=hd;
                if(overFootprint)
                {
                    if(active.floors>1)
                    {
                        float roofBase=active.groundY+active.floors*active.floorHeight;
                        float roofDeck=roofBase+.09f;
                        if(Mathf.Abs(item.min.y-roofBase)<=tol || Mathf.Abs(item.min.y-roofDeck)<=tol)return true;
                        for(int f=0;f<active.floors;f++)
                        {
                            float fy=active.groundY+f*active.floorHeight+.06f;
                            if(Mathf.Abs(item.min.y-fy)<=tol)return true;
                        }
                    }
                    else
                    {
                        float parapetY=active.groundY+active.h;
                        if(Mathf.Abs(item.min.y-parapetY)<=tol)return true;
                    }
                }
            }
            // 3. Standing directly on top of any solid scene obstacle (e.g. meeting table, tower roof body).
            for(int j=0;j<obstacles.Count;j++)
            {
                var ob=obstacles[j].bounds;
                if(Mathf.Abs(item.min.y-ob.max.y)<=tol &&
                   item.max.x>ob.min.x-.05f && item.min.x<ob.max.x+.05f &&
                   item.max.z>ob.min.z-.05f && item.min.z<ob.max.z+.05f)
                    return true;
            }
            // 4. Flat roof/deck props such as helipad or static shell platform renderers.
            foreach(var obj in props)
            {
                if(!obj || !obj.activeInHierarchy)continue;
                if(setRoot && obj.transform.IsChildOf(setRoot))continue;
                if(obj.name is not ("helipad" or "rug"))continue;
                if(!TrySolidBounds(obj,out var pb))continue;
                if(Mathf.Abs(item.min.y-pb.max.y)<=tol &&
                   item.max.x>pb.min.x-.05f && item.min.x<pb.max.x+.05f &&
                   item.max.z>pb.min.z-.05f && item.min.z<pb.max.z+.05f)
                    return true;
            }
            // 5. Seated actor resting on the seat cushion of their assigned chair.
            if(endingFilm!=null && endingFilm.SeatedActors.TryGetValue(itemRoot,out var chair) &&
               chair && chair.gameObject.activeInHierarchy && TrySolidBounds(chair.gameObject,out var cb))
            {
                float seatY=cb.min.y+cb.size.y*.43f;
                bool overChair=item.center.x>=cb.min.x-.18f && item.center.x<=cb.max.x+.18f &&
                               item.center.z>=cb.min.z-.18f && item.center.z<=cb.max.z+.18f;
                if(overChair && Mathf.Abs(item.min.y-seatY)<=tol)
                    return true;
            }
            return false;
        }

        public List<string> EndingIntersections()
        {
            var pairs=Intersections();
            if(endingFilm==null || !endingFilm.SetRoot)return pairs;
            var obstacles=EndingSceneObstacles(endingFilm.IgnoredSceneProps);
            var spawned=new List<(string name,Transform root,Bounds bounds,bool allowAir,bool isParticle)>();
            foreach(Transform child in endingFilm.SetRoot)
            {
                if(!child || !child.gameObject.activeInHierarchy)continue;
                if(child.name.StartsWith("FxGlow",StringComparison.Ordinal))continue;
                if(!TrySolidBounds(child.gameObject,out var b))continue;
                bool isConfetti=child.name.StartsWith("Confetti",StringComparison.Ordinal);
                spawned.Add((child.name,child,b,isConfetti,isConfetti));
            }
            foreach(var moved in endingFilm.MovedSceneProps)
            {
                if(!moved || !moved.gameObject.activeInHierarchy)continue;
                if(!TrySolidBounds(moved.gameObject,out var b))continue;
                spawned.Add((moved.name,moved,b,true,false));
            }
            for(int i=0;i<spawned.Count;i++)
            {
                var item=spawned[i];
                if(!item.isParticle)
                {
                    for(int j=0;j<obstacles.Count;j++)
                        if(Overlaps3D(item.bounds,obstacles[j].bounds))
                            pairs.Add($"ending:{item.name} / {obstacles[j].id}");
                }
                if(!item.allowAir && !IsSupportedSurface(item.bounds,item.root,obstacles))
                    pairs.Add($"floating:{item.name}@y={item.bounds.min.y:F2}");
                for(int k=i+1;k<spawned.Count;k++)
                {
                    var other=spawned[k];
                    if(item.allowAir || other.allowAir)continue;
                    if(Overlaps3D(item.bounds,other.bounds,.05f))
                        pairs.Add($"ending:{item.name} / ending:{other.name}");
                }
            }
            return pairs;
        }

        // Call after a completed gameplay-camera frame. Count props, since only the
        // renderers of the selected LOD should be visible at a given distance.
        internal List<string> AuditView(string label)
        {
            var errors=new List<string>();
            var planes=GeometryUtility.CalculateFrustumPlanes(view);
            int visible=0,outside=0,inactive=0,groups=0;
            foreach(var obj in props.Where(p=>p))
            {
                if(!obj.activeInHierarchy)
                {
                    inactive++;
                    bool storedRack=racks.Any(r=>r.obj==obj && r.index>=(tripTime>=0?firstRack:desiredRacks));
                    if(!storedRack && !excludedTrees.Contains(obj) && !cutawayProps.Contains(obj))errors.Add(Id(obj)+" unexpectedly inactive");
                    continue;
                }
                var rs=obj.GetComponentsInChildren<Renderer>();
                foreach(var group in obj.GetComponentsInChildren<LODGroup>())
                {
                    groups++;
                    var lods=group.GetLODs();
                    var center=group.transform.TransformPoint(group.localReferencePoint);
                    var groupRenderers=group.GetComponentsInChildren<Renderer>();
                    if(groupRenderers.Length>0 && BoundsOf(groupRenderers).SqrDistance(center)>.04f)
                        errors.Add(Id(obj)+" LOD reference point outside renderer bounds");
                    if(!group.enabled || lods.Length==0 || lods[lods.Length-1].screenRelativeTransitionHeight!=0 ||
                       !lods[lods.Length-1].renderers.Any(r=>r && r.enabled) || !(group.size>0))
                        errors.Add(Id(obj)+" invalid final LOD or bounds");
                    if(groupRenderers.Any(r=>GeometryUtility.TestPlanesAABB(planes,r.bounds)) &&
                       !groupRenderers.Any(r=>r.enabled && r.isVisible && GeometryUtility.TestPlanesAABB(planes,r.bounds)))
                        errors.Add(Id(obj)+" invisible LOD group "+group.name);
                }
                if(rs.Length==0 || !(BoundsOf(rs).size.sqrMagnitude>0)){errors.Add(Id(obj)+" empty bounds");continue;}
                foreach(var r in rs)
                {
                    var mesh=r.GetComponent<MeshFilter>()?.sharedMesh;
                    if(!mesh)continue;
                    var source=mesh!.bounds;
                    var local=r.localBounds;
                    if(local.SqrDistance(source.min)>.001f || local.SqrDistance(source.max)>.001f)
                        errors.Add(Id(obj)+" renderer bounds exclude mesh extent: "+r.name);
                    var expected=r.transform.TransformPoint(source.center);
                    if(r.bounds.SqrDistance(expected)>.001f)errors.Add(Id(obj)+" renderer bounds exclude mesh center: "+r.name);
                }
                var inside=rs.Where(r=>GeometryUtility.TestPlanesAABB(planes,r.bounds)).ToArray();
                if(inside.Length==0){outside++;continue;}
                if(inside.Any(r=>r.enabled && r.isVisible))visible++;
                else errors.Add(Id(obj)+" in frustum, no visible renderer");
            }
            if(visible==0)errors.Add("No visible props");
            var pairs=Intersections();
            Debug.Log($"Office audit {label}: visible={visible} outside={outside} inactive={inactive} LODGroups={groups} missing={errors.Count} intersections={pairs.Count} "+string.Join(", ",errors.Concat(pairs)));
            errors.AddRange(pairs);
            return errors;
        }

        // Measures the fraction [0, 1] of opaque office focus pixels occluded by
        // opaque non-office geometry (surrounding buildings, roof props, street trees, etc.).
        public float MeasureFocusOcclusion()
        {
            if(!view || !room)return 0f;
            static bool Under(Transform node,GameObject? ancestor) => ancestor!=null && node.IsChildOf(ancestor.transform);
            bool IsOccluder(Renderer r)
            {
                var tr=r.transform;
                if(Under(tr,streetBaseRoot) || Under(tr,streetPropsRoot) || Under(tr,streetCutawaysRoot) ||
                   Under(tr,streetTrafficRoot) || Under(tr,dropsRoot))return true;
                for(var cur=tr;cur!=null && cur!=room.transform;cur=cur.parent)
                    if(Tree(cur.name))return true;
                return false;
            }
            static bool IsOpaque(Renderer r)
            {
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy)return false;
                if(r.GetComponent<TextMesh>()!=null)return false;
                string n=r.gameObject.name;
                if(n.StartsWith("FxGlow",StringComparison.Ordinal) || n.StartsWith("MonitorGlow",StringComparison.Ordinal))return false;
                var mats=r.sharedMaterials;
                if(mats==null || mats.Length==0)return false;
                for(int i=0;i<mats.Length;i++)
                {
                    var mat=mats[i];
                    if(!mat)continue;
                    if(mat.renderQueue>=3000)continue;
                    if(mat.HasProperty("_Surface") && mat.GetFloat("_Surface")>.5f)continue;
                    return true;
                }
                return false;
            }

            var focus=new List<(Renderer r,Material[] orig,MaterialPropertyBlock?[] blocks)>();
            var occluders=new List<(Renderer r,Material[] orig,MaterialPropertyBlock?[] blocks)>();
            static MaterialPropertyBlock?[] CaptureBlocks(Renderer r,int count)
            {
                var blocks=new MaterialPropertyBlock?[count];
                if(!r.HasPropertyBlock())return blocks;
                for(int i=0;i<count;i++)
                {
                    var b=new MaterialPropertyBlock();
                    r.GetPropertyBlock(b,i);
                    if(!b.isEmpty)blocks[i]=b;
                }
                return blocks;
            }
            foreach(var r in room.GetComponentsInChildren<Renderer>(false))
            {
                if(Under(r.transform,rainRoot))continue;
                if(!IsOpaque(r))continue;
                var orig=r.sharedMaterials;
                var blocks=CaptureBlocks(r,orig.Length);
                if(IsOccluder(r))occluders.Add((r,orig,blocks));
                else focus.Add((r,orig,blocks));
            }
            if(focus.Count==0)return 0f;

            var baseMat=GameShell.Required<Material>("Whitebox");
            Material MakeMask(Color col)
            {
                var m=new Material(baseMat);
                m.SetColor("_BaseColor",Color.black);
                m.SetFloat("_Metallic",0f);
                m.SetFloat("_Smoothness",0f);
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",col*2f);
                return m;
            }
            var greenMat=MakeMask(Color.green);
            var redMat=MakeMask(Color.red);

            const int W=256,H=144;
            var prevTarget=view.targetTexture;
            var prevFlags=view.clearFlags;
            var prevBg=view.backgroundColor;
            bool prevHdr=view.allowHDR;
            bool prevFog=RenderSettings.fog;
            var prevActive=RenderTexture.active;
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
            var camData=view.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            bool prevPost=camData!=null && camData.renderPostProcessing;
#endif
            var rt=RenderTexture.GetTemporary(W,H,24,RenderTextureFormat.ARGB32);
            var tex=new Texture2D(W,H,TextureFormat.RGB24,false);
            try
            {
                RenderSettings.fog=false;
                view.allowHDR=false;
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                if(camData!=null)camData.renderPostProcessing=false;
#endif
                view.targetTexture=rt;
                view.clearFlags=CameraClearFlags.SolidColor;
                view.backgroundColor=Color.black;

                static void ApplyMask(List<(Renderer r,Material[] orig,MaterialPropertyBlock?[] blocks)> list,Material mask,bool enabled)
                {
                    for(int i=0;i<list.Count;i++)
                    {
                        var (r,orig,blocks)=list[i];
                        r.enabled=enabled;
                        if(enabled)
                        {
                            var arr=new Material[orig.Length];
                            for(int j=0;j<arr.Length;j++)
                            {
                                arr[j]=mask;
                                if(blocks[j]!=null)r.SetPropertyBlock(null,j);
                            }
                            r.sharedMaterials=arr;
                        }
                    }
                }

                // Pass 1: focus only (green)
                ApplyMask(focus,greenMat,true);
                ApplyMask(occluders,redMat,false);
                view.Render();
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,W,H),0,0,false);
                var p1=tex.GetPixels32();

                // Pass 2: focus (green) + opaque occluders (red)
                ApplyMask(occluders,redMat,true);
                view.Render();
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,W,H),0,0,false);
                var p2=tex.GetPixels32();

                int focusPixels=0,occludedPixels=0;
                for(int i=0;i<p1.Length;i++)
                {
                    if(p1[i].g>128 && p1[i].r<64)
                    {
                        focusPixels++;
                        if(p2[i].r>128 && p2[i].g<64)occludedPixels++;
                    }
                }
                return focusPixels>0?(float)occludedPixels/focusPixels:0f;
            }
            finally
            {
                static void Restore(List<(Renderer r,Material[] orig,MaterialPropertyBlock?[] blocks)> list)
                {
                    for(int i=0;i<list.Count;i++)
                    {
                        var (r,orig,blocks)=list[i];
                        r.sharedMaterials=orig;
                        for(int j=0;j<blocks.Length;j++)
                            if(blocks[j]!=null)r.SetPropertyBlock(blocks[j],j);
                        r.enabled=true;
                    }
                }
                Restore(focus);
                Restore(occluders);
                view.targetTexture=prevTarget;
                view.clearFlags=prevFlags;
                view.backgroundColor=prevBg;
                view.allowHDR=prevHdr;
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
                if(camData!=null)camData.renderPostProcessing=prevPost;
#endif
                RenderSettings.fog=prevFog;
                RenderTexture.active=prevActive;
                RenderTexture.ReleaseTemporary(rt);
                Release(tex);
                Release(greenMat);
                Release(redMat);
            }
        }
    }
}
