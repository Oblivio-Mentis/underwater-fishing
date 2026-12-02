Shader "Raid/Kraken Gullet"
{
    Properties
    {
        _Lining("Mucosal recesses",Color)=(.26,.085,.14,1)
        _Fold("Raised palatal muscle",Color)=(.63,.285,.32,1)
        [HDR] _Heat("Deep amber irritation",Color)=(1.34,.235,.047,1)
        _Wetness("Mucus around crests",Range(0,1))=.68
        [HideInInspector] _OralSignal("Meal position, inhalation, pressure, fire",Vector)=(-2,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Lining, _Fold, _Heat;
            float4 _OralSignal;
            half _Wetness;
            CBUFFER_END

            struct Input { float3 position:POSITION; float2 uv:TEXCOORD0; };
            struct Surface { float4 position:SV_POSITION; float3 world:TEXCOORD0; float2 uv:TEXCOORD1; };

            float Meal(float t)
            {
                float offset=(t-_OralSignal.x)/.144;
                return exp2(-offset*offset*1.7);
            }

            Surface Vert(Input input)
            {
                Surface output;
                float t=saturate(input.position.z/4.82);
                // Matches the curved centre-line followed by a whole fish through this mesh.
                float2 center=float2(1.73*pow(t,2.48),-2.58*pow(t,1.67));
                float a=input.uv.x*6.2831853;
                float distal=1-smoothstep(.70,1.0,t);
                float ripple=Meal(t)-.48*Meal(t-.18);
                float gape=.18*ripple-.105*_OralSignal.y+.16*_OralSignal.z+.14*_OralSignal.w;
                float pleat=cos(7*a+.83*sin(2*a+t*7)+t*3)*.033;
                input.position.xy=center+(input.position.xy-center)*(1+(gape+pleat)*distal);
                output.world=TransformObjectToWorld(input.position);
                output.position=TransformWorldToHClip(output.world);
                output.uv=input.uv;
                return output;
            }

            half4 Frag(Surface input) : SV_Target
            {
                float t=input.uv.y,a=input.uv.x*6.2831853;
                float helical=7*a+.83*sin(2*a+t*7)+t*3;
                float vein=.5+.5*cos(helical+.34*sin(11*a-t*15));
                float crest=smoothstep(.47,.95,vein);
                float bias=.5+.5*sin(a*3-t*5+.59*sin(a+t*9));
                float foldWave=.5+.5*cos(15*t+1.6*sin(a*2.0+.45)+.64*cos(3*a-t*5));
                float shallow=exp2(-t*5.9);
                half3 tissue=lerp(_Lining.rgb,_Fold.rgb,.17+.56*crest+.19*foldWave);
                half3 normal=normalize(cross(ddy(input.world),ddx(input.world)));
                half3 view=SafeNormalize(GetWorldSpaceViewDir(input.world));
                normal=faceforward(normal,-view,normal);
                Light light=GetMainLight();
                float cheek=.24+.76*saturate(dot(normal,light.direction)*.66+.36);
                float glint=pow(saturate(dot(normal,SafeNormalize(light.direction+view))),19);
                float wet=(.16+.84*crest)*_Wetness;
                float rolling=Meal(t);
                half3 color=tissue*(.46+.31*bias+.19*cheek+.23*rolling)*shallow;
                color+=(_Fold.rgb+half3(.024,.031,.036))*wet*(glint*.79+pow(foldWave,7)*.105)*shallow;
                color+=half3(.0026,.0012,.0033)*(1-shallow);
                // Heat wells up behind the turn, then travels forward into the same aperture as the flame.
                float charge=_OralSignal.y;
                float source=exp2(-abs(t-lerp(.60,.17,charge))*7.5);
                color+=_Heat.rgb*(source*charge*.58+_OralSignal.w*exp2(-t*3.1)*.84)*(.27+.5*crest+.24*foldWave);
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}
