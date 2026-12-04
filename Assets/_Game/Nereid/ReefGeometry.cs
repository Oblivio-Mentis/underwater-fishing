using System.Collections.Generic;
using UnityEngine;

namespace Raid.Nereid
{
    // Low-poly forms share indexed rings, vertex colours, and a single draw per material.
    sealed class ReefGeometry
    {
        readonly List<Vector3> points=new();
        readonly List<Color> colours=new();
        readonly List<int> indices=new();
        List<Vector4> practicals;
        List<Vector2> bladeFlex;
        List<Vector2> sandCover;
        float longestFlex;
        List<int> distantIndices;
        int nextNearIndex;
        internal bool HasDistantShape => distantIndices != null;

        // Only selected shapes supply a coarser index stream. Shapes sharing this
        // chunk before, between and after them are copied from LOD 0 verbatim.
        internal List<int> BeginDistantShape()
        {
            distantIndices ??= new List<int>();
            CopyUnchangedIndices();
            return distantIndices;
        }

        internal void EndDistantShape() => nextNearIndex = indices.Count;

        void CopyUnchangedIndices()
        {
            for (; nextNearIndex < indices.Count; nextNearIndex++)
                distantIndices.Add(indices[nextNearIndex]);
        }

        // Station geometry is batched across rooms. Each room keeps the local source for its
        // emergency lighting in UV1, so a lit shelf never illuminates through the next bulkhead.
        internal void SetPractical(int first, Vector3 lamp, int circuit)
        {
            practicals ??= new List<Vector4>();
            while (practicals.Count < first) practicals.Add(Vector4.zero);
            var data = new Vector4(lamp.x, lamp.y, lamp.z, circuit == 1 ? 1f : 0f);
            while (practicals.Count < points.Count) practicals.Add(data);
        }

        internal int VertexCount => points.Count;
        public int Add(Vector3 point, Color colour)
        {
            points.Add(point);colours.Add(colour);return points.Count-1;
        }
        // Most chunks use one mesh for drawing and contact. A sand-covered station keeps
        // the original contact triangles where its render surface follows exposed room lids.
        List<int> contactIndices;
        int nextContactIndex;
        void CopyContactIndices()
        {
            contactIndices ??= new List<int>();
            for (; nextContactIndex < indices.Count; nextContactIndex++) contactIndices.Add(indices[nextContactIndex]);
        }

        internal void ContactQuad(int a, int b, int c, int d)
        {
            CopyContactIndices();
            contactIndices.Add(a); contactIndices.Add(b); contactIndices.Add(c);
            contactIndices.Add(a); contactIndices.Add(c); contactIndices.Add(d);
        }

        internal void BeginVisualSurface() => CopyContactIndices();
        internal void EndVisualSurface() => nextContactIndex = indices.Count;

        internal Mesh ContactMesh(Mesh drawn)
        {
            if (contactIndices == null) return drawn;
            CopyContactIndices();
            var mesh = new Mesh { name = drawn.name + " contact", indexFormat = drawn.indexFormat };
            mesh.SetVertices(points);
            mesh.SetTriangles(contactIndices, 0);
            return mesh;
        }

        // A station shares its solid chunk with exposed limestone. Tag only the connected sand cap.
        internal int AddStationSand(Vector3 point, Color pigment)
        {
            sandCover ??= new List<Vector2>();
            while (sandCover.Count < points.Count) sandCover.Add(Vector2.zero);
            sandCover.Add(Vector2.right);
            return Add(point, pigment);
        }

        internal int AddGrassLeaf(Vector3 point, Color colour, float flex, float phase)
        {
            bladeFlex ??= new List<Vector2>();
            while (bladeFlex.Count < points.Count) bladeFlex.Add(Vector2.zero);
            bladeFlex.Add(new Vector2(flex, phase));
            longestFlex = Mathf.Max(longestFlex, flex);
            return Add(point, colour);
        }

        public void Face(int a,int b,int c) {indices.Add(a);indices.Add(b);indices.Add(c);}
        public void Quad(int a,int b,int c,int d) {Face(a,b,c);Face(a,c,d);}

        internal void Kelp(Vector3 root,float size,float yaw,Color low,Color high)
        {
            var forward=new Vector3(Mathf.Cos(yaw),0,Mathf.Sin(yaw));
            var side=Vector3.Cross(Vector3.up,forward);
            int first=VertexCount;
            for(int i=0;i<=5;i++)
            {
                float t=i/5f;
                var mid=root+Vector3.up*(size*2.1f*t)+forward*size*(.5f*t+.42f*t*t)+side*Mathf.Sin(t*6+yaw)*size*.17f;
                float width=(Mathf.Sin(t*Mathf.PI)*.21f+.01f)*size;
                var colour=Color.Lerp(low,high,t);
                Add(mid-side*width,colour);
                Add(mid+forward*width*.25f,colour*1.1f);
                Add(mid+side*width,colour);
                if(i==0)continue;
                for(int k=0;k<2;k++)
                {
                    int q=first+(i-1)*3+k;
                    Quad(q,q+3,q+4,q+1);
                }
            }
        }

        public void Tube(Vector3[] path, float[] radii, Color color, int sides=8, float height=1)
        {
            int start=points.Count;
            Vector3 axis=Vector3.zero;
            for(int i=0;i<path.Length;i++)
            {
                var tangent=(path[Mathf.Min(i+1,path.Length-1)]-path[Mathf.Max(i-1,0)]).normalized;
                if(i==0) axis=Mathf.Abs(Vector3.Dot(tangent,Vector3.up))>.9f?Vector3.right:Vector3.Cross(tangent,Vector3.up).normalized;
                axis=Vector3.ProjectOnPlane(axis,tangent).normalized;
                var other=Vector3.Cross(tangent,axis);
                for(int j=0;j<sides;j++)
                {
                    float angle=2*Mathf.PI*j/sides;
                    Add(path[i]+radii[i]*(axis*Mathf.Cos(angle)+other*(height*Mathf.Sin(angle))),color*(.9f+.1f*Mathf.Sin(angle+.8f)));
                }
                if(i==0) continue;
                for(int j=0;j<sides;j++)
                {
                    int a=start+(i-1)*sides+j,b=start+(i-1)*sides+(j+1)%sides;
                    Quad(a,b,b+sides,a+sides);
                }
            }
            int cap=Add(path[0],color),end=Add(path[path.Length-1],color);
            for(int j=0;j<sides;j++)
            {
                int a=start+j,b=start+(j+1)%sides,extension=(path.Length-1)*sides;
                Face(cap,b,a);Face(end,a+extension,b+extension);
            }
        }

        public Mesh Mesh(string name, Vector3[] normals = null)
        {
            var result=new Mesh{name=name};
            if(points.Count>65534) result.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            result.SetVertices(points);
            if (practicals != null)
            {
                while (practicals.Count < points.Count) practicals.Add(Vector4.zero);
                result.SetUVs(1, practicals);
            }
            if (sandCover != null)
            {
                while (sandCover.Count < points.Count) sandCover.Add(Vector2.zero);
                result.SetUVs(2, sandCover);
            }
            result.SetColors(colours);
            result.SetTriangles(indices,0);
            if (normals == null) result.RecalculateNormals();
            else result.normals = normals;
            if (HasDistantShape)
            {
                CopyUnchangedIndices();
                result.lodCount = 2;
                result.SetIndices(distantIndices, MeshTopology.Triangles, 0, 1, false, 0);
            }
            if (bladeFlex != null)
            {
                while (bladeFlex.Count < points.Count) bladeFlex.Add(Vector2.zero);
                result.SetUVs(3, bladeFlex);
                var bounds = result.bounds;
                float pad = .30f * longestFlex;
                bounds.Expand(new Vector3(pad, .08f, pad));
                result.bounds = bounds;
            }
            return result;
        }
    }
}
