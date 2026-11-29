Shader "RAID/Nereid Wet Fauna"
{
    Properties
    {
        _BaseColor("Skin",Color)=(.35,.45,.48,1)
        _RimColor("Wet scales",Color)=(.32,.56,.60,1)
        _Smoothness("Wetness",Range(0,1))=.52
        _PatternStrength("Scale coat",Range(0,1))=0
        _CargoLighting("Controlled inspection light",Range(0,1))=0
        [HDR] _EmissionColor("Photophores",Color)=(0,0,0,0)
        _Flash("Fight flash",Range(0,1))=0
        [PerRendererData] _Spine("Swimmer spine",Vector)=(0,0,0,0)
        [PerRendererData] _FishFlash("Swimmer fight flash",Float)=0
        [PerRendererData] _StripeTint("Swimmer stripe tint",Color)=(0,0,0,0)
        [HideInInspector] _LateralStripe("Lateral stripe",Float)=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor,_RimColor,_EmissionColor;
        half _Smoothness,_PatternStrength,_CargoLighting,_Flash,_LateralStripe;
        CBUFFER_END
        UNITY_INSTANCING_BUFFER_START(FishPose)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Spine)
        UNITY_DEFINE_INSTANCED_PROP(float, _FishFlash)
        UNITY_DEFINE_INSTANCED_PROP(float4, _StripeTint)
        UNITY_INSTANCING_BUFFER_END(FishPose)

        struct A
        {
            float4 pos:POSITION;
            float3 normal:NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Match CatchFishModel.Displace, including the two different fin motions.
        float3 PoseFish(float3 position, float4 spine)
        {
            if(spine.y<=0) return position;
            float t=saturate((.52-position.z)/(.52+.47));
            float envelope=.08+t*t*(.3+.7*t);
            float wave=sin(spine.x-t*3.1)*spine.y*envelope;
            float bend=spine.z*t*t;
            if(spine.w>.5)
            {
                position.y+=sin(spine.x-abs(position.x)*2.4-t*1.2)*spine.y*.9*saturate(abs(position.x)*1.4);
                position.x+=wave*.25+bend*.6;
            }
            else
            {
                position.x+=wave+bend;
                float fin=saturate((abs(position.x)-.22)/.18);
                position.y+=sin(spine.x*1.15+sign(position.x)*.6)*(.03+spine.y*.35)*fin;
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "NereidDiveLamp.hlsl"
            #include "NereidWaterColumn.hlsl"
            float3 _NereidReefClarity;
            struct V
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half fog:TEXCOORD2;
                float3 model:TEXCOORD3;
                half3 modelNormal:TEXCOORD4;
                half deformed:TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            V vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 spine=UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine);
                V o;
                UNITY_TRANSFER_INSTANCE_ID(i,o);
                o.model=PoseFish(i.pos.xyz,spine);
                o.deformed=spine.y>0?1:0;
                o.world=TransformObjectToWorld(o.model);o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.normal);o.fog=ComputeFogFactor(o.pos.z);
                o.modelNormal=i.normal;return o;
            }
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n=FacetNormalWS(i.world,i.normal);
                half3 nOS=i.deformed>.5?FacetNormalWS(i.model,i.modelNormal):normalize(i.modelNormal);
                half3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
                Light key=GetMainLight();
                half face=saturate(abs(dot(v,n))), edge=(1.-face)*(1.-face);
                // Broad flank markings follow the same species through every stage of the catch.
                half flank=smoothstep(-.18,.18,cos(i.model.z*6.5+abs(i.model.x)*1.8));
                half4 stripe=UNITY_ACCESS_INSTANCED_PROP(FishPose,_StripeTint);
                half3 skin=lerp(_BaseColor.rgb,stripe.rgb,stripe.a*_LateralStripe);
                half3 base=skin*(1.+_PatternStrength*(.18*flank-.06));
                // Countershading from the object normal: a cool dorsal surface, a warmer, paler underside.
                half belly=smoothstep(-.15,.75,-nOS.y);
                base*=lerp(half3(.88,.96,1.07),half3(1.14,1.05,.94)*(1.+.16*belly),belly);
                // Wrapped diffuse keeps the far side of the body readable in the dim water column.
                half3 sky=max(half3(.065,.095,.13),SampleSH(n));
                half wrapped=saturate((dot(n,key.direction)+.55)/1.55);
                half3 body=base*(sky+key.color*wrapped*wrapped*.74)+_EmissionColor.rgb;
                half3 beam=NereidBeam(i.world)*_NereidTurbidity*half3(.83,.95,1.);
                // Soft wet specular: a broad sheen plus a tighter glint over the scale coat.
                half nh=saturate(dot(n,normalize(key.direction+v)));
                half keySheen=pow(nh,9)*.045+pow(nh,34)*(.045+.035*flank*_PatternStrength);
                body+=_RimColor.rgb*key.color*keySheen*_Smoothness*1.6;
                // Thin membranes and fin edges pick up a light rim where the surface turns away.
                half finRim=pow(1.-face,3.)*saturate(.6+.4*dot(n,half3(0,1,0)));
                body+=(_RimColor.rgb*.55+sky*.8)*finRim*.34;
                body+=beam*(base*(.30+.70*face)+_RimColor.rgb*(edge*.58+finRim*.3+pow(face,24.)*_Smoothness*.16));
                // Fight flash: the flank catches light as the body twists, read from any distance.
                half flash=max(_Flash,UNITY_ACCESS_INSTANCED_PROP(FishPose,_FishFlash));
                body=lerp(body,body*1.45+half3(.40,.54,.58)*(.35+.65*face),flash);
                body=lerp(body,clamp(body,base*.63,base*1.40+.028+_EmissionColor.rgb*.16),_CargoLighting);
                // Fall into the water column the same way the reef does, so a far catch sits in the same haze.
                float3 delta=i.world-GetCameraPositionWS();
                float transmission=exp2(-dot(delta,delta)*_NereidReefClarity.x);
                half3 submerged=lerp(WaterColumnColor(-v),body,transmission);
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
                float3 world=TransformObjectToWorld(PoseFish(i.pos.xyz,UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine)));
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
                return TransformObjectToHClip(PoseFish(i.pos.xyz,UNITY_ACCESS_INSTANCED_PROP(FishPose,_Spine)));
            }

            half DepthFragment(float4 position:SV_POSITION):SV_TARGET { return position.z; }
            ENDHLSL
        }
    }
}
