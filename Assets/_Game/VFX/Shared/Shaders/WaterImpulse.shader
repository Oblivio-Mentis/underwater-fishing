Shader "RAID/VFX/Water Impulse"
{
    Properties
    {
        _Shape("Optical shape", Float)=0
        _SoftDistance("Intersection fade distance", Range(.01,1))=.14
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Back ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Shape, _SoftDistance;
            CBUFFER_END
            struct In {float4 pos:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0;};
            struct Out {float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 color:COLOR; float2 uv:TEXCOORD2; half fog:TEXCOORD3; float depth:TEXCOORD4;};
            Out vert(In v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.pos.xyz);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.color=v.color; o.uv=v.uv*2-1;
                o.fog=ComputeFogFactor(o.pos.z);
                o.depth=-TransformWorldToView(o.world).z;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float2 p=i.uv;
                half alpha;
                half light=.85;
                if(_Shape<.5)
                {
                    half3 n=normalize(i.normal), v=SafeNormalize(GetWorldSpaceViewDir(i.world));
                    half rim=pow(1-saturate(dot(n,v)),1.6);
                    half facing=saturate(dot(n,half3(-.32,.85,-.21)));
                    alpha=.028+rim*(.20+.59*facing)+.19*pow(facing,7);
                    light=.65+.34*facing+.29*saturate(NereidBeam(i.world));
                }
                else
                {
                    float r=length(p);
                    float uneven=.06*sin(p.x*9.5+p.y*3.5)*sin(p.y*7.4-p.x*2.1);
                    if(_Shape<1.5) // disappearing curved slivers of displaced water
                        alpha=(1-smoothstep(.055,.27,abs(r-.66+uneven)))*smoothstep(-.52,.87,p.y+.35*p.x);
                    else if(_Shape<2.5) // grains and sediment with a ragged soft edge
                        alpha=(1-smoothstep(.08,1,r+uneven))*(.65+.27*sin(p.x*9)*sin(p.y*11));
                    else if(_Shape<3.5) // broken arcs at a receiving surface
                        alpha=(1-smoothstep(.04,.17,abs(r-.67)))*smoothstep(-.65,.3,cos(atan2(p.y,p.x)*3+.6));
                    else if(_Shape<4.5) // short, solid metallic splinters
                        alpha=(1-smoothstep(.56,.85,abs(p.y)))*(1-smoothstep(.07,.23,abs(p.x)+.13*abs(p.y)));
                    else if(_Shape<5.5) // soft folded, irregular organic veil
                        alpha=(1-smoothstep(.12,.94,r+uneven*2))*(.72+.23*sin(p.y*5+p.x*4));
                    else if(_Shape<6.5)
                        alpha=(1-smoothstep(.12,.32,abs(r-.51+uneven)))*smoothstep(-.35,.69,p.y);
                    else
                        alpha=(1-smoothstep(.025,.15,abs(r-.62)))*smoothstep(-.3,.86,p.x+p.y);
                    light+=.18*saturate(NereidBeam(i.world));
                }
                float raw=SampleSceneDepth(GetNormalizedScreenSpaceUV(i.pos));
                if(raw>.00001 && raw<.99999)alpha*=saturate((LinearEyeDepth(raw,_ZBufferParams)-i.depth)/max(.01,_SoftDistance));
                half fog=lerp(1,ComputeFogIntensity(i.fog),saturate(_NereidTurbidity));
                return half4(MixFog(i.color.rgb*light,i.fog),i.color.a*alpha*fog);
            }
            ENDHLSL
        }
    }
}
