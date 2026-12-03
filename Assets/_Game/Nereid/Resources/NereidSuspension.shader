Shader "RAID/Suspended water fines"
{
    Properties { _FlowGain("Current advection",Range(0,3))=1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+3" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "NereidDiveLamp.hlsl"
            #include "NereidWaterFlow.hlsl"
            #include "NereidWorkLights.hlsl"
            float4 _EyeWake;
            CBUFFER_START(UnityPerMaterial)
                float _Waterline, _Density, _DeepWater, _FlowGain;
            CBUFFER_END
            struct Input { float3 seed:POSITION; float2 corner:TEXCOORD0; float2 size:TEXCOORD1; half4 layer:COLOR; };
            struct Vary { float4 clip:SV_POSITION; float2 corner:TEXCOORD0; half4 light:TEXCOORD1; half4 layer:TEXCOORD2; };
            Vary vert(Input v)
            {
                float t = _Time.y;
                float phase = dot(v.seed,float3(13.2,29.3,17.7));
                // Suspended matter hangs and drifts sideways with the water; it does not fall.
                float3 drift = float3(.016+.022*sin(phase),.010*sin(phase*.7),.014*cos(phase*2.9));
                drift+=_DeepWater*float3(.026,-.015,.017);
                float3 origin = TransformObjectToWorld(float3(0,0,0));
                float extent = max(1.,v.size.y);
                // Every layer rides the same slow current field, so fines, plankton and
                // distant haze share a direction without moving in lockstep.
                float3 flow = NereidFlowAt(origin+(v.seed-.5)*extent);
                drift=(drift+flow*_FlowGain)*max(.05,v.layer.b);
                // Wrap a world-stationary field around the moving mask; specks do not follow camera turns.
                float3 q = frac(v.seed+(drift*t+.10*sin(t*.29+v.seed*31)-origin)/extent+.5)-.5;
                float3 p = origin+q*extent;
                // Bow wave of the diver's stroke: fines in front of the mask slide aside
                // around the swim line, strongest within a metre and a half.
                float3 eyeWS = GetCameraPositionWS();
                float swim = length(_EyeWake.xyz);
                if (swim > .05)
                {
                    float3 heading = _EyeWake.xyz / swim;
                    float3 rel = p - eyeWS;
                    float along = dot(rel, heading);
                    float3 aside = rel - heading * along;
                    float near = exp(-dot(aside, aside) * 1.6) * smoothstep(-.4, .5, along) * (1. - smoothstep(1.5, 3.5, along));
                    p += normalize(aside + float3(.0003, .0002, .0001)) * near * min(swim, 2.5) * .22 * v.layer.y;
                }
                float dist = distance(GetCameraPositionWS(),p);
                float weight = 1-smoothstep(.38,.5,max(max(abs(q.x),abs(q.y)),abs(q.z)));
                // Near layer keeps parallax and fades before touching the lens; the far
                // layer dissolves into density instead of reading as a snowfield.
                weight *= smoothstep(v.layer.a*.45,max(v.layer.a,.05),dist);
                weight *= 1-smoothstep(extent*.60,extent*.92,dist);
                weight *= step(p.y,_Waterline)*smoothstep(-.035,.035,_Density-v.seed.z)*v.layer.x;
                // Density is uneven: dense drifts and near-empty water instead of a field of dots.
                float clump=sin(dot(p,float3(.17,.11,.13))+t*.05)*sin(dot(p,float3(-.12,.09,.15))-t*.035);
                weight*=lerp(.22,1.,saturate(.58+.72*clump));
                // Open-water fines sit back (x.8); inside the helmet and hull cones they read x1.5 brighter.
                // Motes scatter more than the column around them: they read as lit
                // organic matter, never as slightly darker water or as bright snow.
                float3 light = lerp(float3(.30,.36,.29),float3(.08,.13,.16),_DeepWater);
                light+=NereidBeam(p)*lerp(float3(.345,.42,.285),float3(.36,.585,.72),_DeepWater);
                UNITY_BRANCH if (NereidInWorkLightRange(p))
                {
                    [unroll] for(int j=0;j<NEREID_WORK_LIGHT_COUNT;j++)
                    {
                        float4 source = _NereidWorkLightPositions[j], axis = _NereidWorkLightDirections[j], lamp = _NereidWorkLightRadiance[j];
                        float3 ray=p-source.xyz; float sq=max(dot(ray,ray),.001);
                        float cone=saturate((dot(axis.xyz,ray*rsqrt(sq))-axis.w)*lamp.w);
                        float falloff=saturate(1.-sq*source.w);
                        light+=lamp.rgb*(.195*cone*cone*falloff*falloff/max(8.,sq));
                    }
                }
                // Only the near and mid layers catch the lamps; the far haze stays ambient.
                light*=lerp(.28,1.,v.layer.y)*lerp(.74,1.06,v.seed.x);
                // Rift plankton: a few motes in the deep water flash cold cyan on their
                // own slow rhythm. Rare and brief, so the dark keeps its weight.
                float living=_DeepWater*step(.935,frac(v.seed.x*37.1+v.seed.z*11.3))*v.layer.y;
                float flash=pow(saturate(sin(t*(.31+.37*v.seed.z)+phase*3.1)),10.);
                light+=living*flash*float3(.10,.62,.70)*3.2;
                weight=max(weight,weight*living*flash*3.);
                float3 view = TransformWorldToView(p);
                // Keep distant lit debris subpixel with a faint, anti-aliased footprint.
                float radius = max(v.size.x*lerp(.68,.91,v.seed.x),dist/_ScreenParams.y*.62)*(1.+living*flash*1.6);
                float angle=phase*.72+t*.21;
                // Low seeds become thin filaments, high seeds soft flecks.
                float2 flake=v.corner*float2(1,lerp(.18,1.35,v.seed.y*v.seed.y));
                float2 turn=float2(cos(angle),sin(angle));
                view.xy += float2(dot(flake,float2(turn.x,-turn.y)),dot(flake,turn.yx))*radius;
                Vary o; o.clip = mul(UNITY_MATRIX_P,float4(view,1));
                o.corner=v.corner; o.layer=v.layer; o.light=half4(min(light,2.0),weight*(.30+.30*v.seed.y)); return o;
            }
            half4 frag(Vary i):SV_Target
            {
                float rr=dot(i.corner,i.corner);
                // Soft silhouette with a brighter centre, so one mote has body instead
                // of a flat translucent stamp.
                float core=1-smoothstep(.05,.85,rr);
                return half4(i.light.rgb*(.88+.50*core),i.light.a*(1-smoothstep(.12,1.,rr)));
            }
            ENDHLSL
        }
    }
}
