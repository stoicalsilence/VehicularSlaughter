Shader "Custom/VehicularSlaughter/Drone Station Ring"
{
    Properties
    {
        _Progress("Progress", Range(0,1))=0
        _Active("Capturing", Range(0,1))=0
        _Finished("Finished", Range(0,1))=0
        _Fade("Fade", Range(0,1))=1
        [HDR] _IdleColor("Idle", Color)=(.9,.45,.12,1)
        [HDR] _ChargeColor("Charge", Color)=(.25,2.6,2.1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend SrcAlpha One Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float _Progress,_Active,_Finished,_Fade;
            half4 _IdleColor,_ChargeColor;
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            v2f vert(appdata v) { v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; UNITY_TRANSFER_FOG(o,o.pos); return o; }
            half4 frag(v2f i):SV_Target
            {
                float angle=i.uv.x;
                float mainBand=step(.3,i.uv.y)*step(i.uv.y,.7);
                float segmented=step(.10,frac(angle*40))*step(frac(angle*40),.94);
                float filled=step(angle,_Progress)*step(.0001,_Progress);
                float head=exp(-abs(angle-_Progress)*125)*_Active*step(.0001,_Progress);
                float pulse=.75+.25*sin(_Time.y*5.5+angle*12);
                half3 idle=lerp(_IdleColor.rgb,_ChargeColor.rgb*.24,_Active);
                half3 col=lerp(idle,_ChargeColor.rgb,filled);
                col=lerp(col,_ChargeColor.rgb*1.25,_Finished);
                col+=head*_ChargeColor.rgb*1.3;
                half alpha=lerp(.24,lerp(.36,.86,filled)*segmented,mainBand)*_Fade*lerp(1,pulse,_Active*.6);
                half4 c=half4(col,alpha);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,c,half4(0,0,0,0)); return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
