Shader "Raid/UI/Exit Menu Blur"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZTest Always ZWrite Off
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex;
        float _ExitBlurStep;
        half4 Filter(float2 uv,float2 stepUV)
        {
            half3 c=tex2D(_MainTex,uv).rgb*.227028;
            c+=(tex2D(_MainTex,uv+stepUV*1.384615).rgb+tex2D(_MainTex,uv-stepUV*1.384615).rgb)*.316216;
            c+=(tex2D(_MainTex,uv+stepUV*3.230769).rgb+tex2D(_MainTex,uv-stepUV*3.230769).rgb)*.070270;
            return half4(c,1);
        }
        half4 Horizontal(v2f_img i):SV_Target {return Filter(i.uv,float2(_ExitBlurStep,0));}
        half4 Vertical(v2f_img i):SV_Target {
            half4 c=Filter(i.uv,float2(0,.00275));
            #ifdef UNITY_COLORSPACE_GAMMA
            c.rgb*=.71;
            #else
            c.rgb*=.47;
            #endif
            return c;
        }
        ENDCG
        Pass {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Horizontal
            ENDCG
        }
        Pass {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Vertical
            ENDCG
        }
    }
}
