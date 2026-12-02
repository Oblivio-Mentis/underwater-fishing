Shader "RAID/NEREID/Bathyal iris"
{
    Properties
    {
        _BaseColor("Pale iris",Color)=(.77,.85,.86,1)
        _VeinColor("Dark limbus",Color)=(.129,.080,.050,1)
        _EmissionColor("Retinal glint",Color)=(.42,.17,.043,1)
        [HideInInspector] _NereidContactBed("Shelf displacement",2D)="black" {}
        [HideInInspector] _NereidContactWindow("Shelf texture transform",Vector)=(0,0,0,0)
        [HideInInspector] _NereidContactPlane("Shelf reference height and enable",Vector)=(0,0,0,0)
        [HideInInspector] _NereidMantleResponse("Inhale, meal, charge, release",Vector)=(0,-2,0,0)
        [HideInInspector] _NereidEyeResponse("Feeding response",Float)=1
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _BaseColor;
        half4 _VeinColor;
        half4 _EmissionColor;
        half _NereidEyeResponse;
        half4 _NereidMantleResponse;
        float4 _NereidContactWindow, _NereidContactPlane;
        CBUFFER_END
        #include "BowShelfContact.hlsl"
        struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;half4 motif:COLOR;float2 uv:TEXCOORD0;};
        void FadeBowLOD(float4 clip)
        {
            #if defined(LOD_FADE_CROSSFADE)
            LODFadeCrossFade(clip);
            #endif
        }
        ENDHLSL
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile _ LOD_FADE_CROSSFADE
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

            struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 positionOS:TEXCOORD1;half3 normalWS:TEXCOORD2;half fog:TEXCOORD3;half3 motif:TEXCOORD4;};
            Varyings vert(Attributes input)
            {
                Varyings output;VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS=p.positionWS;output.positionOS=input.positionOS.xyz;
                float3 normal=TransformObjectToWorldNormal(input.normalOS);
                FitToShelf(output.positionWS,normal,input.motif.a);
                output.positionCS=TransformWorldToHClip(output.positionWS);
                output.motif=half3(input.uv,0);output.normalWS=normal;
                output.fog=ComputeFogFactor(output.positionCS.z);return output;
            }
            half4 frag(Varyings input):SV_Target
            {
                FadeBowLOD(input.positionCS);

                float2 uv=input.motif.rg*2-1;
                half3 normal=normalize(input.normalWS);
                half3 viewDir=SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                InputData lighting=(InputData)0;
                lighting.positionWS=input.positionWS;lighting.positionCS=input.positionCS;lighting.normalWS=normal;
                lighting.viewDirectionWS=viewDir;lighting.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                lighting.fogCoord=input.fog;lighting.vertexLighting=VertexLighting(input.positionWS,normal);lighting.bakedGI=SampleSH(normal);
                lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);lighting.shadowMask=half4(1,1,1,1);
                half radius=length(uv);
                half angle=atan2(uv.y,uv.x);
                half fibers=.48+.23*sin(19*angle+radius*5)+.13*cos(31*angle-radius*7);
                half limbus=smoothstep(.84,1.0,radius);
                half pupilY=abs(uv.y-.08*uv.x*uv.x+.025);
                half mealBlink=1-smoothstep(.03,.44,abs(_NereidMantleResponse.y-.34));
                half alert=saturate(_NereidMantleResponse.z+.64*_NereidMantleResponse.w);
                half irisOpening=1+.49*mealBlink-.42*alert+.054*(_NereidMantleResponse.x-.5);
                half aperture=1-smoothstep(.15,.23,pupilY/max(.04,irisOpening*(1-uv.x*uv.x/.55)));
                aperture*=1-smoothstep(.56,.73,abs(uv.x));
                half3 iris=lerp(_BaseColor.rgb*(.29+.58*fibers),_VeinColor.rgb,limbus);
                half ring=(1-smoothstep(.04,.19,abs(radius-.54)))*(1-aperture);
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=lerp(iris,half3(.008,.009,.006),aperture);
                surface.specular=half3(.020,.017,.013);surface.smoothness=.38;
                surface.normalTS=half3(0,0,1);surface.occlusion=1;surface.alpha=1;

                surface.emission=_EmissionColor.rgb*(.28+.38*fibers+.40*ring)*(1-aperture)*(1-limbus)*_NereidEyeResponse;
                half4 color=UniversalFragmentPBR(lighting,surface);
                // Deep water retains a pale iris around the dark horizontal pupil.
                color.rgb+=surface.albedo*.055+_BaseColor.rgb*ring*.035;
                half bright=max(max(color.r,color.g),color.b);
                color.rgb=color.rgb/(1+.18*bright);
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
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex shadowVert
            #pragma fragment depthFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;float3 _LightPosition;
            float4 shadowVert(Attributes input):SV_POSITION
            {
                float3 world=TransformObjectToWorld(input.positionOS.xyz),normal=TransformObjectToWorldNormal(input.normalOS);
                FitToShelf(world,normal,input.motif.a);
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
            half4 depthFrag(float4 clip:SV_POSITION):SV_Target {FadeBowLOD(clip);return 0;}
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode"="DepthOnly"}
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex depthVert
            #pragma fragment depthFrag
            float4 depthVert(Attributes input):SV_POSITION {float3 w=TransformObjectToWorld(input.positionOS.xyz),n=TransformObjectToWorldNormal(input.normalOS);FitToShelf(w,n,input.motif.a);return TransformWorldToHClip(w);}
            half4 depthFrag(float4 clip:SV_POSITION):SV_Target {FadeBowLOD(clip);return 0;}
            ENDHLSL
        }
    }
}
