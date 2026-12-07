Shader "RAID/UI/Kraken Painting"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painted layer", 2D) = "white" {}
        _Wave ("Amplitude XY, phase, spatial frequency", Vector) = (0,0,0,0)
        _TipAngle ("Distal curl angle in radians", Float) = 0
        _Offset ("Layer offset in painting pixels", Vector) = (0,0,0,0)
        _Lid ("Is lid, closure, left and right seam heights", Vector) = (0,0,0,0)
        _PlateRect ("Crop in full painting UV", Vector) = (0,0,1,1)
        _Breath ("Mantle expansion in full painting UV", Vector) = (0,0,0,0)
        _WaterFlow ("Painted current travel XY and phase", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode] Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _Wave, _Offset, _Lid, _PlateRect, _Breath, _WaterFlow;
            float _TipAngle;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 path : TEXCOORD1; };
            struct Output { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            Output vert(Input v)
            {
                Output o;
                float phase = _Wave.z - v.path.x * _Wave.w;
                float s,c;
                sincos(_TipAngle * v.path.y, s, c);
                float2 lever = v.path.zw;
                v.vertex.xy += (c-1)*lever + s*float2(-lever.y,lever.x);
                v.vertex.xy += _Offset.xy + smoothstep(0, .9, v.path.x) * _Wave.xy * float2(sin(phase), cos(phase));
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                // Inverse mapping in a common painting space keeps both eye patches registered
                // with the mantle. The neck below the sockets is the fixed attachment.
                float2 canvas = _PlateRect.xy + i.uv * _PlateRect.zw;
                float crown = smoothstep(.44, .85, canvas.y);
                float side = clamp((canvas.x - .823) / .16, -1, 1);
                i.uv -= _Breath.xy * crown * float2(side,1) / _PlateRect.zw;
                if (any(_WaterFlow.xy))
                {
                    // Undulate the baked wisps below the shafts with the surface and rocks anchored.
                    float floorY = lerp(.20,.09,smoothstep(.22,.38,i.uv.x)) + .07*smoothstep(.87,.99,i.uv.x);
                    float band = smoothstep(floorY,floorY+.10,i.uv.y) * (1-smoothstep(.44,.62,i.uv.y));
                    float phase = 2*UNITY_PI*_WaterFlow.z + i.uv.x*3.4 + i.uv.y*2;
                    i.uv -= .5 * band * _WaterFlow.xy * float2(sin(phase),sin(phase+.9));
                }
                half4 paint = tex2D(_MainTex, i.uv);
                if (_Lid.x > .5)
                {
                    float seam = lerp(_Lid.z, _Lid.w, i.uv.x) - .085 * sin(UNITY_PI * i.uv.x);
                    float upper = lerp(1.02, seam - .016, _Lid.y);
                    float lower = lerp(-.02, seam + .016, _Lid.y);
                    float cover = max(smoothstep(upper-.009, upper+.009, i.uv.y),
                                      1-smoothstep(lower-.009, lower+.009, i.uv.y));
                    // The painted rim travels with each lid. Keep its outer attachment fixed.
                    float upperUV = lerp(seam, 1, saturate((i.uv.y-upper) / max(.001,1-upper)));
                    float lowerUV = seam * saturate(i.uv.y / max(.001,lower));
                    float skinY = i.uv.y >= seam ? upperUV : lowerUV;
                    paint.rgb = tex2D(_MainTex, float2(i.uv.x, lerp(skinY,i.uv.y,smoothstep(.94,1,_Lid.y)))).rgb;
                    paint.a *= cover;
                }
                // Grade the painted layers in display space, keeping their alpha and registration.
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint.rgb = LinearToGammaSpace(paint.rgb);
                #endif
                half luma = dot(paint.rgb, half3(.2126,.7152,.0722));
                half exposure = lerp(.59,.75,smoothstep(.04,.40,luma));
                half highlights = 1 - .20 * smoothstep(.47,.92,luma);
                paint.rgb = lerp(paint.rgb, luma.xxx, .22) * half3(.90,1,.80) * exposure * highlights;
                #ifndef UNITY_COLORSPACE_GAMMA
                    paint.rgb = GammaToLinearSpace(paint.rgb);
                #endif
                return paint;
            }
            ENDCG
        }
    }
}
