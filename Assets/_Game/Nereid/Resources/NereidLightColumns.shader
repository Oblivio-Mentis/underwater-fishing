Shader "RAID/Nereid Light Columns"
{
    Properties
    {
        _ShaftColor("Suspended daylight (linear RGB)", Vector) = (.49,.82,.80,1)
        _ShaftGain("Scattering gain", Range(0,2)) = 1.10
    }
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
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "NereidWaterOptics.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _ShaftColor;
            float _ShaftGain;
            CBUFFER_END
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
                float3 ray=-eye/range;
                float alignment=dot(ray,i.axis);
                float tAlong=dot(i.anchor-GetCameraPositionWS(),ray-i.axis*alignment)/max(.035,1.-alignment*alignment);
                float3 samplePos=GetCameraPositionWS()+ray*clamp(tAlong,0,range);
                half visibility=GetMainLight(TransformWorldToShadowCoord(samplePos)).shadowAttenuation;
                float t=_Time.y*.115;
                float swell=sin(dot(water,float2(.38,.21))+t+.72*sin(water.y*.24-t*.64));
                float second=sin(water.y*.57-water.x*.11+t*.51);
                float heightFade=smoothstep(-22,-7,samplePos.y)*(1.-smoothstep(12,23,samplePos.y));
                float distanceFade=smoothstep(1.8,7,range)*(1.-smoothstep(31,70,range));
                float murk=lerp(1.,.69+.18*smoothstep(8,32,range),_NereidTurbidity);
                float alpha=density*density*i.widthAndDensity.y*heightFade*distanceFade*murk;
                alpha*=lerp(.024,.12,smoothstep(-1.1,.9,swell+.38*second))*lerp(.08,1.,visibility);
                // The shaft's light reaches the eye from its nearest point on the ray.
                alpha*=NereidTransparentVeil(samplePos,_NereidTurbidity);
                return half4(_ShaftColor.rgb,alpha*_ShaftGain);
            }
            ENDHLSL
        }
    }
}
