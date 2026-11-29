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

            struct Input { float3 pos:POSITION; float3 norm:NORMAL; float4 column:COLOR; };
            struct Vary
            {
                float4 clip:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 anchor:TEXCOORD1;
                float3 axis:TEXCOORD2;
                float2 widthAndDensity:TEXCOORD3;
                half3 normal:TEXCOORD4;
            };

            Vary vert(Input v)
            {
                Vary o;
                o.world=TransformObjectToWorld(v.pos);
                o.clip=TransformWorldToHClip(o.world);
                // Authored Pale Shoals columns store the surface intercept and local opening.
                o.anchor=TransformObjectToWorld(float3(v.column.x,0,v.column.y));
                o.axis=TransformObjectToWorldDir(float3(-.49,.84,-.21));
                o.widthAndDensity=v.column.zw;
                o.normal=TransformObjectToWorldNormal(v.norm);
                return o;
            }

            half4 frag(Vary i):SV_Target
            {
                float3 eye=GetWorldSpaceViewDir(i.world);
                float range=max(.001,length(eye));
                float3 across=cross(i.axis,eye/range);
                float acrossLength=length(across);
                // Project the camera ray onto the beam cross-section. Coverage goes to zero
                // before the mesh boundary even on a flat polygon face.
                float edge=abs(dot(i.world-i.anchor,across))/(max(.035,acrossLength)*max(.10,i.widthAndDensity.x));
                float density=1-smoothstep(.10,.94,edge);
                // Former map bakes stored white vertex colour and have no beam intercept.
                if (all(abs(i.widthAndDensity-1)<.0001))
                    density=pow(abs(dot(normalize(i.normal),eye/range)),3);
                float2 water=i.world.xz-float2(-.49,-.21)*i.world.y/.84;
                float wave=sin(dot(water,float2(.63,.27))+_Time.y*.16+.65*sin(water.y*.37-_Time.y*.11));
                float heightFade=smoothstep(-19,-9,i.world.y)*(1-smoothstep(11,24,i.world.y));
                float distanceFade=smoothstep(1.8,7,range)*(1-smoothstep(28,75,range));
                float murk=lerp(1,.70*(1-smoothstep(13,35,range)),_NereidTurbidity);
                float alpha=density*i.widthAndDensity.y*heightFade*distanceFade*murk*lerp(.046,.124,wave*.5+.5);
                return half4(.56,.75,.62,alpha);
            }
            ENDHLSL
        }
    }
}
