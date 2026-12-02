Shader "Raid/UI/Living Ink"
{
    Properties {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }
    SubShader {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha ColorMask [_ColorMask]
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct app { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct varying { float4 p : SV_POSITION; float4 c : COLOR; float2 uv : TEXCOORD0; };
            float4 _Signals[12];
            float _Still;
            varying vert(app v) { varying o; o.p=UnityObjectToClipPos(v.vertex); o.c=v.color; o.uv=v.uv; return o; }
            fixed4 frag(varying i) : SV_Target {
                int slot=(int)floor(i.uv.x*.5);
                float t=i.uv.x-2*slot, v=i.uv.y;
                float4 signal=_Signals[slot];
                float age=max(0,_Time.y-signal.x);
                float pulse=exp(-92*pow(t-saturate(age*1.7),2))*saturate((.95-age)*5);
                float recall=exp(-75*pow(t-(1-(_Time.y-signal.z)*3.2),2));
                float focus=signal.y>0 ? saturate(age*2.7-t*.85) : saturate(1-(_Time.y-signal.w)*4);
                float drift=.5+.5*sin(_Time.y*.86-slot*1.7-t*9);
                float across=saturate(1-abs(v-.47)*1.76);
                float edge=exp(-120*pow(v-.18,2));
                float2 cup=float2((frac(t*15+.12)-.5)*2.8,(v-.60)*7.5);
                float cups=1-smoothstep(.12,.42,abs(length(cup)-.68));
                float3 pearl=float3(.83,.97,.94);
                float3 base=lerp(i.c.rgb,pearl,.36*(1-smoothstep(0,.27,t)));
                float3 col=base*(.29+.48*across+.23*edge+.37*cups);
                col+=base*(.08*drift+.36*pulse+.44*recall)*(1-_Still)+base*.19*focus;
                float aa=max(fwidth(v),.018);
                return float4(col, i.c.a*smoothstep(0,aa,min(v,1-v)));
            }
            ENDCG
        }
    }
}