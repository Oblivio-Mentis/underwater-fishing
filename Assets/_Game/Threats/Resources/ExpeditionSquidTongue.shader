Shader "RAID/Expedition/Squid tongue"
{
    Properties
    {
        _Grip("Contraction", Range(0,1)) = 0
        [HideInInspector] _CameraClearance("Camera clearance", Float) = .075
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidWaterColumn.hlsl"
            #include "Assets/_Game/Nereid/Resources/NereidDiveLamp.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Grip, _CameraClearance;
            CBUFFER_END
            float3 _NereidReefClarity;

            struct Varyings { float4 clip:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; float2 section:TEXCOORD2; };
            Varyings Vert(float3 vertex:POSITION,float2 uv:TEXCOORD0, float2 section:TEXCOORD1)
            {
                Varyings o;
                o.world=TransformObjectToWorld(vertex);
                o.clip=TransformWorldToHClip(o.world);
                o.uv=uv;
                o.section=section;
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 delta=i.world-GetCameraPositionWS();
                float range=dot(delta,delta);
                clip(range-_CameraClearance*_CameraClearance);
                float3 view=SafeNormalize(delta);
                float3 normal=SafeNormalize(cross(ddy(i.world),ddx(i.world)));
                normal*=dot(normal,view)>0?-1:1;
                float3 light=normalize(float3(-.44,.78,-.37));
                half diffuse=.40+.60*saturate(dot(normal,light)*.64+.36);
                half underside=smoothstep(.28,.83,i.uv.y);
                half muscle=smoothstep(.16,.86,i.uv.x);
                half3 hide=lerp(half3(.137,.026,.056),half3(.377,.095,.133),underside*.78+muscle*.18);
                half ridge=exp2(-19*abs(i.uv.y-.89))*.17;
                half frill=.91+.09*sin(i.uv.x*16+i.uv.y*8);
                half sheen=pow(saturate(dot(reflect(-light,normal),-view)),18);
                half lamp=saturate(NereidBeam(i.world));
                half3 wet=hide*diffuse*frill*(1+lamp*.61+_Grip*.11);
                // Small paired cups lie on the inner face of the catching club.
                // Filter their lips to prevent a dotted shimmer as the animal recedes.
                float row = i.uv.x * 23 + (i.section.x > 0 ? .43 : 0);
                float2 cup = float2((abs(i.section.x) - .42) * 4.1, (frac(row) - .5) * 3.2);
                float radius = length(cup);
                float filterWidth = max(.08, fwidth(radius));
                float lips = 1 - smoothstep(.10, .10 + filterWidth, abs(radius - .70));
                float disc = 1 - smoothstep(.40, .40 + filterWidth, radius);
                float visible = smoothstep(.48,.74,i.section.y) * smoothstep(.49,.71,i.uv.x)
                    * (1-smoothstep(.92,.992,i.uv.x)) * (1-smoothstep(.24,.7,fwidth(row)));
                wet += (half3(.105,.077,.063)*lips - wet*.28*disc)*visible*(.74+.26*lamp);
                wet+=half3(.24,.094,.106)*(ridge+sheen*(.16+lamp*.30));
                return half4(lerp(wet,NereidWaterFade(wet,view,range,_NereidReefClarity.x),_NereidTurbidity),1);
            }
            ENDHLSL
        }
    }
}
