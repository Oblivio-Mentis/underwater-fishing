Shader "Raid/UI/Pause contour"
{
    Properties { [PerRendererData] _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; float4 state : COLOR; float2 pos : TEXCOORD0; };
            Output vert(Input v)
            {
                Output o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                float icon = floor((v.uv.x+1024)/2048);
                o.pos = v.uv - float2(icon*2048,0);
                o.state = float4(v.color.rg,icon*.5,v.color.a);
                return o;
            }
            float segment(float2 p, float2 a, float2 b)
            {
                float2 d = b-a;
                return length(p-a-d*saturate(dot(p-a,d)/dot(d,d)));
            }
            float glyph(float2 p, float id)
            {
                if (id < .25)
                {
                    float2 a=float2(-14,-18), b=float2(-14,18), c=float2(17,0);
                    return min(segment(p,a,b),min(segment(p,b,c),segment(p,c,a)));
                }
                if (id < .75)
                {
                    // One sector of an eight-tooth gear, mirrored about the tooth centre.
                    float angle=abs(frac(atan2(p.y,p.x)*1.27323954+.5)-.5)*.78539816;
                    float2 q=length(p)*float2(cos(angle),sin(angle));
                    float teeth=min(segment(q,float2(21,0),float2(21,3.8)),
                        min(segment(q,float2(21,3.8),float2(16.6,4.7)),segment(q,float2(16.6,4.7),float2(15.6,6.47))));
                    return min(teeth,abs(length(p)-6.8));
                }
                float jamb=min(segment(p,float2(-5,17),float2(18,17)),segment(p,float2(-5,-17),float2(18,-17)));
                jamb=min(jamb,segment(p,float2(18,-17),float2(18,17)));
                jamb=min(jamb,min(segment(p,float2(-5,17),float2(-5,12)),segment(p,float2(-5,-17),float2(-5,-12))));
                float arrow=min(segment(p,float2(-20,0),float2(7,0)),min(segment(p,float2(7,0),float2(.5,6.5)),segment(p,float2(7,0),float2(.5,-6.5))));
                return min(jamb,arrow);
            }
            float4 frag(Output i) : SV_Target
            {
                float2 p=i.pos;
                float2 q=abs(p)-float2(314-24,41-24);
                float boundary=length(max(q,0))+min(max(q.x,q.y),0)-24;
                float aa=max(.55, fwidth(boundary)*.62);
                float focus=i.state.r, press=i.state.g;
                float edge=abs(boundary);
                float core=(1-smoothstep(.15+.65*focus,1.05+aa+.55*focus,edge))*(.48+.50*focus);
                // End the halo inside the mesh, including at the brightest focus state.
                float sigma=2.6+1.9*focus;
                float nearHalo=exp(-.5*edge*edge/(sigma*sigma))*(.048+.19*focus);
                float softHalo=exp(-edge*edge/150)*(.009+.065*focus);
                float halo=(nearHalo+softHalo)*(1-smoothstep(22,31,edge));
                float inner=exp2(-edge/8.5)*step(boundary,0)*(.035+.12*focus+.22*press);
                float dist=min(glyph(p-float2(-215,0),i.state.b),segment(p,float2(-154,-21),float2(-154,21))+.38);
                float ink=1-smoothstep(.52,1.12+max(.42,fwidth(dist)*.50),dist);
                float white=saturate(core+halo+inner+ink*(.90+.10*focus));
                float backing=(1-smoothstep(-aa,aa,boundary))*(.58+.06*focus);
                float alpha=white+(1-white)*backing;
                float3 light=float3(.98,.985,.975)*white;
                float3 glass=float3(.018,.034,.038)*backing*(1-white);
                return float4((glass+light)*i.state.a, alpha*i.state.a);
            }
            ENDCG
        }
    }
}
