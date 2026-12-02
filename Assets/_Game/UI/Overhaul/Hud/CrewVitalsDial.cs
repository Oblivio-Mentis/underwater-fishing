using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // Both gauges start at the foot of the dial. The short unpainted seam
    // separates their rounded ends even with a full tank and full health.
    public sealed class CrewVitalsDial : MaskableGraphic
    {
        const int Segments=96;
        const float Start=187f, Sweep=346f;
        static readonly Color Track=new(.41f,.49f,.50f,.53f);
        static readonly Color Health=new(.87f,.62f,.60f,.96f);
        static readonly Color Oxygen=new(.64f,.82f,.86f,.97f);
        float hp=-1,air=-1;

        public void SetReadings(float health,float oxygen)
        {
            if(Mathf.Abs(hp-health)<.001f && Mathf.Abs(air-oxygen)<.001f)return;
            hp=health;air=oxygen;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            float radius=Mathf.Min(rectTransform.rect.width,rectTransform.rect.height)*.5f-3;
            if(radius<12)return;
            Shade(mesh,radius);
            Stroke(mesh,radius,3.3f,1,Track);
            Stroke(mesh,radius-8.6f,2.7f,1,Track);
            Stroke(mesh,radius,3.3f,hp,hp<.25f?UiTheme.Red:Health);
            Stroke(mesh,radius-8.6f,2.7f,air,air<.14f?UiTheme.Amber:Oxygen);
        }

        static Vector2 Direction(float degrees)
        {
            float radians=degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(radians),Mathf.Cos(radians));
        }

        void Shade(VertexHelper mesh,float radius)
        {
            Vector2 origin=rectTransform.rect.center;
            var center=new Color(.025f,.061f,.070f,.51f);
            var edge=new Color(center.r,center.g,center.b,0);
            mesh.AddVert(origin,center,Vector2.zero);
            for(int i=0;i<=Segments;i++)
            {
                var ray=Direction(i*(360f/Segments));
                int vertex=mesh.currentVertCount;
                mesh.AddVert(origin+ray*(radius-4),center,Vector2.zero);
                mesh.AddVert(origin+ray*(radius+3),edge,Vector2.zero);
                if(i==0)continue;
                mesh.AddTriangle(0,vertex-2,vertex);
                mesh.AddTriangle(vertex-2,vertex-1,vertex+1);
                mesh.AddTriangle(vertex-2,vertex+1,vertex);
            }
        }

        void Stroke(VertexHelper mesh,float radius,float width,float fraction,Color ink)
        {
            if(fraction<=0)return;
            int steps=Mathf.CeilToInt(Segments*fraction);
            int start=mesh.currentVertCount;
            Color clear=ink;clear.a=0;
            Vector2 origin=rectTransform.rect.center;
            float half=width*.5f;
            for(int i=0;i<=steps;i++)
            {
                Vector2 dir=Direction(Start+Sweep*Mathf.Min(i/(float)Segments,fraction));
                mesh.AddVert(origin+dir*(radius+half+1),clear,Vector2.zero);
                mesh.AddVert(origin+dir*(radius+half-.25f),ink,Vector2.zero);
                mesh.AddVert(origin+dir*(radius-half+.25f),ink,Vector2.zero);
                mesh.AddVert(origin+dir*(radius-half-1),clear,Vector2.zero);
                if(i==0)continue;
                int a=start+(i-1)*4;
                for(int j=0;j<3;j++,a++)
                {
                    mesh.AddTriangle(a,a+4,a+1);
                    mesh.AddTriangle(a+1,a+4,a+5);
                }
            }
            Cap(mesh,origin,Direction(Start),radius,half,-1,ink);
            Cap(mesh,origin,Direction(Start+Sweep*fraction),radius,half,1,ink);
        }

        static void Cap(VertexHelper mesh,Vector2 origin,Vector2 radial,float radius,float half,int side,Color ink)
        {
            Vector2 at=origin+radial*radius;
            Vector2 tangent=new Vector2(radial.y,-radial.x)*side;
            Color clear=ink;clear.a=0;
            int center=mesh.currentVertCount;
            mesh.AddVert(at,ink,Vector2.zero);
            for(int i=0;i<=8;i++)
            {
                float a=i*Mathf.PI/8;
                var dir=radial*Mathf.Cos(a)+tangent*Mathf.Sin(a);
                int pair=mesh.currentVertCount;
                mesh.AddVert(at+dir*(half-.2f),ink,Vector2.zero);
                mesh.AddVert(at+dir*(half+.8f),clear,Vector2.zero);
                if(i==0)continue;
                mesh.AddTriangle(center,pair-2,pair);
                mesh.AddTriangle(pair-2,pair-1,pair+1);
                mesh.AddTriangle(pair-2,pair+1,pair);
            }
        }
    }
}