Shader "RAID/VFX/Fishing Displaced Water"
{
    Properties {}
    SubShader
    {
        // Before translucent particles and the line. Only the already-rendered opaque world is refracted.
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-80" "RenderType"="Transparent" }
        Pass
        {
            Cull Front ZTest Always ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"

            float _RaidHideFishingOptics, _RaidHideFishingCurrent;
            float4 _WakeCenter[20], _WakeAcross[20], _WakeUp[20], _WakeHeading[20], _WakeFlow[20];
            struct Attributes { float3 proxy:POSITION; float2 slot:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; nointerpolation uint slot:TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                uint k=(uint)(v.slot.x+.5);
                o.slot=k;
                o.positionWS=_WakeCenter[k].xyz+_WakeAcross[k].xyz*v.proxy.x+_WakeUp[k].xyz*v.proxy.y+_WakeHeading[k].xyz*v.proxy.z;
                o.positionCS=TransformWorldToHClip(o.positionWS);
                if (max(_WakeFlow[k].x,_WakeFlow[k].w)<=0) o.positionCS=float4(-2,-2,0,1);
                return o;
            }

            float3 IntoVolume(float3 v,float4 x,float4 y,float4 z)
            {
                return float3(dot(v,x.xyz)*x.w,dot(v,y.xyz)*y.w,dot(v,z.xyz)*z.w);
            }

            // Two uneven strands of entrained seawater curve through depth. Their cross-sections
            // rotate as they travel, so crossing the wake from the side reveals a different volume.
            float2 WaterColumn(float3 p,float age,float seed,float shape)
            {
                float along=p.z;
                float turn=along*3.25-age*4.4+seed;
                float2 coil=float2(cos(turn),sin(turn));
                float2 drift=float2(.13*sin(along*3.2-age*3.9+seed),.13*sin(along*3.6+age*2.7+seed*.7));
                float fan=shape>2.5 ? .16*along : 0;
                float2 path=(.27+fan)*coil+float2(.10,.04);
                float2 a=p.xy-drift-path;
                float2 b=p.xy-drift+path*.87;
                float narrow=lerp(24.,13.,saturate(age));
                // A fast narrow core travels inside a slower, broader body of displaced water.
                float core=exp2(-narrow*(dot(a,a)+3.*pow(abs(dot(a,coil)),2)));
                float flank=exp2(-17.*(dot(b,b)+2.2*pow(abs(dot(b,coil)),2)));
                float grains=.69+.31*sin(12.*along-9.*age+seed+2.7*dot(p.xy,coil));
                float head=1-smoothstep(.53,1.,abs(along));
                return float2(core*grains,flank*(shape<1.5?.27:.82))*head;
            }

            half4 Frag(Varyings i):SV_Target
            {
                uint k=i.slot;
                float4 c=_WakeCenter[k], x=_WakeAcross[k], y=_WakeUp[k], z=_WakeHeading[k], flow=_WakeFlow[k];
                float3 ray=normalize(i.positionWS-GetCameraPositionWS());
                float3 q=IntoVolume(GetCameraPositionWS()-c.xyz,x,y,z);
                float3 d=IntoVolume(ray,x,y,z);
                float aa=dot(d,d), b=dot(q,d), disc=b*b-aa*(dot(q,q)-1);
                clip(disc-1e-5);
                float chord=sqrt(max(0,disc));
                float enter=max(0,(-b-chord)/aa), leave=(-b+chord)/aa;
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                float forward=max(.001,-mul((float3x3)UNITY_MATRIX_V,ray).z);
                float wall=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
                leave=min(leave,wall/forward);
                clip(leave-enter-.002);
                float mid=(enter+leave)*.5;
                float3 p=q+d*mid;
                float t=c.w, seed=flow.y;
                // A travelling pressure front rolls over two counter-rotating cores. Their
                // centres wander along the stroke so the wake also reads from above and behind.
                float2 drift=float2(.13*sin(3.2*p.z-3.9*t+seed),.13*sin(p.z*3.6+2.7*t+seed*.7));
                float2 a=p.xy-drift-float2(.32,.12);
                float2 other=p.xy-drift+float2(.29,.10);
                float2 roll=float2(-a.y,a.x)*exp2(-5.5*dot(a,a))
                    -float2(-other.y,other.x)*exp2(-5.2*dot(other,other));
                // A sheds a narrow laminar slip, B a rolling pair, C spreads the pair into a broad fan.
                if (flow.z<1.5) roll=lerp(float2(.46*p.x,-.22*p.y),roll,.32);
                if (flow.z>2.5) roll+=float2(.56*p.x,-.18*p.y)*(1-saturate(p.z*p.z));
                float front=p.z-lerp(-.54,.52,t)+.32*dot(p.xy,p.xy)+.1*sin(p.x*3+seed);
                float pressure=front*exp2(-10*front*front);
                float envelope=(1-smoothstep(.22,1,dot(p,p)))*saturate((leave-enter)*sqrt(aa)*.78);
                float gain=smoothstep(0,.10,t)*(1-smoothstep(.35,1,t));
                float3 bendWS=(normalize(x.xyz)*(roll.x*2.5+p.x*pressure)+normalize(y.xyz)*(roll.y*2.5+p.y*pressure)
                             + normalize(z.xyz)*pressure*2.5)*flow.x*envelope*gain;
                bendWS*=lerp(1.,1.58,smoothstep(4.,12.,mid));
                float3 bendVS=mul((float3x3)UNITY_MATRIX_V,bendWS);
                float2 offset=bendVS.xy*float2(UNITY_MATRIX_P._m00,UNITY_MATRIX_P._m11)*.5/max(.65,mid*forward);
                #if UNITY_UV_STARTS_AT_TOP
                    offset.y*=-1;
                #endif
                float px=length(offset*_ScaledScreenParams.xy);
                offset*=min(1,(_ScaledScreenParams.y*.029)/max(.001,px));
                float2 dest=clamp(uv+offset*(1-_RaidHideFishingOptics),.001,.999);
                float movedDepth=LinearEyeDepth(SampleSceneDepth(dest),_ZBufferParams);
                float behind=smoothstep(-.01,.10,movedDepth-enter*forward);
                float optical=smoothstep(.12,1.25,px)*envelope*gain*behind*(1-_RaidHideFishingOptics);

                // Integrate only the part of the moving column visible in front of the opaque world.
                // These are samples of the same local volume as the deflection; nothing faces the camera.
                float2 density=0;
                if (_RaidHideFishingCurrent<.5 && flow.w>0)
                {
                    [unroll] for (int j=0;j<5;++j)
                        density+=WaterColumn(q+d*lerp(enter,leave,(j+.5)*.2),t,seed,flow.z);
                    density*=.20*saturate((leave-enter)*sqrt(aa)*.85)*gain;
                }
                float scatter=saturate((density.x+density.y)*flow.w*1.33);
                float alpha=optical+scatter*(1-optical);
                clip(alpha-.002);
                half3 scene=SampleSceneColor(dest);
                float lighting=saturate(.24+.26*normalize(y.xyz).y+.50*saturate(NereidBeam(GetCameraPositionWS()+ray*mid)));
                float bright=density.x/max(.001,density.x+density.y);
                // Transmitted light on the compressed side and colder water in the returning eddy.
                half3 water=scene*lerp(.57,.79,bright)+lerp(half3(.012,.045,.052),half3(.10,.23,.235),
                    saturate(bright*(.65+.35*lighting)+.18*lighting));
                return half4((scene*optical*(1-scatter)+water*scatter)/alpha,alpha);
            }
            ENDHLSL
        }
    }
}
