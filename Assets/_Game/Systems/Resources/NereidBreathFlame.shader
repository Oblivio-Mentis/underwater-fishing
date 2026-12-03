Shader "RAID/NEREID/Breath flame"
{
    Properties
    {
        [HDR] _Amber("Luminous core",Color)=(1.34,.69,.21,1)
        [HDR] _Ember("Cooling tongues",Color)=(1.02,.16,.028,1)
        _Breakup("Open flame gaps",Range(.12,.7))=.43
        _RollingSpeed("Travel along jet",Range(1,12))=6.5
        _NearSoftness("Camera clearance in metres",Range(.3,3))=1.65
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+12" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Amber,_Ember;
            float _Breakup,_NearSoftness,_RollingSpeed;
            CBUFFER_END
            struct Input { float3 local:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Surface { float4 clip:SV_POSITION; float3 local:TEXCOORD0; half4 color:COLOR; float2 uv:TEXCOORD1; float depth:TEXCOORD2; };

            Surface Vert(Input input)
            {
                Surface o;
                float3 view=TransformWorldToView(TransformObjectToWorld(input.local));
                o.clip=TransformWViewToHClip(view);
                o.local=input.local;
                o.depth=-view.z;
                o.uv=input.uv;
                o.color=input.color;
                return o;
            }

            half4 Frag(Surface i):SV_Target
            {
                // Three curling scalar waves travel along the real mesh in metres. Continuity
                // across its duplicated edge vertices keeps each moving gap independent of facets.
                float3 p=i.local;
                float phase=p.z*1.72-_Time.y*_RollingSpeed;
                float r=sin(phase+p.x*3.1+sin(p.y*3.7-phase*.43));
                float curl=sin(p.y*4.6-.72*phase+1.23*r);
                float threads=sin(p.x*7.9+p.y*5.2-phase*1.62+1.7*curl);
                float density=.52+.22*r+.16*curl+.12*threads;
                float t=i.uv.x;
                float erosion=_Breakup-.14+.28*t;
                float film=smoothstep(erosion-.065,erosion+.19,density);
                float whiteHeat=saturate(.17+.49*density+.27*(1-t)+.18*saturate(i.color.g*.48));
                half3 flame=lerp(_Ember.rgb,_Amber.rgb,whiteHeat*whiteHeat);
                flame*=.82+.53*whiteHeat;
                float axial=smoothstep(.02,.13,t)*(1-smoothstep(.76,1,t));
                float clearance=smoothstep(.22,max(.36,_NearSoftness),i.depth);
                return half4(flame,i.color.a*axial*clearance*film*(.46+.33*density));
            }
            ENDHLSL
        }
    }
}
