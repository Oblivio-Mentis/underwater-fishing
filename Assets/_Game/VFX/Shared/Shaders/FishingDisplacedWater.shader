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

            float _RaidHideFishingOptics, _RaidHideFishingCurrent, _RaidHideSwarmWater;
            float4 _WakeCenter[28], _WakeAcross[28], _WakeUp[28], _WakeHeading[28], _WakeFlow[28];
            struct Attributes { float3 proxy:POSITION; float2 slot:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; nointerpolation uint slot:TEXCOORD1; nointerpolation float grain:TEXCOORD2; half shade:TEXCOORD3; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                uint k=(uint)(v.slot.x+.5);
                o.slot=k;
                o.grain=v.slot.y;
                o.shade=0;
                float3 proxy=v.proxy;
                if (o.grain>.5)
                {
                    // Motions are continuous over the lifetime of one burst. A leading group
                    // rolls outward and a smaller group travels down the returning side.
                    float age=_WakeCenter[k].w, seed=_WakeFlow[k].y, id=o.grain;
                    float noise=frac(id*.618034+seed*.113);
                    float lane=frac(id*.413+seed*.37);
                    float side=lane<.63 ? 1 : -1;
                    float travel=age*(side>0 ? 1.35 : .72)+frac(id*.754+seed*.19)*.82-.22;
                    float z=lerp(-.95,.98,saturate(travel));
                    float angle=z*3.25-age*4.4+seed;
                    float2 orbit=float2(cos(angle),sin(angle));
                    float2 perp=float2(-orbit.y,orbit.x);
                    float radius=.24+.10*noise;
                    float2 center=float2(.13*sin(z*3.2-age*3.9+seed),.13*sin(z*3.6+age*2.7+seed*.7))
                        + side*(radius*orbit+float2(.10,.04)) + perp*((lane-.5)*.21);
                    float3 tangent=normalize(float3(side*perp*radius*3.25,1));
                    float3 right=normalize(cross(float3(0,1,0),tangent));
                    float sz=lerp(.008,.025,noise*noise)*smoothstep(-.05,.12,travel)*(1-smoothstep(.83,1.07,travel));
                    float motion=_WakeFlow[k].z;
                    if(motion>7.5)
                    {
                        // Entrained specks travel round an advecting, tilted loop.
                        float phi=6.283*lane+age*(2.6+noise*.8)+seed;
                        float2 spoke=float2(cos(phi),sin(phi));
                        float r=.58+.10*sin(phi*3+seed)+.12*(noise-.5);
                        center=spoke*r;
                        z=.26*sin(phi+.65)+.18*cos(2*phi+seed)+.18*(noise-.5);
                        tangent=normalize(float3(-spoke.y*r,spoke.x*r,.26*cos(phi+.65)));
                        right=normalize(cross(float3(0,1,0),tangent)+float3(.0001,0,0));
                        sz*=1.42;
                    }
                    else if(motion>3.5)
                    {
                        float phi=6.283*(lane+.24*age)+seed;
                        float2 spoke=float2(cos(phi),sin(phi));
                        float ramp=saturate(travel);
                        if(motion<5.5)
                        {
                            // Sediment rolls sideways off the bow and then up the flanks of the strike.
                            center=spoke*(.18+.56*ramp)*float2(1,.75);
                            z=.48-.76*ramp*ramp+noise*.11;
                            tangent=normalize(float3(spoke,-.8*ramp));
                        }
                        else
                        {
                            float radial=motion<6.5?lerp(.58,.085,ramp):lerp(.10,.43,ramp);
                            center=spoke*radial;
                            tangent=normalize(float3(float2(-spoke.y,spoke.x)*radial,1));
                        }
                        right=normalize(cross(float3(0,1,0),tangent));
                    }
                    proxy=float3(center,z)+sz*(right*v.proxy.x+cross(tangent,right)*v.proxy.y*.68+tangent*v.proxy.z*2.8);
                    o.shade=saturate(.55+.35*v.proxy.y+.15*v.proxy.x);
                }
                o.positionWS=_WakeCenter[k].xyz+_WakeAcross[k].xyz*proxy.x+_WakeUp[k].xyz*proxy.y+_WakeHeading[k].xyz*proxy.z;
                o.positionCS=TransformWorldToHClip(o.positionWS);
                if (max(_WakeFlow[k].x,_WakeFlow[k].w)<=0 || (_WakeFlow[k].z>7.5 && _RaidHideSwarmWater>.5)) o.positionCS=float4(-2,-2,0,1);
                return o;
            }

            float3 IntoVolume(float3 v,float4 x,float4 y,float4 z)
            {
                return float3(dot(v,x.xyz)*x.w,dot(v,y.xyz)*y.w,dot(v,z.xyz)*z.w);
            }

            // A detached vortex ring tilts with the stroke. Its returning side is
            // displaced downstream, so it reads as a turning volume from every angle.
            float3 TailColumn(float3 p,float age,float seed)
            {
                float radial=length(p.xy);
                float2 spoke=p.xy/max(radial,.001);
                float twist=spoke.x*spoke.y*2;
                float2 crossSection=float2(radial-(.56+.10*twist),
                    p.z-(.29*spoke.y+.15*twist+.11*sin(seed-age*2.5)*spoke.x));
                float dist2=dot(crossSection*float2(1.,.83),crossSection);
                float curl=exp2(-21*dist2);
                float film=exp2(-78*dist2);
                float patch=smoothstep(-.82,.65,spoke.x*sin(seed)+spoke.y*cos(seed)+.50*twist);
                return float3(curl*(.22+.77*patch),curl*(.42-.32*patch),
                    film*(.28+.72*patch)*(.75+.25*sin(p.z*13.+age*6.+seed)));
            }

            float3 AttackColumn(float3 p,float age,float seed,float shape)
            {
                float along=p.z;
                // A split pressure shoulder crosses the nose; only isolated folds catch the light.
                float2 q=p.xy+float2(.08*sin(along*3+seed),.06*cos(seed+age*3));
                float radius2=dot(q,q);
                float envelope=saturate(1.-dot(p,p));
                if(shape<5.5)
                {
                    float fold=along+.94*radius2-.34;
                    float shoulder=exp2(-13.*fold*fold)*smoothstep(.025,.27,radius2);
                    float pockets=.45+.55*smoothstep(-.48,.80,sin(q.x*7.+seed+age*2.)+.48*cos(q.y*8.-age*4.));
                    return float3(shoulder*pockets,.37*shoulder,shoulder*pockets*pockets*.42)*envelope;
                }
                float angle=along*(shape<6.5?2.2:3.6)+seed-age*3.8;
                float2 axis=float2(cos(angle),sin(angle));
                float radius=shape<6.5?lerp(.46,.10,along*.5+.5):lerp(.09,.45,along*.5+.5);
                float2 core=q-radius*axis,back=q+radius*.82*axis;
                float cut=.50+.50*smoothstep(-.6,.7,sin(along*7.-age*5.+seed));
                return float3(exp2(-13.*dot(core,core))*cut,exp2(-10.*dot(back,back))*.52,
                    exp2(-34.*dot(core,core))*cut)*envelope;
            }

            // Two uneven strands of entrained seawater curve through depth. Their cross-sections
            // rotate as they travel, so crossing the wake from the side reveals a different volume.
            float3 WaterColumn(float3 p,float age,float seed,float shape)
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
                // A denser line separates the fast core from the counterflow. Break it
                // into irregular drifting sections; apparent speed comes from advection.
                float2 jet=a+float2(-coil.y,coil.x)*(.075*sin(along*7.-age*8.+seed));
                float thread=exp2(-65.*(dot(jet,jet)+3.*pow(abs(dot(jet,coil)),2)));
                float segments=smoothstep(-.68,.72,sin(along*12.-age*10.+seed)+.35*sin(along*23.-age*16.));
                // Thin, torn layers cup the outside of the coiling core. Integration through them
                // leaves clear patches between the lit creases when viewed along the tail.
                float eddy = dot(a,a) + 2.4 * dot(a,coil) * dot(a,coil);
                float crease = eddy - (.061 + .015*sin(15.*along - 6.*age + seed));
                float film = exp2(-3400.*crease*crease);
                float tears = smoothstep(-.35,.69,sin(along*16.+dot(a,coil)*11.-age*8.+seed));
                return float3(core*grains*.72 + film*tears*.54, flank*(shape<1.5?.27:.68),
                    thread*(.28+.72*segments) + film*tears*.21)*head;
            }

            half4 Frag(Varyings i):SV_Target
            {
                uint k=i.slot;
                float4 c=_WakeCenter[k], x=_WakeAcross[k], y=_WakeUp[k], z=_WakeHeading[k], flow=_WakeFlow[k];
                // A vortex whose fin is hidden behind the hull, a rock or the cage must
                // not spill its refraction across them, even when the packet volume
                // reaches past the occluder. Test the packet centre against the wall.
                // The centre is a world point, not a fragment: convert it to the same
                // normalized screen UV the depth texture is sampled with.
                float2 centreUV=ComputeNormalizedDeviceCoordinates(c.xyz,UNITY_MATRIX_VP);
                float centreWall=LinearEyeDepth(SampleSceneDepth(saturate(centreUV)),_ZBufferParams);
                clip(centreWall-(-TransformWorldToView(c.xyz).z)+.45);
                if (i.grain>.5)
                {
                    clip(.5-_RaidHideFishingCurrent);
                    float2 screen=GetNormalizedScreenSpaceUV(i.positionCS);
                    float distanceToWall=LinearEyeDepth(SampleSceneDepth(screen),_ZBufferParams)+TransformWorldToView(i.positionWS).z;
                    float age=c.w;
                    float weight=saturate(distanceToWall*13)*smoothstep(.02,.16,age)*(1-smoothstep(.50,.98,age))*flow.w;
                    clip(weight-.006);
                    half3 detail=SampleSceneColor(screen)*.52+lerp(half3(.016,.045,.052),half3(.24,.43,.40),i.shade);
                    return half4(detail,min(.8,weight*.79));
                }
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
                if(flow.z>7.5)
                {
                    float r=length(p.xy);
                    float2 spoke=p.xy/max(r,.001);
                    float axis=.29*spoke.y+.30*spoke.x*spoke.y;
                    float2 section=float2(r-.56,p.z-axis);
                    float swirl=exp2(-11.*dot(section,section));
                    roll=(spoke*(-section.y*3.)+float2(-spoke.y,spoke.x)*.20)*swirl;
                    pressure=section.x*3.2*swirl;
                }
                else if(flow.z>3.5)
                {
                    if(flow.z<5.5)
                    {
                        float face=p.z+.94*dot(p.xy,p.xy)-.34;
                        float skin=exp2(-4.5*face*face);
                        roll=p.xy*skin*(flow.z<4.5?.62:1.28);
                        pressure=.44*skin;
                    }
                    else if(flow.z<6.5)
                    {
                        roll=(-p.xy*.80+float2(-p.y,p.x)*.55)*(1.-saturate(p.z*p.z));
                        pressure=.23;
                    }
                    else
                    {
                        roll=roll*.68+p.xy*(.27+.28*p.z);
                        pressure=.46*exp2(-4.*dot(p.xy,p.xy));
                    }
                }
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
                float3 density=0; float corePeak=0;
                if (_RaidHideFishingCurrent<.5 && flow.w>0)
                {
                    [unroll] for (int j=0;j<5;++j)
                    {
                        float3 samplePoint=q+d*lerp(enter,leave,(j+.5)*.2);
                        float3 column;
                        if(flow.z>7.5)column=TailColumn(samplePoint,t,seed);
                        else if(flow.z>3.5)column=AttackColumn(samplePoint,t,seed,flow.z);
                        else column=WaterColumn(samplePoint,t,seed,flow.z);
                        density+=column;
                        corePeak=max(corePeak,column.z);
                    }
                    density*=.20*saturate((leave-enter)*sqrt(aa)*.85)*gain;
                    corePeak*=gain;
                }
                float scatter=saturate((density.x+density.y+corePeak*.34)*flow.w*1.58);
                float alpha=optical+scatter*(1-optical);
                clip(alpha-.002);
                half3 scene=SampleSceneColor(lerp(uv,dest,behind));
                float lighting=saturate(.24+.26*normalize(y.xyz).y+.50*saturate(NereidBeam(GetCameraPositionWS()+ray*mid)));
                float bright=density.x/max(.001,density.x+density.y);
                // Transmitted light on the compressed side and colder water in the returning eddy.
                half3 water=scene*lerp(.57,.79,bright)+lerp(half3(.012,.045,.052),half3(.15,.31,.30),
                    saturate(bright*(.65+.35*lighting)+.18*lighting));
                water+=half3(.062,.123,.115)*corePeak*lighting;
                if(flow.z>7.5)
                {
                    float3 at=GetCameraPositionWS()+ray*mid;
                    float lit=saturate(max(NereidBeam(at),RaidSearchBeam(at)*2));
                    // Only the lit wrinkles brighten. Peripheral water absorbs light,
                    // while the rolling core still bends the outline of distant rocks.
                    water=scene*(.57+.33*bright)+half3(.020,.071,.087)*
                        (bright+.55*corePeak)*(1+1.8*lit)+half3(.14,.26,.26)*lit*corePeak;
                }
                return half4((scene*optical*(1-scatter)+water*scatter)/alpha,alpha);
            }
            ENDHLSL
        }
    }
}
