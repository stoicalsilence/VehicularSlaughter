Shader "Skybox/Desert Sunset"
{
    Properties
    {
        _Clouds ("Cloud noise", 2D) = "gray" {}
        _Horizon ("Horizon", Color) = (.94,.69,.46,1)
        _Zenith ("Upper sky", Color) = (.34,.345,.455,1)
        _Shadow ("Cloud shadow", Color) = (.48,.335,.325,1)
        _Light ("Cloud light", Color) = (1,.725,.44,1)
        _Speed ("Wind", Range(0, .01)) = .0008
        _Exposure ("Exposure", Range(.25, 2)) = 1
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
            sampler2D _Clouds;
            half3 _Horizon, _Zenith, _Shadow, _Light;
            float _Speed, _Exposure;
            struct Varyings { float4 position : SV_POSITION; float3 ray : TEXCOORD0; };
            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.ray = vertex.xyz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.ray);
                float y = max(d.y, 0);
                float facing = saturate(dot(d, normalize(_WorldSpaceLightPos0.xyz)));
                float glow = pow(facing, 5);
                float core = pow(facing, 64);
                half3 sky = lerp(_Horizon, _Zenith, smoothstep(0, .72, y));
                sky += glow * half3(.32,.23,.13) + core * half3(.42,.34,.19);

                // Two wind-sheared cloud decks compressed into perspective near the horizon.
                float2 p = d.xz / (y + .125);
                float2 uv = float2(.84*p.x + .54*p.y, .84*p.y - .54*p.x);
                uv = uv * float2(.102, .245) + float2(_Time.y * _Speed, .25);
                float2 warp = tex2D(_Clouds, uv * .63).rg - .5;
                uv += warp * .045;
                half2 noise = tex2D(_Clouds, uv).rg;
                half wisps = tex2D(_Clouds, uv*float2(1.6,4.2) - warp*.04).r;
                half density = noise.r*.7 + noise.g*.09 + wisps*.21;
                half cover = smoothstep(.36, .65, density);
                half rim = smoothstep(.33, .495, density) * (1-smoothstep(.49,.63,density));
                half3 lit = lerp(_Shadow, _Light, saturate(.19 + .41*glow + rim*.46 - y*.35));
                lit += rim * glow * half3(.47,.27,.11) + core * half3(.52,.42,.24);
                sky = lerp(sky, lit, cover * smoothstep(.025,.16,y)*.92);
                sky += half3(1,.86,.54) * (.52*pow(facing, 370) + .57*smoothstep(.9988,.99991,facing));
                sky = lerp(_Horizon*.65, sky, smoothstep(-.13,.02,d.y));
                return half4(sky*_Exposure,1);
            }
            ENDCG
        }
    }
}
