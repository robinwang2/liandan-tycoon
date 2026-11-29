Shader "Hidden/Liandan/AuditComposite"
{
    Properties
    {
        _MainTex ("Office", 2D) = "black" {}
        _PanelTex ("UI Toolkit", 2D) = "black" {}
    }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _PanelTex;
            half4 frag(v2f_img i) : SV_Target
            {
                half4 ui = tex2D(_PanelTex, i.uv);
                half3 office = tex2D(_MainTex, i.uv).rgb;
                // UI Toolkit renders premultiplied color into its transparent target.
                return half4(ui.rgb + office * (1.0h - ui.a), 1.0h);
            }
            ENDCG
        }
    }
}
