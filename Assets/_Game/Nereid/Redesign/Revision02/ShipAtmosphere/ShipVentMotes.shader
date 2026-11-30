Shader "RAID/NEREID/Lit vent motes"
{
    Properties { _Tint ("Dust in the grille light",Color) = (.92,.80,.65,.48) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
            CBUFFER_END
            float4 _NereidCabinSignal;
            struct In {float4 p:POSITION;half4 c:COLOR;float2 uv:TEXCOORD0;};
            struct Out {float4 p:SV_POSITION;half4 c:COLOR;float2 uv:TEXCOORD0;};
            Out Vert(In v)
            {
                Out o; float3 at=TransformObjectToWorld(v.p.xyz);
                o.p=TransformWorldToHClip(at);o.uv=v.uv;
                float dist=distance(at,GetCameraPositionWS());
                o.c=v.c*_Tint;
                o.c.a*=smoothstep(.34,.95,dist)*(1-smoothstep(7.5,10.,dist))*_NereidCabinSignal.w;
                return o;
            }
            half4 Frag(Out i):SV_Target
            {
                float2 p=(i.uv-.5)*2;
                float feather=saturate(1-dot(p,p));
                return half4(i.c.rgb,i.c.a*feather*feather);
            }
            ENDHLSL
        }
    }
}
