using UnityEngine;

namespace Raid
{
    // The imported joint hierarchy retains Tripo's skin weights. Procedural motion and all
    // attachment points use the game's +Z swim axis, independent of the source bone axes.
    [DefaultExecutionOrder(890)]
    public sealed class TripoSwimRig : MonoBehaviour
    {
        public SkinnedMeshRenderer skin;
        public Transform[] joints;
        public Vector3[] bindPoints;
        public Transform[] poseDrivers;
        public Vector3[] driverOffsets;
        public Mesh shoalMesh;
        public Vector3[] flankRings;
        public Vector3 nose, beak;
        internal float mantlePhase, mantleEffort;
        public float[] armFlex=System.Array.Empty<float>();
        BoneWeight[] skinWeights;
        Vector3[] contactVertices;
        int[] bodyTriangles,tailTriangles;

        internal bool TryContact(bool tail,int triangle,Vector3 barycentric,out Vector3 point,out Vector3 normal)
        {
            contactVertices??=skin.sharedMesh.vertices;
            var faces=tail?(tailTriangles??=transform.Find("Caudal fin").GetComponent<MeshFilter>().sharedMesh.triangles):
                (bodyTriangles??=GetComponent<MeshFilter>().sharedMesh.triangles);
            int start=triangle*3;
            if(start<0 || start+2>=faces.Length){point=normal=default;return false;}
            Vector3 Vertex(int i)=>SkinVertex(faces[i],contactVertices[faces[i]]);
            var a=Vertex(start);var b=Vertex(start+1);var c=Vertex(start+2);
            point=a*barycentric.x+b*barycentric.y+c*barycentric.z;
            normal=Vector3.Cross(b-a,c-a).normalized;
            return true;
        }
        public static GameObject Prefab(string species) => Resources.Load<GameObject>("TripoFauna/"+species);

        void LateUpdate()
        {
            if (poseDrivers.Length==0) return;
            for (int i=0;i<joints.Length;i++)
            {
                var driver=poseDrivers[i];
                var position=driver.TransformPoint(driverOffsets[i]);
                var facing=driver.rotation;
                if(mantleEffort>0 && armFlex.Length>i && armFlex[i]>0)
                {
                    float flex=armFlex[i];
                    float delay=mantlePhase-flex*3.1f+bindPoints[i].x*.91f;
                    float wave=Mathf.Sin(delay)*mantleEffort*flex;
                    position+=transform.TransformVector(new Vector3(wave*.19f,Mathf.Cos(delay)*mantleEffort*flex*.12f,0));
                    facing*=Quaternion.Euler(-wave*9,wave*14,0);
                }
                joints[i].SetPositionAndRotation(position,facing);
            }
        }

        internal void PoseCatch(CatchFishModel fish,Transform tail)
        {
            for (int i=0;i<joints.Length;i++)
            {
                var p=bindPoints[i];
                if (p.z<-.43f)
                {
                    joints[i].SetPositionAndRotation(tail.TransformPoint(p+Vector3.forward*.43f),tail.rotation);
                    continue;
                }
                Vector3 centre=fish.Displace(p);
                var forward=fish.Displace(p+Vector3.forward*.015f)-centre;
                var up=fish.Displace(p+Vector3.up*.015f)-centre;
                joints[i].SetPositionAndRotation(transform.TransformPoint(centre),
                    transform.rotation*Quaternion.LookRotation(forward,up));
            }
        }

        internal Vector3 SkinVertex(int vertex,Vector3 point)
        {
            skinWeights??=skin.sharedMesh.boneWeights;
            var weight=skinWeights[vertex];
            Vector3 World(int i) => joints[i].TransformPoint(point-bindPoints[i]);
            var sum=World(weight.boneIndex0)*weight.weight0;
            if(weight.weight1>0)sum+=World(weight.boneIndex1)*weight.weight1;
            if(weight.weight2>0)sum+=World(weight.boneIndex2)*weight.weight2;
            if(weight.weight3>0)sum+=World(weight.boneIndex3)*weight.weight3;
            return transform.InverseTransformPoint(sum);
        }

        internal void PoseEel(Vector3[] path)
        {
            int last=path.Length-1;
            for(int i=0;i<joints.Length;i++)
            {
                var point=bindPoints[i];
                float u=Mathf.Clamp01(-point.z/3.7f)*last;
                int a=Mathf.Min(Mathf.FloorToInt(u),last-1);
                var centre=Vector3.Lerp(path[a],path[a+1],u-a);
                var rotation=Quaternion.LookRotation(path[a]-path[a+1],Vector3.up);
                var offset=point-Vector3.back*(3.7f*u/last);
                joints[i].SetPositionAndRotation(transform.TransformPoint(centre+rotation*offset),transform.rotation*rotation);
            }
        }
    }
}
