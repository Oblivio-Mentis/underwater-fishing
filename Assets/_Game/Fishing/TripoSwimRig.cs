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
        public Mesh fullSkin, distantSkin;
        [Tooltip("Projected body length as a fraction of screen height below which to use the distant skin.")]
        [Range(.01f,.12f)] public float distantScreenHeight = .045f;
        float nextLodCheck;
        Mesh ContactSkin => fullSkin ? fullSkin : skin.sharedMesh;

        void UpdateSkinLod()
        {
            if (!distantSkin || !fullSkin || Time.unscaledTime < nextLodCheck) return;
            nextLodCheck = Time.unscaledTime + .21f + .001f*(GetEntityId().GetHashCode() & 31);
            var look = UnderwaterLook.Instance;
            var eye = look && look.DiverCamera ? look.DiverCamera : Camera.main;
            if (!eye || eye.orthographic) return;
            var centre = transform.TransformPoint(fullSkin.bounds.center);
            var diameter = Vector3.Scale(fullSkin.bounds.size, transform.lossyScale).magnitude;
            float threshold = distantScreenHeight * (skin.sharedMesh == distantSkin ? 1.18f : 1f);
            float switchAt = diameter / (2f * Mathf.Tan(eye.fieldOfView * Mathf.Deg2Rad * .5f) * threshold);
            var target = (eye.transform.position - centre).sqrMagnitude > switchAt * switchAt ? distantSkin : fullSkin;
            if (skin.sharedMesh != target) skin.sharedMesh = target;
        }
        public Vector3[] flankRings;
        public Vector3 nose, beak;
        internal float mantlePhase, mantleEffort;
        public float[] armFlex=System.Array.Empty<float>();
        BoneWeight[] skinWeights;
        Vector3[] contactVertices;
        int[] bodyTriangles,tailTriangles;
        Vector4 entryStroke;
        float entryTime,entryMinZ,entryInvLength;

        internal SquidArmMotion ArmMotion { get; private set; }

        void Awake()
        {
            ArmMotion = GetComponent<SquidArmMotion>();
            if (ArmMotion) ArmMotion.Bind(this);
        }

        internal void ContinueApproach(Vector4 motion)
        {
            entryStroke=motion;
            entryTime=Time.time;
            var bounds=ContactSkin.bounds;
            entryMinZ=bounds.min.z;
            entryInvLength=1f/Mathf.Max(.01f,bounds.size.z);
        }

        // Match the incoming school's vertex bend at the joints, then transition into
        // the combat rig while drawing one opaque skin throughout the turn.
        Vector3 EntryPoint(Vector3 p,float phase)
        {
            float aft=1-Mathf.Clamp01((p.z-entryMinZ)*entryInvLength);
            float amplitude=entryStroke.y*entryStroke.w;
            if(entryStroke.z==4)
            {
                float squeeze=Mathf.Sin(phase)*amplitude*aft;
                p.x*=1-squeeze*.27f;
                p.y=p.y*(1-squeeze*.27f)+Mathf.Sin(phase+aft*3)*amplitude*.30f*(1-aft);
                p.z-=squeeze*.19f;
            }
            else
            {
                float mask=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,1,aft));
                p.x+=Mathf.Sin(phase-aft*4.1f)*mask*mask*amplitude;
                p.y+=Mathf.Cos(phase-aft*3.4f)*mask*amplitude*.15f;
            }
            return p;
        }

        internal bool TryContact(bool tail,int triangle,Vector3 barycentric,out Vector3 point,out Vector3 normal)
        {
            contactVertices??=ContactSkin.vertices;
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
            UpdateSkinLod();
            if (poseDrivers.Length==0) return;
            float elapsed=Time.time-entryTime;
            if(entryStroke.z>0 && elapsed>=.22f)entryStroke=default;
            float blend=entryStroke.z>0?Mathf.SmoothStep(0,1,elapsed/.22f):1;
            float phase=entryStroke.x+elapsed*5.5f;
            for (int i=0;i<joints.Length;i++)
            {
                var driver=poseDrivers[i];
                Vector3 position = default;
                Quaternion facing = Quaternion.identity;
                if (!ArmMotion || mantleEffort <= 0 || !ArmMotion.Pose(i, bindPoints[i], mantlePhase, mantleEffort, ref position, ref facing))
                {
                    position=driver.TransformPoint(driverOffsets[i]);
                    facing=driver.rotation;
                }
                if(!ArmMotion && mantleEffort>0 && armFlex.Length>i && armFlex[i]>0)
                {
                    float flex=armFlex[i];
                    float delay=mantlePhase-flex*3.1f+bindPoints[i].x*.91f;
                    float wave=Mathf.Sin(delay)*mantleEffort*flex;
                    position+=transform.TransformVector(new Vector3(wave*.19f,Mathf.Cos(delay)*mantleEffort*flex*.12f,0));
                    facing*=Quaternion.Euler(-wave*9,wave*14,0);
                }
                if(blend<1)
                {
                    var bind=bindPoints[i];
                    var p=EntryPoint(bind,phase);
                    var tangent=EntryPoint(bind+Vector3.forward*.02f,phase)-p;
                    position=Vector3.Lerp(transform.TransformPoint(p),position,blend);
                    facing=Quaternion.Slerp(transform.rotation*Quaternion.LookRotation(tangent,Vector3.up),facing,blend);
                }
                joints[i].SetPositionAndRotation(position,facing);
            }
        }

        internal void PoseCatch(CatchFishModel fish,Transform tail)
        {
            UpdateSkinLod();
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
            skinWeights??=ContactSkin.boneWeights;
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
            UpdateSkinLod();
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
