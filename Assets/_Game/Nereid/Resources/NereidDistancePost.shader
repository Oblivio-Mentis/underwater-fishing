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

            float _NereidTurbidity, _RaidConcealment;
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
                float depth=EyeDepth(uv);
                float deep=NereidDeepWater(_NereidReefClarity.x);
                half scatter=smoothstep(lerp(15,9,deep),lerp(65,43,deep),depth);
                if(scatter<.001)return source;
                float2 spacing=float2(_ScaledScreenParams.y/_ScaledScreenParams.x,1)*(.00072+.0043*scatter)*_NereidTurbidity;
                const float2 taps[6]={float2(1,0),float2(.50,.86),float2(-.50,.86),float2(-1,0),float2(-.50,-.86),float2(.50,-.86)};
                half3 sum=source.rgb*2;
                half weight=2;
                [unroll] for(int j=0;j<6;j++)
                {
                    float2 sampleAt=saturate(uv+taps[j]*spacing);
                    float sampleDepth=EyeDepth(sampleAt);
                    half sameWater=smoothstep(12,32,min(depth,sampleDepth));
                    half nearby=1-smoothstep(3,10,abs(depth-sampleDepth));
                    half contribution=max(sameWater,nearby);
                    sum+=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,sampleAt).rgb*contribution;
                    weight+=contribution;
                }
                half strength=scatter*_NereidTurbidity;
                half3 haze=lerp(half3(.017,.062,.080),half3(.007,.023,.038),deep);
                half3 softened=lerp(source.rgb,sum/weight,strength*.86);
                half absorption=strength*lerp(.26,.47,deep);
                source.rgb=lerp(softened,haze*(1-.64*_RaidConcealment),absorption);
                return source;
            }
            ENDHLSL
        }
    }
}
