using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Geometry is in canvas units; the enclosing Selectable keeps a larger hit area.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SettingsGlyph : MaskableGraphic
    {
        public bool knob, right;
        float glow;
        internal void Highlight(float amount)
        {
            if(Mathf.Approximately(glow,amount))return;
            glow=amount;SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if(knob){
                var c=rectTransform.rect.center;
                for(int ring=0;ring<3;ring++){
                    float radius=ring==0?13:ring==1?8:6.5f;
                    var tint=color;tint.a*=ring==0?0:ring==1?.09f+.38f*glow:1;
                    for(int i=0;i<24;i++){
                        float a=i*Mathf.PI/12;mesh.AddVert(c+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,tint,Vector2.zero);
                        if(ring>0){int k=ring*24+i,n=ring*24+(i+1)%24;mesh.AddTriangle(k-24,k,n);mesh.AddTriangle(k-24,n,n-24);}
                    }
                }
                mesh.AddVert(c,color,Vector2.zero);for(int i=0;i<24;i++)mesh.AddTriangle(48+i,72,48+(i+1)%24);
            }else{
                float d=right?1:-1;var center=rectTransform.rect.center;
                Vector2[] path={new(-d*4,9),new(d*4,0),new(-d*4,-9)};
                for(int pass=0;pass<2;pass++)for(int i=0;i<2;i++){
                    var a=center+path[i];var b=center+path[i+1];var v=b-a;var n=new Vector2(-v.y,v.x).normalized*(pass==0?3.5f:1.25f);
                    var tint=color;if(pass==0)tint.a*=glow*.19f;
                    int k=mesh.currentVertCount;mesh.AddVert(a+n,tint,Vector2.zero);mesh.AddVert(a-n,tint,Vector2.zero);
                    mesh.AddVert(b-n,tint,Vector2.zero);mesh.AddVert(b+n,tint,Vector2.zero);
                    mesh.AddTriangle(k,k+1,k+2);mesh.AddTriangle(k,k+2,k+3);
                }
            }
        }
    }
}
