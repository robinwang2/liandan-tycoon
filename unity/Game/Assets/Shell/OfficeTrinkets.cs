using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Liandan.Shell
{
    // Desk trinkets: port of src/scene3a/trinkets.js. Empty desks stay bare; each month an employee stays
    // there is a chance of one more ornament (max 5), drawn from the 美术.xlsx pool with a display-only hash
    // stream keyed by the employee UID, so web and Unity show the same desk for the same save.
    public sealed partial class Office
    {
        [Serializable] public class TrinketCfg { public double monthlyOdds=.35, maxCount=5, prefBoost=2.2; }
        [Serializable] public class TrinketItem { public string id="",prop="",region="",track="",quirk=""; public float scale=1,weight,yaw; }
        [Serializable] public class TrinketModel { public string key="",model=""; }
        [Serializable] public class TrinketCatalog
        {
            public TrinketCfg cfg=new();
            public TrinketItem[] pool=Array.Empty<TrinketItem>();
            public float[] slots=Array.Empty<float>();
            public float topY=.74f, seatDz=.68f;
            public TrinketModel[] models=Array.Empty<TrinketModel>();
        }

        readonly Dictionary<string,(string key,GameObject root)> trinketRoots=new();
        Dictionary<string,string>? trinketModels;
        string trinketRegion="",trinketTrack="";
        int trinketMonth;
        Dictionary<string,(int since,string quirk)> trinketPeople=new();

        internal readonly struct TrinketPlacement
        {
            public readonly string Id,Prop; public readonly float Scale,X,Z,YawDeg; public readonly int Seed;
            public TrinketPlacement(string id,string prop,float scale,float x,float z,float yawDeg,int seed)
            { Id=id; Prop=prop; Scale=scale; X=x; Z=z; YawDeg=yawDeg; Seed=seed; }
        }

        internal static uint TrinketHash(string text)
        {
            uint h=2166136261u;
            unchecked { foreach(char c in text){ h^=c; h*=16777619u; } }
            return h;
        }

        internal static uint TrinketMix(uint x)
        {
            unchecked
            {
                uint h=x;
                h^=h>>16; h*=0x7feb352du;
                h^=h>>15; h*=0x846ca68bu;
                h^=h>>16;
                return h;
            }
        }

        static int[] TrinketSlotOrder(uint baseHash,int count)
        {
            var order=Enumerable.Range(0,count).ToArray();
            unchecked
            {
                for(int i=count-1;i>0;i--)
                {
                    uint h=TrinketMix(baseHash^(uint)((i+1)*(int)0x9e3779b1u));
                    int j=(int)Math.Floor(h/4294967296.0*(i+1));
                    (order[i],order[j])=(order[j],order[i]);
                }
            }
            return order;
        }

        static long TrinketWeight(TrinketItem item,string region,string track,string quirk,double prefBoost)
        {
            double w=item.weight;
            if(w<=0)return 0;
            if(item.region!="" && region!="" && item.region==region)w*=prefBoost;
            if(item.track!="" && track!="" && item.track==track)w*=prefBoost;
            if(item.quirk!="" && quirk!="" && item.quirk==quirk)w*=prefBoost;
            return Math.Max(1,(long)Math.Floor(w*1000+.5));
        }

        static TrinketItem TrinketPick(List<TrinketItem> candidates,string region,string track,string quirk,double prefBoost,uint seed)
        {
            var weights=candidates.Select(c=>TrinketWeight(c,region,track,quirk,prefBoost)).ToArray();
            long total=weights.Sum();
            if(total<=0)return candidates[0];
            long target=(long)Math.Floor(seed/4294967296.0*total);
            for(int i=0;i<candidates.Count;i++){ target-=weights[i]; if(target<0)return candidates[i]; }
            return candidates[^1];
        }

        internal static List<TrinketPlacement> DeskTrinkets(TrinketCatalog cat,string id,int since,string quirk,int month,string region,string track)
        {
            var result=new List<TrinketPlacement>();
            int slotCount=cat.slots.Length/2;
            int months=month-since;
            int maxCount=Math.Min(slotCount,Math.Max(0,(int)cat.cfg.maxCount));
            double odds=cat.cfg.monthlyOdds;
            if(string.IsNullOrEmpty(id) || cat.pool.Length==0 || months<=0 || maxCount<=0 || odds<=0)return result;
            uint baseHash=TrinketHash("trinket:"+id);
            var chosen=new List<(TrinketItem item,int calMonth)>();
            var used=new HashSet<string>();
            unchecked
            {
                for(int m=1;m<=months && chosen.Count<maxCount;m++)
                {
                    int calMonth=since+m;
                    uint roll=TrinketMix(baseHash^(uint)(calMonth*(int)0x9e3779b1u)^0x51a7c3d5u);
                    if(roll/4294967296.0>=odds)continue;
                    var unused=cat.pool.Where(item=>!used.Contains(item.id) && item.weight>0).ToList();
                    var candidates=unused.Count>0?unused:cat.pool.Where(item=>item.weight>0).ToList();
                    if(candidates.Count==0)break;
                    uint pick=TrinketMix(baseHash^(uint)(calMonth*(int)0x85ebca6bu)^0x2c1b3c6du);
                    var item=TrinketPick(candidates,region,track,quirk,cat.cfg.prefBoost,pick);
                    chosen.Add((item,calMonth)); used.Add(item.id);
                }
                if(chosen.Count==0)return result;
                var slots=TrinketSlotOrder(baseHash,slotCount);
                for(int i=0;i<chosen.Count;i++)
                {
                    var (item,calMonth)=chosen[i];
                    int slot=slots[i];
                    uint jitter=TrinketMix(baseHash^(uint)((slot+1)*0x45d9f3b)^0x165667b1u);
                    double yaw=item.yaw+(jitter/4294967296.0*2-1)*20;
                    int seed=(int)(TrinketMix(baseHash^(uint)(calMonth*0x27d4eb2d))%5);
                    result.Add(new TrinketPlacement(item.id,item.prop,item.scale,cat.slots[slot*2],cat.slots[slot*2+1],(float)yaw,seed));
                }
            }
            return result;
        }

        void SetTrinketContext(int month,string region,string track,string[]? ids,int[]? since,string[]? quirks)
        {
            trinketMonth=month; trinketRegion=region; trinketTrack=track;
            trinketPeople=new();
            if(ids==null)return;
            for(int i=0;i<ids.Length;i++)
                trinketPeople[ids[i]]=(since!=null && i<since.Length?since[i]:month, quirks!=null && i<quirks.Length?quirks[i]??"":"");
        }

        void SyncTrinkets()
        {
            var cat=catalog.trinkets;
            if(cat==null || cat.models==null || team==null){ ClearTrinkets(); return; }
            trinketModels??=cat.models.ToDictionary(m=>m.key,m=>m.model);
            var seen=new HashSet<string>();
            foreach(var w in workers)
            {
                if(w.IsBoss || !w.IsSeated || !trinketPeople.TryGetValue(w.Id,out var person))continue;
                var home=w.HomePosition;
                string key=$"{trinketMonth}|{person.since}|{trinketRegion}|{trinketTrack}|{person.quirk}|{home.x:F3}|{home.y:F3}|{home.z:F3}";
                seen.Add(w.Id);
                if(trinketRoots.TryGetValue(w.Id,out var existing) && existing.root && existing.key==key)continue;
                if(existing.root)Remove(existing.root);
                var list=DeskTrinkets(cat,w.Id,person.since,person.quirk,trinketMonth,trinketRegion,trinketTrack);
                if(list.Count==0){ trinketRoots.Remove(w.Id); continue; }
                var root=Child("Trinkets "+w.Id,team.transform);
                // Web desk centre is seat + (0, .06+top, +seatDz) in three.js; Unity mirrors z.
                root.transform.localPosition=home+new Vector3(0,.06f+cat.topY,-cat.seatDz);
                foreach(var t in list)
                {
                    if(!trinketModels.TryGetValue(t.Prop+":"+t.Seed,out var model))continue;
                    var node=AddModel(model,"trinket-"+t.Id,root.transform);
                    node.transform.localPosition=new Vector3(t.X,0,-t.Z);
                    node.transform.localRotation=Quaternion.Euler(0,-t.YawDeg,0);
                    node.transform.localScale=Vector3.one*t.Scale;
                }
                trinketRoots[w.Id]=(key,root);
            }
            foreach(var id in trinketRoots.Keys.Where(id=>!seen.Contains(id)).ToList())
            {
                if(trinketRoots[id].root)Remove(trinketRoots[id].root);
                trinketRoots.Remove(id);
            }
        }

        void ClearTrinkets()
        {
            foreach(var entry in trinketRoots.Values)if(entry.root)Remove(entry.root);
            trinketRoots.Clear();
        }
    }
}
