Shader "Hidden/MarkPreview"
{
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        ZTest LEqual
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _MeshRect;
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(vertex);
                o.uv = (vertex.xy - _MeshRect.xy) / _MeshRect.zw;
                return o;
            }

            fixed4 frag(Varyings i) : SV_Target
            {
                // In the prism's local space the tip is at (0.5, 1).
                float side = (0.5 - abs(i.uv.x - 0.5) - 0.5 * i.uv.y) * 0.8944;
                float edge = min(side, i.uv.y);
                fixed4 outline = fixed4(.10, .055, .045, .88);
                fixed4 rim = fixed4(1, .97, .87, .98);
                fixed4 fill = fixed4(1, .42, .34, .42);
                fixed4 color = lerp(outline, rim, smoothstep(.02, .055, edge));
                return lerp(color, fill, smoothstep(.10, .135, edge));
            }
            ENDCG
        }
    }
    Fallback Off
}

