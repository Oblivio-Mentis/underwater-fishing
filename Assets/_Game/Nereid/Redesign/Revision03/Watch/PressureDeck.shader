Shader "RAID/NEREID/Pressure-deck finish"
{
    Properties
    {
        _BaseColor("Pigment",Color)=(.25,.29,.32,1)
        _Metallic("Metallic",Range(0,1))=.22
        _Smoothness("Finish",Range(0,1))=.32
        _DeckResponse("Walking surface",Range(0,1))=1
        _SeamDepth("Seam shading",Range(0,1))=.34
        _Wear("Traffic polish",Range(0,1))=.6
        _ContactPlan("Dry-compartment contacts and traffic",2D)="white" {}
        _Indirect("Indirect response",Range(0,1))=.28
        [HideInInspector] _Cull("Culling",Float)=2
        [NoScaleOffset][HideInInspector] _BaseMap("Surface",2D)="white" {}
        [HideInInspector] _Cutoff("Cutoff",Float)=.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags {"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_ContactPlan); SAMPLER(sampler_ContactPlan);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Metallic,_Smoothness,_DeckResponse,_SeamDepth,_Wear,_Indirect;
            CBUFFER_END
            float4x4 _NereidDeckWorldToLocal;
            float4 _NereidDryIndirect;
            struct App { float4 pos:POSITION; float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out {float4 pos:SV_POSITION;float3 world:TEXCOORD0;half3 normal:TEXCOORD1;half fog:TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };
            Out Vert(App v)
            {
                Out o=(Out)0; UNITY_SETUP_INSTANCE_ID(v);UNITY_TRANSFER_INSTANCE_ID(v,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p=GetVertexPositionInputs(v.pos.xyz);
                o.pos=p.positionCS;o.world=p.positionWS;o.normal=TransformObjectToWorldNormal(v.normal);o.fog=ComputeFogFactor(p.positionCS.z);return o;
            }
            float cellNoise(float2 cell)
            {
                float3 p=frac(float3(cell.xyx)*float3(.1031,.1030,.0973));
                p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);
            }
            half4 Frag(Out i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 at=mul(_NereidDeckWorldToLocal,float4(i.world,1)).xyz;
                half3 n=NormalizeNormalPerPixel(i.normal);
                half3 localN=normalize(mul((float3x3)_NereidDeckWorldToLocal,n));
                half3 plan=SAMPLE_TEXTURE2D(_ContactPlan,sampler_ContactPlan,(at.xz+float2(9,34))/float2(19,51)).rgb;
                half contact=lerp(plan.r,plan.g,smoothstep(2.4,4.4,at.y));
                half floorWeight=_DeckResponse*smoothstep(.60,.88,localN.y);
                float2 panel=at.xz/float2(.83,1.42);
                panel.x+=.5*fmod(abs(floor(panel.y)),2);
                float2 edge=(.5-abs(frac(panel)-.5))*float2(.83,1.42);
                float edgeDist=min(edge.x,edge.y);
                float aa=max(fwidth(edgeDist),.0008);
                half seam=1-smoothstep(.003-aa,.009+aa,edgeDist);
                half rim=(1-smoothstep(.013-aa,.025+aa,edgeDist))*(1-seam);
                float seed=cellNoise(floor(panel));
                // A few short wheel/boot grazes only on actual traffic runs; stable in ship metres.
                float2 grain=at.xz*float2(3.13,2.50)+float2(seed*.17,0);
                float2 g=frac(grain)-.5;
                float score=abs(g.y-g.x*.15);
                float soft=max(fwidth(score),.002);
                half scratch=(1-smoothstep(.015-soft,.035+soft,score))*(1-smoothstep(.10,.33,abs(g.x)))*step(.74,cellNoise(floor(grain)));
                half polish=plan.b*_Wear;
                half pattern=lerp(1,lerp(.94,1.05,seed)*(1-_SeamDepth*seam)+.12*rim+.22*scratch*polish,floorWeight);
                half anchor=lerp(1,contact,floorWeight*.69);
                SurfaceData s=(SurfaceData)0;
                s.albedo=_BaseColor.rgb*pattern;s.metallic=saturate(_Metallic+.07*polish*floorWeight);
                s.smoothness=saturate(_Smoothness+floorWeight*(.12*polish+.07*rim-.11*seam+.08*scratch));
                s.normalTS=half3(0,0,1);s.occlusion=lerp(1,anchor,.60);s.alpha=1;
                InputData input=(InputData)0;input.positionWS=i.world;input.normalWS=n;input.viewDirectionWS=GetWorldSpaceNormalizeViewDir(i.world);
                input.shadowCoord=TransformWorldToShadowCoord(i.world);input.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                input.shadowMask=half4(1,1,1,1);input.vertexLighting=VertexLighting(i.world,n);
                // Diffuse first bounce from the actual warm ceiling/cool bulkhead pair; no emissive floor.
                half slope=saturate(dot(localN,normalize(half3(-.38,.80,.29)))*.5+.5);
                // Multiple broad reflections light silhouettes at boot height. The control only affects fitted ship surfaces.
                half3 fill=half3(1.08,1.23,1.38)+lerp(half3(.20,.29,.42),half3(.56,.40,.21),slope);
                input.bakedGI=SampleSH(n)+fill*_Indirect*_NereidDryIndirect.x;
                half4 col=UniversalFragmentPBR(input,s);
                return half4(MixFog(col.rgb,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    Fallback Off
}
