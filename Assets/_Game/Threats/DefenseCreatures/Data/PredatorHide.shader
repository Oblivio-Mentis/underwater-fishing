Shader "RAID/Nereid Predator Hide"
{
    Properties
    {
        [Toggle(_TRIPO_SKIN)] _PaintedSkin("Use painted skin maps",Float)=0
        _PaintMap("Painted pigment",2D)="white" {}
        _LuminousTint("Photophore light",Color)=(.35,.87,.85,1)
        _LuminousStrength("Painted photophore intensity",Range(0,2))=0
        _PigmentLift("Deep pigment lift",Range(0,.45))=.13
        [Normal] _FineNormal("Fine relief",2D)="bump" {}
        _SurfaceMap("Occlusion, roughness, metal",2D)="white" {}
        [PerRendererData] _FishFlash("Catch glint",Float)=0
        [PerRendererData] _SpecimenInspection("Catch reservoir inspection light",Float)=0
        [PerRendererData] _StripeTint("Fight tint",Color)=(0,0,0,0)
        _Tint("Pigment tint",Color)=(1,1,1,1)
        _RimColor("Cool wet facets",Color)=(.65,.78,.89,1)
        _FinLight("Thin tissue in transmitted light",Color)=(.95,.53,.38,1)
        _WaterReflection("Directional shelf reflection",Range(0,2))=.75
        _Finish("Wet coat strength",Range(0,1))=.74
        _MembraneKey("Painted tissue mask (normalized vertex RGB, tolerance)",Vector)=(.55,.74,1,.13)
        [HideInInspector] _RaidPromotion("Raid swimmer appearing",Range(0,1))=1
        [PerRendererData] _RaidSchoolStroke("Approach stroke, effort, species, amplitude",Vector)=(0,0,0,0)
        [PerRendererData] _RaidSchoolForm("Tail Z and inverse body length",Vector)=(0,0,0,0)
        [HideInInspector] _EncounterClearance("First-person clearance",Float)=0
        [HideInInspector] _RemoraJaw("Remora jaw and length",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraForward("Remora body direction",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraPull("Remora pull displacement",Vector)=(0,0,0,0)
        [PerRendererData] _PeelGrip("Harpoon contact and peel load",Vector)=(0,0,0,0)
        [PerRendererData] _PeelAnchor("Grip on the unstretched skin",Vector)=(0,0,0,0)
        [PerRendererData] _PeelRadius("Loaded tissue radius",Float)=1
        [PerRendererData] _PeelTint("Loaded tissue emission",Color)=(.83,.31,1.65,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Assets/_Game/Threats/Resources/RemoraStretch.hlsl"
        #include "Assets/_Game/Nereid/Redesign/Revision02/Interior/NereidSpecimenInspection.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Tint,_RimColor,_FinLight,_MembraneKey;
        half _WaterReflection,_Finish,_RaidPromotion,_EncounterClearance;
        half4 _StripeTint,_LuminousTint; half _FishFlash,_LuminousStrength,_PigmentLift;
        half _SpecimenInspection;
        float4 _RemoraJaw,_RemoraForward,_RemoraPull,_RaidSchoolStroke,_RaidSchoolForm;
        float4 _PeelGrip,_PeelTint,_PeelAnchor;
        float _PeelRadius;
        CBUFFER_END

        // The incoming pod uses the live painted mesh in its neutral pose. Let the
        // stroke travel aft along the body; use the same surface in both render passes.
        float3 SwimApproach(float3 p)
        {
            if (_RaidSchoolStroke.z < .5) return p;
            float aft=1-saturate((p.z-_RaidSchoolForm.x)*_RaidSchoolForm.y);
            float phase=_RaidSchoolStroke.x;
            float amplitude=_RaidSchoolStroke.y*_RaidSchoolStroke.w;
            if (abs(_RaidSchoolStroke.z-4)<.25)
            {
                float squeeze=sin(phase)*amplitude;
                // The mantle is aft of the beak. The forward arms follow with a lag.
                p.xy*=1-squeeze*.27*aft;
                p.z-=squeeze*.19*aft;
                p.y+=sin(phase+aft*3)*amplitude*.30*(1-aft);
            }
            else
            {
                float mask=smoothstep(.18,1.,aft);
                p.x+=sin(phase-aft*4.1)*mask*mask*amplitude;
                p.y+=cos(phase-aft*3.4)*mask*amplitude*.15;
            }
            return p;
        }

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
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidFaunaFinish.hlsl"
            float3 _NereidReefClarity;
            #pragma shader_feature_local _TRIPO_SKIN
            TEXTURE2D(_PaintMap); SAMPLER(sampler_PaintMap);
            TEXTURE2D(_FineNormal); SAMPLER(sampler_FineNormal);
            TEXTURE2D(_SurfaceMap); SAMPLER(sampler_SurfaceMap);
            struct Attributes {float3 p:POSITION;half3 n:NORMAL;half4 paint:COLOR;float2 uv:TEXCOORD0;half4 tangent:TANGENT;};
            struct Varyings {float4 clip:SV_POSITION;float3 world:TEXCOORD0;half3 normal:TEXCOORD1;half4 skin:TEXCOORD2;half fog:TEXCOORD3;float2 uv:TEXCOORD4;half4 tangent:TEXCOORD5;half lengthwise:TEXCOORD6;float3 hide:TEXCOORD7;};
            Varyings Vert(Attributes i)
            {
                Varyings o;
                o.world=StretchRemora(TransformObjectToWorld(SwimApproach(i.p)),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(i.n);
                o.hide=i.p;
                o.uv=i.uv;
                o.lengthwise=saturate((i.p.z-_RaidSchoolForm.x)*_RaidSchoolForm.y);
                o.tangent=half4(TransformObjectToWorldDir(i.tangent.xyz),i.tangent.w*GetOddNegativeScale());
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
                half3 facet=FacetNormalWS(i.world,i.normal);
                half3 n=SafeNormalize(lerp(facet,SafeNormalize(i.normal),lerp(.72h,.20h,i.skin.a)));
                half3 pigment=i.skin.rgb;
                half coat=1;
                half glow=0;
                #if defined(_TRIPO_SKIN)
                    pigment=SAMPLE_TEXTURE2D(_PaintMap,sampler_PaintMap,i.uv).rgb*_Tint.rgb;
                    half3 orm=SAMPLE_TEXTURE2D(_SurfaceMap,sampler_SurfaceMap,i.uv).rgb;
                    // Restrict the internal light to painted chromatic markings. Dark pupils,
                    // neutral teeth and the shadowed body continue to catch light from the water.
                    half peak=max(pigment.r,max(pigment.g,pigment.b));
                    half3 chroma=pigment/max(.001,peak);
                    half3 reference=_LuminousTint.rgb/max(.001,max(_LuminousTint.r,max(_LuminousTint.g,_LuminousTint.b)));
                    glow=(1-smoothstep(.18,.50,length(chroma-reference)))*smoothstep(.20,.67,peak)*_LuminousStrength;
                    pigment=(pigment+_PigmentLift*sqrt(pigment)*(1-peak))*lerp(.80,1.,orm.r);
                    pigment=lerp(pigment,_StripeTint.rgb,saturate(_StripeTint.a)*.31);
                    half3 bump=UnpackNormalScale(SAMPLE_TEXTURE2D(_FineNormal,sampler_FineNormal,i.uv),.29);
                    half3 tangent=normalize(i.tangent.xyz);
                    half3 bitangent=cross(n,tangent)*i.tangent.w;
                    n=normalize(n*bump.z+tangent*bump.x+bitangent*bump.y);
                    coat=lerp(1.27,.66,orm.g);
                #endif
                half depth=NereidDeepWater(_NereidReefClarity.x);
                Light key=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 flux=key.color*(key.shadowAttenuation*key.distanceAttenuation)*(1-.94*depth);
                half wrap=saturate((dot(n,key.direction)+.25)/1.25);
                half3 sky=max(half3(.095,.124,.15),SampleSH(n))*(1-.67*depth);
                half3 body=pigment*(sky+flux*.83*wrap);
                half polished=coat*_Finish*lerp(.47,1.,smoothstep(.04,.21,NereidLuminance(pigment)));
                body += FaunaWaterReflection(n,view,pigment,_RimColor.rgb,_FinLight.rgb,i.skin.a,polished,depth) * _WaterReflection;
                body+=FaunaLitCoat(n,view,key.direction,flux,_RimColor.rgb,_FinLight.rgb,polished,i.skin.a);
                body+=FaunaLampLight(i.world,n,view,pigment,_RimColor.rgb,_FinLight.rgb,polished,i.skin.a)*saturate(_NereidTurbidity+_RaidLampsActive);
                // The outward flank briefly catches the water light as the school banks.
                half turnLight=_RaidSchoolForm.z*saturate(dot(n,normalize(half3(.2,.92,-.32))));
                half along=saturate(.5+.5*cos(_RaidSchoolForm.w*.55+i.lengthwise*4.7));
                half edge=1-saturate(dot(n,view));
                body+=half3(.065,.16,.19)*turnLight*along*edge*edge;
                if(_RemoraJaw.w>0)
                {
                    half t=saturate(length(_RemoraPull.xyz)*_RemoraJaw.w);
                    half aft=saturate(dot(_RemoraJaw.xyz-i.world,_RemoraForward.xyz)*_RemoraJaw.w);
                    half grazing=1-abs(dot(n,view));
                    body+=half3(.086,.18,.20)*t*grazing*grazing*sin(aft*3.14159);
                }
                body+=_FishFlash*half3(.32,.60,.65)+_LuminousTint.rgb*glow;
                if (_SpecimenInspection > .5)
                {
                    body+=NereidTankLight(i.world,n,view,pigment,polished,_NereidTankPortPosition,_NereidTankPortDirection,_NereidTankPortRadiance);
                    body+=NereidTankLight(i.world,n,view,pigment,polished,_NereidTankStarboardPosition,_NereidTankStarboardDirection,_NereidTankStarboardRadiance);
                }
                if(_PeelGrip.w>.002)
                {
                    // Work on the unstretched skin; the same folds travel with the
                    // tissue instead of sliding across it as the harpoon bends the body.
                    float load=saturate(_PeelGrip.w);
                    float3 deltaOS=i.hide-_PeelAnchor.xyz;
                    float3 offset=mul((float3x3)unity_ObjectToWorld,deltaOS);
                    float3 pull=_RemoraPull.xyz+.022*_RemoraForward.xyz;
                    float3 direction=pull*rsqrt(max(dot(pull,pull),.000001));
                    float along=dot(offset,direction);
                    float3 across=offset-direction*along;
                    float extent=max(.05,_PeelRadius*lerp(.16,1.,load));
                    // The strained patch opens lengthwise towards the cable. It reaches
                    // neighbouring folds progressively, leaving the deep furrows dark.
                    float stretchDistance=sqrt(dot(across,across)*1.65+along*along*.48)/extent;
                    float flank=i.hide.y*10.8+abs(i.hide.x)*4.3;
                    float backbone=i.hide.z;
                    float grooves=flank+1.32*sin(backbone*4.1+i.hide.x*1.3)
                               +.48*sin(backbone*10.3-flank*.7);
                    half fold=.5+.5*sin(grooves*2.15+backbone*.7);
                    half sideBranch=.5+.5*sin(grooves*3.05-backbone*7.8+i.hide.y*3.4);
                    half striae=smoothstep(.58,.96,fold)+.44*smoothstep(.77,.99,sideBranch)*(1-fold);
                    half coverage=1-smoothstep(.15,1.20,stretchDistance+.21*(1-fold));
                    half pigmentation=smoothstep(.018,.23,max(pigment.r,max(pigment.g,pigment.b)));
                    half tissue=lerp(.62,1.,pigmentation);
                    half light=coverage*load*tissue;
                    // Subsurface colour follows existing pigment, then peaks on stretched ridges.
                    body=lerp(body,body*half3(1.18,.76,1.24),light);
                    half3 wetPigment=lerp(half3(.70,.67,.75),half3(1.,.94,1.),pigmentation);
                    body+=_PeelTint.rgb*wetPigment*light*(.68+.18*fold+.23*striae);
                    body+=half3(.19,.11,.12)*light*(.55+.45*striae);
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
                o.world=StretchRemora(TransformObjectToWorld(SwimApproach(p)),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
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
