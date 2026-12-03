Shader "RAID/Tall laminaria"
{
    Properties
    {
        _BladeShade("Blade pigment in shade (linear multiplier)", Vector) = (.49,.53,.49,0)
        _BladeTip("Upper blade pigment (linear multiplier)", Vector) = (.73,.77,.70,0)
        _BladeLampGain("Blade reflectance under work lights", Range(0,1)) = .58
        _BladeTransmission("Crown backlighting", Range(0,.5)) = .21
        _FrondSway("Current displacement (m)", Range(0,.65)) = .29
        _CurrentRate("Current speed", Range(.15,2)) = .78
        _TipFlutter("Ripple along blade edges (m)", Range(0,.16)) = .054
        [HideInInspector] _KelpDrawRange("Coast visibility (m)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            Tags {"LightMode"="UniversalForward"}
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "NereidDiveLamp.hlsl"
            #include "NereidWorkLights.hlsl"
            #include "NereidWaterFlow.hlsl"
            #include "NereidWaterColumn.hlsl"
            #include "NereidSunOpenings.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BladeShade, _BladeTip;
                float _BladeTransmission, _BladeLampGain;
                float _KelpDrawRange;
                float _BendRadius, _BendMetres, _FrondSway, _CurrentRate, _TipFlutter;
                float4 _KelpSwimmers[5], _KelpHunter, _KelpHunterForward;
            CBUFFER_END
            float3 _NereidReefClarity;
            struct Input {float3 pos:POSITION; float3 normal:NORMAL; float2 rhythm:TEXCOORD0; float3 midrib:TEXCOORD1; half4 color:COLOR;};
            struct Vary {float4 clip:SV_POSITION; float3 pos:TEXCOORD0; half3 color:COLOR; half3 normal:TEXCOORD1; half crown:TEXCOORD2; half3 hullLight:TEXCOORD3;};
            Vary vert(Input v)
            {
                float3 p=TransformObjectToWorld(v.pos);
                float h=v.color.a;
                float3 center = TransformObjectToWorld(v.midrib);
                float phase=dot(center.xz,float2(.35,.24))+center.y*.54;
                // Authored blades keep a rate and flexibility for their entire length.
                // Older banks with an empty UV0 retain the ambient current.
                float2 rhythm=v.rhythm.x>.01?v.rhythm:float2(1,1);
                float time=_Time.y*_CurrentRate;
                float t=time*rhythm.x;
                float seaState=saturate((_NereidReefClarity.x-.00136)*171);
                float frond=smoothstep(0,.72,h);
                float swell=sin(time*.57+dot(center.xz,float2(.13,.081)));
                float recoil=sin(t*.86+phase*.67-h*2.25);
                float flutter=sin(phase*1.6-t*1.32+h*3.8)*h*h;
                float2 current=(_FrondSway*(float2(.92,.39)*swell+float2(.38,-.29)*recoil)
                    +_TipFlutter*float2(.74,.67)*flutter)*rhythm.y*frond*(1+seaState*.32);
                // The same visual current that carries the suspension leans every bank;
                // each blade keeps its own swell and flutter on top of that drift.
                current+=normalize(NereidFlowAt(center).xz+float2(.0003,.0002))
                    *_FrondSway*(.30+.24*saturate((_NereidFlow.w-.65)/2.5))*rhythm.y*frond*(1+seaState*.32);
                // The edges roll around the midrib as the swell passes; the stalk stays planted.
                float3 bladeOffset=p-center;
                float roll=.26*sin(t*.94+phase+h*5)*frond;
                float2 crossCurrent=normalize(float2(.38,.92));
                p.y+=dot(bladeOffset.xz,crossCurrent)*roll;
                p.xz-=crossCurrent*bladeOffset.y*roll;
                p.xz+=current; center.xz+=current;
                float2 push=0;
                [unroll] for(int i=0;i<5;i++)
                {
                    float3 offset=center-_KelpSwimmers[i].xyz;
                    // A diver-length capsule opens the near side of the bank, tip by tip.
                    offset.y-=clamp(offset.y,-.45,.6);
                    float bend=1-smoothstep(.15,_BendRadius,length(offset));
                    float2 normal=offset.xz+float2(.0007,.0003);
                    push+=normal*rsqrt(max(dot(normal,normal),.000001))*bend*_KelpSwimmers[i].w;
                }
                // The longer caudal wake brushes past after the head. The root remains planted.
                float3 fromHunter=center-_KelpHunter.xyz;
                float along=clamp(dot(fromHunter,_KelpHunterForward.xyz),-2.8,1.05);
                float3 offBody=fromHunter-_KelpHunterForward.xyz*along;
                float wake=(1-smoothstep(.3,2.35,length(offBody)))*_KelpHunter.w;
                float2 flank=offBody.xz+float2(.0004,-.0003);
                push+=flank*rsqrt(max(dot(flank,flank),.000001))*wake*(1.32+.13*sin(_Time.y*3.1+along));
                p.xz+=push*_BendMetres*smoothstep(0,.43,h)/max(1.,length(push));
                Vary o; o.clip=TransformWorldToHClip(p); o.pos=p;
                // Broad pigment gradients follow a blade from its anchored stipe into the light.
                half crown=smoothstep(.16,.93,h);
                half3 tissue=lerp(_BladeShade.rgb,_BladeTip.rgb,crown);
                half3 n=TransformObjectToWorldNormal(v.normal);
                n=normalize(n+half3(-crossCurrent.x*n.y, dot(n.xz,crossCurrent), -crossCurrent.y*n.y)*roll);
                o.normal=n;
                o.crown=crown;
                o.color=v.color.rgb*tissue;
                o.hullLight=o.color*_BladeLampGain*NereidWorkLightDiffuse(p,n,lerp(.14,.55,crown));
                if (_NereidGardenSunlight>.001)
                {
                    float2 foot=NereidSunFoot(p);
                    half opening=NereidOpening(foot);
                    half edge=saturate(length(bladeOffset)*1.8);
                    half skylight=crown*(1.-saturate(_NereidWaterLight.y));
                    half window=opening*NereidSunFolds(foot,_Time.y)*skylight*_NereidGardenSunlight;
                    o.color*=lerp(half3(.67,.89,.93),half3(1.,1.,1.),saturate(.6*crown+opening));
                    o.color+=v.color.rgb*half3(.23,.33,.28)*sqrt(opening)*skylight*edge*_NereidGardenSunlight;
                    o.color+=v.color.rgb*half3(.80,.89,.76)*window*(.21+.53*edge);
                }
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float3 ray=i.pos-GetCameraPositionWS();
                float d=max(.001,length(ray));
                NereidRangeClip(d,_KelpDrawRange,i.clip.xy);
                float glint=NereidBeam(i.pos);
                // A folded blade reflects the mask light differently on each side of its
                // midrib. Roll off the wet highlight when the diver is right on the leaf.
                half3 normal=SafeNormalize(i.normal);
                half3 view=ray/d;
                half3 sky=normalize(half3(-.49,.84,-.21));
                half incidence=abs(dot(normal,sky));
                half through=saturate(dot(view,sky))*i.crown;
                half facing=abs(dot(normal,view));
                half beam=glint/(1.+.42*glint);
                half sheen=(1.-facing)*(1.-facing);
                half daylight=(.46+.47*incidence+_BladeTransmission*through)
                    * (1.-.72*saturate(_NereidWaterLight.z));
                float3 close=i.color*(daylight+_BladeLampGain*beam*(.35+.65*facing))+i.hullLight;
                close+=beam*sheen*half3(.004,.013,.014);
                float extinction=lerp(.00136,_NereidReefClarity.x,_NereidTurbidity);
                return half4(NereidWaterFade(close,ray/d,d*d,extinction),1);
            }
            ENDHLSL
        }
    }
}
