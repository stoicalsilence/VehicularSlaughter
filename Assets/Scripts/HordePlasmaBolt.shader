Shader "Custom/VehicularSlaughter/Horde Plasma Bolt"
{
    Properties
    {
        _BallRadius ("Ball radius", Range(.04,.5)) = .16
        _TrailLength ("Trail length", Range(.1,10)) = 7.2
        _TrailWidth ("Trail width", Range(.01,.5)) = .15
        [PerRendererData] _LaunchPosition ("Launch position", Vector) = (0,0,0,0)
        _CentreTint ("Centre tint", Color) = (.19,.54,1,1)
        _BallColor ("Ball and trail", Color) = (0,.3233,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _BallRadius, _TrailLength, _TrailWidth;
            float3 _LaunchPosition;
            half4 _BallColor, _CentreTint;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 local : TEXCOORD0;
                UNITY_FOG_COORDS(1)
            };
            Varyings vert(float4 vertex : POSITION)
            {
                Varyings o;
                // Project the flight axis onto a camera-facing quad. A shot aimed
                // straight at the camera contracts into a round blue ball.
                float3 p = UnityObjectToViewPos(float3(0,0,0));
                float3 dir = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldDir(float3(0,0,1)));
                float2 projected = dir.xy - p.xy * dir.z / min(p.z, -.01);
                float s = length(projected);
                float2 axis = s > .001 ? projected / s : float2(1,0);
                // Clamp the projected tail to the muzzle, including for incoming shots
                // where perspective would stretch a short trail behind the shooter.
                float3 launch = UnityWorldToViewPos(_LaunchPosition);
                float travelled = length(p - launch);
                float muzzleDistance = travelled * s * min(p.z, -.01) / min(launch.z, -.01);
                float wake = min(_TrailLength * saturate(s), muzzleDistance);
                float extent = max(_BallRadius, _TrailWidth * .5) * 1.15;
                float2 uv = float2(lerp(-extent-wake, extent, vertex.x+.5), vertex.y * 2 * extent);
                p.xy += axis * uv.x + float2(-axis.y,axis.x) * uv.y;
                o.pos = mul(UNITY_MATRIX_P, float4(p,1));
                o.local = float3(uv, wake);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.local.xy) / _BallRadius;
                half ball = 1 - smoothstep(.91, 1.09, r);
                // Match the old TrailRenderer's smooth taper at 48 m/s for 0.15 s.
                float fade = saturate(1 + i.local.x / max(.01, i.local.z));
                float halfWidth = .5 * _TrailWidth * smoothstep(0, 1, fade);
                float aa = max(.004, .5 * fwidth(i.local.y));
                half trail = step(i.local.x, 0) * saturate(halfWidth / aa)
                    * (1 - smoothstep(halfWidth - aa, halfWidth + aa, abs(i.local.y)));
                half alpha = max(ball, trail * fade * (2 - fade));
                half3 rgb = lerp(_BallColor.rgb, _CentreTint.rgb, 1 - smoothstep(0, .95, r)) * alpha;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,rgb,unity_FogColor.rgb*alpha);
                return half4(rgb,alpha);
            }
            ENDCG
        }
    }
}
