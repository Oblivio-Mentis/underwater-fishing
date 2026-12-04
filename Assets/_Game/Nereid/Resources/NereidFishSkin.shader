Shader "RAID/Nereid Wet Fauna"
{
    Properties
    {
        _Dorsal("Back", Color)=(.13,.30,.38,1)
        _Stripe("Lateral band", Color)=(.32,.56,.59,1)
        _Belly("Belly", Color)=(.58,.69,.68,1)
        _Fin("Fin membrane", Color)=(.18,.33,.4,1)
        _Lens("Eye and photophores", Color)=(.60,.95,.90,1)
        _RimColor("Cool scale reflection",Color)=(.60,.78,.88,1)
        _FinLight("Fin margin in transmitted light",Color)=(.94,.56,.38,1)
        _Smoothness("Wet coat strength",Range(0,1))=.67
        _PatternStrength("Scale plate variation",Range(0,1))=.52
        _WaterReflection("Directional shelf reflection",Range(0,2))=1
        _FlankBounce("Water bounce on flank and belly",Range(0,1))=.46
        _FinSpan("Pectoral tip distance",Float)=.40
        _CrownHeight("Dorsal tip height",Float)=.30
        [HideInInspector] _SkinRole("Pigment region",Float)=0
        [HideInInspector] _BaseColor("Applied pigment",Color)=(.24,.4,.43,1)
        [HideInInspector] _CargoLighting("Controlled inspection light",Range(0,1))=0
        [HideInInspector] [HDR] _EmissionColor("Photophores",Color)=(0,0,0,0)
        [HideInInspector] _Flash("Fight flash",Range(0,1))=0
        [PerRendererData] _Spine("Swimmer spine",Vector)=(0,0,0,0)
        [PerRendererData] _FishFlash("Swimmer fight flash",Float)=0
        [PerRendererData] _StripeTint("Swimmer stripe tint",Color)=(0,0,0,0)
        [PerRendererData] _FreeStroke("Free swimming fins and curl",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor,_RimColor,_FinLight,_EmissionColor;
        half4 _Dorsal,_Stripe,_Belly,_Fin,_Lens;
        half _Smoothness,_PatternStrength,_CargoLighting,_Flash,_SkinRole,_FinSpan,_CrownHeight,_FlankBounce,_WaterReflection;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(FishPose)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Spine)
        UNITY_DEFINE_INSTANCED_PROP(float4, _FreeStroke)
        UNITY_DEFINE_INSTANCED_PROP(float, _FishFlash)
        UNITY_DEFINE_INSTANCED_PROP(float4, _StripeTint)
        UNITY_INSTANCING_BUFFER_END(FishPose)

        struct A
        {
            float4 pos:POSITION;
            float3 normal:NORMAL;
            float3 rest:TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Match CatchFishModel.Displace, including the two different fin motions.
        float3 PoseFish(float3 position, float4 spine, float4 stroke)
        {
            if(stroke.w<.5) return position;
            float t=saturate((.52-position.z)/(.52+.47));
            float envelope=.08+t*t*(.3+.7*t);
            float wave=sin(spine.x-t*3.1)*spine.y*envelope;
            float bend=spine.z*t*t+stroke.x*t*t*(2.2-1.2*t);
            position.z+=abs(bend)*.31*t;
            if(spine.w>.5)
            {
                float span=saturate(abs(position.x)/.90);
                position.y+=(sin(spine.x-span*2.9-t*.9)*spine.y*2.4
                    +sin(spine.x*.5+sign(position.x))*.015*stroke.y)*span*span;
                position.z+=spine.y*.39*span*cos(spine.x-span*2.7);
                position.x+=wave*.25+bend*.6;
            }
            else
            {
                position.x+=wave+bend;
                float fin=saturate((abs(position.x)-.22)/.18);
                float paddle=sin(spine.x*.82+sign(position.x)*.72);
                position.y+=(.061*stroke.y*paddle+.045*(stroke.z-.5))*fin;
                position.z+=.043*stroke.y*cos(spine.x*.82)*fin;
            }
            return position;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "NereidFaunaFinish.hlsl"
            #include "Assets/_Game/Nereid/Redesign/Revision02/Interior/NereidSpecimenInspection.hlsl"
            float3 _NereidReefClarity;
            struct V
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half fog:TEXCOORD2;
                float3 rest:TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            V vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                V o;
                UNITY_TRANSFER_INSTANCE_ID(i,o);
                float3 posed=PoseFish(i.pos.xyz,UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine),
                    UNITY_ACCESS_INSTANCED_PROP(FishPose,_FreeStroke));
                o.world=TransformObjectToWorld(posed);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normal);
                o.fog=ComputeFogFactor(o.pos.z);
                o.rest=i.rest;
                return o;
            }
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 facet=FacetNormalWS(i.world,i.normal);
                half softBody=1.0h-step(2.5h,_SkinRole);
                half3 n=SafeNormalize(lerp(facet,SafeNormalize(i.normal),.72h*softBody));
                half3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
                Light key=GetMainLight(TransformWorldToShadowCoord(i.world));
                half4 tint=UNITY_ACCESS_INSTANCED_PROP(FishPose,_StripeTint);
                half3 pigment=lerp(_BaseColor.rgb,tint.rgb,tint.a*(1-step(.5,abs(_SkinRole-1))));
                half lens=step(3.5,_SkinRole);
                half membrane=1-abs(clamp(_SkinRole,2,4)-3);
                // Mark only the ends of the pectorals, the dorsal sail and the two caudal lobes.
                // The map stays fixed in the undeformed mesh, including the ray's articulated wing.
                half distal=smoothstep(.61,.98,abs(i.rest.x)/max(.02,_FinSpan));
                half crown=smoothstep(.72,1.,i.rest.y/max(.02,_CrownHeight));
                half fork=smoothstep(.13,.23,abs(i.rest.y))*smoothstep(.15,.30,-i.rest.z);
                half tip=membrane*max(max(crown,distal),fork);
                // The bristle's separate upper spines share their pigment with its shoulder stripe.
                tip=max(tip,(1-saturate(abs(_SkinRole-1)))*crown);
                // Broad overlapping plates break the specular flash across the upper shoulder.
                float fold=i.rest.z*6.4-i.rest.y*3.3+abs(i.rest.x)*1.7;
                half plate=smoothstep(.12,.81,abs(frac(fold)-.5)*2);
                plate=lerp(plate,.5,saturate(fwidth(fold)*2.));
                half shoulder=smoothstep(-.11,.07,i.rest.y);
                half polish=_Smoothness*(.32+.68*shoulder)*lerp(1.,.44+.84*plate,_PatternStrength);
                polish=lerp(polish,_Smoothness*.52,membrane);
                polish=lerp(polish,.22,lens);
                half depth=NereidDeepWater(_NereidReefClarity.x)*_NereidTurbidity;
                half3 flux=key.color*(key.shadowAttenuation*key.distanceAttenuation)*(1-.94*depth);
                half incidence=dot(n,key.direction);
                half wrap=saturate((incidence+.28)/1.28);
                half3 sky=max(half3(.055,.077,.093),SampleSH(n))*(1-.63*depth);
                // Reflected light from the water column reveals the lateral line in the reef's
                // shadow. Only the low flank and belly catch this bounce. Its soft upper margin
                // also reads from above when the narrow physical stripe rolls out of view.
                half stripe=1-saturate(abs(_SkinRole-1));
                half belly=1-saturate(abs(_SkinRole-2));
                half side=abs(i.rest.x)/max(.004,abs(i.rest.x)+abs(i.rest.y));
                half upperBand=smoothstep(.46,.78,side)*(1-saturate(_SkinRole));
                half orient=.76+.24*saturate(n.y*.65+abs(n.x)*.23+.45);
                half3 reflected=half3(.78,.95,1.06)*_FlankBounce*(1-.46*depth)*orient;
                half3 bandPigment=lerp(pigment,_Stripe.rgb,.35);
                half3 bounce=reflected*(stripe*(bandPigment+_RimColor.rgb*.047)+
                    belly*(pigment*.81+_RimColor.rgb*.025)+upperBand*(_Stripe.rgb*.29+_RimColor.rgb*.035));
                half3 body=pigment*(sky+flux*(wrap*.74))+bounce+_EmissionColor.rgb;
                body += FaunaWaterReflection(n,v,pigment,_RimColor.rgb,_FinLight.rgb,tip,polish,depth)
                    * _WaterReflection * (1 - _CargoLighting);
                body+=FaunaLitCoat(n,v,key.direction,flux,_RimColor.rgb,_FinLight.rgb,polish,tip);
                body+=FaunaLampLight(i.world,n,v,pigment,_RimColor.rgb,_FinLight.rgb,polish,tip)*_NereidTurbidity;
                half flankFlash=(.2+.8*shoulder)*(.4+.6*plate);
                body+=max(_Flash,UNITY_ACCESS_INSTANCED_PROP(FishPose,_FishFlash))*flankFlash*(pigment*.45+half3(.055,.090,.10));
                // In the crate and machines use reflected fill to read the species, retaining the coat.
                body=lerp(body,clamp(body,pigment*.46,pigment*1.42+.066+_EmissionColor.rgb*.50),_CargoLighting);
                if (_CargoLighting > .5)
                {
                    body+=NereidTankLight(i.world,n,v,pigment,polish,_NereidTankPortPosition,_NereidTankPortDirection,_NereidTankPortRadiance);
                    body+=NereidTankLight(i.world,n,v,pigment,polish,_NereidTankStarboardPosition,_NereidTankStarboardDirection,_NereidTankStarboardRadiance);
                }
                float3 delta=i.world-GetCameraPositionWS();
                half3 submerged=NereidWaterFade(body,-v,dot(delta,delta),_NereidReefClarity.x);
                return half4(lerp(MixFog(body,i.fog),submerged,_NereidTurbidity),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            float4 ShadowVertex(A i):SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 world=TransformObjectToWorld(PoseFish(i.pos.xyz,UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine),
                    UNITY_ACCESS_INSTANCED_PROP(FishPose,_FreeStroke)));
                float3 normal=TransformObjectToWorldNormal(i.normal);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 light=normalize(_LightPosition-world);
                #else
                    float3 light=_LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world,normal,light)));
            }

            half4 ShadowFragment():SV_TARGET { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing

            float4 DepthVertex(A i):SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                return TransformObjectToHClip(PoseFish(i.pos.xyz,UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine),
                    UNITY_ACCESS_INSTANCED_PROP(FishPose,_FreeStroke)));
            }

            half DepthFragment(float4 position:SV_POSITION):SV_TARGET { return position.z; }
            ENDHLSL
        }
    }
}
