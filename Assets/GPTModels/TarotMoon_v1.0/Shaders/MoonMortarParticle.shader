Shader "Custom/VehicularSlaughter/MoonMortarParticle"
{
    Properties { _MainTex("Particle texture",2D)="white" {} [HDR] _Tint("Tint",Color)=(1,1,1,1) [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination blend",Float)=10 _Additive("Additive fog",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off ZTest LEqual Blend SrcAlpha [_DstBlend]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            sampler2D _MainTex; float4 _MainTex_ST,_Tint; float _Additive;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.color=v.color; o.uv=TRANSFORM_TEX(v.uv,_MainTex); UNITY_TRANSFER_FOG(o,o.pos); return o; }
            half4 frag(v2f i):SV_Target { half4 c=tex2D(_MainTex,i.uv)*i.color*_Tint; UNITY_APPLY_FOG_COLOR(i.fogCoord,c,lerp(unity_FogColor, float4(0,0,0,0), _Additive)); return c; }
            ENDCG
        }
    }
}
