Shader "RAID/Nereid Reef"
{
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _Glow("Bioluminescence",Range(0,3))=0
        _PredatorEye("Predator eye",Float)=0
        _Hide("Wet hide",Range(0,1))=0
        _BasaltLayers("Basalt layers",Range(0,1))=0
        [HDR] _CoralTipLight("Fluorescence of violet coral tips",Color)=(0,0,0,1)
        _ReefRelief("Crown to crevice contrast", Range(0,1))=0
        _Sand("Current-washed sand",Float)=0
        [HideInInspector] _GeneratedShelf("Procedural shelf",Float)=0
        [HideInInspector] _CoastRangeGroup("Reef draw group",Float)=0
        _SandLightWaves("Surface light on sand",Range(0,2))=0
        [HideInInspector] _EelgrassCurrent("Authored eelgrass flex", Float)=0
        _Rift("Abyssal strata",Float)=0
        _StoneArch("Exposed limestone fractures",Float)=0
        _Wreck("Oxidized hull finish",Float)=0
        _WreckDirection("Wreck length",Vector)=(0,0,1,0)
        _WreckLampOrigin("First worklight",Vector)=(0,0,0,0)
        _PigmentLightCap("Matte pigment light cap",Float)=0
        [HideInInspector] _RaidPromotion("Raid swimmer appearing", Range(0,1))=1
        [HideInInspector] _EncounterClearance("First-person clearance",Float)=0
        [HideInInspector] _RemoraJaw("Remora jaw and length",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraForward("Remora body direction",Vector)=(0,0,0,0)
        [HideInInspector] _RemoraPull("Remora pull displacement",Vector)=(0,0,0,0)
        [HideInInspector] _PredatorFinish("Predator wet pigment",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Cull Off
        HLSLINCLUDE
        #include "NereidWaterFlow.hlsl"
        float2 EelgrassLean(float3 positionWS, float bladePhase, float seconds)
        {
            float t = seconds * .78;
            float2 heading = NereidFlowAt(positionWS).xz;
            heading *= rsqrt(max(dot(heading, heading), .0001));
            float2 side = float2(-heading.y, heading.x);
            float swell = sin(t * .57 + dot(positionWS.xz, float2(.13, .081)));
            float recoil = sin(t * .86 + bladePhase + dot(positionWS.xz, float2(.08, .11)));
            return heading * (.086 * swell + .027 * recoil) + side * (.033 * recoil);
        }
        ENDHLSL
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Materials/FacetNormal.hlsl"
            #include "Assets/_Game/Threats/Resources/RemoraStretch.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _CoralTipLight;
            float _CoastRangeGroup, _SandLightWaves, _EelgrassCurrent;
            float _Glow, _PredatorEye, _Hide, _BasaltLayers, _ReefRelief, _GeneratedShelf, _Sand, _Rift, _PigmentLightCap, _StoneArch, _Wreck, _EncounterClearance, _RaidPromotion;
            float4 _WreckDirection, _WreckLampOrigin;
            float4 _RemoraJaw, _RemoraForward, _RemoraPull, _PredatorFinish;
            CBUFFER_END
            #include "NereidDiveLamp.hlsl"
            #include "NereidWaterColumn.hlsl"
            #include "NereidCaustics.hlsl"
            #include "NereidSunOpenings.hlsl"
            // Squared-distance extinction, diffuse skylight and work-light attenuation at this depth.
            float3 _NereidReefClarity;
            // This large generated terrain is shared by both Forward renderers. Read the
            // actual spot lights so distant per-object light selection cannot move their footprints.
            #include "NereidWorkLights.hlsl"
            float _NereidWorkLightSandReturn;
            half3 HullIrradiance(float3 position,half3 n)
            {
                float3 total=0, floorReturn=0;
                float sediment=_Sand*(1.-_Rift)*_NereidWorkLightSandReturn*smoothstep(.08,.83,n.y);
                UNITY_BRANCH if (NereidInWorkLightRange(position))
                {
                    [unroll] for(int j=0;j<NEREID_WORK_LIGHT_COUNT;j++)
                    {
                        float4 source=_NereidWorkLightPositions[j], axis=_NereidWorkLightDirections[j], lamp=_NereidWorkLightRadiance[j];
                        float3 ray=position-source.xyz;
                        float squared=max(dot(ray,ray),.01);
                        float fraction=squared*source.w;
                        if(source.w<=0. || fraction>=1.)continue;
                        float3 dir=ray*rsqrt(squared);
                        float spot=saturate((dot(axis.xyz,dir)-axis.w)*lamp.w);
                        float falloff=saturate(1-fraction*fraction);
                        float incidence=saturate(dot(n,-dir));
                        float3 flux=lamp.rgb*falloff*falloff;
                        total+=flux*(spot*spot*incidence/max(4.,squared));
                        if(sediment>0. && axis.y<-.6 && ray.y<-1.)
                        {
                            // Project this fixture onto the local bed elevation. Light returned by
                            // the lit sediment wraps onto nearby slopes even when they face away.
                            float height=-ray.y;
                            float2 fromPool=ray.xz-axis.xz*(height/-axis.y);
                            float radius=4.+height*.96;
                            float kernel=rcp(1.+dot(fromPool,fromPool)/(radius*radius));
                            floorReturn+=flux*(kernel*kernel/(max(49.,height*height)+36.));
                        }
                    }
                }
                // Keep the clean direct highlights in the centre of each beam.
                return max(total,floorReturn*sediment);
            }
            struct Input {float3 pos:POSITION;float3 norm:NORMAL;half4 color:COLOR;float2 bladeFlex:TEXCOORD3;};
            struct Vary {float4 clip:SV_POSITION;float3 pos:TEXCOORD0;half4 norm:TEXCOORD1;half4 color:COLOR;float3 local:TEXCOORD2;};
            Vary vert(Input v)
            {
                Vary o;o.pos=StretchRemora(TransformObjectToWorld(v.pos),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
                o.norm=half4(TransformObjectToWorldNormal(v.norm),v.color.a);
                // Only the leaf midribs and tips carry a bend weight. Co-batched gravel,
                // holdfasts and coral keep their authored positions.
                UNITY_BRANCH if (_EelgrassCurrent > .5 && v.bladeFlex.x > 0)
                {
                    float2 lean = EelgrassLean(o.pos, v.bladeFlex.y, _Time.y);
                    o.pos.xz += lean * v.bladeFlex.x;
                    o.norm.xyz = normalize(o.norm.xyz - half3(lean.x, 0, lean.y) * o.norm.y * v.bladeFlex.x);
                }
                o.clip=TransformWorldToHClip(o.pos);
                o.color=v.color;
                // These fan meshes have an authored pigment gradient along each branch.
                // Bright violet is confined to terminal buds. Fittings and other pigments stay dark.
                o.color.a=smoothstep(.35,.443,v.color.b)*smoothstep(.03,.074,v.color.b-v.color.r)
                    *smoothstep(.08,.15,v.color.b-v.color.g);
                o.local=v.pos;return o;
            }
            float2 jitter(float2 v)
            {
                float3 p=frac(v.xyx*float3(.1031,.1030,.0973));p+=dot(p,p.yzx+32.33);
                return frac((p.xx+p.yz)*p.zy);
            }
            float ReefNoise(float2 p)
            {
                float2 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(jitter(i).x,jitter(i+float2(1,0)).x,f.x),lerp(jitter(i+float2(0,1)).x,jitter(i+1).x,f.x),f.y);
            }
            half caustic(float2 p,float time)
            {
                // Crossing swells intermittently focus short ripples inside a broader pool of light.
                // Subpixel waves disappear rather than leaving a high-contrast traced network.
                float2 q=p+.32*sin(p.yx*.81+float2(time*.29,-time*.23));
                float phase=dot(q,float2(2.28,1.45))+.51*sin(q.y*1.42)+time*.62;
                float crossPhase=dot(q,float2(-1.06,2.52))+.62*sin(q.x*1.27)-time*.41;
                float focus=smoothstep(-.20,.86,sin(crossPhase));
                float fold=smoothstep(.22,.96,cos(phase));
                float resolved=1.-smoothstep(.38,1.8,fwidth(phase));
                return (.25+.75*fold)*focus*resolved;
            }
            half4 frag(Vary i):SV_Target
            {
                float time=_Time.y*.36;
                float2 projected=i.pos.xz+float2(-.28,.24)*i.pos.y;
                half field=ReefNoise(projected*.103+float2(time*.045,0));
                half litPool=smoothstep(.31,.83,field)*smoothstep(.22,.74,ReefNoise(projected*.23+field*1.86));
                half3 facet = FacetNormalWS(i.pos, i.norm.xyz);
                half3 smoothN = SafeNormalize(i.norm.xyz);
                // Only loose sediment gets soft shading. Exposed steep faces retain the
                // limestone planes; small foliage uses the curves of its authored mesh.
                half terraceSand = _GeneratedShelf * (1.-_Rift) * i.norm.w;
                half looseSand = _Sand * max(smoothstep(.44h, .83h, smoothN.y), terraceSand);
                half organic = max(_Hide * .76h, 1.0h - saturate(abs(_CoastRangeGroup - 1.0h)));
                half3 n = SafeNormalize(lerp(facet, smoothN, max(looseSand, organic)));
                float3 eye=GetCameraPositionWS();
                float3 toSurface=i.pos-eye;
                float d=max(.01,length(toSurface));
                if (_CoastRangeGroup>.5)
                    NereidRangeClip(d,_CoastRangeGroup<1.5 ? _NereidCoastRanges.x : _NereidCoastRanges.y,i.clip.xy);
                if(_RaidPromotion<.9999 || _EncounterClearance>.01)
                {
                    float keep=_EncounterClearance>.01?smoothstep(_EncounterClearance*.70,_EncounterClearance,d):1;
                    float pattern=frac(52.9829189*frac(dot(floor(i.clip.xy),float2(.06711056,.00583715))));
                    clip(min(keep,_RaidPromotion)-pattern-.001);
                }
                float3 view=toSurface/d;
                // Rift basalt and anything standing in Depth II water loses the surface key
                // (sun direction, shadowed shafts, wet gloss). A weak wrap from above keeps forms round.
                half rift=max(step(.5,_Rift),NereidDeepWater(_NereidReefClarity.x));
                Light key=GetMainLight(TransformWorldToShadowCoord(i.pos));
                half daylight=lerp(1,.18,_NereidWaterLight.y);
                half sunlit=saturate(key.shadowAttenuation)*daylight;
                float2 sunFoot=NereidSunFoot(i.pos);
                half patch=NereidOpening(sunFoot)*(1-rift)*daylight;
                half shaft=smoothstep(.03,.83,n.y)*sunlit*(1-rift);
                half sun=saturate(dot(n,normalize(half3(-.49,.84,-.21))));
                half wrap=saturate(n.y*.5+.5);
                half skyAccess=lerp(.53,1.,sunlit);
                half light=lerp(.32+.23*wrap+.52*sun*skyAccess+.12*saturate(dot(n,key.direction))*sunlit,
                    .40+.36*wrap*wrap,rift);
                light*=lerp(1,.60,_NereidWaterLight.y);
                // Directional colour reflected from the surface. Under ledges only the
                // grazing blue light remains; the lamp still reaches into these shadows.
                half edgeLight=saturate(sun*skyAccess+patch*.34);
                half3 reefFill=lerp(half3(.50,.72,.84),half3(1.02,1.06,1.05),edgeLight);
                half3 base=i.color.rgb*_Tint.rgb;
                if (_Rift > .5)
                {
                    half3 cool=NereidLuminance(base)*half3(.63,1.08,1.25);
                    base=lerp(base,cool,.32);
                }
                else if (_BasaltLayers > .5)
                {
                    half crown=saturate(n.y*.65+.25);
                    base=lerp(half3(.082,.106,.12),half3(.177,.199,.206),crown);
                }
                if(_StoneArch>.5)
                {
                    // Chalk collects on exposed facets. Keep the cut-through dark
                    // and warm the crown so the arch reads across the fishing lane.
                    half crown=smoothstep(-.18,.8,n.y);
                    base*=lerp(half3(.62,.88,.96),half3(1.32,1.26,.93),crown);
                }
                if(_Sand>.5 && rift<.5)
                {
                    base*=lerp(half3(.86,.95,.98),half3(1.08,1.08,1.02),field);
                    // Broad curved sand waves taper out against stone and into the lee.
                    // The frequency is metric and filtered, so the floor stays quiet at a distance.
                    float2 shore=(i.pos.xz-float2(35,-38))*float2(.115,.095);
                    float mobileSand = smoothstep(.27,.69,field+.13*sin(i.pos.z*.11+i.pos.x*.08));
                    float sandBank=lerp(exp2(-dot(shore,shore)), .40+.60*mobileSand, _GeneratedShelf)*smoothstep(.73,.97,n.y);
                    float phase=dot(i.pos.xz,float2(2.1,-3.9))+2.72*sin(i.pos.z*.24+i.pos.x*.18)+1.12*sin(i.pos.x*.38);
                    float wave=sin(phase+.25*sin(phase));
                    float detail=1-smoothstep(.17,1.0,fwidth(phase));
                    float ridge=smoothstep(.30,.94,wave);
                    float ripplePatch=smoothstep(.18,.69,field+.15*sin(i.pos.z*.49));
                    base*=1+(ridge*.098-.045)*detail*sandBank*ripplePatch;
                    float2 lee=(i.pos.xz-float2(46,-56))*float2(.15,.11);
                    float shelter=exp2(-dot(lee,lee))*(1-_GeneratedShelf);
                    litPool=saturate(.28*litPool+.82*patch);
                    litPool*=1-.78*shelter;
                    // Baked shelter beneath the cantilever adds occlusion even when distant
                    // cascades stop sampling the overhang. The diver lamp still lights this sand.
                    float2 recess=(i.pos.xz-float2(40.5,-57.7))*float2(.36,.22);
                    float occlusion=(1-_GeneratedShelf)*exp2(-dot(recess,recess))*(1-smoothstep(-16,-12,i.pos.y));
                    light*=1-.69*occlusion;
                    litPool*=1-.87*occlusion;
                }
                if (_GeneratedShelf>.5)
                {
                    // Outcrops and canyon walls expose the same inclined beds. Soft partings
                    // weather into shadowed seams; discontinuities keep the stone from looking striped.
                    half exposed=1-smoothstep(.42,.89,n.y);
                    float2 face=i.pos.xz*.19 + i.pos.y*float2(.075,-.094);
                    float lens=ReefNoise(face);
                    float bedding=(i.pos.y-.086*i.pos.x+.054*i.pos.z)*.36
                        + .59*field + .23*lens + .58*sin(i.pos.y*.31+field*3);
                    float seamWidth=max(.045,fwidth(bedding)*1.25);
                    float parting=(1-smoothstep(seamWidth,seamWidth+.105,abs(frac(bedding+.5)-.5)))
                        *smoothstep(.23,.72,lens+.16*field);
                    float ledge=smoothstep(.10,.34,frac(bedding))*(1-smoothstep(.40,.81,frac(bedding)));
                    float joint=1-smoothstep(.018,.11,abs(frac(dot(i.pos.xz,float2(.135,-.114))+bedding*.074+.40*lens)-.5));
                    float readable=1-smoothstep(.11,.38,fwidth(bedding));
                    base*=1+exposed*readable*((.13*ledge-.32*parting)*smoothstep(.19,.73,lens+.28*field)
                        -.14*joint*smoothstep(.43,.75,lens));
                    base=lerp(base,base*half3(1.13,1.08,.91),exposed*ledge*field);
                }
                if(_Wreck>.5) base=lerp(base*.84,half3(.112,.138,.146),.28);
                half wet=saturate(dot(reflect(-normalize(half3(-.49,.84,-.21)),n),-view))*(1-rift);
                half3 rgb=base*(light*lerp(1.,reefFill,_ReefRelief)+_Glow)
                    +base*half3(.66,.58,.42)*litPool*shaft;
                rgb*=lerp(half3(.93,.96,1.02),half3(1.07,1.03,.95),sun*skyAccess*(1-rift));
                // A cool top light so needle crowns and terrace edges keep a silhouette in the rift.
                rgb+=half3(.019,.056,.070)*saturate(n.y)*saturate(n.y)*.90*rift;
                if(_Rift<.5)
                {
                    // The same refracted net as on the hull, cast from the swell above.
                    // It only reaches the shelf while the sun is strong, so dusk, night
                    // and the raid's blackout leave the sand without a moving light net.
                    half sunPower=smoothstep(.10,.55,NereidLuminance(key.color))*daylight;
                    if (_SandLightWaves > 0)
                    {
                        half shelf = smoothstep(-78.,-26.,i.pos.y) * smoothstep(.60,.91,n.y);
                        half skylight = smoothstep(.025,.16,NereidLuminance(key.color))
                            * saturate(1.-_NereidWaterLight.y) * key.shadowAttenuation;
                        half waves = caustic(projected*float2(.87,1.21),time);
                        rgb += base * half3(.40,.43,.38) * waves * shelf * skylight
                            * smoothstep(.20,.80,max(litPool,field)) * _SandLightWaves * (1.-smoothstep(25.,57.,d));
                    }
                    if (patch*_NereidGardenSunlight>.006 && (_GeneratedShelf<.5 || _Sand<.5))
                        rgb+=base*half3(.94,1.14,.86)*NereidSunFolds(sunFoot,_Time.y)*patch*shaft*sunPower*_NereidGardenSunlight;
                    half reach=lerp(smoothstep(-30.,-12.,i.pos.y),smoothstep(-52.,-17.,i.pos.y),_GeneratedShelf)*sunPower*(1-smoothstep(38.,70.,d));
                    // Sand and pale stone show it clearly, dark rock and hides more faintly;
                    // the old surface pools now only vary its strength across the shelf.
                    half receiver=lerp(lerp(.55,1.,saturate(_Sand+_StoneArch+_BasaltLayers)),.45,saturate(_Hide));
                    half pool=lerp(.55,1.,saturate(litPool+patch));
                    if(reach*shaft>.004 && (_GeneratedShelf<.5 || _Sand<.5))
                        rgb+=base*half3(2.9,2.8,2.15)*NereidCaustics(i.pos,n,_Time.y)*shaft*reach*receiver*pool*saturate(1-.58*NereidBeam(i.pos));
                }
                else
                {
                    // Local colour near the deep fissures. Their surroundings still recede into fog.
                    float2 first=i.pos.xz-float2(41,-46.2);
                    float2 second=i.pos.xz-float2(45.5,-58);
                    float2 third=i.pos.xz-float2(52,-52.2);
                    float distanceToVent=min(dot(first,first),min(dot(second,second),dot(third,third)));
                    half vent=exp2(-distanceToVent*.23)*saturate((-i.pos.y-12.5)*.25);
                    rgb+=half3(.013,.086,.079)*vent*(.45+.55*abs(n.y));
                    float2 lower=i.pos.xz-float2(43,-86),fault=i.pos.xz-float2(48.4,-88.5);
                    float2 crown=i.pos.xz-float2(51,-80),terminal=i.pos.xz-float2(47,-95);
                    float2 gate=i.pos.xz-float2(41.5,-77);
                    half blueGlow=exp2(-min(dot(lower,lower),min(dot(crown,crown),dot(gate,gate)))*.135);
                    half violetGlow=exp2(-min(dot(fault,fault),dot(terminal,terminal))*.21);
                    float2 portVoid=i.pos.xz-float2(-29,-35),foreVent=i.pos.xz-float2(17,30);
                    half portGlow=exp2(-dot(portVoid,portVoid)*.091)*saturate((-i.pos.y-17)*.17);
                    half foreGlow=exp2(-dot(foreVent,foreVent)*.112)*saturate((-i.pos.y-11)*.19);
                    rgb+=half3(.038,.026,.096)*portGlow+half3(.012,.074,.092)*foreGlow;
                    rgb+=(blueGlow*half3(.011,.049,.110)+violetGlow*half3(.072,.020,.093))*
                        saturate((-i.pos.y-21.)*.12)*(.50+.50*abs(n.y));
                }
                if(_Wreck>.5)
                {
                    float3 fromLamp=i.pos-_WreckLampOrigin.xyz;
                    float nearest=4.2*clamp(round(dot(fromLamp,_WreckDirection.xyz)/4.2),0,3);
                    float3 delta=fromLamp-_WreckDirection.xyz*nearest;
                    float warmth=exp2(-dot(delta,delta)*.21);
                    rgb+=warmth*half3(.16,.175,.18)*(.44+.56*abs(n.y));
                }
                rgb+=half3(.02,.044,.05)*pow(max(0.,wet),12.)*key.shadowAttenuation;
                // Wavelength-dependent extinction gives both cliff layers an underwater silhouette.
                float range=max(0,d-4);
                half3 transmit=exp(-range*float3(.031,.019,.014));
                half3 water=half3(.010,.071,.098);
                // The school eclipses the shelf. Local helmet and ship beams are added below.
                half raidAmbient=1.-_NereidWaterLight.z;
                half3 outside=(rgb*transmit+water*(1-transmit))*raidAmbient;
                float pool=NereidBeam(i.pos);
                float face=abs(dot(n,-view));
                float rim=(1.-face)*(1.-face);
                float wrapped=.32+.68*face;
                half3 lit=rgb*_NereidReefClarity.y*raidAmbient+i.color.a*_CoralTipLight.rgb;
                if(_Sand>.5)
                {
                    // Sand under the key compresses towards .75 luminance; it never goes to white.
                    half lum=NereidLuminance(lit);
                    half knee=.55;
                    half shoulder=knee+(.75-knee)*(1-exp2(-(lum-knee)*5.));
                    lit*=lerp(1.,shoulder/max(lum,.001),step(knee,lum));
                }
                // Rough limestone reflects a broad, coloured pool. Keep terraces in the
                // beam distinct at working distance instead of painting a white disc.
                float lampFace=lerp(wrapped,.22+.78*face,_ReefRelief);
                half3 closeColor=lit+pool*lampFace*(base*lerp(1.45,1.16,_ReefRelief)+half3(.014,.024,.025));
                closeColor+=_Hide*pool*rim*half3(.025,.092,.103);
                half3 murk=NereidWaterFade(closeColor,view,d*d,_NereidReefClarity.x);
                half3 workLight=base*HullIrradiance(i.pos,n)*.95;
                if (_Sand>.5 && rift<.5)
                {
                    // Wet sediment keeps its pigment where the four footprints overlap.
                    // Roll only the bright end of the reflected hull light into a soft shoulder.
                    half luminance=NereidLuminance(workLight);
                    half excess=max(0.,luminance-.12);
                    half shoulder=.12+excess/(1.+excess*3.5);
                    workLight*=min(1.,shoulder/max(.001,luminance));
                }
                // The volumetric composite attenuates this camera leg once together with the other opaque surfaces.
                half3 workTransmission=lerp(transmit,exp2(-d*_NereidReefClarity.z*half3(.089,.064,.055)),
                    _NereidTurbidity);
                workTransmission=lerp(workTransmission,half3(1,1,1),_NereidUnified*_NereidTurbidity);
                half glassHaze=_RaidDryHaze*smoothstep(4,23,d);
                half3 result=lerp(outside,murk,max(_NereidTurbidity,glassHaze))+workLight*workTransmission;
                // A close mask lamp should still reveal the companion's shell markings.
                if (_PigmentLightCap>0) result=min(result,base*_PigmentLightCap+.022+rgb*_Wreck*.38);
                if(_PredatorFinish.w>0 && _Hide>.1)
                {
                    float2 skin=i.local.xz+float2(.35,.17)*i.local.y;
                    half flecks=ReefNoise(skin*11+float2(4.1,2));
                    half mottled=ReefNoise(skin*3.7)*.77+flecks*.23;
                    half gloss=pow(saturate(dot(reflect(-normalize(float3(-.28,.88,-.31)),n),-view)),14);
                    half lanternSpec=pow(face,8)*pool;
                    half underlip=smoothstep(-.55,.36,i.local.y);
                    half3 colour=_PredatorFinish.rgb;
                    half3 sheen=colour*(gloss*.16+rim*(.07+underlip*.07)+lanternSpec*.23);
                    half marks=ReefNoise(skin*5.0+_Time.y*float2(.66,.15));
                    half chromatophore=smoothstep(.51,.82,mottled)*(.18+.82*marks);
                    half strength=_PredatorFinish.w*_Hide*exp2(-d*d*.0028);
                    result=result*lerp(1,.89+.22*mottled,strength*.74)+
                        (sheen+colour*chromatophore*(.02+.09*pool))*strength;
                }
                if(_RemoraJaw.w>0)
                {
                    half tension=saturate(length(_RemoraPull.xyz)*_RemoraJaw.w);
                    half aft=saturate(dot(i.pos-_RemoraJaw.xyz,_RemoraForward.xyz)*_RemoraJaw.w);
                    result+=half3(.086,.18,.20)*tension*rim*sin(aft*3.14159)*exp2(-d*d*.006);
                }
                if(_PredatorEye>.5)
                {
                    half iris=lerp(.51,.87,saturate(dot(n,-view)*.6+.4));
                    half air=1-_NereidTurbidity;
                    half visible=max(air,exp2(-d*d*.00085));
                    result=lerp(WaterColumnColor(view,_NereidReefClarity.x)*.55,
                        half3(.74,.034,.027)*iris,visible);
                }
                return half4(result,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode"="DepthOnly"}
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex VertDepth
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Game/Threats/Resources/RemoraStretch.hlsl"
            #include "NereidWaterOptics.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Tint, _CoralTipLight;
            float _CoastRangeGroup, _SandLightWaves, _EelgrassCurrent;
            float _Glow, _PredatorEye, _Hide, _BasaltLayers, _ReefRelief, _GeneratedShelf, _Sand, _Rift, _PigmentLightCap, _StoneArch, _Wreck, _EncounterClearance, _RaidPromotion;
            float4 _WreckDirection, _WreckLampOrigin;
            float4 _RemoraJaw, _RemoraForward, _RemoraPull, _PredatorFinish;
            CBUFFER_END
            struct DepthInput {float3 position:POSITION; float2 bladeFlex:TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct DepthOutput {float4 clip:SV_POSITION; float3 world:TEXCOORD0;};
            DepthOutput VertDepth(DepthInput v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                DepthOutput o;
                o.world=StretchRemora(TransformObjectToWorld(v.position),_RemoraJaw,_RemoraForward.xyz,_RemoraPull.xyz);
                UNITY_BRANCH if (_EelgrassCurrent > .5 && v.bladeFlex.x > 0)
                    o.world.xz += EelgrassLean(o.world, v.bladeFlex.y, _Time.y) * v.bladeFlex.x;
                o.clip=TransformWorldToHClip(o.world);
                return o;
            }
            half FragDepth(DepthOutput i):SV_Target
            {
                if (_CoastRangeGroup>.5)
                    NereidRangeClip(distance(i.world,GetCameraPositionWS()),_CoastRangeGroup<1.5 ? _NereidCoastRanges.x : _NereidCoastRanges.y,i.clip.xy);
                if(_RaidPromotion<.9999 || _EncounterClearance>.01)
                {
                    float d=distance(i.world,GetCameraPositionWS());
                    float keep=_EncounterClearance>.01?smoothstep(_EncounterClearance*.70,_EncounterClearance,d):1;
                    float pattern=frac(52.9829189*frac(dot(floor(i.clip.xy),float2(.06711056,.00583715))));
                    clip(min(keep,_RaidPromotion)-pattern-.001);
                }
                return i.clip.z;
            }
            ENDHLSL
        }
    }
}
