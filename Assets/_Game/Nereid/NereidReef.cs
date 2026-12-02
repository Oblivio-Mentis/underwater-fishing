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
        internal bool CollisionReady(int depth)
        {
            var bed = BedFor(depth);
            return shownDepth == (depth >= 2 ? 2 : 1) && bed && bed.enabled &&
                bed.gameObject.activeInHierarchy && bed.sharedMesh && bed.sharedMesh.vertexCount > 0;
        }
        [Header("First horizon | sunlight footprints")]
        [Tooltip("Local X, Z and the two radii in metres on the sandy bank. Select the reef to move the openings in the Scene view.")]
        [SerializeField] Vector4[] surfaceOpenings = {
            new(36.5f,-38,4.8f,3.15f),new(43.8f,-43.2f,3.1f,5.5f),new(30.7f,-46.4f,3.3f,2.25f)
        };
        const int OpeningCount=3;
        static readonly int SurfaceOpenings=Shader.PropertyToID("_NereidSurfaceOpenings");
        static readonly int GardenSunlight=Shader.PropertyToID("_NereidGardenSunlight");
        float generatedDaylight;
        readonly Vector4[] projectedOpenings=new Vector4[OpeningCount];
        int shownDepth;

        void OnEnable()=>PublishSunlight();
        void OnDisable()=>Shader.SetGlobalFloat(GardenSunlight, 0f);
        public void PublishSunlight()
        {
            for(int i=0;i<OpeningCount;i++)
            {
                if(surfaceOpenings==null || i>=surfaceOpenings.Length || surfaceOpenings[i].z<=0 || surfaceOpenings[i].w<=0){projectedOpenings[i]=Vector4.zero;continue;}
                var p=surfaceOpenings[i];
                var centre=transform.TransformPoint(new Vector3(p.x,-17,p.y));
                var scale=transform.lossyScale;
                projectedOpenings[i]=new Vector4(centre.x,centre.z,1/Mathf.Max(.25f,Mathf.Abs(p.z*scale.x)),1/Mathf.Max(.25f,Mathf.Abs(p.w*scale.z)));
            }
            Shader.SetGlobalVectorArray(SurfaceOpenings,projectedOpenings);
            Shader.SetGlobalFloat(GardenSunlight, shownDepth == 2 ? 0f : generatedDaylight);
        }

        public GameObject Shoal => shoal;
        public GameObject Rift => abyss;

        // The generated first location replaces the hand-built shoal for the whole session.
        internal void UseGeneratedShoal(GameObject region, MeshCollider bed)
        {
            if (shoal && shoal != region) shoal.SetActive(false);
            shoal = region;
            shallowBed = bed;
            shownDepth = 0;
            SelectDepth();
        }

        internal void SetSurfaceOpenings(Vector4[] openings, float daylight)
        {
            generatedDaylight = daylight;
            surfaceOpenings = openings == null ? new Vector4[0] : (Vector4[])openings.Clone();
            // Generated openings are already in world XZ; the reef root sits at the origin.
            for (int i = 0; i < surfaceOpenings.Length; i++)
            {
                var local = transform.InverseTransformPoint(new Vector3(surfaceOpenings[i].x, -17, surfaceOpenings[i].y));
                surfaceOpenings[i].x = local.x;
                surfaceOpenings[i].y = local.z;
            }
            PublishSunlight();
        }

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
            if (UI.UiRoot.Instance && !UI.UiRoot.Instance.CanActivateDepth(depth)) return;
            shownDepth = depth;
            Shader.SetGlobalFloat(GardenSunlight, depth == 1 ? generatedDaylight : 0f);
            shoal.SetActive(depth == 1);
            abyss.SetActive(depth == 2);
            if(depth==2)EnsureDeepVegetation();
        }
    }
}
