Shader "Hidden/RAID/Underwater Distance"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "NereidWaterColumn.hlsl"

            float _NereidTurbidity;
            float3 _NereidReefClarity;

            float EyeDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
            }

            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.texcoord;
                half4 source=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                if(_NereidTurbidity<.002)return source;
                float rawDepth=SampleSceneDepth(uv);
                float depth=LinearEyeDepth(rawDepth,_ZBufferParams);
                #if UNITY_REVERSED_Z
                if(rawDepth<=.000001)return source;
                #else
                if(rawDepth>=.999999)return source;
                rawDepth=lerp(UNITY_NEAR_CLIP_VALUE,1,rawDepth);
                #endif
                float3 surface=ComputeWorldSpacePosition(uv,rawDepth,UNITY_MATRIX_I_VP);
                float path=distance(surface,GetCameraPositionWS());
                float deep=NereidDeepWater(_NereidReefClarity.x);
                float onset=lerp(56,48,deep);
                half scatter=smoothstep(onset,lerp(106,91,deep),path);
                if(scatter<.001)return source;
                float2 spacing=rsqrt(max(1,1080/_ScaledScreenParams.y))*(.85+2.05*scatter)/_ScaledScreenParams.xy;
                float radialScale=path/max(.01,depth);
                const float2 taps[6]={float2(1,0),float2(.50,.86),float2(-.50,.86),float2(-1,0),float2(-.50,-.86),float2(.50,-.86)};
                half3 sum=source.rgb*2;
                half weight=2;
                [unroll] for(int j=0;j<6;j++)
                {
                    float2 sampleAt=saturate(uv+taps[j]*spacing);
                    float sampleDepth=EyeDepth(sampleAt);
                    half sameWater=smoothstep(onset-2,onset+8,sampleDepth*radialScale);
                    half nearby=1-smoothstep(2.5,13,abs(depth-sampleDepth));
                    half contribution=sameWater*nearby;
                    sum+=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,sampleAt).rgb*contribution;
                    weight+=contribution;
                }
                source.rgb=lerp(source.rgb,sum/weight,scatter*_NereidTurbidity*.74);
                return source;
            }
            ENDHLSL
        }
    }
}
