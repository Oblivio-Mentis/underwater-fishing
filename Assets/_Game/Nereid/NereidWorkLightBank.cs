using UnityEngine;

namespace Raid.Nereid
{
    // One bank on the authored hull. Legacy vessels bind their existing moving dock lamps instead.
    [DefaultExecutionOrder(550), DisallowMultipleComponent]
    public sealed class NereidWorkLightBank : MonoBehaviour
    {
        const int Capacity = 4;
        [Tooltip("Spotlights sampled by the reef, wildlife and water, in fixture order (maximum four).")]
        public Light[] sources = new Light[Capacity];

        [Tooltip("Relative scattering in the water between each flood and its working surface.")]
        [Range(0,2)] public float waterScatter = 1f;
        [Tooltip("Diffuse return from loose sediment around the four work light footprints.")]
        [Range(0,1)] public float sandReturn;

        static readonly int SandReturn = Shader.PropertyToID("_NereidWorkLightSandReturn");
        static readonly int WaterScatter = Shader.PropertyToID("_NereidWorkLightWaterScatter");
        static readonly int Positions = Shader.PropertyToID("_NereidWorkLightPositions");
        static readonly int Directions = Shader.PropertyToID("_NereidWorkLightDirections");
        static readonly int Radiance = Shader.PropertyToID("_NereidWorkLightRadiance");
        static readonly int Region = Shader.PropertyToID("_NereidWorkLightRegion");
        readonly Vector4[] positions = new Vector4[Capacity], directions = new Vector4[Capacity], radiance = new Vector4[Capacity];
        bool uploaded;
        float publishedScatter, publishedReturn;

        void OnEnable() => uploaded = false;

        void LateUpdate()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            bool changed = !uploaded || publishedScatter != waterScatter || publishedReturn != sandReturn;
            float maxRange = 0;
            Bounds centres = default;
            for (int i = 0; i < Capacity; i++)
            {
                Light lamp = sources != null && i < sources.Length ? sources[i] : null;
                Vector4 position = default, direction = default, flux = default;
                if (lamp && lamp.isActiveAndEnabled && lamp.type == LightType.Spot && lamp.intensity > 0 && lamp.range > 0)
                {
                    Transform mount = lamp.transform;
                    Vector3 p = mount.position, axis = mount.forward;
                    if (maxRange == 0) centres.center = p;
                    centres.Encapsulate(p);
                    maxRange = Mathf.Max(maxRange, lamp.range);
                    float outer = Mathf.Cos(lamp.spotAngle * .5f * Mathf.Deg2Rad);
                    float inner = Mathf.Cos(lamp.innerSpotAngle * .5f * Mathf.Deg2Rad);
                    Color colour = QualitySettings.activeColorSpace == ColorSpace.Linear ? lamp.color.linear : lamp.color;
                    position = new Vector4(p.x, p.y, p.z, 1f / (lamp.range * lamp.range));
                    direction = new Vector4(axis.x, axis.y, axis.z, outer);
                    flux = new Vector4(colour.r * lamp.intensity, colour.g * lamp.intensity, colour.b * lamp.intensity,
                        1f / Mathf.Max(.001f, inner - outer));
                }
                changed |= !positions[i].Equals(position) || !directions[i].Equals(direction) || !radiance[i].Equals(flux);
                positions[i] = position;
                directions[i] = direction;
                radiance[i] = flux;
            }
            if (!changed) return;
            float radius = centres.extents.magnitude + maxRange;
            Vector3 c = centres.center;
            publishedScatter = waterScatter;
            publishedReturn = sandReturn;
            Shader.SetGlobalFloat(SandReturn, sandReturn);
            Shader.SetGlobalFloat(WaterScatter, waterScatter);
            Shader.SetGlobalVector(Region, new Vector4(c.x, c.y, c.z, radius * radius));
            Shader.SetGlobalVectorArray(Positions, positions);
            Shader.SetGlobalVectorArray(Directions, directions);
            Shader.SetGlobalVectorArray(Radiance, radiance);
            uploaded = true;
        }

        void OnDisable()
        {
            if (!uploaded) return;
            Shader.SetGlobalVector(Region, Vector4.zero);
            System.Array.Clear(radiance, 0, Capacity);
            Shader.SetGlobalVectorArray(Radiance, radiance);
            uploaded = false;
        }
    }
}
