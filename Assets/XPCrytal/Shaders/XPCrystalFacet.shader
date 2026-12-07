Shader "Custom/VehicularSlaughter/XP Crystal Facets"
{
    Properties { [HDR] _Tint ("Facet intensity", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; half4 col : COLOR; UNITY_FOG_COORDS(0) };
            half4 _Tint;
            v2f vert(appdata v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex);
                float3 n=UnityObjectToWorldNormal(v.normal);
                float shade=.68+.32*saturate(dot(n,normalize(float3(-.6,.9,.4))));
                o.col=half4(v.color.rgb*_Tint.rgb*shade,1);
                UNITY_TRANSFER_FOG(o,o.pos); return o;
            }
            half4 frag(v2f i) : SV_Target { half4 c=i.col; UNITY_APPLY_FOG(i.fogCoord,c); return c; }
            ENDCG
        }
    }
    Fallback Off
}
