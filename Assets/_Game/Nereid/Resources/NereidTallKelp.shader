Shader "RAID/Tall laminaria"
{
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
            #include "NereidWaterColumn.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _BendRadius, _BendMetres;
                float4 _KelpSwimmers[5], _KelpHunter, _KelpHunterForward;
            CBUFFER_END
            float3 _NereidReefClarity;
            struct Input {float3 pos:POSITION; float3 normal:NORMAL; float3 midrib:TEXCOORD1; half4 color:COLOR;};
            struct Vary {float4 clip:SV_POSITION; float3 pos:TEXCOORD0; half3 color:COLOR;};
            Vary vert(Input v)
            {
                float3 p=TransformObjectToWorld(v.pos);
                float h=v.color.a;
                float3 center = TransformObjectToWorld(v.midrib);
                float phase=dot(center.xz,float2(.35,.24))+center.y*.54;
                float t=_Time.y*.79;
                float seaState=saturate((_NereidReefClarity.x-.00136)*171);
                float frond=smoothstep(0,.65,h);
                float swell=sin(t*.60+dot(center.xz,float2(.16,.09)));
                float flutter=sin(phase*1.7-t*1.23)*h*h;
                float2 current=(float2(.29,.11)*swell+float2(.085,-.10)*sin(t+phase)
                    +float2(.047,.035)*flutter)*frond*(1+seaState*.34);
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
                // Olive laminaria from the palette: the top light is cool, so the blade loses the acid yellow.
                half3 tissue=lerp(half3(.65,.82,.76),half3(1.12,1.19,.86),smoothstep(.16,.9,h));
                o.color=v.color.rgb*tissue*(.76+.38*abs(dot(v.normal,normalize(float3(.45,.78,-.4)))));
                return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float3 ray=i.pos-GetCameraPositionWS();
                float d=max(.001,length(ray));
                float glint=NereidBeam(i.pos);
                float3 close=i.color*(.83+.53*glint)+glint*half3(.013,.022,.009);
                float extinction=lerp(.00136,_NereidReefClarity.x,_NereidTurbidity);
                return half4(NereidWaterFade(close,ray/d,d*d,extinction),1);
            }
            ENDHLSL
        }
    }
}
