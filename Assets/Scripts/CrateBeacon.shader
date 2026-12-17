Shader "Custom/VehicularSlaughter/CrateBeacon"
{
    Properties
    {
        [HDR] _Tint ("Beacon Color", Color) = (1, 0.68, 0.3, 0.7)
        _Opacity ("Opacity", Range(0, 1)) = 1
        [HideInInspector] _Phase ("Pulse Phase", Float) = 0
        [HideInInspector] _Landmark ("Long Range", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        ZTest LEqual
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            float4 _Tint;
            float _Opacity;
            float _Phase;
            float _Landmark;

            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float pulse = 0.95 + 0.05 * sin(_Time.y * 1.8 + _Phase);

                float center = saturate(1.0 - abs(uv.x * 2.0 - 1.0));
                float halo = pow(center, 2.5);
                float core = pow(center, lerp(18.0, 5.0, _Landmark));
                float heightFade = 1.0 - smoothstep(0.28, 1.0, uv.y);
                float baseFade = 0.72 + 0.28 * smoothstep(0.0, 0.04, uv.y);

                // Sparse points drift upward inside the shaft without a particle system per crate.
                float sparks = 0.0;
                [unroll]
                for (int i = 0; i < 3; i++)
                {
                    float x = 0.32 + 0.18 * sin(i * 7.13 + 1.4);
                    float y = frac(_Time.y * (0.055 + i * 0.012) + i * 0.37 + _Phase * 0.13);
                    float2 delta = (uv - float2(x, y)) * float2(9.0, 1.0);
                    sparks += 0.12 * exp(-dot(delta, delta) * 650.0);
                }

                float alpha = (0.12 * halo + 0.36 * core + sparks) * heightFade * baseFade;
                alpha *= lerp(1.0, 1.65, _Landmark);
                float3 color = _Tint.rgb * (0.82 + 0.38 * core + sparks);
                color += _Landmark * core * float3(0.45, 0.15, 0.1);
                return float4(color, saturate(alpha * _Tint.a * _Opacity * pulse));
            }
            ENDCG
        }
    }
    FallBack Off
}
