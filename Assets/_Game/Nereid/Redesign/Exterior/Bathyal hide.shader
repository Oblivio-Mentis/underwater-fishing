Shader "RAID/NEREID/Bathyal hide"
{
    Properties
    {
        _BaseColor("Tissue tone",Color)=(.18,.12,.2,1)
        _VeinColor("Flank band pigment",Color)=(.095,.112,.102,1)
        _VentralColor("Exposed warm skin",Color)=(.52,.31,.18,1)
        _Smoothness("Wet surface",Range(0,1))=.4
        _CavityDepth("Cavity darkening",Range(0,1))=0
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        half4 _VeinColor;
        half4 _VentralColor;
        half _Smoothness;
        half _CavityDepth;
        CBUFFER_END
        struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;half4 motif:COLOR;};
        ENDHLSL
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #define _SPECULAR_SETUP 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 positionOS:TEXCOORD1;half3 normalWS:TEXCOORD2;half fog:TEXCOORD3;half3 motif:TEXCOORD4;};
            Varyings vert(Attributes input)
            {
                Varyings output;VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS=p.positionCS;output.positionWS=p.positionWS;output.positionOS=input.positionOS.xyz;
                output.motif=input.motif.rgb;output.normalWS=TransformObjectToWorldNormal(input.normalOS);output.fog=ComputeFogFactor(p.positionCS.z);return output;
            }
            half4 frag(Varyings input):SV_Target
            {
                half3 normal=SafeNormalize(lerp(normalize(input.normalWS),FacetNormalWS(input.positionWS,input.normalWS),.62));
                half3 maps=saturate(input.motif);
                half cavity=maps.b*_CavityDepth;
                half3 viewDir=SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                InputData lighting=(InputData)0;
                lighting.positionWS=input.positionWS;lighting.positionCS=input.positionCS;lighting.normalWS=normal;
                lighting.viewDirectionWS=viewDir;lighting.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord=input.fog;lighting.vertexLighting=VertexLighting(input.positionWS,normal);lighting.bakedGI=SampleSH(normal);
                lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);lighting.shadowMask=half4(1,1,1,1);
                // Coarse chromatophore bands and a warmer ventral zone are painted on the imported vertices.
                half3 hide=lerp(_BaseColor.rgb,_VentralColor.rgb,maps.g*.79);
                hide=lerp(hide,_VeinColor.rgb,maps.r*.94);
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=hide*(1-cavity*.38);
                surface.metallic=0;surface.specular=half3(.009,.008,.006);
                surface.smoothness=saturate(_Smoothness-.08*maps.r+.06*maps.g);
                surface.normalTS=half3(0,0,1);surface.occlusion=1-cavity*.48;surface.alpha=1;
                half4 color=UniversalFragmentPBR(lighting,surface);
                Light key=GetMainLight(lighting.shadowCoord);
                half grazing=pow(1-saturate(dot(normal,viewDir)),3);
                half wrap=saturate((dot(normal,key.direction)+.65)/1.65);
                color.rgb+=_VentralColor.rgb*.023*key.color*key.shadowAttenuation*grazing*wrap*(1-cavity);
                // Chromatic compression prevents a cool work lamp from bleaching the entire flank.
                half bright=max(max(color.r,color.g),color.b);
                color.rgb=color.rgb/(1+.64*bright);
                color.rgb*=lerp(half3(1,1,1),half3(1.03,.90,.76),saturate(bright)*.50);
                color.rgb+=hide*.034*(1-cavity);
                color.rgb=MixFog(color.rgb,input.fog);return color;
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags {"LightMode"="ShadowCaster"}
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex shadowVert
            #pragma fragment depthFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;float3 _LightPosition;
            float4 shadowVert(Attributes input):SV_POSITION
            {
                float3 world=TransformObjectToWorld(input.positionOS.xyz),normal=TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 direction=normalize(_LightPosition-world);
                #else
                float3 direction=_LightDirection;
                #endif
                float4 clip=TransformWorldToHClip(ApplyShadowBias(world,normal,direction));
                #if UNITY_REVERSED_Z
                clip.z=min(clip.z,UNITY_NEAR_CLIP_VALUE*clip.w);
                #else
                clip.z=max(clip.z,UNITY_NEAR_CLIP_VALUE*clip.w);
                #endif
                return clip;
            }
            half4 depthFrag():SV_Target {return 0;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode"="DepthOnly"}
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex depthVert
            #pragma fragment depthFrag
            float4 depthVert(Attributes input):SV_POSITION {return TransformObjectToHClip(input.positionOS.xyz);}
            half4 depthFrag():SV_Target {return 0;}
            ENDHLSL
        }
    }
}
