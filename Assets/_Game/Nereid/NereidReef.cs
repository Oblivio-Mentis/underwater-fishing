using UnityEngine;

namespace Raid.Nereid
{
    [DisallowMultipleComponent]
    public sealed partial class NereidReef : MonoBehaviour
    {
        [SerializeField] GameObject shoal, abyss;
        [SerializeField] MeshRenderer horizon;
        [SerializeField] MeshCollider shallowBed, deepBed;
        internal MeshCollider BedFor(int depth) => depth >= 2 ? deepBed : shallowBed;
        internal MeshCollider Seabed => BedFor(shownDepth);
        [Header("First horizon | sunlight footprints")]
        [Tooltip("Local X, Z and the two radii in metres on the sandy bank. Select the reef to move the openings in the Scene view.")]
        [SerializeField] Vector4[] surfaceOpenings = {
            new(36.5f,-38,4.8f,3.15f),new(43.8f,-43.2f,3.1f,5.5f),new(30.7f,-46.4f,3.3f,2.25f)
        };
        const int OpeningCount=3;
        static readonly int SurfaceOpenings=Shader.PropertyToID("_NereidSurfaceOpenings");
        readonly Vector4[] projectedOpenings=new Vector4[OpeningCount];
        int shownDepth;

        void OnEnable()=>PublishSunlight();
        public void PublishSunlight()
        {
            for(int i=0;i<OpeningCount;i++)
            {
                if(surfaceOpenings==null || i>=surfaceOpenings.Length){projectedOpenings[i]=Vector4.zero;continue;}
                var p=surfaceOpenings[i];
                var centre=transform.TransformPoint(new Vector3(p.x,-17,p.y));
                var scale=transform.lossyScale;
                projectedOpenings[i]=new Vector4(centre.x,centre.z,1/Mathf.Max(.25f,Mathf.Abs(p.z*scale.x)),1/Mathf.Max(.25f,Mathf.Abs(p.w*scale.z)));
            }
            Shader.SetGlobalVectorArray(SurfaceOpenings,projectedOpenings);
        }

        public GameObject Shoal => shoal;
        public GameObject Rift => abyss;

        void Awake()
        {
            // The horizon shader follows the camera at far depth. Its small source sphere stays at the origin.
            if (horizon) horizon.localBounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            SelectDepth();
        }

        void Update() => SelectDepth();

        void SelectDepth()
        {
            int depth = RaidWorld.Instance && RaidWorld.Instance.CurrentDepth >= 2 ? 2 : 1;
            if (depth == shownDepth || !shoal || !abyss) return;
            shownDepth = depth;
            shoal.SetActive(depth == 1);
            abyss.SetActive(depth == 2);
            if(depth==2)EnsureDeepVegetation();
        }
    }
}
