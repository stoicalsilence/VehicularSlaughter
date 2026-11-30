Shader "Custom/Tarot/SolarAdditive"
{
    Properties { _Radial("Radial particle (1) / beam (0)", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Radial;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            v2f vert(appdata v) { v2f o; o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            float4 frag(v2f i) : SV_Target
            {
                float d = lerp(abs(i.uv.y * 2 - 1), length(i.uv * 2 - 1), saturate(_Radial));
                float glow = pow(saturate(1-d), 1.7);
                return float4(i.color.rgb * i.color.a * glow * 2.8, 0);
            }
            ENDCG
        }
    }
}
