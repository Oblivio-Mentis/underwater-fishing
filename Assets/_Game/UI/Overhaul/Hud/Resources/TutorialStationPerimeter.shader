Shader "RAID/Tutorial/Instrument Perimeter"
{
    Properties
    {
        _Dimensions ("Quad size and frame half-size", Vector) = (1,1,.4,.4)
        _Corner ("Frame corner radius", Float) = .05
        _Pulse ("Brightness", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Dimensions;
                float _Corner, _Pulse;
            CBUFFER_END
            struct Vertex { float3 position : POSITION; float2 uv : TEXCOORD0; };
            struct Fragment { float4 position : SV_POSITION; float2 surface : TEXCOORD0; };
            Fragment Vert(Vertex input)
            {
                Fragment o;
                o.position=TransformObjectToHClip(input.position);
                o.surface=(input.uv-.5)*_Dimensions.xy;
                return o;
            }
            half4 Frag(Fragment input) : SV_Target
            {
                float2 q=abs(input.surface)-_Dimensions.zw+_Corner;
                float distanceToEdge=abs(length(max(q,0))+min(max(q.x,q.y),0)-_Corner);
                float shortest=min(_Dimensions.z,_Dimensions.w);
                float pixel=clamp(fwidth(distanceToEdge),shortest*.0008,shortest*.045);
                float distancePixels=distanceToEdge/pixel;
                float core=1-smoothstep(.55,1.75,distancePixels);
                float halo=exp2(-.105*distancePixels*distancePixels);
                half3 tint=lerp(half3(.90,.036,.014),half3(1,.34,.19),core);
                return half4(tint,lerp(.57,1,_Pulse)*saturate(core+.65*halo));
            }
            ENDHLSL
        }
    }
}
