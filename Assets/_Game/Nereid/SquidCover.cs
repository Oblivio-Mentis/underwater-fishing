using UnityEngine;

namespace Raid.Nereid
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshCollider))]
    public sealed class SquidCover : MonoBehaviour
    {
        internal const int QueryLayer=2;

#if UNITY_EDITOR
        internal static void AddTo(GameObject scenery)
        {
            if(!scenery.TryGetComponent<MeshFilter>(out var source) || !source.sharedMesh ||
                scenery.GetComponentInChildren<SquidCover>(true))return;
            var proxy=new GameObject("Squid cover",typeof(SquidCover));
            proxy.layer=QueryLayer;
            proxy.transform.SetParent(scenery.transform,false);
            var surface=proxy.GetComponent<MeshCollider>();
            surface.sharedMesh=source.sharedMesh;
            // The baked rubble and vegetation continue to be passable for divers and other fish.
            surface.excludeLayers=Physics.AllLayers;
            surface.layerOverridePriority=10;
        }
#endif
    }
}
