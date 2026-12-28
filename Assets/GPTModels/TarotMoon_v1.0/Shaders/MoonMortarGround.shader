Shader "Custom/VehicularSlaughter/MoonMortarGround"
{
    Properties { _Tint("Tint", Color) = (1,.29,.16,.85) _Progress("Warning progress", Range(0,1)) = 0 _Fill("Fill", Range(0,1)) = .12 _Scorch("Scorch mode", Float) = 0
        _Core("Impact core", Range(.3,1)) = 1
        _Wave("Shockwave progress", Float) = -1
        _HighContrast("Outlined warning", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest LEqual Offset -1,-1 Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            float4 _Tint; float _Progress,_Fill,_Scorch,_Core,_Wave,_HighContrast;
            float waveFront() { return lerp(.12, 1, 1-(1-_Wave)*(1-_Wave)); }
            v2f vert(appdata v)
            {
                v2f o;
                o.uv = v.uv*2-1;
                if (_Wave >= 0)
                {
                    // In wave mode _Core carries the jump clearance in metres.
                    float crest = 1-smoothstep(.01,.085,abs(length(o.uv)-waveFront()));
                    v.vertex.y += crest * _Core;
                }
                o.pos = UnityObjectToClipPos(v.vertex);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv);
                float edge=1-smoothstep(.97,1.005,r);
                float4 c=_Tint;
                if (_Wave >= 0)
                {
                    // A bright leading lip, dark soil and a broken wake. Keep the
                    // lip on the collision radius even when the terrain slopes.
                    float d = waveFront() - r;
                    float aa = clamp(fwidth(r), .002, .025);
                    float lip = 1-smoothstep(.012,.018+aa,abs(d));
                    float grain = .5+.5*sin(i.uv.x*94+sin(i.uv.y*51))*sin(i.uv.y*73);
                    float band = 1-smoothstep(.018,.056+aa,abs(d-.012*grain));
                    float wake = (1-smoothstep(.05,.18,d))*smoothstep(.02,.05,d);
                    float ripple = 1-smoothstep(.005,.016+aa,abs(d-.085-.016*grain));
                    c.rgb = lerp(c.rgb,float3(.28,.047,.01),band*(.8-.42*grain));
                    c.rgb = lerp(c.rgb,lerp(_Tint.rgb,float3(1,.97,.74),.86),lip);
                    c.a *= saturate(band + wake*(.13+.44*grain) + ripple*.43)
                        * (1-smoothstep(.94,1,_Wave));
                }
                else if (_Scorch>.5)
                {
                    float a=atan2(i.uv.y,i.uv.x);
                    float irregular=.84+.08*sin(a*7)+.035*sin(a*19);
                    float noise=.75+.25*sin(i.uv.x*43+sin(i.uv.y*32))*sin(i.uv.y*51);
                    c.a *= (1-smoothstep(irregular*.45,irregular,r))*noise;
                }
                else
                {
                    // Full-size for rockets and mortars. Airstrikes use a tighter
                    // countdown around the fireball and a faint outer blast zone.
                    float fringe = _Core < 1 ? edge*(.035 + .16*smoothstep(.98,1,r)) : 0;
                    r /= max(.3, _Core);
                    edge = 1-smoothstep(.97,1.005,r);
                    float aa = clamp(fwidth(r), .005, .045);
                    float rim = smoothstep(.955-aa, .955+aa, r);
                    float axes = min(abs(i.uv.x), abs(i.uv.y)) / max(.3, _Core);
                    float ticks = (1-smoothstep(.013, .013+aa, axes))*smoothstep(.82,.85,r);
                    float radius = lerp(.89, .04, _Progress);
                    float timer = 1-smoothstep(.012, .012+aa, abs(r-radius));
                    float crosshair = (1-smoothstep(.012,.012+aa,axes))*(1-smoothstep(.10,.14,r));
                    float urgency = smoothstep(.60,1,_Progress);
                    if (_HighContrast > .5)
                    {
                        // Dark backing keeps the moving ring legible over sunlit grass.
                        float stroke = saturate(rim + ticks + timer + crosshair);
                        float backing = max(smoothstep(.92-aa,.92+aa,r),
                            1-smoothstep(.045,.045+aa,abs(r-radius)));
                        float3 ink = float3(.014,.025,.006);
                        c.rgb = lerp(c.rgb, ink, backing);
                        c.rgb = lerp(c.rgb, lerp(_Tint.rgb,float3(.82,.98,.46),
                            saturate(.32 + .55*timer + .24*urgency)), stroke);
                        c.a *= saturate(fringe + edge*max(_Fill*(.7+urgency),max(stroke,backing*.88)));
                    }
                    else
                    {
                        c.rgb = lerp(c.rgb, float3(1,.81,.55), saturate(timer*.67+urgency*.31));
                        c.a *= fringe + edge*saturate(_Fill*(.55+urgency)+rim+ticks+timer*.92+crosshair*.9);
                    }
                }
                UNITY_APPLY_FOG(i.fogCoord,c); return c;
            }
            ENDCG
        }
    }
}
