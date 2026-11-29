using UnityEngine;

namespace Raid
{
    public struct CreatureAnchorSample
    {
        public Vector3 position, direction, velocity;
        public float area;
    }

    [DisallowMultipleComponent]
    public sealed class CreatureVfxRig : MonoBehaviour
    {
        [SerializeField] CreaturePresentationProfile profile;
        public CreaturePresentationProfile Profile => profile;
        CatchFishModel fish;
        CreaturePresentationProfile bound;
        Transform[] bones, overrides;
        string[] paths;
        Vector3[] previous, speeds;
        double[] clocks;
        double poseClock=double.NaN;
        public void SetPresentationClock(double seconds) => poseClock=seconds;

        public static CreatureVfxRig GetOrBind(Transform model, string speciesId)
        {
            if (!model) return null;
            if (!model.TryGetComponent(out CreatureVfxRig rig)) rig = model.gameObject.AddComponent<CreatureVfxRig>();
            if (!rig.profile) rig.profile = CreaturePresentationProfile.Load(speciesId);
            rig.EnsureBound();
            return rig;
        }

        void EnsureBound()
        {
            if (!profile || (bound == profile && bones != null && bones.Length == profile.anchors.Length)) return;
            bound = profile;
            TryGetComponent(out fish);
            int count = profile.anchors.Length;
            bones = new Transform[count];
            paths = new string[count];
            overrides = new Transform[count];
            previous = new Vector3[count];
            clocks = new double[count];
            speeds = new Vector3[count];
            for (int i=0;i<count;i++) clocks[i] = -1;
        }

        public bool TrySample(CreaturePart part,out CreatureAnchorSample sample,int occurrence=0)
        {
            EnsureBound();
            if (profile) for (int i=0;i<profile.anchors.Length;i++)
                if (profile.anchors[i].part == part && occurrence-- == 0) return TrySampleIndex(i,out sample);
            sample=default;
            return false;
        }

        public bool TryEmission(CreaturePart part,out CreatureAnchorSample sample,out CreatureBinding settings,int occurrence=0)
        {
            EnsureBound();
            settings=null;
            sample=default;
            if (!profile) return false;
            for (int i=0;i<profile.anchors.Length;i++)
            {
                var binding=profile.anchors[i];
                if (binding.part!=part || occurrence--!=0) continue;
                settings=binding;
                return binding.enabled && TrySampleIndex(i,out sample);
            }
            return false;
        }

        public void OverrideAnchor(CreaturePart part,Transform anchor)
        {
            EnsureBound();
            if (profile) for (int i=0;i<profile.anchors.Length;i++)
                if (profile.anchors[i].part==part) { overrides[i]=anchor; clocks[i]=-1; }
        }

        public bool TrySampleIndex(int index,out CreatureAnchorSample sample)
        {
            sample=default;
            EnsureBound();
            if (!profile || index<0 || index>=profile.anchors.Length) return false;
            var a=profile.anchors[index];
            Vector3 local=a.position, axis=Quaternion.Euler(a.euler)*Vector3.forward;
            var frame=BindingFrame(index);
            if (!frame) return false;
            if (overrides[index]) local=Vector3.zero;
            if (fish && frame==transform)
            {
                axis=fish.Displace(local+axis*.01f)-fish.Displace(local);
                local=fish.Displace(local);
            }
            sample.position=frame.TransformPoint(local);
            sample.direction=frame.TransformVector(axis).normalized;
            sample.area=a.radius*Mathf.Max(.001f,Mathf.Abs(frame.lossyScale.x));
            double now=double.IsNaN(poseClock)?(Application.isPlaying?Time.timeAsDouble:Time.realtimeSinceStartupAsDouble):poseClock;
            if (now<clocks[index] || now-clocks[index]>.0001)
            {
                double dt=now-clocks[index];
                if (clocks[index]>=0 && dt>0 && dt<.5)
                    speeds[index]=Vector3.ClampMagnitude((sample.position-previous[index])/(float)dt,32);
                else speeds[index]=Vector3.zero;
                previous[index]=sample.position;
                clocks[index]=now;
            }
            sample.velocity=speeds[index];
            return true;
        }

        public Transform BindingFrame(int index)
        {
            EnsureBound();
            if (!profile || index<0 || index>=profile.anchors.Length) return null;
            if (overrides[index]) return overrides[index];
            string path=profile.anchors[index].bone;
            if (string.IsNullOrEmpty(path)) return fish ? transform : null;
            if (paths[index]!=path)
            {
                paths[index]=path;
                bones[index]=transform.Find(path);
            }
            return bones[index];
        }

#if UNITY_EDITOR
        SquidTongueView previewTongue;
        Transform previewTip;
        public void PreviewTongue(bool extending,float seconds)
        {
            if(!profile || profile.species!="Abductor")return;
            if(!previewTongue)
            {
                if(!extending)return;
                previewTongue=SquidTongueView.Attach(transform);
                if(!previewTongue)return;
                previewTip=new GameObject("Tongue contact preview").transform;
                previewTip.SetParent(transform,false);
                OverrideAnchor(CreaturePart.TongueTip,previewTip);
            }
            if(!TrySample(CreaturePart.TongueRoot,out var root))return;
            float travel=extending?Mathf.Sin(Mathf.Clamp01(Mathf.Repeat(seconds,1.55f)/1.28f)*Mathf.PI):0;
            var direction=(transform.forward+transform.right*.19f+transform.up*.05f).normalized;
            previewTip.SetPositionAndRotation(root.position+direction*(travel*1.68f),Quaternion.LookRotation(direction));
            previewTongue.Present(root.position,previewTip.position,null,0,seconds*5,false);
        }
#endif

        public void PreviewPose(FishBehaviour phase,float seconds,bool dead=false)
        {
            EnsureBound();
            if (fish) fish.PreviewPose(phase,seconds,dead);
        }
    }
}
