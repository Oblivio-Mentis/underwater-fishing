Shader "RAID/Nereid Predator Hide"
{
    Properties
    {
        _Tint("Pigment tint",Color)=(1,1,1,1)
        _RimColor("Cool wet facets",Color)=(.65,.78,.89,1)
        _FinLight("Thin tissue in transmitted light",Color)=(.95,.53,.38,1)
        _WaterReflection("Directional shelf reflection",Range(0,2))=.75
        _Finish("Wet coat strength",Range(0,1))=.74
        _MembraneKey("Painted tissue mask (normalized vertex RGB, tolerance)",Vector)=(.55,.74,1,.13)
        [HideInInspector] _RaidPromotion("Raid swimmer appearing",Range(0,1))=1
        [HideInInspector] _EncounterClearance("First-person clearance",Float)=0
        [HideInInspector] _RemoraJaw("Remora jaw and length",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraForward("Remora body direction",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraPull("Remora pull displacement",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Assets/_Game/Threats/Resources/RemoraStretch.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Tint,_RimColor,_FinLight,_MembraneKey;
        half _WaterReflection,_Finish,_RaidPromotion,_EncounterClearance;
        float4 _RemoraJaw,_RemoraForward,_RemoraPull;
        CBUFFER_END

        void ClipSwimmer(float4 positionCS, float distanceToEye)
        {
            if(_RaidPromotion<.9999 || _EncounterClearance>.01)
            {
                float keep=_EncounterClearance>.01?smoothstep(_EncounterClearance*.70,_EncounterClearance,distanceToEye):1;
                float threshold=frac(52.9829189*frac(dot(floor(positionCS.xy),float2(.06711056,.00583715))));
                clip(min(keep,_RaidPromotion)-threshold-.001);
            }
        }
        ENDHLSL
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidFaunaFinish.hlsl"
            float3 _NereidReefClarity;
            struct Attributes {float3 p:POSITION;half3 n:NORMAL;half4 paint:COLOR;};
            struct Varyings {float4 clip:SV_POSITION;float3 world:TEXCOORD0;half3 normal:TEXCOORD1;half4 skin:TEXCOORD2;half fog:TEXCOORD3;};
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.world=StretchRemora(TransformObjectToWorld(i.p),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.n);
                o.fog=ComputeFogFactor(o.clip.z);
                // Existing painted fin rays, suckers and spines remain attached in every skeletal pose.
                half3 hue=i.paint.rgb/max(.001,max(i.paint.r,max(i.paint.g,i.paint.b)));
                half3 deviation=abs(hue-_MembraneKey.xyz);
                half error=max(deviation.x,max(deviation.y,deviation.z));
                half tissue=1-smoothstep(_MembraneKey.w*.38,_MembraneKey.w,error);
                o.skin=half4(i.paint.rgb*_Tint.rgb,tissue);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 delta=i.world-GetCameraPositionWS();
                float d2=max(.00001,dot(delta,delta));
                ClipSwimmer(i.clip,sqrt(d2));
                half3 view=-delta*rsqrt(d2);
                half3 n=FacetNormalWS(i.world,i.normal);
                half3 pigment=i.skin.rgb;
                half depth=NereidDeepWater(_NereidReefClarity.x);
                Light key=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 flux=key.color*(key.shadowAttenuation*key.distanceAttenuation)*(1-.94*depth);
                half wrap=saturate((dot(n,key.direction)+.25)/1.25);
                half3 sky=max(half3(.095,.124,.15),SampleSH(n))*(1-.67*depth);
                half3 body=pigment*(sky+flux*.83*wrap);
                half polished=_Finish*lerp(.47,1.,smoothstep(.04,.21,NereidLuminance(pigment)));
                body += FaunaWaterReflection(n,view,pigment,_RimColor.rgb,_FinLight.rgb,i.skin.a,polished,depth) * _WaterReflection;
                body+=FaunaLitCoat(n,view,key.direction,flux,_RimColor.rgb,_FinLight.rgb,polished,i.skin.a);
                body+=FaunaLampLight(i.world,n,view,pigment,_RimColor.rgb,_FinLight.rgb,polished,i.skin.a)*_NereidTurbidity;
                if(_RemoraJaw.w>0)
                {
                    half t=saturate(length(_RemoraPull.xyz)*_RemoraJaw.w);
                    half aft=saturate(dot(_RemoraJaw.xyz-i.world,_RemoraForward.xyz)*_RemoraJaw.w);
                    half grazing=1-abs(dot(n,view));
                    body+=half3(.086,.18,.20)*t*grazing*grazing*sin(aft*3.14159);
                }
                half haze=max(_NereidTurbidity,_RaidDryHaze*smoothstep(4.,23.,sqrt(d2)));
                half3 water=NereidWaterFade(body,-view,d2,_NereidReefClarity.x);
                return half4(lerp(MixFog(body,i.fog),water,haze),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Vary { float4 clip:SV_POSITION;float3 world:TEXCOORD0; };
            Vary DepthVert(float3 p:POSITION)
            {
                Vary o;
                o.world=StretchRemora(TransformObjectToWorld(p),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
                o.clip=TransformWorldToHClip(o.world);
                return o;
            }
            half DepthFrag(Vary i):SV_Target
            {
                ClipSwimmer(i.clip,distance(i.world,GetCameraPositionWS()));
                return i.clip.z;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
}
