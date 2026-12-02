using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SkillWires : MaskableGraphic
    {
        public struct Link
        {
            public SkillId? From, To;
            public Vector2[] Points;
            public Color Tint;
            public bool Owned;
            public Link(SkillId? from, SkillId? to, params object[] path) { From = from; To = to; Points = null; Tint = default; Owned = false; }
            public Link(SkillId? from, SkillId? to, Vector2 start, Vector2 end, Color tint, bool owned)
            { From = from; To = to; Points = new[] { start, end }; Tint = tint; Owned = owned; }
        }

        readonly List<Link> links = new();
        [Min(1)] public float width = 2f;
        [Range(0, .6f)] public float halo = .22f;
        public Color unavailable = new(.18f, .24f, .27f, .8f);

        internal void SetLinks(IEnumerable<Link> paths)
        {
            links.Clear();
            if (paths != null) links.AddRange(paths);
            if (links.Count == 0) impulseEnds = 0;
            SetVerticesDirty();
        }

        [Min(.1f)] public float impulseSeconds = .58f;
        float impulseEnds;
        Vector2 impulseAt;
        internal void Illuminate(Vector2 source){ impulseAt=source; impulseEnds=Time.unscaledTime+impulseSeconds; SetVerticesDirty(); }
        void Update()
        {
            if(impulseEnds==0)return;
            if(Time.unscaledTime>=impulseEnds)impulseEnds=0;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            foreach (var link in links)
            {
                if (link.Points == null) continue;
                Color tint = link.Owned ? Color.Lerp(link.Tint, UiTheme.Text, .32f) : Color.Lerp(unavailable, link.Tint, .68f);
                for (int i = 1; i < link.Points.Length; i++) Curve(mesh, link.Points[i - 1], link.Points[i], tint);
            }
        }

        void Curve(VertexHelper mesh, Vector2 start, Vector2 end, Color tint)
        {
            // The curve leaves and enters vertically within the band of free space between rows.
            float dy=end.y-start.y;
            float dx=end.x-start.x;
            var a=start+new Vector2(0,dy*.65f);
            var b=end-new Vector2(0,dy*.62f);
            bool from=(start-impulseAt).sqrMagnitude<125*125 && Mathf.Abs(start.x-impulseAt.x)<1;
            bool to=(end-impulseAt).sqrMagnitude<125*125 && Mathf.Abs(end.x-impulseAt.x)<1;
            float elapsed=1-(impulseEnds-Time.unscaledTime)/impulseSeconds;
            int samples=Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(dx)/28),8,42);
            for(int i=0;i<=samples;i++)
            {
                float t=i/(float)samples,s=1-t;
                var point=s*s*s*start+3*s*s*t*a+3*s*t*t*b+t*t*t*end;
                var normal=Vector2.Perpendicular((s*s*(a-start)+2*s*t*(b-a)+t*t*(end-b)).normalized);
                float pulse=impulseEnds>0 && (from||to) ? Mathf.SmoothStep(0,1,1-Mathf.Abs((from?t:1-t)-elapsed)*5.5f) : 0;
                float socket=Mathf.Pow(Mathf.Abs(2*t-1),12);
                float core=width*(.69f+.65f*socket+.30f*pulse);
                int at=mesh.currentVertCount;
                Color ink=Color.Lerp(tint,UiTheme.Text,.14f+.75f*pulse);
                var edge=new Color(ink.r,ink.g,ink.b,0);
                var mid=new Color(ink.r,ink.g,ink.b,.31f+.3f*pulse);
                mesh.AddVert(point-normal*(core+4),edge,Vector2.zero);
                mesh.AddVert(point-normal*core,mid,Vector2.zero);
                mesh.AddVert(point,ink,Vector2.zero);
                mesh.AddVert(point+normal*core,mid,Vector2.zero);
                mesh.AddVert(point+normal*(core+4),edge,Vector2.zero);
                if(i==0)continue;
                for(int band=0;band<4;band++){
                    int j=at+band;
                    mesh.AddTriangle(j-5,j-4,j);mesh.AddTriangle(j,j-4,j+1);
                }
            }
        }

    }
}
