Shader "RAID/Defense/Swarm Silhouette"
{
    Properties
    {
        _Tint ("Body colour multiplier", Color) = (1,1,1,1)
        _SchoolAlbedo ("Tripo hide", 2D) = "gray" {}
        [HDR] _SchoolIris ("Iris pigment", Color) = (1,.38,.12,1)
        [HideInInspector] _EyePass ("Eye surface", Float) = 0
        _EyeGlow ("Eye brightness", Range(0,3)) = 1.35
        _Fade ("Swarm visibility", Range(0,1)) = 1
        _Range ("Dissolve distance", Float) = 47
        _Billow ("Swim speed and flexibility", Vector) = (5,.22,0,0)
        [HideInInspector] _CloudBatch ("Batched bank", Float) = 0
        [HideInInspector] _Motion ("Stroke, effort, species, pigment", Vector) = (0,1,0,1)
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidWaterColumn.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"
            TEXTURE2D(_SchoolAlbedo); SAMPLER(sampler_SchoolAlbedo);
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint, _SchoolIris;
            half _EyeGlow, _Fade, _EyePass;
            float _Range;
            float4 _Billow, _Motion;
            float _CloudBatch;
            float4 _LeftEyeSocket, _RightEyeSocket;
            float4 _CloudPoints[110], _CloudHeadings[110], _CloudMotion[110];
            CBUFFER_END
            float3 _NereidReefClarity;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half4 pigment : COLOR;
                float2 uv : TEXCOORD0;
                float4 bank : TEXCOORD1;
                float4 neighbour : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 pigment : TEXCOORD2;
                half beat : TEXCOORD3;
                float2 halo : TEXCOORD4;
                half visibility : TEXCOORD5;
                half emergence : TEXCOORD6;
                half layer : TEXCOORD7;
                float4 cheek : TEXCOORD8;
                float2 uv : TEXCOORD9;
            };

            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                float3 root = TransformObjectToWorld(float3(0,0,0));
                int index = (int)v.bank.x;
                float4 motion=_Motion;
                o.cheek=float4(v.position,v.bank.w<-1.5?1.:0.);
                o.uv=v.uv;
                o.emergence=1;
                o.layer=0;
                if(_CloudBatch>.5)
                {
                    root=_CloudPoints[index].xyz;
                    motion=_CloudMotion[index];
                    o.emergence=saturate(frac(motion.z)*1.25);
                    float rank=floor(motion.z);
                    o.layer=floor(rank/5.);
                    motion.z=rank-5*o.layer;
                }
                // Each low-detail companion has its own position, phase and scale.
                // Local changes of bearing travel down the school without CPU actors.
                float memberStep=dot(v.neighbour.xyz,float3(.73,1.31,.89));
                float beat=motion.x+memberStep, effort=motion.y;
                float shell=saturate(.54-v.position.z);
                float fin=saturate(abs(v.position.x)-.18);
                if(abs(motion.z-3)<.25)
                {
                    // The squid's mantle takes in water and contracts. Its arm tips
                    // trail the change of course with a delayed, independent curl.
                    float jet=sin(beat);
                    float reach=saturate(.45+v.position.z);
                    float delay=beat-reach*2.7+v.position.x*3.5;
                    v.position.xy*=1.-.12*jet*shell*effort;
                    v.position.z-=.12*jet*shell*effort;
                    v.position.xy+=float2(sin(delay),cos(delay*.89))*.094*reach*reach*effort;
                }
                else
                {
                    bool sucker=abs(motion.z-1)<.25;
                    float drive=sucker?.69:abs(motion.z)<.25?.80:1.18;
                    float tail=sin(beat+v.position.z*(sucker?5.5:4.4))*shell*shell;
                    v.position.x+=tail*_Billow.y*effort*drive;
                    v.position.y+=cos(beat*.82+abs(v.position.x)*2.9)*fin*_Billow.y*.43*effort;
                }
                if(_CloudBatch>.5 && v.neighbour.w>0)
                {
                    float slip=sin(motion.x*.26+memberStep);
                    float wheel=cos(motion.x*.17+memberStep*.65);
                    float yaw=.31*slip+.17*sin(memberStep*2.8);
                    float pitch=.21*wheel+.12*cos(memberStep*2.1);
                    float3 body=v.position*v.neighbour.w;
                    body.xy+=float2(yaw,pitch)*body.z;
                    body.z-=yaw*body.x+pitch*body.y;
                    v.normal.xy+=float2(yaw,pitch)*v.normal.z;
                    v.normal.z-=yaw*v.normal.x+pitch*v.normal.y;
                    v.position=body+v.neighbour.xyz+float3(slip*.42,wheel*.35,slip*wheel*.45);
                }
                o.world = TransformObjectToWorld(v.position);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.halo=v.bank.yz;
                o.visibility=v.bank.w<-.5?1:0;
                if(_CloudBatch>.5)
                {
                    float4 heading=_CloudHeadings[index];
                    float3 forward=heading.xyz;
                    float3 side=SafeNormalize(cross(float3(0,1,0),forward));
                    float3 up=cross(forward,side);
                    float twist=sin(heading.w), upright=cos(heading.w);
                    float3 bank=side*upright+up*twist;
                    up=up*upright-side*twist;
                    o.world=root+(v.position.x*bank+v.position.y*up+v.position.z*forward)*_CloudPoints[index].w;
                    o.normal=v.normal.x*bank+v.normal.y*up+v.normal.z*forward;
                    if(v.bank.w>.5)
                    {
                        float3 view=SafeNormalize(GetCameraPositionWS()-o.world);
                        float face=dot(view,forward);
                        float bearing=.43+.57*smoothstep(-.53,.61,face);
                        float sideways=smoothstep(-.48,.28,dot(view,o.normal));
                        o.visibility=bearing*lerp(sideways,1.,smoothstep(.58,.91,face));
                        // Cover a pixel even through the wheelhouse window at low
                        // render scale. Only the very small core below is emissive.
                        float viewDepth=abs(TransformWorldToView(o.world).z);
                        float pixel=2.*viewDepth/(abs(UNITY_MATRIX_P._m11)*_ScaledScreenParams.y);
                        float size=clamp(1.95*pixel,.18,1.25);
                        float3 right=UNITY_MATRIX_I_V._m00_m10_m20;
                        float3 vertical=UNITY_MATRIX_I_V._m01_m11_m21;
                        o.world+=(right*v.bank.y+vertical*v.bank.z)*size+view*.065;
                    }
                }
                o.clip = TransformWorldToHClip(o.world);
                o.pigment = v.pigment.rgb;
                o.beat = motion.w*(.92+.08*sin(beat*.41));
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 delta = i.world - GetCameraPositionWS();
                float d2 = dot(delta,delta);
                float distanceToEye = sqrt(d2);
                // Keep a distant glint on the visible head as the authored offshore route moves.
                float eyeDepth2=_CloudBatch>.5 ? d2*(192./max(_Range,1.))*(192./max(_Range,1.)) : d2;
                half3 view = -SafeNormalize(delta);
                half luminous = _EyePass;
                half limit = 1-smoothstep(_Range*.76,_Range,distanceToEye);
                // Let the water column obscure each successive rank; only the
                // searchlight briefly picks out the lit shoulders of the bank.
                half search=saturate(RaidSearchBeam(i.world)*3);
                half waterPath=smoothstep(.15,.83,distanceToEye/max(_Range,1.));
                half transmission=lerp(1.,lerp(.42,.77,search),waterPath);
                if(luminous>1.5)
                {
                    float haloRadius=dot(i.halo,i.halo);
                    // Keep a tight iris inside the scattered light at subpixel distances.
                    half falloff=exp2(-6.5*haloRadius)*.18 + exp2(-18*haloRadius)*1.35;
                    half halo=saturate(1-haloRadius)*falloff*limit*_Fade*i.visibility*smoothstep(.03,.50,i.emergence);
                    halo*=exp2(-eyeDepth2*.000027)*lerp(1.,.18,i.layer*.5);
                    half lit=search;
                    halo*=transmission;
                    half3 iris=lerp(half3(1.34,.26,.064),_SchoolIris.rgb*1.67,.33)+lit*half3(.27,.27,.085);
                    half3 seaScatter=lerp(iris,half3(.105,.036,.034),saturate(haloRadius*2.8));
                    return half4(seaScatter*halo*_EyeGlow*i.beat,0);
                }
                // Distant packs have their own transparent depth-tested material.
                // Use stable transparency for the school as it emerges from the haze.
                half emergence=lerp(smoothstep(.28,.96,i.emergence),smoothstep(.04,.68,i.emergence),luminous);
                half coverage = limit * smoothstep(2.5,5.6,distanceToEye) * _Fade * emergence;
                if(_CloudBatch>.5) coverage*=transmission;
                half opacity=1;
                if(_CloudBatch>.5)
                {
                    clip(coverage-.012);
                    opacity=smoothstep(.008,.92,coverage);
                }
                else
                {
                    float dither=frac(52.9829189*frac(dot(floor(i.clip.xy),float2(.06711056,.00583715))));
                    clip(coverage-dither-.002);
                }

                half3 n = FacetNormalWS(i.world,i.normal);
                if(_CloudBatch>.5)n=SafeNormalize(lerp(n,i.normal,.44));
                half edge = saturate(1 - abs(dot(n,view)));
                half overhead = saturate(dot(n, half3(-.32,.90,-.28))*.55+.45);
                half3 pigment = i.pigment * _Tint.rgb;
                half beam=saturate(NereidBeam(i.world)*2);
                half3 color=pigment*(.10+.21*overhead)+pigment*pow(edge,2.3)*.15;
                color+=pigment*beam*(.29+.51*overhead);
                half3 column=WaterColumnColor(-view,_NereidReefClarity.x);
                half extinction=exp2(-d2*max(.00029,_NereidReefClarity.x*lerp(.50,.22,_CloudBatch)));
                half3 hazeTint=column*.62+pigment*(.035+.18*search)*edge;
                half3 shadow=lerp(hazeTint,color,max(extinction,search*.89));
                if(_CloudBatch>.5)
                {
                    // Water between successive schools contributes light. The distant
                    // silhouettes can be a little lighter than the water behind them;
                    // a nearby rank occludes them and still reads against the reef.
                    half veil=i.layer*.50;
                    half side=saturate(1-abs(n.y)*.74);
                    half dorsal=smoothstep(-.48,.82,n.y);
                    half roll=saturate(dot(n,SafeNormalize(view+half3(-.40,.78,.36)))*.5+.5);
                    half spec=smoothstep(.49,.95,roll);
                    half scaleLight=side*(.30+.70*spec)+dorsal*.34;
                    half3 cold=half3(.047,.126,.158);
                    half3 nearFlank=column*(.48+.22*overhead)+cold*scaleLight*
                        (.30+.70*smoothstep(.12,.79,roll));
                    half3 middleFlank=column*.88+half3(.012,.043,.062)*(side*.62+dorsal*.54+.18);
                    half3 rearFlank=column*1.04+half3(.009,.027,.043)*(.45+.47*side+.22*dorsal);
                    half3 pelagic=lerp(lerp(nearFlank,middleFlank,saturate(veil*2)),rearFlank,saturate(veil*2-1));
                    // All school LODs carry the UV islands from the painted Tripo animal.
                    // Mip filtering keeps small markings coherent as the flank turns.
                    half3 hide=SAMPLE_TEXTURE2D(_SchoolAlbedo,sampler_SchoolAlbedo,i.uv).rgb;
                    half value=NereidLuminance(hide);
                    half3 dye=hide/max(.022,value);
                    half markings=smoothstep(.025,.37,value);
                    half3 reflectance=max(.002,lerp(hide,dye*(.034+.32*markings),.44));
                    half3 absorption=lerp(half3(.82,.97,1.03),half3(.52,.84,1.02),veil);
                    half exposure=.34+.29*overhead+.25*scaleLight+.14*spec;
                    half3 skin=reflectance*absorption*(exposure+search*.93+beam*.67);
                    half3 flash=half3(.065,.13,.15)*(.19+.81*scaleLight)*(.24+.76*spec);
                    // Far water veils the distant layer while the nearby flank retains
                    // its own markings and the colour of its individual species.
                    shadow=pelagic*(.27+.63*veil)+skin*lerp(1.05,.30,veil)+
                        flash*search*lerp(1.,.35,veil);
                    // The retinal reflection belongs to the shaded cheek itself. Its
                    // prefiltered footprint survives projection even when the optical
                    // haze overlaps a foreground fin or this head is only a few pixels.
                    if(i.cheek.w>.5)
                    {
                        float3 socket=i.cheek.x<0?_LeftEyeSocket.xyz:_RightEyeSocket.xyz;
                        float3 offset=i.cheek.xyz-socket;
                        float2 footprint=clamp(fwidth(i.cheek.yz)*.95,float2(.085,.12),float2(.27,.34));
                        float2 iris=offset.yz/footprint;
                        float surface=1.-smoothstep(.065,.21,abs(offset.x));
                        half lens=exp2(-1.7*dot(iris,iris))*surface*lerp(1.,.29,veil);
                        shadow+=lerp(half3(1.47,.28,.07),_SchoolIris.rgb*1.75,.33)*lens*_EyeGlow*i.beat;
                    }
                }
                shadow=lerp(shadow,column,waterPath*(_CloudBatch>.5?.50:.23)*(1-search*.72));
                half eyeFalloff=exp2(-eyeDepth2*lerp(.000089,.000059,_CloudBatch));
                half3 lamp=lerp(half3(.46,.028,.022),half3(.98,.19,.052),_CloudBatch)*_EyeGlow*eyeFalloff*i.beat;
                return half4(lerp(shadow,lamp*transmission,luminous),opacity);
            }
            ENDHLSL
        }
    }
}
