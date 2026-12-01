Shader "Hidden/Liandan/OfficeSky"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.09, 0.28, 0.68, 1)
        _HorizonColor ("Horizon Color", Color) = (0.34, 0.56, 0.84, 1)
        _LowerColor ("Lower Color", Color) = (0.18, 0.30, 0.48, 1)
        _SunColor ("Sun Color", Color) = (1.0, 0.88, 0.68, 1)
        _SunDir ("Sun Direction", Vector) = (-0.67, 0.60, -0.44, 0)
        _MoonDir ("Moon Direction", Vector) = (-0.40, 0.75, 0.50, 0)
        _Night ("Night Factor", Range(0, 1)) = 0.0
        _Cloud ("Cloud Cover", Range(0, 1)) = 0.3
        _TimeVal ("Sky Time", Float) = 0.0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _ZenithColor;
            fixed4 _HorizonColor;
            fixed4 _LowerColor;
            fixed4 _SunColor;
            float4 _SunDir;
            float4 _MoonDir;
            float _Night;
            float _Cloud;
            float _TimeVal;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    v += a * noise2(p);
                    p = p * 2.03 + 17.1;
                    a *= 0.5;
                }
                return v;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                // The isometric/title camera pitches down ~19-35 deg, so visible sky sits around d.y in [-0.26, 0.12].
                float t = saturate((d.y + 0.25) / 0.55);
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(t, 0.72));
                float below = smoothstep(-0.22, -0.55, d.y);
                col = lerp(col, _LowerColor.rgb, below);

                // Night stars across the upper dome
                float2 sp = d.xz / (abs(d.y + 0.28) + 0.35);
                float star = step(0.9965, hash21(floor(sp * 90.0))) * _Night * smoothstep(-0.22, 0.15, d.y);
                col += star * (0.6 + 0.4 * sin(_TimeVal * 2.0 + sp.x * 40.0));

                // Sun and moon glow matching stage.js SKY_FS
                float3 sunDir = normalize(_SunDir.xyz);
                float3 moonDir = normalize(_MoonDir.xyz);
                float sd = saturate(dot(d, sunDir));
                float md = saturate(dot(d, moonDir));
                float horizonGlow = exp(-abs(d.y + 0.12) * 6.5);
                col += _SunColor.rgb * (pow(sd, 6.0) * 0.12 + pow(sd, 28.0) * 0.14) * (0.4 + 0.6 * horizonGlow) * (1.0 - _Night);
                col += float3(0.75, 0.82, 1.0) * (pow(md, 240.0) * 1.4 + pow(md, 32.0) * 0.10) * _Night;

                // Soft atmospheric clouds driven by _Cloud and _TimeVal
                float cloudN = fbm3(sp * 1.15 + float2(0.3, -0.2) + _TimeVal * 0.006);
                float cloudLo = lerp(0.56, 0.16, saturate((_Cloud - 0.3) / 0.7));
                float cloudHi = cloudLo + 0.26;
                float cloudMask = smoothstep(cloudLo, cloudHi, cloudN) * smoothstep(-0.26, -0.05, d.y);
                float overcastDim = lerp(1.0, 0.62, saturate((_Cloud - 0.55) * 2.5));
                float3 cloudCol = lerp(_HorizonColor.rgb, float3(0.92, 0.96, 1.0), 0.45) * lerp(1.0, 0.14, _Night) * overcastDim
                    + _SunColor.rgb * pow(sd, 5.0) * 0.25 * (1.0 - _Night);
                float cloudAlpha = lerp(0.28, 0.78, saturate((_Cloud - 0.3) / 0.7));
                col = lerp(col, cloudCol, cloudMask * cloudAlpha);

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
