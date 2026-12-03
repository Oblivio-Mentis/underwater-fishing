Shader "RAID/UI/Bathymetric Chart"
{
    Properties
    {
        [PerRendererData] _MainTex ("Biome illustrations", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            sampler2D _MainTex;
            float4 _ClipRect;
            struct V { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct F { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; };
            F vert(V a)
            {
                F o;
                o.pos = UnityObjectToClipPos(a.vertex);
                o.local = a.vertex.xy;
                o.color = a.color;
                o.uv = a.uv;
                return o;
            }
            fixed4 frag(F i) : SV_Target
            {
                float2 cell = floor(i.uv);
                float2 uv = frac(i.uv);
                float4 ink;
                if (cell.y >= 5)
                {
                    float2 p = (uv - .5) * float2(215,50);
                    float d = length(float2(max(0,abs(p.x)-82),p.y))-23;
                    float rim = 1-smoothstep(.35,1.8,abs(d));
                    ink = float4(lerp(float3(.025,.075,.092),i.color.rgb,rim),
                        (1 - smoothstep(-1,1,d)) * lerp(.75,1,rim));
                }
                else if (cell.y >= 4)
                {
                    float light = pow(uv.y, 3) * (.24 + .76 * saturate(1 - abs(uv.x - .45) * 1.8));
                    float3 water = tex2D(_MainTex,float2(lerp(.013,.318,uv.x),lerp(.945,.993,uv.y))).rgb;
                    float3 sky = lerp(float3(.045,.29,.32),water,.47);
                    ink = float4(lerp(float3(.018,.048,.077), sky, light), 1);
                }
                else
                {
                    float state = floor(cell.x / 3);
                    cell.x -= state * 3;
                    float2 size = float2(cell.x == 2 && cell.y == 2 ? 736 : 266, 102);
                    float2 p = (uv - .5) * size;
                    p.x -= .43 * p.y;
                    float2 q = abs(p) - (size * .5 - float2(.215 * size.y + 4,4)) + 9;
                    float d = length(max(q,0)) + min(max(q.x,q.y),0) - 9;
                    float aa = clamp(fwidth(d),.65,2);
                    float face = 1 - smoothstep(-aa,aa,d);
                    float rim = 1 - smoothstep(.7,1.3 + aa,abs(d));
                    float2 tile = float2(cell.x,2-cell.y);
                    float2 crop = clamp(float2(uv.x,.30 + .55 * uv.y), .035,.965);
                    float2 sampleAt = (tile + crop) / 3;
                    // Sample from within the same tile even on a small distant display.
                    float3 art = state < 1 ? tex2Dlod(_MainTex,float4((tile + clamp(crop,.18,.82))/3,0,6)).rgb : tex2D(_MainTex,sampleAt).rgb;
                    float shade = lerp(.28,.92,smoothstep(.04,.78,uv.y));
                    if (state < 1) art = lerp(float3(.034,.085,.11),art,.12);
                    float halo = state > 1 ? exp(-abs(d)*.53) * .68 : 0;
                    float3 edge = i.color.rgb * (state < 1 ? .35 : state > 1 ? 1.27 : .8);
                    ink = float4(lerp(art * shade,edge,max(rim,halo)),max(face,halo));
                }
                ink.a *= i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                ink.a *= UnityGet2DClipping(i.local,_ClipRect);
                #endif
                return ink;
            }
            ENDCG
        }
    }
}
