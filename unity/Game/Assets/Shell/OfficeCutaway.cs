using System;
using System.Collections.Generic;
using UnityEngine;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        sealed class CutawayInstance
        {
            public Transform root = null!;
            public bool isTree;
            public float x, z, r, h;
            public float s = 1f, shown = -1f;
        }

        sealed class DropInstance
        {
            public Transform root = null!;
            public bool axisZ;
            public float min;
            public float s = 1f, shown = -1f;
        }

        sealed class YardTreeInstance
        {
            public GameObject obj = null!;
            public Vector3 baseScale;
            public float x, z, topY;
            public float s = 1f, shown = -1f;
        }

        readonly List<CutawayInstance> cutaways = new();
        readonly List<DropInstance> shellDrops = new();
        readonly List<YardTreeInstance> yardTrees = new();
        readonly HashSet<GameObject> cutawayProps = new();
        GameObject? streetPropsRoot, streetCutawaysRoot, dropsRoot;

        void BuildStreetProps()
        {
            if (street == null || street.props == null || street.props.Length == 0) return;
            streetPropsRoot = Child("StreetProps", room.transform);
            foreach (var item in street.props)
            {
                var obj = AddItem(item, streetPropsRoot.transform);
                BindProp(item, obj);
            }
        }

        void BuildCutaways()
        {
            cutaways.Clear();
            shellDrops.Clear();
            yardTrees.Clear();
            cutawayProps.Clear();

            if (street != null && street.cutaways != null && street.cutaways.Length > 0)
            {
                streetCutawaysRoot = Child("StreetCutaways", room.transform);
                foreach (var spec in street.cutaways)
                {
                    bool isTree = spec.kind == "tree";
                    var cutRoot = Child(isTree ? "TreeCutaway" : "BuildingCutaway", streetCutawaysRoot.transform);
                    cutRoot.transform.localPosition = new Vector3(0f, spec.baseY, 0f);
                    var offset = Child("Offset", cutRoot.transform);
                    offset.transform.localPosition = new Vector3(0f, -spec.baseY, 0f);
                    if (!string.IsNullOrEmpty(spec.model))
                        AddModel(spec.model, "Upper", offset.transform);
                    if (spec.items != null)
                    {
                        foreach (var item in spec.items)
                        {
                            var obj = AddItem(item, offset.transform);
                            BindProp(item, obj);
                            cutawayProps.Add(obj);
                        }
                    }
                    cutaways.Add(new CutawayInstance
                    {
                        root = cutRoot.transform,
                        isTree = isTree,
                        x = spec.x,
                        z = spec.z,
                        r = spec.r,
                        h = spec.h,
                    });
                }
            }

            if (active != null && active.drops != null && active.drops.Length > 0)
            {
                dropsRoot = Child("Drops", room.transform);
                foreach (var drop in active.drops)
                {
                    float pivotY = active.groundY + drop.y0;
                    var dRoot = Child("Drop_" + drop.axis, dropsRoot.transform);
                    dRoot.transform.localPosition = new Vector3(0f, pivotY, 0f);
                    var offset = Child("Offset", dRoot.transform);
                    offset.transform.localPosition = new Vector3(0f, -pivotY, 0f);
                    if (!string.IsNullOrEmpty(drop.model))
                        AddModel(drop.model, "DropMesh", offset.transform);
                    if (drop.items != null)
                    {
                        foreach (var item in drop.items)
                        {
                            var obj = AddItem(item, offset.transform);
                            BindProp(item, obj);
                            cutawayProps.Add(obj);
                        }
                    }
                    shellDrops.Add(new DropInstance
                    {
                        root = dRoot.transform,
                        axisZ = drop.axis == "z",
                        min = drop.min,
                    });
                }
            }

            foreach (var obj in props)
            {
                if (!obj || !obj.activeInHierarchy || !Tree(obj.name)) continue;
                if (excludedTrees.Contains(obj) || cutawayProps.Contains(obj)) continue;
                if (!TrySolidBounds(obj, out var b)) continue;
                cutawayProps.Add(obj);
                yardTrees.Add(new YardTreeInstance
                {
                    obj = obj,
                    baseScale = obj.transform.localScale,
                    x = b.center.x,
                    z = -b.center.z,
                    topY = b.max.y,
                });
            }
        }

        void UpdateCutaways(float dt, bool instant)
        {
            if (active == null) return;
            float cx = Mathf.Sin(currentAz);
            float cz = Mathf.Cos(currentAz);
            float tan = Mathf.Tan(Mathf.Max(0.05f, currentEl));
            float lotR = street != null && street.lotR > 0.1f
                ? street.lotR
                : Mathf.Sqrt(Mathf.Pow(active.w * 0.5f + 3.4f, 2f) + Mathf.Pow(active.d * 0.5f + 3.4f, 2f));
            float wide = title ? 2.4f : 1f;
            float kf = instant || dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 7f);
            float kd = instant || dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 6f);
            float camHoriz = currentDist * Mathf.Cos(Mathf.Max(0f, currentEl));

            for (int i = 0; i < cutaways.Count; i++)
            {
                var b = cutaways[i];
                if (!b.root) continue;
                float along = b.x * cx + b.z * cz;
                float lat = Mathf.Abs(b.x * cz - b.z * cx);
                bool cut;
                if (!b.isTree)
                {
                    // Exact match to web src/scene3a/city.js lines 523-524.
                    float allow = Mathf.Max(0f, along - b.r - lotR * 0.55f) * tan;
                    cut = along > 0f && lat < (lotR + b.r + 4f) * wide && b.h > allow + 2f;
                }
                else
                {
                    float allowTree = Mathf.Max(0f, along - b.r - lotR * 0.45f) * tan;
                    cut = along > lotR * 0.55f && along < camHoriz && lat < lotR * 0.65f && b.h > allowTree + 0.8f;
                }

                b.s = Mathf.Lerp(b.s, cut ? 0f : 1f, kf);
                float q = b.s < 0.02f ? 0f : b.s > 0.995f ? 1f : b.s;
                if (!Mathf.Approximately(q, b.shown))
                {
                    b.shown = q;
                    b.root.localScale = new Vector3(1f, Mathf.Max(q, 0.001f), 1f);
                    bool show = q > 0f;
                    if (b.root.gameObject.activeSelf != show) b.root.gameObject.SetActive(show);
                }
            }

            for (int i = 0; i < shellDrops.Count; i++)
            {
                var d = shellDrops[i];
                if (!d.root) continue;
                // Exact match to web src/scene3a/office.js line 1122.
                float target = Mathf.Clamp01(((d.axisZ ? cz : cx) + 0.02f) / 0.2f);
                d.s = Mathf.Lerp(d.s, target, kd);
                float q = d.min + (1f - d.min) * d.s;
                if (Mathf.Abs(q - d.shown) > 0.0005f)
                {
                    d.shown = q;
                    d.root.localScale = new Vector3(1f, Mathf.Max(0.001f, q), 1f);
                    bool show = q > 0.01f;
                    if (d.root.gameObject.activeSelf != show) d.root.gameObject.SetActive(show);
                }
            }

            float yardLatLimit = Mathf.Min(active.w, active.d) * 0.36f;
            for (int i = 0; i < yardTrees.Count; i++)
            {
                var t = yardTrees[i];
                if (!t.obj) continue;
                float along = t.x * cx + t.z * cz;
                float lat = Mathf.Abs(t.x * cz - t.z * cx);
                float allow = Mathf.Max(0f, along - 2.2f) * tan;
                bool cut = along > 3.5f && along < camHoriz && lat < yardLatLimit && t.topY > allow + 0.6f;
                t.s = Mathf.Lerp(t.s, cut ? 0f : 1f, kf);
                float q = t.s < 0.02f ? 0f : t.s > 0.995f ? 1f : t.s;
                if (!Mathf.Approximately(q, t.shown))
                {
                    t.shown = q;
                    t.obj.transform.localScale = new Vector3(t.baseScale.x, t.baseScale.y * Mathf.Max(q, 0.001f), t.baseScale.z);
                    bool show = q > 0f;
                    if (t.obj.activeSelf != show) t.obj.SetActive(show);
                }
            }
        }

        void ClearCutaways()
        {
            cutaways.Clear();
            shellDrops.Clear();
            yardTrees.Clear();
            cutawayProps.Clear();
            streetPropsRoot = streetCutawaysRoot = dropsRoot = null;
        }
    }
}
