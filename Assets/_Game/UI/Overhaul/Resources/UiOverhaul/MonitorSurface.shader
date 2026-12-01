Shader "Raid/UI/Monitor Surface"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _BaseColor ("Display black level", Color) = (0.041, 0.095, 0.109, 1)
        _Phosphor ("Phosphor", Color) = (0.102, 0.394, 0.407, 1)
        _Glow ("Phosphor intensity", Range(0, 0.4)) = 0.08
        _Scan ("Scan intensity", Range(0, 0.08)) = 0.016
        _ScanCount ("Visible scan lines", Range(32, 500)) = 196
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="False" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "Monitor phosphor"
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _Phosphor;
                half _Glow;
                half _Scan;
                half _ScanCount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 Fragment(Varyings i) : SV_Target
            {
                float2 panel = i.uv * 2 - 1;
                float vignette = saturate(1 - dot(panel * float2(.56, .64), panel * float2(.56, .64)));
                float2 radius = (i.uv - float2(.49, .69)) * float2(1.63, 1.45);
                float bloom = exp2(-4.2 * dot(radius, radius));
                float rasterLine = i.uv.y * _ScanCount;
                float pixelVisibility = 1 - smoothstep(.2, .6, fwidth(rasterLine));
                float scan = (.5 + .5 * cos(rasterLine * 6.283185)) * pixelVisibility;
                float sweep = 1 - smoothstep(0, .09, abs(i.uv.y - frac(_Time.y * .095)));
                half3 rgb = _BaseColor.rgb * lerp(.5, 1, vignette) +
                    _Phosphor.rgb * (bloom * _Glow + (scan + sweep * .25) * _Scan);
                return half4(rgb * i.color.rgb * i.color.a, i.color.a);
            }
            ENDHLSL
        }
    }
}
