Shader "RAID/NEREID Cabin Glass"
{
    Properties
    {
        _BaseColor("Clear laminate", Color) = (.28,.46,.49,.055)
        [Toggle(_EMISSION)] _WindowLight("Cabin lights", Float) = 1
        [HDR] _EmissionColor("Diffused cabin light", Color) = (1.14,1.26,1.36,1)
        _BayPitch("Transom spacing (hull units)", Range(.5,3)) = 1.4
        _PaneLimits("Sill and lintel (local Y)", Vector) = (-.72,1.08,0,0)
        [Toggle] _Gallery("Side gallery glazing", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _EMISSION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "NereidWaterOptics.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _EmissionColor;
                float4 _PaneLimits;
                float _BayPitch, _Gallery;
            CBUFFER_END
            float4x4 _NereidDeckWorldToLocal;
            float _NereidTurbidity;
            struct Attributes { float3 pos:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 clip:SV_POSITION; float3 world:TEXCOORD0; float4 pane:TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.world=TransformObjectToWorld(v.pos);
                o.clip=TransformWorldToHClip(o.world);
                float fromSea=1.;
                if (_Gallery>.5)
                {
                    // Wall bays are closed laminated slabs with two visible surfaces.
                    // Only the face looking out of the vessel catches light from the cabin.
                    float side=sign(mul(_NereidDeckWorldToLocal,float4(o.world,1.)).x);
                    float cameraX=TransformWorldToObject(GetCameraPositionWS()).x;
                    fromSea=side==0. ? _NereidTurbidity : step(.035,cameraX*side);
                }
                // Windshield U is baked arc length and follows the curve around the bow.
                o.pane=float4(lerp(v.uv.x,v.pos.z,_Gallery),v.pos.y,fromSea,0.);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half coverage=_BaseColor.a;
                half3 glass=_BaseColor.rgb;
                #if defined(_EMISSION)
                float height=saturate((i.pane.y-_PaneLimits.x)/max(.01,_PaneLimits.y-_PaneLimits.x));
                float along=i.pane.x/max(.1,_BayPitch);
                float seam=abs(frac(along+.5)-.5);
                float aa=min(.10,fwidth(along));
                half pane=smoothstep(.022,.055+aa,seam);
                float range=distance(i.world,GetCameraPositionWS());
                half merged=smoothstep(5.,29.,range);
                // At close range only the clerestory is opal. From the water the lit
                // furnishings and transom read together within each recessed opening.
                half frosted=smoothstep(lerp(.57,.15,merged),lerp(.78,.44,merged),height)
                    * (1.-smoothstep(.88,1.,height));
                half inset=smoothstep(.015,.095,height)*(1.-smoothstep(.94,1.,height));
                half interiorLight=i.pane.z*inset*pane*(.065+.18*merged+.69*frosted);
                // Premultiply the emitted contribution by its own pane coverage only.
                // The clear eye-level laminate stays transparent when approached.
                half transmission=dot(NereidTransmittance(range),half3(.30,.55,.15));
                half veil=lerp(1.,transmission,saturate(_NereidTurbidity));
                half reflected=interiorLight*veil;
                half combined=coverage+reflected*(1.-coverage);
                glass=lerp(glass,_EmissionColor.rgb,reflected/max(.001,combined));
                coverage=combined;
                #endif
                return half4(glass,coverage);
            }
            ENDHLSL
        }
    }
}
