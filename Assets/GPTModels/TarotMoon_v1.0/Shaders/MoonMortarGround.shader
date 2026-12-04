Shader "Custom/VehicularSlaughter/MoonMortarGround"
{
    Properties { _Tint("Tint", Color) = (1,.29,.16,.85) _Progress("Warning progress", Range(0,1)) = 0 _Fill("Fill", Range(0,1)) = .12 _Scorch("Scorch mode", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest LEqual Offset -1,-1 Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            float4 _Tint; float _Progress,_Fill,_Scorch;
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv*2-1; UNITY_TRANSFER_FOG(o,o.pos); return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv); float a=atan2(i.uv.y,i.uv.x);
                float edge=1-smoothstep(.97,1.005,r);
                float4 c=_Tint;
                if (_Scorch>.5)
                {
                    float irregular=.84+.08*sin(a*7)+.035*sin(a*19);
                    float noise=.75+.25*sin(i.uv.x*43+sin(i.uv.y*32))*sin(i.uv.y*51);
                    c.a *= (1-smoothstep(irregular*.45,irregular,r))*noise;
                }
                else
                {
                    float dash=step(.24,frac(a*2.54648+.5));
                    float outer=smoothstep(.90,.935,r)*edge;
                    float inner=(1-smoothstep(.018,.045,abs(r-.78)))*dash;
                    float timer=(1-smoothstep(.015,.045,abs(r-lerp(.86,.06,_Progress))));
                    float cross=(1-smoothstep(.018,.034,min(abs(i.uv.x),abs(i.uv.y))))*(1-smoothstep(.13,.20,r));
                    float tick=step(.93,abs(sin(a*4)))*smoothstep(.72,.86,r)*edge;
                    float pulse=.80+.20*sin(_Progress*(_Progress*22+6));
                    c.rgb=lerp(c.rgb,float3(1,.70,.38),_Progress*.5);
                    c.a*=edge*saturate(_Fill*(.7+_Progress)+outer*.95+inner*.45+timer*.72+cross*.85+tick*.6)*pulse;
                }
                UNITY_APPLY_FOG(i.fogCoord,c); return c;
            }
            ENDCG
        }
    }
}
