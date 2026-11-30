Shader "RAID/Pressure pump flow"
{
    Properties
    {
        [HideInInspector] _Transfer("Level and pump motion",Vector)=(0,0,0,0)
        [HideInInspector] _Outlet("Outlet in chamber",Vector)=(0,0,0,0)
        [HideInInspector] _Intake("Intake in chamber",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Transfer, _Outlet, _Intake;
            CBUFFER_END
            struct A { float3 shape:POSITION; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; half4 color:COLOR; float fog:TEXCOORD0; float3 water:TEXCOORD1; float3 world:TEXCOORD2; float3 normalWS:TEXCOORD3; };
            float hash(float x) {return frac(sin(x*93.784)*3727.192);}
            V vert(A v)
            {
                float h=_Transfer.x, fill=_Transfer.y, time=_Time.y;
                float s=v.uv.x, seed=floor(s*34.0), spray=v.uv.y;
                float phase=frac(s+time*(1.4+.27*hash(seed+2.)));
                float angle=6.28318*hash(seed+11.);
                float2 axis=float2(cos(angle),sin(angle));
                float3 p;

                half4 col;
                if(fill>0.)
                {
                    float f=_Transfer.z*s;
                    float zSpeed=_Transfer.w;
                    float beneath=saturate((h-_Outlet.y+.03)*4.);
                    float radius=lerp(.117,.061,s)*(1.+.14*sin(time*10.-s*23.+v.shape.x*2.));
                    float spread=s*s*.018;

                    float3 center=_Outlet.xyz+float3(0,-.35*f-3.9*f*f,-zSpeed*f);
                    center=lerp(center,_Outlet.xyz+float3(.035*sin(6.*s+time)*s,.12*s*s,-.8*s),beneath);
                    float2 normal=normalize(float2(zSpeed,-.35-7.8*f));
                    if(spray<.5)
                    {
                        p=center+float3(v.shape.x*(radius+spread),v.shape.z*radius*normal.x,v.shape.z*radius*normal.y);
                        p.x+=sin(s*11.-time*5.)*.015*s;
                        col=0; // The main stream samples the scene in the fragment pass.
                    }
                    else
                    {
                        float3 impact=float3(_Outlet.x,h,_Outlet.z-zSpeed*_Transfer.z);
                        float reach=(.26+.62*hash(seed+13.))*phase;
                        float3 drop=impact+float3(axis.x*reach,.028+4.*phase*(1.-phase)*(.12+.24*hash(seed+8.)),axis.y*reach);
                        float3 bubble=_Outlet.xyz+float3(axis.x*(.11+phase*.24),phase*min(.85,max(.18,h-_Outlet.y+.04)),-.18-.64*phase+axis.y*phase*.19);
                        float size=(.014+.026*hash(seed))*sin(phase*3.14159);
                        p=lerp(drop,bubble,beneath)+v.shape*float3(size,size*1.35,size);
                        // Submerged bubbles catch a glint on their upper shoulder. Keep the
                        // jet legible through the bulk water without adding a second emitter.
                        float sheen=saturate(.48+.42*v.shape.y+.26*v.shape.x);
                        col=half4(lerp(half3(.40,.73,.77),half3(.84,.96,.99),sheen),
                            lerp(.68,.43,beneath)*sin(phase*3.14159));
                    }
                }
                else
                {
                    float3 top=float3(_Intake.x,h-.04,_Intake.z-.61);
                    float3 bottom=float3(_Intake.x,min(_Intake.y,max(.064,h*.6)),_Intake.z);
                    if(spray<.5)
                    {
                        float radius=lerp(.057,.32,s*s);
                        float turn=s*7.-time*3.;
                        float2 ring=float2(v.shape.x*cos(turn)-v.shape.z*sin(turn),v.shape.x*sin(turn)+v.shape.z*cos(turn));
                        p=lerp(bottom,top,s)+float3(ring.x*radius,0,ring.y*radius);
                        float filament=saturate(.4+.7*v.shape.x);
                        col=half4(.12,.44,.49,(.05+.18*filament)*saturate((h+.12)*2.));
                    }
                    else
                    {
                        float u=1.-phase;
                        float spin=angle+phase*9.+time*.7;
                        float r=(.08+.46*u*u)*(.7+.32*hash(seed+1.));
                        float size=(.011+.014*hash(seed+17.))*sin(phase*3.14159);
                        p=lerp(bottom,top,u)+float3(r*cos(spin),-.026*sin(phase*3.14159),r*sin(spin))+size*v.shape;
                        float sheen=saturate(.48+.42*v.shape.y-.26*v.shape.x);
                        col=half4(lerp(half3(.35,.65,.67),half3(.78,.91,.92),sheen),(.24+.53*u)*sin(phase*3.14159));
                    }
                }
                V o;
                o.world = TransformObjectToWorld(p);
                float flight = _Transfer.z * s;
                float2 jetNormal = normalize(float2(_Transfer.w, -.35 - 7.8 * flight));
                o.normalWS = TransformObjectToWorldNormal(float3(v.shape.x, v.shape.z * jetNormal.x, v.shape.z * jetNormal.y));
                o.water = float3(s, spray, v.shape.x);
                o.positionCS=TransformObjectToHClip(p);o.color=col;o.fog=ComputeFogFactor(o.positionCS.z);return o;
            }
            half4 frag(V i):SV_Target
            {
                if (_Transfer.y <= 0 || i.water.y > .5)
                    return half4(MixFog(i.color.rgb,i.fog), i.color.a);
                float along = i.water.x;
                float t = _Time.y;
                float pulse = sin(along * 28 - t * 11 + i.water.z * 3);
                float3 normal = normalize(i.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.world);
                float rim = pow(1 - saturate(abs(dot(normal,view))), 2.4);
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float2 bend = mul((float3x3)UNITY_MATRIX_V,normal).xy * (.0034 + .0014 * pulse);
                float2 sampleUV = saturate(uv + bend);
                float depth = LinearEyeDepth(SampleSceneDepth(sampleUV), _ZBufferParams);
                if (depth < i.positionCS.w - .025) sampleUV = uv;
                half3 transmitted = SampleSceneColor(sampleUV);
                float air = saturate((_Outlet.y - _Transfer.x) * 3);
                float tear = smoothstep(.58,1,along) * smoothstep(.3,.88,pulse);
                float glint = pow(saturate(dot(normal,normalize(view+float3(.22,.87,-.44)))),12);
                float helix=dot(normal.xz,float2(cos(along*17.-t*4.3),sin(along*17.-t*4.3)));
                float thread=smoothstep(.50,.92,helix+.22*sin(along*37.-t*12.));
                float breaks=smoothstep(-.58,.65,sin(along*26.-t*9.+helix*3.));
                float aeration=(.10+.29*along)*thread*(.38+.62*breaks)*air;
                half3 water = transmitted * half3(.84,.97,1.0) + half3(.045,.13,.15) * rim;
                water += (.29*rim + .38*glint + .16*tear*air + aeration) * half3(.56,.84,.88);
                float alpha = (.34+.37*rim+.22*glint+.27*thread) * lerp(.32,1.,air) * (1.-.44*tear);
                return half4(MixFog(water,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
