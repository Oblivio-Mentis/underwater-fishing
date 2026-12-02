Shader "RAID/Flooded Station"
{
    Properties
    {
        _Ambient ("Dark adapted fill", Range(0,0.5)) = 0.053
        _LampPower ("Emergency light output", Range(0,4)) = 1.28
        _BounceRange ("Emergency light bounce radius (m)", Range(2,12)) = 5.7
        _Cyan ("Instrument circuit", Color) = (.35,.84,.83,1)
        _Amber ("Pump circuit", Color) = (1,.56,.24,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "NereidDiveLamp.hlsl"
            #include "NereidWaterColumn.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Ambient, _LampPower, _BounceRange;
            float4 _Cyan, _Amber;
            CBUFFER_END
            float3 _NereidReefClarity;
            struct Attributes { float3 pos:POSITION; half3 n:NORMAL; float4 lamp:TEXCOORD1; half4 colour:COLOR; };
            struct Varyings { float4 clip:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1; float4 lamp:TEXCOORD2; half3 colour:COLOR; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.pos);
                o.clip = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(v.n);
                o.lamp = float4(TransformObjectToWorld(v.lamp.xyz),v.lamp.w);
                o.colour = v.colour.rgb;
                return o;
            }
            half4 frag(Varyings i, FRONT_FACE_TYPE face:FRONT_FACE_SEMANTIC):SV_Target
            {
                float3 n = normalize(i.n) * IS_FRONT_VFACE(face,1,-1);
                float3 ray = i.lamp.xyz-i.world;
                float squared = max(.035,dot(ray,ray));
                float bounce = .32+.68*saturate(dot(n,ray*rsqrt(squared)));
                float pool = _LampPower*bounce/(1+.39*squared);
                float seam = sin(i.world.y*2.8 + .11*i.world.x + .23*sin(i.world.z*.58));
                float tarnish = .96 - .10*smoothstep(.72,.99,seam)*(1-abs(n.y));
                // A broad, cool return from the flooded deck lifts wall detail. The warm/cyan
                // instrument cone is narrower, so its lit face remains the point of interest.
                float deckReturn = .45 + .55*saturate(n.y*.5+.5);
                float reflected = (.13+.09*deckReturn)/(1+squared/max(1,_BounceRange*_BounceRange));
                float3 colour = tarnish * i.colour * ((_Ambient*deckReturn+reflected)*float3(.63,.91,1.05) +
                    pool*lerp(_Cyan.rgb,_Amber.rgb,i.lamp.w) + min(2.4,NereidBeam(i.world))*float3(.9,1,1));
                float3 sight = i.world-GetCameraPositionWS();
                return half4(NereidWaterFade(colour,normalize(sight),dot(sight,sight),_NereidReefClarity.x),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
