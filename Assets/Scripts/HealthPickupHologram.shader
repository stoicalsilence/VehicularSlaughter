Shader "Custom/VehicularSlaughter/HealthPickupHologram"
{
    Properties
    {
        [HDR] _Tint ("Hologram Color", Color) = (0.12, 1.8, 0.65, 0.85)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            float4 _Tint;

            struct Varyings
            {
                float4 vertex : SV_POSITION;
                float3 worldPosition : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            Varyings Vert(appdata_base input)
            {
                Varyings output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.worldPosition = mul(unity_ObjectToWorld, input.vertex).xyz;
                output.worldNormal = UnityObjectToWorldNormal(input.normal);
                UNITY_TRANSFER_FOG(output, output.vertex);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 normal = normalize(input.worldNormal);
                float3 viewDirection = normalize(_WorldSpaceCameraPos.xyz - input.worldPosition);
                float rim = pow(1.0 - saturate(dot(normal, viewDirection)), 2.0);
                float scan = smoothstep(0.55, 0.9, sin(input.worldPosition.y * 48.0 - _Time.y * 6.0));
                float faceLight = 0.78 + 0.22 * abs(dot(normal, normalize(float3(0.5, 1.0, 0.6))));
                float brightness = faceLight * (0.76 + 0.34 * scan + 0.5 * rim);
                float4 color = float4(_Tint.rgb * brightness, saturate(_Tint.a * (0.75 + 0.16 * scan + 0.2 * rim)));
                UNITY_APPLY_FOG(input.fogCoord, color);
                return color;
            }
            ENDCG
        }
    }
}
