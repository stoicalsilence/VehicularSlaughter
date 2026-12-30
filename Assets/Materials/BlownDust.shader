Shader "Vehicular Slaughter/Blown Dust"
{
    Properties { _MainTex ("Dust noise", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_particles
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            struct Varyings
            {
                float4 pos : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                #ifdef SOFTPARTICLES_ON
                float4 screen : TEXCOORD2;
                #endif
            };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                #ifdef SOFTPARTICLES_ON
                o.screen = ComputeScreenPos(o.pos);
                o.screen.z = -UnityObjectToViewPos(v.vertex).z;
                #endif
                o.uv = v.texcoord.xy;
                o.color = v.color;
                o.color.a *= smoothstep(.65, 3.2, o.pos.w);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv * 2 - 1;
                half n = tex2D(_MainTex, i.uv * .52).r;
                half4 c = i.color;
                #ifdef SOFTPARTICLES_ON
                float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));
                c.a *= saturate((depth - i.screen.z) * 2.8);
                #endif
                c.a *= smoothstep(.03, .86, 1 - dot(q,q) + (n-.56)*1.1) * saturate(n*1.65);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
