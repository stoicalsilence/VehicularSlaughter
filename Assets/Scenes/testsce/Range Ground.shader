Shader "Vehicular Slaughter/Range Ground"
{
    Properties
    {
        _MainTex ("Exposed rock", 2D) = "gray" {}
        _CoverTex ("Grassy foothills", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert noforwardadd
        #include "UnityCG.cginc"

        struct Input
        {
            float4 color : COLOR;
            float3 worldNormal;
            float3 worldPos;
        };

        sampler2D _MainTex;
        sampler2D _CoverTex;

        half3 SampleSlope(sampler2D map, float3 p, half3 weights)
        {
            return tex2D(map, p.zy).rgb * weights.x
                 + tex2D(map, p.xz).rgb * weights.y
                 + tex2D(map, p.xy).rgb * weights.z;
        }

        void surf(Input i, inout SurfaceOutput o)
        {
            half3 stone = i.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                stone = GammaToLinearSpace(stone);
            #endif
            // Project the same terrain textures as the arena across the hillside.
            half3 weights = abs(i.worldNormal);
            weights *= weights;
            weights *= weights;
            weights /= max(weights.x + weights.y + weights.z, 0.001h);
            half3 meadow = SampleSlope(_CoverTex, i.worldPos / 9.0, weights);
            half3 rock = SampleSlope(_MainTex, i.worldPos / 18.0, weights);
            half grain = Luminance(rock);
            half3 crag = lerp(grain.xxx, rock, 0.18h) * half3(0.92h, 1.02h, 1.13h);
            half3 cover = lerp(meadow, Luminance(meadow).xxx, 0.38h) * half3(0.62h, 0.72h, 0.76h);
            half3 surface = lerp(cover, crag, i.color.a);
            o.Albedo = surface * (0.54h + 2.8h * stone) + 0.13h * stone;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
