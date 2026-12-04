Shader "RAID/Faceted Expedition Equipment"
{
    Properties
    {
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Rubber("Seal rubber",Color)=(.22,.25,.26,1)
        _Fabric("Suit fabric / tool casing",Color)=(.30,.37,.38,1)
        _Casing("Moulded casing in fabric paint slot", Range(0,1)) = 0
        _Steel("Pressure steel",Color)=(.47,.53,.54,1)
        _LightSteel("Light alloy",Color)=(.74,.79,.80,1)
        _Safety("Alloy markings",Color)=(.46,.51,.53,1)
        _Bronze("Dark brushed fittings",Color)=(.293,.331,.35,1)
        _Visor("Smoked visor",Color)=(.085,.129,.15,1)
        _FacetWeight("Flat face lighting", Range(0,1)) = .88
        _Metallic("Metallic", Range(0,1)) = .17
        _Smoothness("Smoothness", Range(0,1)) = .26
        _EdgeReflection("Wet alloy edge reflection",Range(0,1))=.42
        _CrewWaterFill("Open-water reflection on distant suit",Range(0,1))=0
        _NearBounce("Near-camera diffuse fill", Range(0,1)) = .57
        _ContactShade("Glove seams and recessed fittings", Range(0,1)) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _Rubber, _Fabric, _Steel, _LightSteel, _Safety, _Bronze, _Visor;
            half _FacetWeight, _Metallic, _Smoothness, _NearBounce, _Casing, _EdgeReflection, _CrewWaterFill, _ContactShade;
            CBUFFER_END

            float _NereidTurbidity;
            float3 _NereidReefClarity;
            float4 _NereidLampOriginRange, _NereidLampForward, _NereidLampCone;

            struct Vertex { float3 position:POSITION; float3 normal:NORMAL; half4 paint:COLOR; };
            struct Interpolants
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 normal:TEXCOORD1;
                half3 pigment:TEXCOORD2;
                half fog:TEXCOORD3;
                half3 vertexLight:TEXCOORD4;
                half2 finish:TEXCOORD5;
                half cavity:TEXCOORD6;
            };
            half3 PartColour(int paint, out half2 finish)
            {
                // Facet paint is assigned per connected part by ExpeditionPartPaint on import.
                // Finish encodes metallic multiplier and smoothness offset from the asset's controls.
                switch(paint)
                {
                    case 0: finish=half2(.03,-.13); return _Rubber.rgb;
                    case 1: finish=half2(.04*_Casing,lerp(-.19,.045,_Casing)); return _Fabric.rgb;
                    case 2: finish=half2(2.1,.13); return _Steel.rgb;
                    case 3: finish=half2(1.6,.17); return _LightSteel.rgb;
                    case 4: finish=half2(.23,.02); return _Safety.rgb;
                    case 5: finish=half2(1.9,.06); return _Bronze.rgb;
                    default: finish=half2(.15,.37); return _Visor.rgb;
                }
            }
            Interpolants Vert(Vertex v)
            {
                Interpolants o;
                o.world=TransformObjectToWorld(v.position);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.clip=TransformWorldToHClip(o.world);
                int paint=(int)round(v.paint.r*(255./32.));
                o.pigment=PartColour(paint, o.finish);
                o.cavity=v.paint.g * _ContactShade;
                o.fog=ComputeFogFactor(o.clip.z);
                o.vertexLight=VertexLighting(o.world,o.normal);
                return o;
            }
            half4 Frag(Interpolants i):SV_Target
            {
                half3 face=FacetNormalWS(i.world,i.normal);
                half3 n=SafeNormalize(lerp(i.normal,face,_FacetWeight));
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=i.pigment*_BaseColor.rgb;
                surface.metallic=saturate(_Metallic*i.finish.x);
                surface.smoothness=saturate(_Smoothness+i.finish.y);
                surface.normalTS=half3(0,0,1);
                surface.occlusion=1-.66*i.cavity;
                surface.alpha=1;
                InputData light=(InputData)0;
                light.positionWS=i.world;
                light.positionCS=i.clip;
                light.normalWS=n;
                light.viewDirectionWS=SafeNormalize(GetWorldSpaceViewDir(i.world));
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
                    light.shadowCoord=float4(GetNormalizedScreenSpaceUV(i.clip),0,1);
                #else
                    light.shadowCoord=TransformWorldToShadowCoord(i.world);
                #endif
                light.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clip);
                // Near the helmet the probe often samples black. Water above and light
                // reflected off the suit give the foreground a broad, directional fill.
                half wrap=saturate(.5+.5*dot(n,half3(-.38,.86,-.34)));
                half close=1.-smoothstep(.85,2.8,distance(i.world,GetCameraPositionWS()));
                half3 indirect=lerp(half3(.14,.15,.15),half3(.62,.76,.80),wrap);
                light.bakedGI=max(SampleSH(n),indirect*(.15+_NearBounce*close));
                light.vertexLighting=i.vertexLight;
                light.shadowMask=half4(1,1,1,1);
                half3 lit=UniversalFragmentPBR(light,surface).rgb;
                // Diffuse equipment response to the inspection lamp. URP uses an
                // inverse-square point emitter; the actual near-field diffuser has
                // a finite apparent area. Roll off that cone before tone mapping.
                float3 lampToPart=i.world-_NereidLampOriginRange.xyz;
                float r2=max(dot(lampToPart,lampToPart),.04);
                half cone=smoothstep(_NereidLampCone.x,max(_NereidLampCone.y,_NereidLampCone.x+.001),
                    dot(lampToPart*rsqrt(r2),_NereidLampForward.xyz));
                float irradiance=_NereidLampForward.w*cone/r2;
                half3 bounce=light.bakedGI*surface.albedo*surface.occlusion;
                lit=min(lit,bounce)+max(0.,lit-bounce)/(1.+irradiance*.55);
                // Broad neoprene stays matte. The lamp and the overhead water pick out
                // a small band on machined rails, wrist hardware and the edges of the spool.
                Light key=GetMainLight();
                half metal=saturate(i.finish.x-.6);
                half3 eye=SafeNormalize(GetWorldSpaceViewDir(i.world));
                half edge=pow(1-saturate(dot(n,eye)),3.);
                half glint=pow(saturate(dot(n,SafeNormalize(eye+key.direction))),28.);
                lit+=half3(.095,.16,.18)*_EdgeReflection*metal*(edge*.68+glint*1.35)*
                    (.40+.60*saturate(key.color.g+cone));
                // Beyond the player's arms, the upper tank, visor and shoulder patches catch
                // reflected shelf light. Dark neoprene receives only the broad diffuse component.
                half visibleWater = _CrewWaterFill * _NereidTurbidity * (1-close);
                half depth = smoothstep(.003,.005,_NereidReefClarity.x);
                half facingWater = saturate(.46 + .54*dot(n,half3(-.69,.66,-.30)));
                half skyReflection = saturate(dot(reflect(-eye,n),half3(-.69,.66,-.30))*.5+.5);
                half visor = smoothstep(.24,.36,i.finish.y);
                half3 suit = surface.albedo * (.18 + .92*facingWater);
                half3 glass = half3(.15,.33,.40)*(.35+skyReflection*skyReflection)*(visor+.46*metal);
                lit += (suit+glass) * visibleWater * lerp(1.,.16,depth);
                // Direct light still reaches the open knuckles. Seams under the cuff
                // and between the fingers scatter much less reflected lamp light.
                lit *= 1-.18*i.cavity;
                half peak=max(lit.r,max(lit.g,lit.b));
                // In the central cone of another diver's lamp irradiance can rise by
                // orders of magnitude. Compress in pigment space so dark neoprene
                // and pale alloy keep different values even at arm's length.
                half pigment=max(surface.albedo.r,max(surface.albedo.g,surface.albedo.b));
                half knee=.12+.48*sqrt(saturate(pigment));
                half shoulder=.10+.25*sqrt(saturate(pigment))+.11*surface.smoothness;
                half excess=max(peak-knee,0.);
                lit*=min(1.,(knee+shoulder*excess/(shoulder+excess))/max(peak,.001));
                return half4(MixFog(lit,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
