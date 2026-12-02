Shader "Raid/UI/Live sonar relief"
{
    Properties
    {
        [PerRendererData] _MainTex ("Live soundings", 2D) = "black" {}
        _Paper ("Chart ground", Color) = (.018,.056,.064,1)
        _Relief ("Relief ink", Color) = (.10,.26,.25,1)
        _Contour ("Depth contour", Color) = (.35,.60,.53,1)
        _ContourStrength ("Contour contrast", Range(0,1)) = .20
        _Grid ("Bearing graduations", Color) = (.61,.78,.74,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Paper, _Relief, _Contour, _Grid;
                half _ContourStrength;
            CBUFFER_END
            struct Input {float4 pos:POSITION; float2 uv:TEXCOORD0; float2 dial:TEXCOORD1;};
            struct Output {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 dial:TEXCOORD1;};
            Output Vert(Input v)
            {
                Output o; o.pos=TransformObjectToHClip(v.pos.xyz); o.uv=v.uv;
                o.dial=v.dial; return o;
            }
            float Line(float dist,float width) { return 1-smoothstep(width*.18,width,abs(dist)); }
            half4 Frag(Output i):SV_Target
            {
                float4 sample=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                float height=(dot(sample.rg,float2(256,1))/257-.5)*1024;
                float band=height*.095;
                float slopeAA=max(fwidth(band),.012);
                float isoline=Line(frac(band+.5)-.5,min(slopeAA*1.12,.42));
                // Flat terraces carry tone only. Avoid a solid line on a shelf at an exact contour height.
                isoline*=smoothstep(.006,.045,slopeAA)*smoothstep(.97,1,sample.a);
                float terrain=saturate(.38+.55*(sample.b-.45)+.065*sin(height*.09));
                half3 ink=lerp(_Paper.rgb,_Relief.rgb,terrain*sample.a);
                ink=lerp(ink,_Contour.rgb,isoline*_ContourStrength*(1-smoothstep(.22,.6,slopeAA)));
                float radius=length(i.dial), aa=max(fwidth(radius),.0025);
                float rings=max(Line(radius-.34,aa),Line(radius-.68,aa));
                float edge=Line(radius-.986,aa*1.35);
                float shoulder=Line(radius-.978,aa*3.4)*.16;
                float axes=min(abs(i.dial.x),abs(i.dial.y));
                float angle=atan2(i.dial.y,i.dial.x+.000001)*3.819719;
                float ticks=Line(frac(angle+.5)-.5,min(fwidth(angle),.10))*step(.945,radius);
                float grid=max(shoulder,max(edge*.88,max(ticks*.47,max(rings*.24,Line(axes,aa)*.085))));
                return half4(lerp(ink,_Grid.rgb,grid),.83*(1-smoothstep(1-aa,1,radius)));
            }
            ENDHLSL
        }
    }
}
