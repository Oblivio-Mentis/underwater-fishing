Shader "RAID/NEREID/Bathyal hide"
{
    Properties
    {
        _BaseColor("Tissue tone",Color)=(.18,.12,.2,1)
        _VeinColor("Flank band pigment",Color)=(.095,.112,.102,1)
        _VentralColor("Exposed warm skin",Color)=(.52,.31,.18,1)
        _Smoothness("Wet surface",Range(0,1))=.4
        _CavityDepth("Cavity darkening",Range(0,1))=0
        _FeedFlush("Feeding chromatophores",Color)=(.93,.48,.21,1)
        _AlarmFlush("Irritated chromatophores",Color)=(.83,.295,.14,1)
        _ResponseStrength("Activity intensity", Range(0,2))=1
        [HideInInspector] _NereidContactBed("Shelf displacement",2D)="black" {}
        [HideInInspector] _NereidContactWindow("Shelf texture transform",Vector)=(0,0,0,0)
        [HideInInspector] _NereidContactPlane("Shelf reference height and enable",Vector)=(0,0,0,0)
        [Toggle] _AttachmentTissue("Collar tendon",Float)=0
        [HideInInspector] _NereidMantleResponse("Inhale, meal, charge, release",Vector)=(0,-2,0,0)
        [HideInInspector] _NereidAlarmTravel("Discharge front",Float)=-2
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
        half4 _VentralColor;
        half _Smoothness;
        half _CavityDepth;
        half4 _FeedFlush, _AlarmFlush, _NereidMantleResponse;
        half _ResponseStrength, _AttachmentTissue, _NereidAlarmTravel;
        float4 _NereidContactWindow, _NereidContactPlane;
        CBUFFER_END
        TEXTURE2D(_NereidContactBed);
        SAMPLER(sampler_NereidContactBed);
        void FitToShelf(inout float3 pos, inout float3 norm)
        {
            float t = saturate((_NereidContactPlane.x+16.0-pos.y)/14.0);
            if (_NereidContactPlane.y < .5 || t <= 0 || _AttachmentTissue > .5) return;
            float2 uv = (pos.xz-_NereidContactWindow.xy)*_NereidContactWindow.zw;
            float3 bed = SAMPLE_TEXTURE2D_LOD(_NereidContactBed, sampler_NereidContactBed, uv, 0).rgb;
            float weight = t*t*(3-2*t);
            float slope = max(.2, 1-bed.x*6*t*(1-t)/14);
            norm.y /= slope;
            norm.xz -= norm.y*weight*bed.yz;
            norm = normalize(norm);
            pos.y += bed.x*weight;
        }
        struct Attributes {float4 positionOS:POSITION;float3 normalOS:NORMAL;half4 motif:COLOR;float4 anatomy:TEXCOORD2;};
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
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            struct Varyings {float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;float3 positionOS:TEXCOORD1;half3 normalWS:TEXCOORD2;half fog:TEXCOORD3;half3 motif:TEXCOORD4;half4 anatomy:TEXCOORD5;};
            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world=TransformObjectToWorld(input.positionOS.xyz), normal=TransformObjectToWorldNormal(input.normalOS);
                FitToShelf(world, normal);
                output.positionCS=TransformWorldToHClip(world);output.positionWS=world;output.positionOS=input.positionOS.xyz;
                output.anatomy=input.anatomy;output.motif=input.motif.rgb;output.normalWS=normal;output.fog=ComputeFogFactor(output.positionCS.z);return output;
            }
            half4 frag(Varyings input):SV_Target
            {
                FadeBowLOD(input.positionCS);
                half3 normal=SafeNormalize(lerp(normalize(input.normalWS),FacetNormalWS(input.positionWS,input.normalWS),.19));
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
                // The baked channels follow skinned tissue and name the sockets where it meets the hull.
                half attachment=_AttachmentTissue;
                half along=lerp(input.anatomy.x+(maps.r-.5)*.034,.19,attachment);
                // The warmer oral lining is visible around the collar and arm insertions beneath the plum sides.
                half oral=(1-smoothstep(.09,.36,input.anatomy.x))*(1-attachment);
                hide=lerp(hide,_VentralColor.rgb,oral*(.16+.17*maps.g));
                half flank=max(input.anatomy.y,attachment);
                half gill=input.anatomy.z;
                half saddle=max(input.anatomy.w,attachment);
                half inhale=_NereidMantleResponse.x;
                half mealPhase=_NereidMantleResponse.y;
                half charge=_NereidMantleResponse.z;
                half firing=_NereidMantleResponse.w;
                half meal=1-smoothstep(.055,.245,abs(along-(mealPhase*1.28-.10)));
                half alarmDistance=along-(_NereidAlarmTravel*1.46-.13);
                half alarm=(1-smoothstep(.03,.29,abs(alarmDistance)))*firing;
                // Pigment opens in asymmetric islands already painted by the artist.
                half grain=lerp(.21,.96,smoothstep(.13,.81,maps.r+.27*maps.b));
                // Sparse islands change first; the surrounding tissue follows with a darker stain.
                half afterglow=(1-smoothstep(.05,.38,abs(alarmDistance+.17)))*firing*(1-grain);
                grain=lerp(grain,.82,attachment);
                half flush=flank*meal*grain;
                half tension=charge*(.22*flank+.54*gill+.35*saddle)+alarm*max(flank,.33)*grain;
                half ventilated=(gill*.084+saddle*.025)*inhale;
                half relief=saturate((flush*.76+tension*.82+ventilated)*_ResponseStrength);
                half3 pigment=lerp(_FeedFlush.rgb,_AlarmFlush.rgb,saturate(tension*2.0));
                hide=lerp(hide,hide*half3(1.32,.79,.73),afterglow*flank*.54);
                hide=lerp(hide,pigment,relief*.72);
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=hide*(1-cavity*.38);
                surface.metallic=0;surface.specular=half3(.009,.008,.006);
                surface.smoothness=saturate(_Smoothness-.08*maps.r+.06*maps.g);
                surface.emission=pigment*relief*(.112+.126*max(meal,alarm));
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
                color.rgb+=hide*.058*(1-cavity);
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
            #pragma target 3.5
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex shadowVert
            #pragma fragment depthFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;float3 _LightPosition;
            float4 shadowVert(Attributes input):SV_POSITION
            {
                float3 world=TransformObjectToWorld(input.positionOS.xyz),normal=TransformObjectToWorldNormal(input.normalOS);
                FitToShelf(world, normal);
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
            #pragma target 3.5
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex depthVert
            #pragma fragment depthFrag
            float4 depthVert(Attributes input):SV_POSITION
            {
                float3 w=TransformObjectToWorld(input.positionOS.xyz), n=TransformObjectToWorldNormal(input.normalOS);
                FitToShelf(w,n);
                return TransformWorldToHClip(w);
            }
            half4 depthFrag(float4 clip:SV_POSITION):SV_Target {FadeBowLOD(clip);return 0;}
            ENDHLSL
        }
    }
}
