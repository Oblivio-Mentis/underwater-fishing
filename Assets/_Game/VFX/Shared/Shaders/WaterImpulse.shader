Shader "RAID/VFX/Water Impulse"
{
    Properties
    {
        _Shape("Optical shape", Float)=0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Visible sides", Float)=2
        _PackedAir("Release grouped bubbles", Range(0,1))=0
        _RimStrength("Membrane rim", Range(.3,1.5))=1
        _GlintStrength("Wet highlight", Range(0,1.5))=1
        _SoftDistance("Intersection fade distance", Range(.01,1))=.14
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull [_Cull] ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Shape, _SoftDistance, _RimStrength, _GlintStrength, _PackedAir;
            CBUFFER_END
            struct In {float4 pos:POSITION; float3 normal:NORMAL; float4 color:COLOR; float4 data:TEXCOORD0; float3 center:TEXCOORD1;};
            struct Out {float4 pos:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; half4 color:COLOR; float2 uv:TEXCOORD2; half fog:TEXCOORD3; float depth:TEXCOORD4; half2 lifeSeed:TEXCOORD5;};
            Out vert(In v)
            {
                Out o;
                o.world=TransformObjectToWorld(v.pos.xyz);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.lifeSeed=saturate(v.data.zw);
                if(_Shape<1.5)
                {
                    float radius=min(distance(o.world,v.center),.55);
                    if (_PackedAir>.5)
                    {
                        float bead=v.data.x, a=6.283*(bead+o.lifeSeed.y);
                        float open=smoothstep(.18,.96,o.lifeSeed.x);
                        o.world+=(o.world-v.center)*open*.45;
                        o.world+=float3(cos(a),.42+bead,sin(a))*open*(.012+.029*bead);
                    }
                    float phase=o.lifeSeed.x*7.8+o.lifeSeed.y*6.283;
                    float oscillation=sin(phase+dot(o.normal,float3(2.2,-1.7,1.4)));
                    o.world+=o.normal*radius*oscillation*(_Shape<.5?.031:.052);
                }
                o.pos=TransformWorldToHClip(o.world);
                o.color=v.color; o.uv=v.data.xy*2-1;
                o.fog=ComputeFogFactor(o.pos.z);
                o.depth=-TransformWorldToView(o.world).z;
                return o;
            }
            half4 frag(Out i):SV_Target
            {
                float2 p=i.uv;
                half alpha;
                half light=.85;
                half3 pigment=i.color.rgb;
                if(_Shape<.5)
                {
                    half3 n=normalize(i.normal);
                    half3 v=unity_OrthoParams.w>.5 ? UNITY_MATRIX_V[2].xyz : SafeNormalize(GetWorldSpaceViewDir(i.world));
                    half3 eyeNormal=TransformWorldToViewDir(n);
                    half facing=saturate(dot(n,v));
                    half rim=1-smoothstep(.07,.72,facing);
                    half top=saturate(.49+.56*eyeNormal.y-.30*eyeNormal.x);
                    half highlight=smoothstep(.83,.975,dot(eyeNormal,normalize(half3(-.50,.63,.59))));
                    half backlight=smoothstep(.83,.98,dot(eyeNormal,normalize(half3(.68,-.48,.25))));
                    half facet=.9+.10*sin(dot(n,half3(3.2,5.4,-2.1))+i.lifeSeed.y*5);
                    // Dark, thin counter-edge stays visible on a pale seabed. Most of the film transmits the scene.
                    half3 edge=lerp(half3(.025,.13,.18),lerp(pigment,half3(.84,.96,1),.68),smoothstep(.10,.62,top));
                    pigment=lerp(edge,half3(.91,.98,1),saturate(highlight*.93+backlight*.53));
                    alpha=.016+rim*(.84+.16*top)*_RimStrength+_GlintStrength*(highlight*.75+backlight*.39);
                    light=facet*(.90+.12*top+.12*saturate(NereidBeam(i.world)));
                }
                else if(_Shape<1.5)
                {
                    // UV.x runs from root to tip along a tapered, folded mesh. UV.y crosses its narrow edge.
                    half u=i.uv.x*.5+.5, edge=abs(i.uv.y);
                    half life=i.lifeSeed.x, seed=i.lifeSeed.y;
                    half endFade=smoothstep(0,.12,u)*smoothstep(0,.13,1-u);
                    half crest=smoothstep(.09,.74,1-abs(i.uv.y-.25));
                    half etched=smoothstep(.25,.73,sin(u*7.8-life*3.2+seed*4)*.5+.5);
                    half gap=smoothstep(-.14,.13,sin(u*19+seed*8)-lerp(-1.3,-.51,life));
                    half3 n=normalize(i.normal);
                    half face=.69+.31*abs(dot(n,SafeNormalize(GetWorldSpaceViewDir(i.world))));
                    alpha=(.32+.42*crest+.12*etched)*endFade*(1-smoothstep(.72,1,edge))*lerp(1,gap,life*.88)*face;
                    pigment=lerp(pigment*.60,lerp(pigment,half3(.83,.96,.96),.67),crest*(.50+.50*etched));
                    light=.97+.15*saturate(NereidBeam(i.world));
                }
                else
                {
                    float r=length(p);
                    float uneven=.06*sin(p.x*9.5+p.y*3.5)*sin(p.y*7.4-p.x*2.1);
                    if(_Shape<2.5) // grains and sediment with a ragged soft edge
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
                if(raw>.00001 && raw<.99999)
                {
                    float sceneDepth=unity_OrthoParams.w>.5 ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw,_ZBufferParams);
                    alpha*=saturate((sceneDepth-i.depth)/max(.008,_SoftDistance));
                }
                half fog=lerp(1,ComputeFogIntensity(i.fog),saturate(_NereidTurbidity));
                // Fog already colours the surface. Keep the wet edge readable within the family's distance gate.
                half visibility=_Shape<1.5?lerp(.72,1,fog):fog;
                return half4(MixFog(pigment*light,i.fog),saturate(i.color.a*alpha*visibility));
            }
            ENDHLSL
        }
    }
}
