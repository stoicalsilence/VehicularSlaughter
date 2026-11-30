Shader "Custom/Tarot/SolarScorch"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; UNITY_FOG_COORDS(1) };
            v2f vert(appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color;
                UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p); f=f*f*(3.0-2.0*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p=i.uv*2.0-1.0;
                float n=noise(i.uv*11.0), fine=noise(i.uv*45.0);
                float r=length(p);
                float edge=1.0-smoothstep(0.55,0.96,r+(n-0.5)*0.20);
                float core=1.0-smoothstep(0.1,0.74,r);
                float alpha=edge*lerp(0.48,1.0,core)*lerp(0.70,1.0,fine)*i.color.a;
                fixed4 c=fixed4(0.025+fine*0.022,0.019+fine*0.014,0.014+fine*0.01,alpha);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
