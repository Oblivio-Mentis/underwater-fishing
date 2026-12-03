using UnityEngine;

namespace Raid.Nereid
{
    // The cone is an authored child of a real spotlight. Its volume follows the same dimmer as the fixture.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class NereidPracticalBeam : MonoBehaviour
    {
        public static readonly Color WorkLightColour = new(.93f, .958f, .98f);
        [SerializeField] Light source;
        [SerializeField, Range(0f, 20f)] float scatter = 9f;
        static readonly int Scatter = Shader.PropertyToID("_LocalScatter");
        MeshRenderer volume;
        MaterialPropertyBlock properties;
        Vector4 previous;
        float reach, angle, parentScale;

        void OnEnable()
        {
            volume = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
            previous = new Vector4(-1,-1,-1,-1);
            reach = -1;
            UpdateBeam();
        }

        void LateUpdate() => UpdateBeam();

        void OnDisable()
        {
            if (volume) volume.enabled = false;
        }

        void UpdateBeam()
        {
            if (!source || !volume) return;
            bool lit = source.isActiveAndEnabled && source.intensity > .01f && scatter > 0f;
            if (volume.enabled != lit) volume.enabled = lit;
            if (!lit) return;
            // The hull can be instanced at a different uniform scale from its prefab.
            float scale = Mathf.Max(.001f, Mathf.Abs(source.transform.lossyScale.z));
            if (reach != source.range || angle != source.spotAngle || parentScale != scale)
            {
                reach = source.range;
                angle = source.spotAngle;
                parentScale = scale;
                float length = reach / scale;
                float radius = length * Mathf.Tan(angle * .5f * Mathf.Deg2Rad);
                transform.localScale = new Vector3(radius, radius, length);
            }
            Color tint = source.color.linear * (source.intensity * scatter);
            Vector4 light = new Vector4(tint.r, tint.g, tint.b, 1f);
            if (light == previous) return;
            previous = light;
            volume.GetPropertyBlock(properties);
            properties.SetVector(Scatter, light);
            volume.SetPropertyBlock(properties);
        }
    }
}
