using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Concentric rounded contours keep the stroke and its focus falloff uniform at every aspect.
    public sealed class JoinCodeFrame : MaskableGraphic
    {
        const int Segments=6, Ring=4*(Segments+1);
        float focus;
        public void SetFocus(bool active,float step)
        {
            float next=Mathf.MoveTowards(focus,active ? 1 : 0,step);
            if (next==focus) return;
            focus=next; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect=rectTransform.rect;
            if (rect.width<14 || rect.height<14) return;
            var white=new Color(.91f,.97f,.98f);
            void Contour(float inset,Color ink,float alpha)
            {
                ink.a=alpha;
                int start=mesh.currentVertCount;
                float r=7-inset;
                for(int corner=0;corner<4;corner++){
                    bool right=corner==0 || corner==3, upper=corner<2;
                    var centre=new Vector2(right ? rect.xMax-7 : rect.xMin+7,upper ? rect.yMax-7 : rect.yMin+7);
                    for(int j=0;j<=Segments;j++) {
                        float angle=(corner+(float)j/Segments)*Mathf.PI*.5f;
                        mesh.AddVert(centre+r*new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)),ink,Vector2.zero);
                    }
                }
                if(start==0) return;
                for(int j=0;j<Ring;j++){
                    int a=start+j,b=start+(j+1)%Ring;
                    mesh.AddTriangle(a-Ring,b-Ring,b); mesh.AddTriangle(a-Ring,b,a);
                }
            }
            Contour(0,white,0);
            Contour(1.7f,white,.04f+.16f*focus);
            Contour(2.4f,white,.54f+.40f*focus);
            Contour(3.4f,white,.54f+.40f*focus);
            Contour(4.4f,white,.035f+.12f*focus);
            var fill=new Color(.025f,.09f,.12f,.15f);
            Contour(6,fill,fill.a);
            int centre=mesh.currentVertCount; mesh.AddVert(rect.center,fill,Vector2.zero);
            for(int j=0;j<Ring;j++)mesh.AddTriangle(centre-Ring+j,centre-Ring+(j+1)%Ring,centre);
        }
    }
}
