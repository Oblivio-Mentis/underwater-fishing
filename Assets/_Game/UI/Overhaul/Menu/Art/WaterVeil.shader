Shader "RAID/UI/Water veil"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
        _Drift ("Texture drift XY, opacity, depth", Vector) = (0,0,.1,.3)
        _Light ("Ray intensity", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Drift;
            float _Light;
            float hash(float2 p) { return frac(sin(dot(p,float2(37.1,97.3))) * 4375.21); }
            float noise(float2 p)
            {
                float2 c=floor(p), f=frac(p); f=f*f*(3-2*f);
                return lerp(lerp(hash(c),hash(c+float2(1,0)),f.x),lerp(hash(c+float2(0,1)),hash(c+1),f.x),f.y);
            }
            half4 frag(v2f_img i) : SV_Target
            {
                float2 uv=i.uv;
                if (_Light > 0) {
                    float shafts = noise(float2(uv.x*27 - uv.y*4.4,3)) * noise(float2(uv.x*11-uv.y*1.7,1));
                    return half4(.44,.83,.80, _Light * shafts * pow(saturate(uv.y),2.6) * smoothstep(.18,.6,uv.x));
                }
                float2 p = uv * float2(4,8) + _Drift.xy;
                float folds = noise(p)*.64 + noise(p*2.15)*.26 + noise(p*4.6)*.1;
                float height = (uv.y - _Drift.w - .065*sin(uv.x*6.2 + _Drift.x) - .08*(folds-.5)) * 7.5;
                float alpha = exp2(-height*height) * smoothstep(.24,.83,folds) * _Drift.z;
                half3 tint = half3(.21,.54,.58);
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint = GammaToLinearSpace(tint);
                #endif
                return half4(tint,alpha);
            }
            ENDCG
        }
    }
}
