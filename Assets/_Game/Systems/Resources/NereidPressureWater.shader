Shader "RAID/NEREID/Expelled water"
{
    Properties
    {
        _Refraction("Refraction offset in screen heights",Range(0,.018))=.006
        _ClearTint("Transmitted water",Color)=(.71,.89,.87,1)
        _EdgeLight("Surface reflection",Color)=(.73,.90,.91,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+11" }
        Pass
        {
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _EdgeLight, _ClearTint;
            float _Refraction;
            CBUFFER_END
            struct Input { float3 local:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Surface { float4 clip:SV_POSITION; float3 world:TEXCOORD0; half4 color:COLOR; float2 uv:TEXCOORD1; };
            Surface Vert(Input input)
            {
                Surface o;
                o.world=TransformObjectToWorld(input.local);
                o.clip=TransformWorldToHClip(o.world);
                o.color=input.color;
                o.uv=input.uv;
                return o;
            }
            half4 Frag(Surface i):SV_Target
            {
                float3 n=SafeNormalize(cross(ddy(i.world),ddx(i.world)));
                float3 eye=SafeNormalize(GetWorldSpaceViewDir(i.world));
                n=faceforward(n,-eye,n);
                float ripple=sin(i.uv.x*21+sin(i.uv.y*3.1)-_Time.y*11);
                float fresnel=pow(1-saturate(dot(n,eye)),2.3);
                float2 normalVS=TransformWorldToViewDir(n).xy;
                float2 offset=normalVS*_Refraction*(.62+.23*ripple)*float2(_ScreenParams.y/_ScreenParams.x,1);
                float2 screen=GetNormalizedScreenSpaceUV(i.clip);
                Light light=GetMainLight();
                float glint=pow(saturate(dot(n,SafeNormalize(eye+light.direction))),24);
                half3 transmitted=i.color.rgb*.52;
                if(_CameraOpaqueTexture_TexelSize.z>2)
                    transmitted=SampleSceneColor(saturate(screen+offset))*_ClearTint.rgb+i.color.rgb*.096;
                half3 surface=lerp(transmitted,_EdgeLight.rgb,.115+.53*fresnel)+light.color*glint*.37;
                return half4(surface,i.color.a*(.78+.22*fresnel));
            }
            ENDHLSL
        }
    }
}
