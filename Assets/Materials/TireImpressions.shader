Shader "Vehicular Slaughter/Tire Impressions"
{
    Properties
    {
        _Duration ("Fade time", Range(1,12)) = 5
        _Tint ("Pressed soil", Color) = (.27,.17,.10,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Offset -1, -1
        Blend DstColor OneMinusSrcAlpha
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Duration;
            half4 _Tint;
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half alpha : TEXCOORD1; };
            Varyings vert(float4 vertex : POSITION, float4 data : TEXCOORD0)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(vertex);
                o.uv = data.xy;
                float age = (_Time.y - data.z) / _Duration;
                o.alpha = data.w * (1-smoothstep(.35,1,age)) * (1-smoothstep(35,80,o.pos.w));
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half side = abs(i.uv.x * 2 - 1);
                half edge = 1 - smoothstep(.72, 1, side);
                half tread = smoothstep(.16, .26, abs(frac(i.uv.y * 4.1 + side * .31)-.5));
                half strength = edge * (.54 + .46*tread) * i.alpha * _Tint.a;
                return half4(_Tint.rgb * strength, strength);
            }
            ENDCG
        }
    }
}
