Shader "RAID/UI/Water veil"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
        _SeaMist ("Silt density and surface light", 3D) = "black" {}
        _Shelter ("Light blocked by the painted figure at three depths", 2D) = "black" {}
        _Drift ("Texture drift XY, opacity, height", Vector) = (0,0,.1,.3)
        _View ("Painting parallax XY and evolving depth", Vector) = (0,0,0,0)
        _Light ("Ray intensity", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Drift, _View;
            float _Light;
            sampler3D _SeaMist;
            sampler2D _Shelter;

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
                    half3 ray = half3(.30,.58,.50);
                    #ifndef UNITY_COLORSPACE_GAMMA
                        ray = GammaToLinearSpace(ray);
                    #endif
                    return half4(ray, .75 * _Light * shafts * pow(saturate(uv.y),2.6) * smoothstep(.18,.6,uv.x));
                }

                // The three canvas draws sit on opposite sides of different painted arms.
                float nearPlane = saturate((.47-_Drift.w)/.32);
                float y = uv.y-_Drift.w;
                float bank = exp2(-y*y*lerp(32,46,nearPlane));
                if (bank < .009 || _Drift.z <= 0) return 0;
                float scale = lerp(1.42,.84,nearPlane);
                float seed = _Drift.w*7.9;
                float2 flow = uv - _Drift.xy + _View.xy;
                float2 centre = float2(.51+.12*sin(seed*3),_Drift.w+.025);
                float2 radius = (uv-centre)*float2(1.78,1);
                float roll = sin(_View.z*43+seed)*1.10*exp2(-dot(radius,radius)*31);
                float sn,cs;
                sincos(roll,sn,cs);
                flow += (float2(cs*radius.x-sn*radius.y,sn*radius.x+cs*radius.y)-radius)*float2(.562,1);
                float2 across = flow*float2(1.83,3.8)*scale;
                float3 broad = float3(flow*float2(.76,.97),seed*.71+_View.z*.62);
                float2 eddy = float2(tex3Dlod(_SeaMist,float4(broad,0)).r,
                                     tex3Dlod(_SeaMist,float4(broad+float3(.37,.23,.41),0)).r);
                across += float2(.20,.42)*(eddy-.36);
                // Turn the field away from the screen axes. The current pulls a lit edge around
                // a dense pocket instead of sliding an entire horizontal ribbon past the figure.
                float2 tilted = float2(dot(across,float2(.91,.42)),dot(across,float2(-.42,.91)));
                float3 start = float3(tilted + float2(seed,seed*.39),seed+_View.z);
                float2 shear = (uv-float2(.62,.66))*float2(.13,.21) + float2(.075,.035);
                half3 shade = half3(.035,.16,.15);
                half3 sun = half3(.26,.50,.44);
                #ifndef UNITY_COLORSPACE_GAMMA
                    shade = GammaToLinearSpace(shade);
                    sun = GammaToLinearSpace(sun);
                #endif
                float exposure = lerp(.36,1,smoothstep(.12,.48,uv.x));
                float amount = bank*_Drift.z*exposure*(.66+.39*eddy.x);
                float3 shelter = tex2D(_Shelter,uv+_View.xy*.35).rgb;
                float blocked = lerp(lerp(shelter.r,shelter.g,saturate(2*nearPlane)),shelter.b,saturate(2*nearPlane-1));
                float transmission = 1;
                float3 scattered = 0;
                [unroll] for (int step=0; step<8; step++)
                {
                    float z = (step+.5)/8.0;
                    float3 p = start + z * float3(shear,.21);
                    p.xy += (z-.5) * .026 * float2(sin(start.y*5.7+_View.z*4),cos(start.x*4.9-_View.z*3));
                    half2 silt = tex3Dlod(_SeaMist,float4(p,0)).rg;
                    float density = smoothstep(.13,.87,silt.r) * amount * (.20+.80*sin(UNITY_PI*z));
                    float extinction = 1-exp2(-density*.90);
                    float illumination = saturate(.09 + silt.g*1.13 + .09*z)*(1-blocked*lerp(.60,.82,z));
                    scattered += transmission * extinction * lerp(shade,sun,illumination);
                    transmission *= 1-extinction;
                }
                float alpha = 1-transmission;
                return half4(scattered/max(.0001,alpha),alpha);
            }
            ENDCG
        }
    }
}
