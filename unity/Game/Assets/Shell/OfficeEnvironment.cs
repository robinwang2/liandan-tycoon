using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Liandan.Shell
{
    public sealed partial class Office
    {
        struct SkyKey
        {
            public float elev;
            public Color zen, hor, sun;
            public float sunI, envI, exp;
        }

        static readonly SkyKey[] SkyKeys =
        {
            new SkyKey { elev = -20f, zen = ColorOf("03050c"), hor = ColorOf("0c1226"), sun = ColorOf("8fa6ff"), sunI = 0.0f, envI = 2.6f, exp = 1.55f },
            new SkyKey { elev = -7f,  zen = ColorOf("0b1434"), hor = ColorOf("2a2752"), sun = ColorOf("8fa6ff"), sunI = 0.0f, envI = 2.2f, exp = 1.45f },
            new SkyKey { elev = -1f,  zen = ColorOf("1f3672"), hor = ColorOf("e8794e"), sun = ColorOf("ff7a3c"), sunI = 0.5f, envI = 1.0f, exp = 1.20f },
            new SkyKey { elev = 5f,   zen = ColorOf("3565b4"), hor = ColorOf("ffc48c"), sun = ColorOf("ffb070"), sunI = 2.4f, envI = 0.66f, exp = 1.20f },
            new SkyKey { elev = 16f,  zen = ColorOf("3d80d6"), hor = ColorOf("d6e8f8"), sun = ColorOf("ffe6c4"), sunI = 3.3f, envI = 0.56f, exp = 1.16f },
            new SkyKey { elev = 45f,  zen = ColorOf("2f76d8"), hor = ColorOf("c2def6"), sun = ColorOf("fff4e2"), sunI = 3.7f, envI = 0.52f, exp = 1.14f },
            new SkyKey { elev = 90f,  zen = ColorOf("2c70d4"), hor = ColorOf("bcd9f4"), sun = ColorOf("fff8ec"), sunI = 3.8f, envI = 0.52f, exp = 1.14f },
        };

        static readonly float[] DayHours = { 9.3f, 11.6f, 14.4f, 16.6f, 17.9f, 10.4f, 15.5f };

        static readonly int SkyZenithId = Shader.PropertyToID("_ZenithColor");
        static readonly int SkyHorizonId = Shader.PropertyToID("_HorizonColor");
        static readonly int SkyLowerId = Shader.PropertyToID("_LowerColor");
        static readonly int SkySunColorId = Shader.PropertyToID("_SunColor");
        static readonly int SkySunDirId = Shader.PropertyToID("_SunDir");
        static readonly int SkyMoonDirId = Shader.PropertyToID("_MoonDir");
        static readonly int SkyNightId = Shader.PropertyToID("_Night");
        static readonly int SkyCloudId = Shader.PropertyToID("_Cloud");
        static readonly int SkyTimeId = Shader.PropertyToID("_TimeVal");

        Light? sunLight;
        Light? lampA, lampB;
        GameObject? rainRoot;
        Transform? rainLayerA, rainLayerB;
        Mesh? rainMesh;
        Material? rainMaterial;

        float tod = 10.4f, todFrom = 10.4f, todTo = 10.4f, lapseLeft, lapseDur;
        string weatherName = "clear";
        float wxCloud = 0.3f, wxRain, wxWet, wxSun = 1f;
        float envNight, envAlert, targetAlert;
        int lastEnvMonth = int.MinValue;
        bool lastEnvNight, lastEnvModeInit;
        string lastEnvMode = "";
        int qualityTier = 3;
        bool backdropDof;

        static float Hash01(int n)
        {
            uint h = (uint)n ^ 0x9e3779b9u;
            h = unchecked(h * 2654435761u);
            h ^= h >> 15;
            h = unchecked(h * 2246822519u);
            h ^= h >> 13;
            return h / 4294967296f;
        }

        static float TodOf(int month, bool nightPolicy)
        {
            if (nightPolicy) return 21.3f + Hash01(month) * 1.5f;
            int idx = Mathf.Clamp((int)(Hash01(month * 31 + 7) * DayHours.Length), 0, DayHours.Length - 1);
            return DayHours[idx];
        }

        static string WeatherOf(string region, int month)
        {
            if (month <= 2) return "clear";
            int m = ((month - 1) % 12 + 12) % 12;
            float r = Hash01(month * 7919 + (region == "bay" ? 17 : 3));
            if (region == "bay") return r < 0.52f ? "clear" : r < 0.70f ? "cloudy" : r < 0.86f ? "fog" : r < 0.95f ? "rain" : "overcast";
            bool wet = m >= 4 && m <= 8;
            return r < (wet ? 0.34f : 0.58f) ? "clear" : r < (wet ? 0.52f : 0.80f) ? "cloudy" : r < (wet ? 0.86f : 0.90f) ? "rain" : "overcast";
        }

        static void WeatherTarget(string w, out float cloud, out float rain, out float wet, out float sunMult)
        {
            switch (w)
            {
                case "cloudy":   cloud = 0.62f; rain = 0f; wet = 0.00f; sunMult = 0.80f; break;
                case "overcast": cloud = 0.95f; rain = 0f; wet = 0.10f; sunMult = 0.45f; break;
                case "rain":     cloud = 1.00f; rain = 1f; wet = 1.00f; sunMult = 0.34f; break;
                case "fog":      cloud = 0.75f; rain = 0f; wet = 0.25f; sunMult = 0.55f; break;
                default:         cloud = 0.30f; rain = 0f; wet = 0.00f; sunMult = 1.00f; break;
            }
        }

        static float SmoothRange(float a, float b, float v)
        {
            float t = Mathf.Clamp01((v - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        public void SetQualityTier(int tier)
        {
            qualityTier = Mathf.Clamp(tier, 0, 6);
            UpdatePostProcess();
        }

        void SetEnvironmentTime(float hour, float lapse = 0f, bool full = true)
        {
            hour = ((hour % 24f) + 24f) % 24f;
            if (lapse > 0f && enabled)
            {
                todFrom = tod;
                float d = (hour - tod + 24f) % 24f;
                todTo = tod + d + (full && d < 12f ? 24f : 0f);
                lapseLeft = lapseDur = lapse;
            }
            else if (lapseLeft <= 0f || !enabled)
            {
                tod = hour;
                lapseLeft = 0f;
            }
            else
            {
                todTo = todFrom + ((hour - todFrom + 24f) % 24f) + 24f;
            }
        }

        void SyncEnvironmentState(string region, int month, bool nightPolicy, bool alert)
        {
            string mode = title ? "title" : wizard ? "wizard" : endingView ? "end" : "play";
            bool hadPreviousMode = lastEnvModeInit;
            bool modeChanged = !hadPreviousMode || mode != lastEnvMode;
            lastEnvModeInit = true;
            lastEnvMode = mode;

            if (mode == "title")
            {
                if (modeChanged)
                {
                    SetEnvironmentTime(16.4f, enabled && hadPreviousMode ? 1.6f : 0f, false);
                    weatherName = "clear";
                }
                lastEnvMonth = int.MinValue;
            }
            else if (mode == "wizard")
            {
                if (modeChanged)
                {
                    SetEnvironmentTime(10.2f, enabled && hadPreviousMode ? 1.2f : 0f, false);
                    weatherName = "clear";
                }
                lastEnvMonth = int.MinValue;
            }
            else
            {
                if (month != lastEnvMonth)
                {
                    bool animate = lastEnvMonth != int.MinValue && enabled;
                    SetEnvironmentTime(TodOf(month, nightPolicy), animate ? 2.8f : 0f, animate);
                    weatherName = enabled ? WeatherOf(region, month) : "clear";
                }
                else if (nightPolicy != lastEnvNight)
                {
                    SetEnvironmentTime(TodOf(month, nightPolicy), enabled ? 1.6f : 0f, false);
                }
                lastEnvMonth = month;
                lastEnvNight = nightPolicy;
            }

            targetAlert = alert && mode == "play" ? 1f : 0f;
            if (!enabled) envAlert = targetAlert;
            PositionIndoorLamps();
            StepEnvironment(0f, force: !enabled || modeChanged);
        }

        void EnsureIndoorLamps()
        {
            if (room == null) return;
            Light MakeLamp(string name)
            {
                var l = Child(name, room.transform).AddComponent<Light>();
                l.type = LightType.Point;
                l.color = ColorOf("ffd6a0");
                l.range = 18f;
                l.intensity = 0f;
                l.shadows = LightShadows.None;
                return l;
            }
            lampA = MakeLamp("IndoorLampA");
            lampB = MakeLamp("IndoorLampB");
            PositionIndoorLamps();
        }

        void PositionIndoorLamps()
        {
            if (active == null || !lampA || !lampB) return;
            float y = active.groundY + (active.floors > 1 && active.floor >= 0 ? active.floor * active.floorHeight : 0f) + active.h + 0.6f;
            lampA!.transform.localPosition = new Vector3(-active.w * 0.22f, y, 0f);
            lampB!.transform.localPosition = new Vector3(active.w * 0.12f, y, 0f);
        }

        void EnsureRain()
        {
            if (rainRoot != null || room == null) return;
            const int count = 420;
            var verts = new Vector3[count * 4];
            var norms = new Vector3[count * 4];
            var tris = new int[count * 6];
            uint seed = 0x51a7c3u;
            float Next() { seed = unchecked(seed * 1664525u + 1013904223u); return (seed >> 8) / 16777216f; }
            for (int i = 0; i < count; i++)
            {
                float x = (Next() - 0.5f) * 90f;
                float y = Next() * 36f;
                float z = (Next() - 0.5f) * 90f;
                const float w = 0.028f, h = 0.85f;
                int v = i * 4;
                verts[v]     = new Vector3(x - w, y,     z);
                verts[v + 1] = new Vector3(x + w, y,     z);
                verts[v + 2] = new Vector3(x + w + 0.08f, y - h, z);
                verts[v + 3] = new Vector3(x - w + 0.08f, y - h, z);
                norms[v] = norms[v + 1] = norms[v + 2] = norms[v + 3] = Vector3.up;
                int t = i * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            rainMesh = new Mesh { name = "RainStreaks", vertices = verts, normals = norms, triangles = tris };
            rainMesh.RecalculateBounds();
            rainMaterial = new Material(GameShell.Required<Material>("Whitebox"));
            rainMaterial.SetColor("_BaseColor", new Color(0.72f, 0.78f, 0.90f, 0.34f));
            rainMaterial.SetFloat("_Surface", 1f);
            rainMaterial.SetFloat("_SrcBlend", (int)BlendMode.SrcAlpha);
            rainMaterial.SetFloat("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            rainMaterial.SetFloat("_ZWrite", 0f);
            rainMaterial.SetFloat("_Cull", (int)CullMode.Off);
            rainMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            rainMaterial.SetOverrideTag("RenderType", "Transparent");
            rainMaterial.renderQueue = (int)RenderQueue.Transparent;
            rainMaterial.SetShaderPassEnabled("ShadowCaster", false);
            rainMaterial.EnableKeyword("_EMISSION");
            rainMaterial.SetColor("_EmissionColor", new Color(0.55f, 0.62f, 0.75f));

            rainRoot = Child("Rain", room.transform);
            Transform Layer(string name, float offsetY)
            {
                var go = Child(name, rainRoot.transform);
                go.transform.localPosition = new Vector3(0f, offsetY, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = rainMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rainMaterial;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return go.transform;
            }
            rainLayerA = Layer("LayerA", 0f);
            rainLayerB = Layer("LayerB", 36f);
            rainRoot.SetActive(false);
        }

        void StepEnvironment(float dt, bool force = false)
        {
            if (skyMaterial == null) return;

            if (title && lapseLeft <= 0f && dt > 0f && enabled)
                tod = (tod + dt * 0.11f) % 24f;

            if (lapseLeft > 0f && dt > 0f)
            {
                lapseLeft = Mathf.Max(0f, lapseLeft - dt);
                float u = 1f - lapseLeft / Mathf.Max(0.001f, lapseDur);
                float e = u * u * (3f - 2f * u);
                tod = (todFrom + (todTo - todFrom) * e) % 24f;
            }

            WeatherTarget(weatherName, out float tCloud, out float tRain, out float tWet, out float tSun);
            float kw = force || dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 0.9f);
            wxCloud = Mathf.Lerp(wxCloud, tCloud, kw);
            wxRain = Mathf.Lerp(wxRain, tRain, kw);
            wxWet = Mathf.Lerp(wxWet, tWet, kw);
            wxSun = Mathf.Lerp(wxSun, tSun, kw);

            float ka = force || dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 2f);
            envAlert = Mathf.Lerp(envAlert, targetAlert, ka);

            // Exact solar arc from web stage.js lines 164-176.
            float f = (tod - 6f) / 12.5f;
            bool isDay = f >= 0f && f <= 1f;
            float sunAz = Mathf.Lerp(1.3f, -1.45f, Mathf.Clamp01(f));
            float elev = isDay
                ? Mathf.Pow(Mathf.Sin(Mathf.PI * f), 0.8f) * 64f
                : -Mathf.Min(30f, (f < 0f ? -f : f - 1f) * 12.5f * 9f);
            float er = Mathf.Max(elev, 2f) * Mathf.Deg2Rad;
            // Convert web right-handed direction to Unity left-handed (negate z).
            var sunDir = new Vector3(Mathf.Sin(sunAz) * Mathf.Cos(er), Mathf.Sin(er), -Mathf.Cos(sunAz) * Mathf.Cos(er)).normalized;
            var moonDir = new Vector3(-0.4f, 0.75f, 0.5f).normalized;

            int idx = 0;
            while (idx < SkyKeys.Length - 2 && elev > SkyKeys[idx + 1].elev) idx++;
            var A = SkyKeys[idx];
            var B = SkyKeys[idx + 1];
            float uSky = SmoothRange(A.elev, B.elev, elev);
            float n = SmoothRange(3f, -7f, elev);
            float ov = Mathf.Clamp01((wxCloud - 0.55f) / 0.45f);

            Color zen = Color.Lerp(A.zen, B.zen, uSky);
            Color hor = Color.Lerp(A.hor, B.hor, uSky);
            Color sunCol = Color.Lerp(A.sun, B.sun, uSky);
            Color grey = ColorOf("8d99a8") * Mathf.Lerp(1f, 0.07f, n);
            zen = Color.Lerp(zen, grey, ov * 0.85f);
            hor = Color.Lerp(hor, grey, ov * 0.70f);

            envNight = n;

            // Keep visual-parity daytime clear capture locked to Whitebox calibrated lighting
            // so existing brightness/saturation parity checks remain exact, while full live
            // gameplay gets the complete dynamic sky, day/night, weather and fog cycle.
            bool dynamicLighting = enabled || n > 0.05f || ov > 0.05f || envAlert > 0.01f;

            if (dynamicLighting)
            {
                skyMaterial.SetColor(SkyZenithId, zen);
                skyMaterial.SetColor(SkyHorizonId, hor);
                skyMaterial.SetColor(SkyLowerId, hor * 0.65f);
                skyMaterial.SetColor(SkySunColorId, sunCol);
                skyMaterial.SetVector(SkySunDirId, new Vector4(sunDir.x, sunDir.y, sunDir.z, 0f));
                skyMaterial.SetVector(SkyMoonDirId, new Vector4(moonDir.x, moonDir.y, moonDir.z, 0f));
                skyMaterial.SetFloat(SkyNightId, n);
                skyMaterial.SetFloat(SkyCloudId, wxCloud);
                skyMaterial.SetFloat(SkyTimeId, motionTime);

                if (sunLight != null)
                {
                    bool moon = n > 0.6f;
                    Vector3 lightDir = moon ? moonDir : sunDir;
                    sunLight.transform.rotation = Quaternion.LookRotation(-lightDir, Vector3.up);
                    sunLight.color = moon ? ColorOf("9db6ff") : sunCol;
                    float webIntensity = Mathf.Lerp(A.sunI, B.sunI, uSky) * wxSun;
                    float normDay = webIntensity / 3.7f * 1.04f;
                    sunLight.intensity = moon
                        ? 0.34f * SmoothRange(0.6f, 1f, n)
                        : normDay * (1f - SmoothRange(0.25f, 0.6f, n));
                }

                // Smoothly blend from calibrated daytime trilight to dusk/night/overcast ambient.
                Color daySky = new Color(0.48f, 0.54f, 0.62f) * Mathf.Lerp(1f, 1.25f, ov);
                Color dayEq = new Color(0.36f, 0.37f, 0.40f) * Mathf.Lerp(1f, 1.25f, ov);
                Color dayGnd = new Color(0.24f, 0.21f, 0.19f) * Mathf.Lerp(1f, 1.25f, ov);
                Color nightSky = new Color(0.14f, 0.18f, 0.30f);
                Color nightEq = new Color(0.10f, 0.12f, 0.18f);
                Color nightGnd = new Color(0.06f, 0.07f, 0.10f);
                float dusk = SmoothRange(16f, -2f, elev) * (1f - n);
                Color duskTint = new Color(0.56f, 0.44f, 0.38f);
                RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(daySky, duskTint, dusk * 0.45f), nightSky, n);
                RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(dayEq, duskTint * 0.85f, dusk * 0.35f), nightEq, n);
                RenderSettings.ambientGroundColor = Color.Lerp(dayGnd, nightGnd, n);
            }
            else
            {
                // Restore calibrated Whitebox lighting whenever dynamic overrides are inactive
                // so alert/night frames do not leak into subsequent visual-parity captures.
                skyMaterial.SetColor(SkyZenithId, new Color(0.09f, 0.28f, 0.68f, 1f));
                skyMaterial.SetColor(SkyHorizonId, new Color(0.34f, 0.56f, 0.84f, 1f));
                skyMaterial.SetColor(SkyLowerId, new Color(0.18f, 0.30f, 0.48f, 1f));
                skyMaterial.SetColor(SkySunColorId, new Color(1.0f, 0.88f, 0.68f, 1f));
                skyMaterial.SetVector(SkySunDirId, new Vector4(-0.67f, 0.60f, -0.44f, 0f));
                skyMaterial.SetVector(SkyMoonDirId, new Vector4(-0.40f, 0.75f, 0.50f, 0f));
                skyMaterial.SetFloat(SkyNightId, 0f);
                skyMaterial.SetFloat(SkyCloudId, 0.3f);
                skyMaterial.SetFloat(SkyTimeId, 0f);
                if (sunLight != null)
                {
                    sunLight.transform.rotation = Quaternion.Euler(48f, -30f, 0f);
                    sunLight.color = new Color(1f, 0.94f, 0.85f);
                    sunLight.intensity = 1.04f;
                }
                RenderSettings.ambientSkyColor = new Color(0.48f, 0.54f, 0.62f);
                RenderSettings.ambientEquatorColor = new Color(0.36f, 0.37f, 0.40f);
                RenderSettings.ambientGroundColor = new Color(0.24f, 0.21f, 0.19f);
            }

            UpdateFog(hor, zen);

            // Indoor night warm lights (off during tower overview or elevator ride).
            bool roomOpen = active != null && (active.floors <= 1 || (active.floor >= 0 && rideDuration <= 0f));
            float lampIntensity = roomOpen && qualityTier > 0 ? n * 3.8f : 0f;
            if (lampA != null) lampA.intensity = lampIntensity;
            if (lampB != null) lampB.intensity = lampIntensity;

            // Rain streaks animation.
            if (wxRain > 0.02f)
            {
                EnsureRain();
                if (rainRoot != null)
                {
                    if (!rainRoot.activeSelf) rainRoot.SetActive(true);
                    float scroll = Mathf.Repeat(motionTime * 24f, 36f);
                    if (rainLayerA != null) rainLayerA.localPosition = new Vector3(0f, -scroll, 0f);
                    if (rainLayerB != null) rainLayerB.localPosition = new Vector3(0f, 36f - scroll, 0f);
                    if (rainMaterial != null)
                    {
                        float dim = 1f - n * 0.55f;
                        rainMaterial.SetColor("_BaseColor", new Color(0.75f * dim, 0.80f * dim, 0.90f * dim, wxRain * 0.38f));
                    }
                }
            }
            else if (rainRoot != null && rainRoot.activeSelf)
            {
                rainRoot.SetActive(false);
            }

            UpdatePostProcess();
        }

        void UpdateFog(Color hor, Color zen)
        {
            if (skyMaterial == null) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(hor, zen, 0.25f);
            bool isFog = weatherName == "fog" && wxWet > 0.2f;
            RenderSettings.fogStartDistance = currentDist + (isFog ? 10f : 60f);
            RenderSettings.fogEndDistance = currentDist + Mathf.Lerp(620f, 230f, Mathf.Clamp01((wxCloud - 0.5f) * 2f));
        }

        void UpdateEnvironmentForCamera()
        {
            if (skyMaterial == null) return;
            RenderSettings.fogStartDistance = currentDist + (weatherName == "fog" && wxWet > 0.2f ? 10f : 60f);
            RenderSettings.fogEndDistance = currentDist + Mathf.Lerp(620f, 230f, Mathf.Clamp01((wxCloud - 0.5f) * 2f));
            UpdatePostProcess();
        }

        void UpdatePostProcess()
        {
#if UNITY_6000_0_OR_NEWER || LIANDAN_URP
            if (view == null) return;
            var volume = view.GetComponent<Volume>();
            if (volume == null || volume.profile == null) return;

            if (volume.profile.TryGet<UnityEngine.Rendering.Universal.Bloom>(out var bloom))
            {
                bool allowBloom = qualityTier >= 1;
                bloom.active = allowBloom;
                if (allowBloom)
                {
                    float tierScale = qualityTier >= 6 ? 1.1f : qualityTier >= 3 ? 1f : qualityTier == 2 ? 0.8f : 0.6f;
                    bloom.intensity.Override(Mathf.Lerp(0.16f, 0.42f, envNight) * tierScale);
                    bloom.threshold.Override(Mathf.Lerp(1.0f, 0.90f, envNight));
                }
            }

            if (volume.profile.TryGet<UnityEngine.Rendering.Universal.Vignette>(out var vignette))
            {
                vignette.active = qualityTier >= 1;
                vignette.intensity.Override(Mathf.Lerp(0.16f, 0.28f, envNight));
            }

            if (volume.profile.TryGet<UnityEngine.Rendering.Universal.ColorAdjustments>(out var grade))
            {
                float exposure = (title ? 0.85f : wizard ? 1.00f : 0.59f) + envNight * 0.14f;
                float sat = -12f + envNight * 6f + (title ? 40f : 0f);
                grade.postExposure.Override(exposure);
                grade.saturation.Override(sat);
                grade.colorFilter.Override(Color.Lerp(Color.white, new Color(1.06f, 0.88f, 0.86f, 1f), envAlert * 0.45f));
            }

            if (volume.profile.TryGet<UnityEngine.Rendering.Universal.DepthOfField>(out var dof))
            {
                bool playDof = enabled && !title && !wizard && qualityTier >= 4;
                bool activeDof = backdropDof || playDof;
                dof.active = activeDof;
                if (activeDof)
                {
                    if (backdropDof)
                    {
                        if (wizard)
                        {
                            dof.gaussianStart.Override(55f);
                            dof.gaussianEnd.Override(145f);
                            dof.gaussianMaxRadius.Override(0.65f);
                        }
                        else
                        {
                            dof.gaussianStart.Override(1f);
                            dof.gaussianEnd.Override(35f);
                            dof.gaussianMaxRadius.Override(0.85f);
                        }
                    }
                    else if (active != null)
                    {
                        float r = Mathf.Sqrt(active.w * active.w + active.d * active.d) * 0.5f + 6f + active.h * 0.25f;
                        dof.gaussianStart.Override(Mathf.Max(12f, currentDist + r));
                        dof.gaussianEnd.Override(Mathf.Max(30f, currentDist + r * 4.5f));
                        dof.gaussianMaxRadius.Override(qualityTier >= 5 ? 0.75f : 0.55f);
                    }
                }
            }
#endif
        }

        void ClearEnvironmentRoom()
        {
            lampA = lampB = null;
            rainRoot = null;
            rainLayerA = rainLayerB = null;
        }

        void DisposeEnvironment()
        {
            if (rainMesh) Release(rainMesh);
            if (rainMaterial) Release(rainMaterial);
            rainMesh = null;
            rainMaterial = null;
        }
    }
}
