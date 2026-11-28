using UnityEngine;

namespace Raid.Nereid
{
    [DisallowMultipleComponent]
    [AddComponentMenu("RAID/Ocean vegetation cover")]
    public sealed class OceanVegetation : MonoBehaviour
    {
        [Tooltip("0 is shared. Otherwise the cover belongs to this expedition depth.")]
        [Min(0)] public int depth;
    }
}
