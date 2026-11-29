Shader "Custom/HordeSupportAura"
{
    Properties
    {
        [HDR] _AuraColor ("Aura Color", Color) = (1,0.57,0.075,1)
        _Intensity ("Glow Intensity", Float) = 2.2
        _Phase ("Animation Offset", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _AuraColor;
            float _Intensity, _Phase;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 mode : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float mode : TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.mode = v.mode.x;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            float hash(float n) { return frac(sin(n * 127.1 + 13.3) * 43758.5453); }
            float band(float x, float center, float width)
            {
                return 1.0 - smoothstep(width * 0.35, width, abs(x - center));
            }
            float4 frag(v2f i) : SV_Target
            {
                float a = i.uv.x;
                float y = saturate(i.uv.y);
                float time = _Time.y + _Phase;
                float pulse = 0.86 + 0.14 * sin(time * 3.8);
                float intensity;
                float whiteHot = 0;
                if (i.mode < 0.5)
                {
                    // Soft radial wash, razor-bright outer boundary, inner dashed
                    // markings and repeated outward energy sweeps.
                    float rim = band(y, 0.93, 0.12);
                    float inner = band(y, 0.22, 0.085);
                    float dash = smoothstep(0.15, 0.4, sin(a * 6.2831853 * 32 - time * 2.4));
                    float run = frac(time * 0.75);
                    float sweep = band(y, run, 0.12) * sin(run * 3.14159265);
                    float highlight = pow(saturate(0.5 + 0.5 * cos(a * 6.2831853 * 3 - time * 2.7)), 5);
                    intensity = (0.13 * sin(y * 3.14159265) + rim * (0.9 + highlight * 0.6) + inner * dash * 0.43 + sweep * 0.38) * pulse;
                    whiteHot = rim * (0.32 + highlight * 0.2);
                }
                else
                {
                    // Rising energy curtain: soft base, upward drifting glints,
                    // broken animated striations. Seamless integer angular cells.
                    float fade = pow(saturate(1-y), 2.1);
                    float angular = a * 72;
                    float cell = floor(angular);
                    float seed = hash(fmod(cell,72));
                    float streak = band(frac(angular), 0.5, 0.23);
                    float rise = frac(time * (0.34 + seed * 0.55) + seed * 11);
                    float mote = band(y, rise, 0.07 + seed * 0.07) * streak * sin(rise * 3.14159265);
                    float waves = pow(saturate(0.5 + 0.5 * sin(a * 6.2831853 * 12 - y * 14 + time * 4)), 4);
                    intensity = (0.17 * fade + streak * fade * 0.12 + waves * fade * 0.08 + mote * 0.8) * pulse;
                    whiteHot = mote * 0.4;
                }
                float3 color = lerp(_AuraColor.rgb, float3(1,0.94,0.72), saturate(whiteHot));
                float4 result = float4(color * intensity * _Intensity * _AuraColor.a, 0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, result, float4(0,0,0,0));
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
