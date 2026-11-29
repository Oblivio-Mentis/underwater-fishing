Shader "RAID/Fishing/Load-bearing braid"
{
    Properties { _BaseColor("Fibre colour",Color)=(.96,.72,.25,1) }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Geometry+12" "RenderType"="Opaque"}
        Pass
        {
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            struct In { float3 vertex:POSITION; float2 uv:TEXCOORD0; };
            struct Out { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; half fog:TEXCOORD2; };
            Out Vert(In v)
            {
                Out o; o.world=TransformObjectToWorld(v.vertex);o.pos=TransformWorldToHClip(o.world);
                o.uv=v.uv;o.fog=ComputeFogFactor(o.pos.z);return o;
            }
            half4 Frag(Out i):SV_Target
            {
                float across=i.uv.y*2-1;
                half roundness=sqrt(saturate(1-across*across));
                float phase=i.uv.x*48+across*3.4;
                float weave=sin(phase)*saturate(1-fwidth(phase)*.47);
                half beam=saturate(NereidBeam(i.world));
                half3 light=GetMainLight().color;
                half3 body=_BaseColor.rgb*(.48+.34*roundness+.08*weave+.19*beam);
                half glint=smoothstep(.08,.80,1-abs(across+.28))*roundness;
                body+=half3(.13,.105,.06)*glint*(.42+.48*beam+.10*saturate(light.g));
                return half4(MixFog(body,i.fog),1);
            }
            ENDHLSL
        }
    }
}
