Shader "RAID/NEREID/Bathyal iris"
{
    Properties
    {
        _BaseColor("Iris pigment",Color)=(.69,.65,.37,1)
        _VeinColor("Dark limbus",Color)=(.129,.080,.050,1)
        _EmissionColor("Retinal glint",Color)=(.42,.17,.043,1)
        [HideInInspector] _NereidMantleResponse("Inhale, meal, charge, release",Vector)=(0,-2,0,0)
        [HideInInspector] _NereidEyeClosure("Lid closure",Range(0,1))=0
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
        half _NereidEyeResponse, _NereidEyeClosure;
        half4 _NereidMantleResponse;
        CBUFFER_END
        struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;};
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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #define _SPECULAR_SETUP 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 positionOS:TEXCOORD1;half3 normalWS:TEXCOORD2;half fog:TEXCOORD3;half3 motif:TEXCOORD4;};
            Varyings vert(Attributes input)
            {
                Varyings output;VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
                output.positionWS=p.positionWS;output.positionOS=input.positionOS.xyz;
                float3 normal=TransformObjectToWorldNormal(input.normalOS);
                output.positionCS=p.positionCS;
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
                half limbus=smoothstep(.73,.995,radius);
                half pupilY=abs(uv.y-.08*uv.x*uv.x+.025);
                half mealBlink=1-smoothstep(.03,.44,abs(_NereidMantleResponse.y-.34));
                half alert=saturate(_NereidMantleResponse.z+.64*_NereidMantleResponse.w);
                half irisOpening=1+.49*mealBlink-.42*alert+.054*(_NereidMantleResponse.x-.5);
                half aperture=1-smoothstep(.15,.23,pupilY/max(.04,irisOpening*(1-uv.x*uv.x/.55)));
                aperture*=1-smoothstep(.56,.73,abs(uv.x));
                half lidShade=1-.60*smoothstep(.36,.86,uv.y+.15*uv.x);
                half socket=smoothstep(.82,.95,radius);
                // The wet skin meets across the horizontally elongated eye. All optical highlights disappear under it.
                half height=sqrt(saturate(1-uv.x*uv.x));
                half seam=-.15+.09*uv.x;
                half upperEdge=lerp(height,seam-.032,_NereidEyeClosure);
                half lowerEdge=lerp(-height,seam+.032,_NereidEyeClosure);
                half cover=max(smoothstep(upperEdge-.025,upperEdge+.025,uv.y),1-smoothstep(lowerEdge-.025,lowerEdge+.025,uv.y));
                socket=max(socket,cover);
                half ridge=1-smoothstep(.018,.155,abs(radius-1.04));
                half3 iris=lerp(_BaseColor.rgb*(.47+.62*fibers),_VeinColor.rgb,limbus)*lidShade;
                half ring=(1-smoothstep(.04,.19,abs(radius-.54)))*(1-aperture);
                SurfaceData surface=(SurfaceData)0;
                half3 lid=lerp(half3(.040,.024,.044),half3(.105,.066,.094),.32+.46*ridge+.12*uv.y);
                surface.albedo=lerp(lerp(iris,half3(.008,.009,.006),aperture),lid,socket);
                surface.specular=half3(.020,.017,.013);surface.smoothness=lerp(.57,.39,socket);
                surface.normalTS=half3(0,0,1);surface.occlusion=1;surface.alpha=1;

                surface.emission=_EmissionColor.rgb*(.105+.15*fibers+.43*ring)*lidShade*(1-aperture)*(1-limbus)*(1-socket)*_NereidEyeResponse;
                half4 color=UniversalFragmentPBR(lighting,surface);
                // Deep water retains a pale iris around the dark horizontal pupil.
                Light eyeLight=GetMainLight(lighting.shadowCoord);
                half glint=pow(saturate(dot(normal,SafeNormalize(eyeLight.direction+viewDir))),68);
                color.rgb+=surface.albedo*.10+(_BaseColor.rgb*ring*.07+glint*eyeLight.color*.115)*(1-socket);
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
            float4 depthVert(Attributes input):SV_POSITION {return TransformObjectToHClip(input.positionOS.xyz);}
            half4 depthFrag(float4 clip:SV_POSITION):SV_Target {FadeBowLOD(clip);return 0;}
            ENDHLSL
        }
    }
}
