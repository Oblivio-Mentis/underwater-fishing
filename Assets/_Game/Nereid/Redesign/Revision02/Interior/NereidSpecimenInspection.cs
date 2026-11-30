using UnityEngine;

namespace Raid.Nereid
{
    /// <summary>The fish skin samples these two short-range cones only on landed fish.</summary>
    [DisallowMultipleComponent]
    public sealed class NereidSpecimenInspection : MonoBehaviour
    {
        public Light port, starboard;
        static readonly int[] Positions = {Shader.PropertyToID("_NereidTankPortPosition"), Shader.PropertyToID("_NereidTankStarboardPosition")};
        static readonly int[] Directions = {Shader.PropertyToID("_NereidTankPortDirection"), Shader.PropertyToID("_NereidTankStarboardDirection")};
        static readonly int[] Radiance = {Shader.PropertyToID("_NereidTankPortRadiance"), Shader.PropertyToID("_NereidTankStarboardRadiance")};
        static NereidSpecimenInspection active;
        static readonly int Inspection = Shader.PropertyToID("_SpecimenInspection");
        NereidVessel vessel;

        public static void MakeInspectable(SkinnedMeshRenderer skin, MaterialPropertyBlock properties = null)
        {
            if (!skin) return;
            if (properties == null)
            {
                properties = new MaterialPropertyBlock();
                skin.GetPropertyBlock(properties);
            }
            properties.SetFloat(Inspection,1);
            skin.SetPropertyBlock(properties);
        }

        void Awake() => vessel = GetComponentInParent<NereidVessel>();

        void LateUpdate()
        {
            if (NereidVessel.Active && vessel != NereidVessel.Active) return;
            active = this;
            Publish(port, 0);
            Publish(starboard, 1);
        }

        static void Publish(Light lamp, int id)
        {
            if (!lamp || !lamp.isActiveAndEnabled || lamp.intensity <= 0 || lamp.range <= .01f)
            {
                Shader.SetGlobalVector(Radiance[id],Vector4.zero);
                return;
            }
            var t = lamp.transform;
            var p = t.position;
            var d = t.forward;
            float outer = Mathf.Cos(lamp.spotAngle * Mathf.Deg2Rad * .5f);
            float inner = Mathf.Cos(lamp.innerSpotAngle * Mathf.Deg2Rad * .5f);
            var colour = lamp.color.linear * lamp.intensity;
            Shader.SetGlobalVector(Positions[id],new Vector4(p.x,p.y,p.z,1f/(lamp.range*lamp.range)));
            Shader.SetGlobalVector(Directions[id],new Vector4(d.x,d.y,d.z,outer));
            Shader.SetGlobalVector(Radiance[id],new Vector4(colour.r,colour.g,colour.b,1f/Mathf.Max(.012f,inner-outer)));
        }

        void OnDisable()
        {
            if (active != this) return;
            active = null;
            foreach (int id in Radiance) Shader.SetGlobalVector(id,Vector4.zero);
        }
    }
}
