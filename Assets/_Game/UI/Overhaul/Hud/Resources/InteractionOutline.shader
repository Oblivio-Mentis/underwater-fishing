Shader "RAID/UI/Interaction Outline"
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
            struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half alpha : COLOR; };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.alpha = v.color.a;
                return o;
            }
            float4 _Bounds, _Panel, _Point, _State, _Optics;
            float segment(float2 p, float2 a, float2 b)
            {
                float2 d = b-a;
                return length(p-a-d*saturate(dot(p-a,d)/max(dot(d,d),0.00001)));
            }
            float stroke(float d,float radius,float aa)
            {
                return 1-smoothstep(radius-aa,radius+aa,d);
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 p=lerp(_Bounds.xy,_Bounds.zw,i.uv);
                float aa=max(0.42,0.55*max(fwidth(p.x),fwidth(p.y)));
                float w=_Panel.x, h=_Panel.y, divider=_Panel.z, cut=h*.94;
                float2 tl=float2(0,h), bl=float2(0,-h), br=float2(w-cut,-h), tip=float2(w,h*.13);
                // Nearest distance to the entire contour gives each joint exactly one halo.
                float border=min(min(segment(p,tl,float2(w-3,h)),segment(p,tl,bl)),
                                 min(segment(p,bl,br),segment(p,br,tip)));
                float divide=segment(p,float2(divider,-h*.67),float2(divider,h*.67));
                float a=_State.x, locked=_State.y, hold=_State.z;
                float frameAlpha=smoothstep(.15,.80,a)*lerp(1,.79,locked);
                float ink=stroke(border,_Optics.x,aa)*frameAlpha;
                float halo=exp2(-border*border*.17)*_Optics.y*frameAlpha;
                ink=max(ink,stroke(divide,.46,aa)*frameAlpha*.86);
                float2 m=_Point.xy;
                float2 delta=abs(p-m);
                float marker=abs(max(delta.x,delta.y)-4.6);
                float markAlpha=smoothstep(0,.35,a)*(1-_State.w);
                ink=max(ink,max(stroke(marker,.70,aa),stroke(length(p-m),1.25,aa)*_Point.w)*markAlpha);
                halo=max(halo,exp2(-marker*marker*.23)*.16*markAlpha);
                bool fromRight=m.x>w;
                float2 end=fromRight?tip:float2(0,-h*.18);
                float2 joint=end+float2((fromRight?1:-1)*min(29,max(7,abs(m.x-end.x)*.34)),0);
                float2 into=joint-m;
                float2 start=m+into*(5.2/max(max(abs(into.x),abs(into.y)),.01));
                float l1=distance(start,joint),l2=distance(joint,end);
                float along=smoothstep(.05,.70,a)*(l1+l2);
                float connector=segment(p,start,lerp(start,joint,saturate(along/max(.01,l1))));
                if(along>=l1) connector=min(connector,segment(p,joint,lerp(joint,end,saturate((along-l1)/max(.01,l2)))));
                ink=max(ink,stroke(connector,.58,aa)*markAlpha*.91);
                halo=max(halo,exp2(-connector*connector*.27)*.11*markAlpha);
                float2 k=p-float2(divider*.5,0);
                if(locked>.5)
                {
                    float shackle=max(abs(length(k-float2(0,3))-4.4)-1.0,-(k.y-3));
                    float legs=max(abs(abs(k.x)-4.4)-1.0,abs(k.y-2)-2);
                    float body=max(abs(k.x)-6.4,abs(k.y+3)-5);
                    float hole=length(k-float2(0,-2.5))-1.55;
                    float lockShape=min(min(shackle,legs),max(body,-hole));
                    ink=max(ink,(1-smoothstep(-aa,aa,lockShape))*frameAlpha);
                }
                if(hold>0)
                {
                    float ring=abs(length(k)-min(h*.83,divider*.46));
                    float angle=frac(atan2(k.x,k.y)/6.2831853+1);
                    ink=max(ink,stroke(ring,.72,aa)*(angle<hold?1:.15)*frameAlpha);
                }
                float edge=max(max(-p.x,p.x-w),max(abs(p.y)-h,(p.x-br.x)-(p.y+h)*cut/(h+tip.y)));
                float fill=(1-smoothstep(-aa,aa,edge))*_Optics.z*frameAlpha;
                float light=saturate(ink+halo*(1-ink));
                float opacity=light+(1-light)*fill;
                return half4((light+(1-light)*fill*.012).xxx*i.alpha,opacity*i.alpha);
            }
            ENDCG
        }
    }
}
