Shader "RAID/UI/Fish School"
{
    Properties { [PerRendererData] _MainTex ("School masks", 2D) = "black" {} _Water ("Water masks", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Water;
            float4 _Layout, _Edge, _WaterLight, _CoreLight, _Field, _Swim, _Shaft;
            float _Clock, _Visibility;
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 tile : TEXCOORD1; float4 motion : TEXCOORD2; };
            struct Output { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 waterPos : TEXCOORD1; float2 ink : TEXCOORD2; };
            float2 rotate(float2 v, float angle)
            {
                float s,c; sincos(angle,s,c); return float2(c*v.x-s*v.y,s*v.x+c*v.y);
            }
            Output vert(Input v)
            {
                Output o;
                float2 local=v.tile.xy, p=local;
                float kind=v.tile.z, t=_Clock, alpha=1;
                float4 m=v.motion;
                if (kind==1)
                {
                    float wave=t*_Shaft.x+_Shaft.z;
                    float total=0, selected=0;
                    [unroll] for (int j=0;j<7;j++)
                    {
                        float w=.5+.5*cos(wave+2.4*j+.24*sin(.53*wave+1.7*j));
                        w=w*w*w+.018;
                        if(j<m.z) total+=w;
                        if(j==m.y) selected=w;
                    }
                    float direction=m.x+_Shaft.y*sin(.64*wave+1.9*m.y);
                    p=rotate(local+float2(.175,0),direction);
                    alpha=1.36*selected/max(.01,total)*_Field.w;
                }
                else if (kind==2)
                {
                    float life=frac(m.w+t*m.z/m.y);
                    float2 dir=float2(cos(m.x),sin(m.x));
                    p+=dir*life*m.y;
                    alpha=_Layout.w*(.38+.62*m.w)*smoothstep(0,.11,life)*(1-smoothstep(.88,1,life));
                }
                else if (kind==3)
                {
                    float phase=m.x+t*_Swim.x+.022*sin(t*.54+3*m.x);
                    float rho=_Swim.y+m.y+_Swim.z*sin(t*.67+m.x*2.7);
                    float2 center=rho*float2(sin(phase),cos(phase));
                    float beat=t*(2.5+.36*m.z)+5*m.x;
                    float tail=1-smoothstep(.16,.67,v.tile.w);
                    local.y-=local.x*local.x/(2*rho);
                    local.y+=m.w*.073*tail*sin(beat+v.tile.w*3);
                    p=center+rotate(local,-phase+.046*sin(beat-.4));
                }
                v.vertex.xy+=(p-v.tile.xy)*_Layout.x;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv; o.waterPos=v.tile.xy; o.ink=float2(kind,alpha);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                float3 rgb; float alpha=1;
                if (i.ink.x<.5)
                {
                    float2 p=i.waterPos;
                    float3 masks=tex2D(_Water,saturate(p*float2(.5,1)+.5)).rgb;
                    float r=length(p);
                    float rimDistance=min(abs(r-.393),abs(r-.482));
                    float ring=1-smoothstep(0,max(fwidth(r),.0025*_Field.z),rimDistance);
                    ring+=.22*(1-smoothstep(0,.009*_Field.z,rimDistance));
                    float rim=(_Field.y*ring*(.75+.48*saturate(-p.x+p.y)))+1.12*masks.b;
                    rgb=lerp(_Edge.rgb,_WaterLight.rgb,masks.r)+(_CoreLight.rgb-_WaterLight.rgb)*masks.g*_Field.x;
                    rgb+=rim*float3(.025,.073,.092);
                }
                else
                {
                    float3 masks=tex2D(_MainTex,i.uv).rgb;
                    if (i.ink.x<1.5) { rgb=float3(.115,.397,.51); alpha=masks.b*i.ink.y*.65; }
                    else if (i.ink.x<2.5) { rgb=float3(.24,.43,.52); alpha=masks.b*i.ink.y; }
                    else
                    {
                        float halo=pow(max(.00001,masks.g),1/_Shaft.w)*_Swim.w;
                        alpha=saturate(masks.r+(1-masks.r)*halo);
                        rgb=lerp(float3(.65,.85,.96),float3(.985,.995,1),masks.r);
                    }
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb=GammaToLinearSpace(rgb);
                #endif
                return half4(rgb,alpha*_Visibility);
            }
            ENDCG
        }
    }
}
