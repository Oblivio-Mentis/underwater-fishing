Shader "RAID/Station Suspension"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"
            struct A { float3 center:POSITION; float2 corner:TEXCOORD0; float2 motion:TEXCOORD1; half4 color:COLOR; };
            struct V { float4 clip:SV_POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            V vert(A v)
            {
                V o;
                float phase = v.motion.x;
                float t = _Time.y * (.21 + .12 * sin(phase));
                float3 p = v.center + float3(.23*sin(t+phase), .14*sin(t*.71-phase), .15*cos(t*.81+phase));
                float3 world = TransformObjectToWorld(p);
                float3 view = TransformWorldToView(world);
                float angle = t*.34 + phase, sine, cosine;
                sincos(angle, sine, cosine);
                float2 corner = v.corner*float2(1,.53 + .34*cos(phase));
                view.xy += mul(float2x2(cosine,-sine,sine,cosine),corner)*v.motion.y;
                o.clip = mul(UNITY_MATRIX_P, float4(view,1));
                o.uv=v.corner;
                float beam = saturate(NereidBeam(world));
                float range = length(world - _WorldSpaceCameraPos);
                o.color=half4(v.color.rgb*(.43+.75*beam), v.color.a*(.37+.63*beam)*
                    smoothstep(.40,1.25,range)*(1-smoothstep(12,21,range)));
                return o;
            }
            half4 frag(V i):SV_Target
            {
                float radius=dot(i.uv,i.uv);
                half falloff=1-smoothstep(.04,1,radius);
                return half4(i.color.rgb,i.color.a*falloff);
            }
            ENDHLSL
        }
    }
}
