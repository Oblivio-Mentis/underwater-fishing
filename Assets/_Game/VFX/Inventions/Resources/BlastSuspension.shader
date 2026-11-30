Shader "RAID/Water/Blast suspension"
{
    Properties
    {
        _Plume("Age, seed, density, sediment",Vector)=(1,0,1,0)
        _WaterColor("Suspended water",Color)=(.09,.185,.185,1)
        _SiltColor("Disturbed bottom",Color)=(.215,.205,.131,1)
        _Bed("Seabed elevation",Float)=-100
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+18" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Front ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../../../Nereid/Resources/NereidDiveLamp.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Plume,_WaterColor,_SiltColor;
            float _Bed;
            CBUFFER_END

            struct Varyings { float4 position:SV_POSITION; float3 world:TEXCOORD0; };
            Varyings Vert(float3 pos:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(pos);
                o.position=TransformWorldToHClip(o.world);
                return o;
            }

            float Hash(float3 p)
            {
                p=frac(p*.1031);
                p+=dot(p,p.yzx+33.33);
                return frac((p.x+p.y)*p.z);
            }
            float Noise(float3 p)
            {
                float3 k=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(lerp(Hash(k),Hash(k+float3(1,0,0)),f.x),
                                 lerp(Hash(k+float3(0,1,0)),Hash(k+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(Hash(k+float3(0,0,1)),Hash(k+float3(1,0,1)),f.x),
                                 lerp(Hash(k+float3(0,1,1)),Hash(k+1),f.x),f.y),f.z);
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 eye=GetCameraPositionWS(), ray=SafeNormalize(i.world-eye);
                float3 start=TransformWorldToObject(eye), dir=TransformWorldToObjectDir(ray,false);
                float a=dot(dir,dir), b=dot(start,dir), disc=b*b-a*(dot(start,start)-1);
                if(disc<=0 || _Plume.z<.004)return 0;
                float first=max(0,(-b-sqrt(disc))/a), last=(-b+sqrt(disc))/a;
                if(min(_CameraDepthTexture_TexelSize.z,_CameraDepthTexture_TexelSize.w)>1)
                {
                    float z=SampleSceneDepth(GetNormalizedScreenSpaceUV(i.position));
                    last=min(last,LinearEyeDepth(z,_ZBufferParams)/max(.001,-TransformWorldToViewDir(ray,false).z));
                }
                if(last<=first)return 0;
                float stride=(last-first)/9, trans=1;
                float3 photons=0;
                float age=_Plume.x, seed=_Plume.y;
                float beamNear=saturate(NereidBeam(eye+ray*lerp(first,last,.16))*.85);
                float beamFar=saturate(NereidBeam(eye+ray*lerp(first,last,.76))*.85);
                [loop] for(int j=0;j<9;j++)
                {
                    float distance=first+(j+.5)*stride;
                    float3 p=start+dir*distance;
                    float3 flow=p*3.3+float3(seed, -age*.17,age*.061);
                    flow.xz+=float2(sin(p.y*4+age*.22),cos(p.y*3.6+seed))*(.16+.31*abs(p.y));
                    float curl=Noise(flow);
                    float billow=Noise(flow*2.08+curl*1.9);
                    float radius=length(p);
                    float body=smoothstep(0,.38, .83-radius+(curl-.51)*.75+(billow-.5)*.26);
                    float floorGap=eye.y+ray.y*distance-_Bed;
                    float grit=_Plume.w*(1-smoothstep(.4,5,floorGap));
                    float crest=smoothstep(.39,.71,billow+.13*sin(flow.y+curl*5));
                    float skirt=grit*(1-smoothstep(.30,1.7,floorGap))*
                        smoothstep(.18,.5,radius)*(1-smoothstep(.70,.99,radius));
                    float veil=(body*(.23+curl*.53+crest*.54)+skirt*.8)*smoothstep(-.18,.25,floorGap);
                    float opacity=1-exp2(-stride*veil*_Plume.z*(.91+grit*.92));
                    float light=saturate(.38+p.y*.38+crest*.52);
                    float lamp=lerp(beamNear,beamFar,j*.125);
                    float3 tint=lerp(_WaterColor.rgb,_SiltColor.rgb,grit);
                    float3 scatter=lerp(float3(.135,.31,.32),float3(.36,.32,.185),grit);
                    photons+=trans*opacity*(tint*(.65+light*.93)+scatter*(.12+.62*lamp)*(.35+.65*crest));
                    trans*=1-opacity;
                    if(trans<.025)break;
                }
                return half4(photons/max(.0001,1-trans),1-trans);
            }
            ENDHLSL
        }
    }
}
