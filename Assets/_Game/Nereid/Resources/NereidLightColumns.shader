Shader "RAID/Nereid Light Columns"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"}
        Pass
        {
            Blend SrcAlpha One
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _NereidTurbidity;
            struct Input {float3 pos:POSITION;float3 norm:NORMAL;half4 col:COLOR;};
            struct Vary {float4 clip:SV_POSITION;float3 pos:TEXCOORD0;half3 norm:TEXCOORD1;};
            Vary vert(Input i){Vary o;o.pos=TransformObjectToWorld(i.pos);o.clip=TransformWorldToHClip(o.pos);o.norm=TransformObjectToWorldNormal(i.norm);return o;}
            half4 frag(Vary i):SV_Target
            {
                float thickness=abs(dot(normalize(i.norm),SafeNormalize(GetWorldSpaceViewDir(i.pos))));
                float distanceToEye=distance(GetCameraPositionWS(),i.pos);
                float2 footprint=i.pos.xz+i.pos.y*float2(.24,-.11);
                float tide=dot(footprint,float2(.78,.43))+_Time.y*.19;
                float current=smoothstep(-.72,.70,sin(tide+.54*sin(footprint.y*.51-_Time.y*.13)));
                float fade=smoothstep(-16.5,-8,i.pos.y)*(1-smoothstep(14,23,i.pos.y))*smoothstep(1.4,7,distanceToEye)*(1-smoothstep(30,85,distanceToEye));
                float murk=lerp(1,.78*(1-smoothstep(13,33,distanceToEye)),_NereidTurbidity);
                return half4(.49,.73,.60,thickness*thickness*fade*murk*lerp(.027,.106,current));
            }
            ENDHLSL
        }
    }
}
