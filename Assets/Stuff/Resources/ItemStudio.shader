Shader "VehicularSlaughter/ItemStudio"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _EmissionColor ("Emission", Color) = (0,0,0,0)
        _Cutoff ("Cutout", Range(0,1)) = 0
        _Finish ("Studio reflection", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color, _EmissionColor;
            half _Cutoff, _Finish;
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 normal:TEXCOORD1; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord,_MainTex);
                o.normal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half4 c = tex2D(_MainTex, i.uv) * _Color;
                clip(c.a - _Cutoff);
                // Fixed daylight relative to the camera, independent of arena lighting and fog.
                half3 n = normalize(i.normal);
                half sky = dot(n, half3(0,.937,.349));
                half3 fill = lerp(half3(.09,.11,.13),half3(.35,.42,.52), sky*.5+.5);
                half key = saturate(dot(n,half3(.32,.52,.79)));
                half3 lit = c.rgb * (fill + key * half3(.85,.89,.92)) + _EmissionColor.rgb;
                if (_Finish > 0)
                {
                    half3 r = reflect(half3(0,0,-1), n);
                    half horizon = smoothstep(-.25,.55,dot(r,half3(0,.937,.349)));
                    half strip = pow(saturate(dot(r,half3(-.46,.83,.31))), 10);
                    half rim = pow(1-saturate(n.z), 3);
                    half reflection = .008 + .045*key + .047*horizon + .14*strip + .055*rim;
                    lit += _Finish * reflection * half3(.79,.89,1);
                }
                return half4(lit, 1);
            }
            ENDCG
        }
    }
}
