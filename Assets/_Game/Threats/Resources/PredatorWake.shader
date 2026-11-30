Shader "RAID/Expedition/Predator wake"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Input { float3 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 clip : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float range : TEXCOORD1; };

            Output Vert(Input i)
            {
                Output o;
                float3 world=TransformObjectToWorld(i.position);
                o.clip=TransformWorldToHClip(world);
                o.range=distance(world,GetCameraPositionWS());
                o.color=i.color;
                o.uv=i.uv;
                return o;
            }

            half4 Frag(Output i) : SV_Target
            {
                float rib=i.uv.x*38-_Time.y*7;
                float axis=abs(i.uv.y*2-1-sin(rib)*.11);
                half rim=1-smoothstep(.52,.99,axis);
                half core=exp2(-axis*axis*15);
                half folds=.55+.45*smoothstep(.1,.8,cos(rib+axis*5));
                half fade=exp2(-i.range*i.range*.0021);
                half3 color=lerp(i.color.rgb*.72,i.color.rgb*1.28,core);
                return half4(color,i.color.a*rim*(.34+.54*core)*folds*fade);
            }
            ENDHLSL
        }
    }
}
