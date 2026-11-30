Shader "RAID/Underwater Particles"
{
    Properties { _Blood("Blood plume",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+12" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidWaterColumn.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half _Blood;
            CBUFFER_END
            float3 _NereidReefClarity;
            struct Input { float3 position:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Vary { float4 clip:SV_POSITION; float3 world:TEXCOORD0; half4 color:COLOR; float2 uv:TEXCOORD1; };

            Vary Vert(Input i)
            {
                Vary o;
                o.world=TransformObjectToWorld(i.position);
                o.clip=TransformWorldToHClip(o.world);
                o.color=i.color;
                o.uv=i.uv;
                return o;
            }

            half4 Frag(Vary i):SV_Target
            {
                float2 p=i.uv*2-1;
                float d=length(p);
                float eye=-TransformWorldToView(i.world).z;
                float raw=SampleSceneDepth(i.clip.xy/_ScaledScreenParams.xy);
                float scene=LinearEyeDepth(raw,_ZBufferParams);
                half softness=saturate((scene-eye)*lerp(13,4,_Blood));
                half range=exp2(-eye*eye*lerp(.00053,.0016,_Blood));
                half3 rgb;
                half alpha;
                if(_Blood>.5)
                {
                    float folds=sin(p.x*12+p.y*7+sin(p.y*15-p.x*3)*1.4);
                    half curl=1-smoothstep(0,1,d+folds*.105);
                    rgb=i.color.rgb*(.63+.20*folds);
                    alpha=curl*curl*.43*smoothstep(.35,1.25,eye);
                }
                else
                {
                    half shell=smoothstep(.45,.90,d)*(1-smoothstep(.84,1,d));
                    half top=saturate(.52+p.y*.65-p.x*.38);
                    half light=exp2(-18*dot(p-float2(-.34,.40),p-float2(-.34,.40)));
                    rgb=i.color.rgb*(.65+.35*top)+light*.23;
                    alpha=shell*(.48+.45*top)+light*.84+(1-smoothstep(.1,.86,d))*.10;
                }
                return half4(rgb,alpha*i.color.a*range*softness);
            }
            ENDHLSL
        }
    }
}
