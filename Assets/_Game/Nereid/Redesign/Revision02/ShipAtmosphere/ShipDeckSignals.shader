Shader "RAID/NEREID/Deck waylight"
{
    Properties
    {
        [HDR] _Watch ("Watch light", Color) = (0.36, 0.70, 0.68, 1)
        [HDR] _Amber ("Warning light", Color) = (1.15, 0.53, 0.12, 1)
        [HDR] _Red ("Action stations", Color) = (1.6, 0.18, 0.07, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Watch, _Amber, _Red;
            CBUFFER_END
            float4 _NereidCabinSignal;
            struct In {float4 pos:POSITION; float2 uv:TEXCOORD0;};
            struct Out {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float fog:TEXCOORD1;};
            Out Vert(In v)
            {
                Out o;
                VertexPositionInputs p=GetVertexPositionInputs(v.pos.xyz);
                o.pos=p.positionCS;
                o.uv=v.uv;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Out i):SV_Target
            {
                // In the common mesh UV.y names the lens facet and UV.x runs along it.
                float station=GetObjectToWorldMatrix()._m23;
                float crest=.5+.5*cos((_NereidCabinSignal.z-station*.023-i.uv.x*.115)*6.2831853);
                half3 response=lerp(_Amber.rgb,_Red.rgb,_NereidCabinSignal.y);
                half3 lamp=lerp(_Watch.rgb,response*(.42+.76*crest*crest),_NereidCabinSignal.x);
                return half4(MixFog(lamp * lerp(.55,1.22,i.uv.y),i.fog),1);
            }
            ENDHLSL
        }
    }
}
