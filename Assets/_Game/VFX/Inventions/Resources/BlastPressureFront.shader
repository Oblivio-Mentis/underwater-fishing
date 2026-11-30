Shader "RAID/Underwater Pressure Front"
{
    Properties
    {
        _Tint("Cavitation colour", Color) = (.51,.81,.91,.6)
        _Phase("Propagation", Range(0,1)) = 0
        _Refraction("Displacement at 1080p (pixels)", Float) = 39
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-12" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Phase, _Refraction;
            CBUFFER_END
            struct Varyings { float4 clip:SV_POSITION; float3 world:TEXCOORD0; float3 radial:TEXCOORD1; };
            Varyings Vert(float3 vertex:POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(vertex);
                o.clip=TransformWorldToHClip(o.world);
                o.radial=TransformObjectToWorldDir(vertex);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 n=normalize(i.radial);
                float viewCos=dot(n,GetWorldSpaceNormalizeViewDir(i.world));
                float3 cameraOS=TransformWorldToObject(_WorldSpaceCameraPos);
                // Exactly one crossing per pixel, on either side of the travelling front.
                clip(dot(cameraOS,cameraOS)>1 ? viewCos : -viewCos);
                float2 uv=GetNormalizedScreenSpaceUV(i.clip);
                float z=-TransformWorldToView(i.world).z;
                float behind=LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams)-z;
                float rim=1-saturate(abs(viewCos));
                float warp=sin(dot(n,float3(8,3,5))-_Phase*5)*sin(dot(n,float3(-2,7,3))+_Phase*3);
                float band=rim+.042*warp;
                float compression=exp2(-13*(band-.58)*(band-.58));
                float release=exp2(-74*(band-.88)*(band-.88));
                float2 flow=TransformWorldToViewDir(n,false).xy;
                #if UNITY_UV_STARTS_AT_TOP
                    flow.y*=-_ProjectionParams.x;
                #endif
                float life=(1-smoothstep(.40,1,_Phase))*smoothstep(0,.065,_Phase);
                float2 offset=flow*float2(_ScaledScreenParams.y/_ScaledScreenParams.x,1)
                    *(_Refraction/1080)*(compression-.78*release)*life;
                float2 refracted=clamp(uv+offset,.001,.999);
                float other=LinearEyeDepth(SampleSceneDepth(refracted),_ZBufferParams);
                refracted=lerp(uv,refracted,smoothstep(.01,.35,other-z));
                half3 scene=SampleSceneColor(refracted);
                float glint=smoothstep(.78,.94,band)*(1-smoothstep(.96,1.04,band));
                scene+=_Tint.rgb*(_Tint.a*.085*glint*(.75+.25*warp));
                half opacity=(.95*compression+.70*release)*life*smoothstep(.005,.38,behind)
                    *smoothstep(0,.12,abs(viewCos));
                return half4(scene,saturate(opacity));
            }
            ENDHLSL
        }
    }
}
