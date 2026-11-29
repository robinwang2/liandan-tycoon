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
            public VehicleBounds(GameObject obj)
            {
                root=obj.transform;
                bool first=true;
                foreach(var r in obj.GetComponentsInChildren<Renderer>())
                {
                    var matrix=root.worldToLocalMatrix*r.localToWorldMatrix;
                    var b=r.localBounds;
                    for(int i=0;i<8;i++)
                    {
                        var p=matrix.MultiplyPoint3x4(new Vector3((i&1)==0?b.min.x:b.max.x,(i&2)==0?b.min.y:b.max.y,(i&4)==0?b.min.z:b.max.z));
                        if(first){local=new Bounds(p,Vector3.zero);first=false;}
                        else local.Encapsulate(p);
                    }
                }
            }
            float Extent(Vector3 axis)=>Mathf.Abs(Vector3.Dot(root.TransformVector(Vector3.right*local.extents.x),axis))
                +Mathf.Abs(Vector3.Dot(root.TransformVector(Vector3.forward*local.extents.z),axis));
            public bool Hits(VehicleBounds other)
            {
                var delta=root.TransformPoint(local.center)-other.root.TransformPoint(other.local.center);
                bool Apart(Vector3 axis)=>Mathf.Abs(Vector3.Dot(delta,axis))>=Extent(axis)+other.Extent(axis);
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
                    if(!storedRack && !excludedTrees.Contains(obj))errors.Add(Id(obj)+" unexpectedly inactive");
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
    }
}
