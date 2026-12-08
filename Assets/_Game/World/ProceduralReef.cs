using System;
using System.Collections;
using System.Threading.Tasks;
using System.Collections.Generic;
using Raid.World;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Raid.Nereid
{
    // The first location, generated from the campaign seed. Every peer builds the same meshes and
    // colliders from the same layout; the server alone decides where creatures and salvage appear.
    [DefaultExecutionOrder(-40)]
    [DisallowMultipleComponent]
    public sealed partial class ProceduralReef : MonoBehaviour
    {
        public static ProceduralReef Active { get; private set; }
        const string PreviewSeedKey = "raid.world.previewSeed";
        const int PreviewSeed = 20261202;

        [SerializeField] ProceduralReefTuning tuning;
        [SerializeField] Material sand, rock, arch, wreck, glow;

        public ReefLayout Layout { get; private set; }
        public int BuiltSeed { get; private set; }
        public int CompletedSeed { get; private set; }
        public MeshCollider Bed { get; private set; }
        public Vector3 SurveyBeacon { get; private set; }
        public ProceduralReefTuning Tuning => tuning;
        internal bool ShowingCoast => region && region.activeInHierarchy;
        // The diagonal of the full terrain square stays inside the camera frustum.
        internal float PanoramaRange => Mathf.Max(extent * 2.85f, Mathf.Max(tuning.solidRange, tuning.kelpRange));
        public event Action<ProceduralReef> Built;

        enum Batch { Rock, Arch, Wreck, Growth, Glow, Cabin, Limestone }
        static readonly bool[] Solid = { true, true, true, false, false, true, true };
        GameObject[] roomPrefabs;

        GameObject PrefabRoom(int index)
        {
            // Authored rooms live in Assets/_Game/World/Resources/StationRooms. Sorted by name so
            // every peer assigns the same prefab to the same room of the same station.
            if (roomPrefabs == null)
            {
                var found = Resources.LoadAll<GameObject>("StationRooms");
                System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
                roomPrefabs = found;
            }
            return roomPrefabs.Length == 0 ? null : roomPrefabs[index % roomPrefabs.Length];
        }

        GameObject region;
        Material coastSand, coastRock;
        readonly Dictionary<Batch,Material> batchMaterials = new();
        readonly List<Object> owned = new();
        readonly List<Renderer> detail = new();
        readonly List<(Renderer surface, bool hasRockLod)> solids = new();
        readonly List<MeshRenderer> groves = new();
        readonly Dictionary<(int chunk, Batch batch), ReefGeometry> batches = new();
        readonly List<GameObject> retired = new();
        float extent, chunkSize;
        int chunks;

        void Awake()
        {
            Active = this;
            if (!tuning) tuning = Resources.Load<ProceduralReefTuning>("ProceduralReefTuning");
            if (!tuning) tuning = ScriptableObject.CreateInstance<ProceduralReefTuning>();
        }

        Coroutine pendingBuild;
        int requestedSeed;

        void Start()
        {
            // The menu backdrop: the last campaign's coast, or a fixed one on a fresh install.
            if (requestedSeed == 0 && BuiltSeed == 0 && !(UI.UiRoot.Instance && UI.UiRoot.Instance.menu.presentation))
                RequestBuild(PlayerPrefs.GetInt(PreviewSeedKey, PreviewSeed));
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            ShallowZones = null;
            Clear();
        }

        public void Build(int seed)
        {
            if (seed == 0) seed = PreviewSeed;
            CancelBuild();
            if (seed == CompletedSeed && region) return;
            foreach (var _ in BuildSteps(seed, ReefLayout.Generate(seed, tuning.layout))) { }
        }

        // Network callbacks only schedule the build. Keep all Unity objects on the main thread.
        public void RequestBuild(int seed)
        {
            if (seed == 0) seed = PreviewSeed;
            if (requestedSeed == seed) return;
            CancelBuild();
            if (CompletedSeed == seed && region) return;
            requestedSeed = seed;
            pendingBuild = StartCoroutine(BuildAcrossFrames(seed));
        }

        public void CancelBuild()
        {
            if (pendingBuild == null) return;
            StopCoroutine(pendingBuild);
            pendingBuild = null;
            requestedSeed = 0;
            if (CompletedSeed == 0) Clear();
        }

        IEnumerator BuildAcrossFrames(int seed)
        {
            var build = GenerateCoast(seed);
            while (true)
            {
                bool more;
                try { more = build.MoveNext(); }
                catch (Exception error)
                {
                    Debug.LogException(error, this);
                    pendingBuild = null;
                    requestedSeed = 0;
                    Clear();
                    var session = FindAnyObjectByType<RaidSession>();
                    if (session && (session.Busy || session.Connected || session.manager.IsServerStarted))
                    {
                        session.Disconnect();
                        session.SetStatus("Не удалось подготовить риф.");
                    }
                    yield break;
                }
                if (!more) break;
                yield return build.Current;
            }
            if (requestedSeed == seed)
            {
                pendingBuild = null;
                requestedSeed = 0;
            }
        }

        IEnumerator GenerateCoast(int seed)
        {
            UI.UiRoot.Instance?.TraceWorldLoad("generation.begin", seed);
            // ReefLayout only uses seed-local numerical data. No Unity objects are passed to the worker.
            var settings = tuning.layout;
            var plan = Task.Run(() => ReefLayout.Generate(seed, settings));
            do { yield return null; } while (!plan.IsCompleted);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var _ in BuildSteps(seed, plan.GetAwaiter().GetResult()))
            {
                if (clock.Elapsed.TotalMilliseconds < 5) continue;
                yield return null;
                clock.Restart();
            }
        }

        IEnumerable<object> BuildSteps(int seed, ReefLayout plan)
        {
            var started = Time.realtimeSinceStartup;
            Clear();
            BuiltSeed = seed;
            Layout = plan;
            var s = tuning.layout;
            chunks = tuning.chunksPerSide;
            extent = s.radius + s.wallStart + s.wallRise + 30;
            chunkSize = 2 * extent / chunks;

            region = new GameObject("01 / Generated reef " + seed);
            region.SetActive(false);
            region.transform.SetParent(transform, false);
            if (sand)
            {
                coastSand = new Material(sand) { name = sand.name + " (generated coast)" };
                coastSand.SetFloat("_GeneratedShelf", 1f);
                coastSand.SetFloat("_SandLightWaves", tuning.sandLightWaves);
                owned.Add(coastSand);
            }
            if (rock && rock.HasProperty("_GeneratedShelf"))
            {
                coastRock=new Material(rock) { name=rock.name+" (weathered outcrops)" };
                coastRock.SetFloat("_GeneratedShelf",1);
                owned.Add(coastRock);
            }
            foreach (var step in BuildSeabed(region.transform)) yield return step;
            foreach (var step in BuildRocks()) yield return step;
            foreach (var step in BuildFaultLedges()) yield return step;
            foreach (var step in BuildScouredBanks()) yield return step;
            foreach (var step in BuildGrowth()) yield return step;
            foreach (var step in BuildCoral()) yield return step;
            BuildArches();
            yield return null;
            BuildCaves();
            yield return null;
            BuildBones();
            yield return null;
            BuildTowers();
            yield return null;
            BuildShells();
            yield return null;
            foreach (var step in BuildDungeons()) yield return step;
            BuildSurveySites();
            yield return null;
            foreach (var step in PublishBatches(region.transform)) yield return step;
            foreach (var step in BuildKelp(region.transform)) yield return step;
            ApplyLife(region.transform);
            region.SetActive(true);
            Physics.SyncTransforms();
            RetireHandBuiltShoal();
            ApplyToReef();
            PlayerPrefs.SetInt(PreviewSeedKey, seed);
            Debug.Log($"[RAID World] Generated reef {seed}: {Layout.Dungeons.Count} dungeons, {Layout.Caves.Count} caves, " +
                      $"{Layout.Arches.Count} arches, {Layout.KelpForests.Count} kelp forests, {Layout.CoralReefs.Count} reefs, " +
                      $"{Layout.Loot.Count} salvage berths, fingerprint {Layout.Fingerprint():X16}, {(Time.realtimeSinceStartup - started) * 1000:F0} ms");
            CompletedSeed = seed;
            UI.UiRoot.Instance?.TraceWorldLoad("generation.complete", seed);
            Built?.Invoke(this);
        }

        void Clear()
        {
            if (region) Destroy(region);
            region = null;
            Layout = null;
            BuiltSeed = CompletedSeed = 0;
            ShallowZones = null;
            Bed = null;
            SurveyBeacon=default;
            bedVertices = null;
            coastSand = coastRock = null;
            batchMaterials.Clear();
            foreach (var item in owned) if (item) Destroy(item);
            owned.Clear();
            detail.Clear(); solids.Clear(); groves.Clear(); batches.Clear();
        }

        void BuildSurveySites()
        {
            foreach (var site in Layout.SurveySites)
            {
                var prop = site.variant == 0 ? tuning.surveyWreck : site.variant == 1 ? tuning.sonarRelay : tuning.surveySkiff;
                if (!prop.shell) continue;
                // The old meshes share the authored map coordinate system, including their trim and lenses.
                var bounds = prop.shell.bounds;
                var pivot = new Vector3(bounds.center.x, bounds.min.y + .22f, bounds.center.z);
                var rotation = Quaternion.Euler(0, site.yaw, 0);
                var mount = new GameObject(prop.shell.name).transform;
                mount.SetParent(region.transform, false);
                mount.SetPositionAndRotation(site.position - rotation * pivot, rotation);
                Place(prop.shell, MaterialFor(Batch.Wreck), true);
                Place(prop.trim, MaterialFor(Batch.Wreck), false);
                Place(prop.lamps, MaterialFor(Batch.Glow), false);
                if (site.variant==1 && Layout.FirstFork!=default) FitSurveyBeacon(site);

                void Place(Mesh mesh, Material material, bool solid)
                {
                    if (!mesh) return;
                    var piece = new GameObject(mesh.name);
                    piece.transform.SetParent(mount, false);
                    piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = piece.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    if (solid) piece.AddComponent<MeshCollider>().sharedMesh = mesh;
                    solids.Add((renderer, false));
                }
            }
        }

        void FitSurveyBeacon(Feature site)
        {
            var centre=new Vector2(site.position.x,site.position.z);
            var towardFork=(Layout.FirstFork-centre).normalized;
            var foot=OnMeshBed(centre+towardFork*2.9f,-.12f);
            var eye=OnMeshBed(Layout.FirstFork,2.1f);
            float top=foot.y+4.4f;
            for(int j=1;j<24;j++)
            {
                float t=j/24f;
                var p=Vector3.Lerp(eye,foot,t);
                float obstructor=OnMeshBed(new Vector2(p.x,p.z),.65f).y;
                top=Mathf.Max(top,eye.y+(obstructor-eye.y)/t);
            }
            SurveyBeacon=new Vector3(foot.x,Mathf.Min(foot.y+13,top),foot.z);
            var body=Into(Batch.Wreck,foot);
            var glow=Into(Batch.Glow,foot);
            float height=SurveyBeacon.y-foot.y;
            body.Tube(new[]{foot,foot+Vector3.up*.29f,foot+Vector3.up*(height*.64f),SurveyBeacon},
                new[]{.57f,.32f,.16f,.13f},Enamel,8);
            for(int i=0;i<3;i++)
            {
                var brace=Quaternion.Euler(0,site.yaw+i*120f,0)*Vector3.forward*1.35f;
                var anchor=OnMeshBed(new Vector2(foot.x+brace.x,foot.z+brace.z));
                body.Tube(new[]{anchor,foot+Vector3.up*height*.43f},new[]{.10f,.057f},BrushedSteel,6);
            }
            var lens=SurveyBeacon;
            glow.Tube(new[]{lens-Vector3.up*.25f,lens+Vector3.up*.21f},new[]{.25f,.23f},new Color(.39f,.88f,.76f),8);
            body.Tube(new[]{lens+Vector3.up*.21f,lens+Vector3.up*.36f},new[]{.34f,.23f},Paint[1],8);
        }

        // ---- Seabed -------------------------------------------------------------------------

        static readonly Color Chalk = new(.27f, .305f, .28f), Silt = new(.12f, .17f, .165f), Stratum = new(.108f, .145f, .153f);
        static readonly Color PathSand = new(.275f, .31f, .288f), DarkStone = new(.060f, .095f, .110f), KelpSilt = new(.058f, .108f, .088f);

        static readonly Color ShellSand = new(.39f, .40f, .309f);

        Color BedColour(float x, float z, float y, float slope)
        {
            float tide = ReefNoise.Value(x * .069f + 4, z * .084f + 3, BuiltSeed + 61);
            float current = Mathf.Sin(x * .21f + z * .14f + 2 * tide) * .09f;
            var grit = Color.Lerp(Silt, Chalk, Mathf.Clamp01(tide * .85f + current));
            float deposit=Layout.SedimentShift(x,z);
            var point = new Vector2(x, z);
            float scour = Layout.Scour(point);
            grit = Color.Lerp(grit, PathSand, Mathf.Clamp01(deposit * .33f + scour * .38f) / (1 + .3f * slope));
            grit = Color.Lerp(grit, Stratum, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 2.2f, slope)) * .82f);
            // Bedded limestone: dark seams between chalk beds, visible on any face that rises.
            float band = Mathf.Repeat(y * .17f + ReefNoise.Value(x * .028f, z * .031f, BuiltSeed + 67) * 1.7f, 1f);
            float seam = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.78f, .97f, band));
            grit = Color.Lerp(grit, DarkStone, seam * .55f * Mathf.Clamp01(slope * .7f));
            float bed = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.30f, .55f, band));
            grit = Color.Lerp(grit, Chalk, bed * .30f * Mathf.Clamp01(slope * .5f));
            grit = Color.Lerp(grit, DarkStone, Layout.RockMask(x, z) * .45f);
            grit = Color.Lerp(grit, KelpSilt, Layout.KelpMask(x, z) * .4f);
            float plateau = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f, 1.25f, Layout.PlateauDistance(x, z)));
            grit = Color.Lerp(grit, PathSand, plateau * Mathf.Lerp(.08f, .43f, tide) / (1 + slope));
            // Shell hash collects in light, irregular runs between the rooted meadows.
            float openSand = (1f - StonyBank(point, scour)) * (1f - Mathf.InverseLerp(.30f, 1.15f, slope));
            grit = Color.Lerp(grit, ShellSand, openSand * Mathf.Lerp(.24f, .61f, Mathf.Max(tide, scour)));
            // Each biome reads in the sand itself: warm chalk on the coral shelf, cold silt in the trough.
            float bio = Layout.Biome(x, z);
            grit = Color.Lerp(grit, new Color(.31f, .31f, .265f), Mathf.Clamp01(1 - Mathf.Abs(bio - .56f) * 7f) * .28f);
            grit = Color.Lerp(grit, new Color(.045f, .085f, .095f), Mathf.Clamp01(1 - Mathf.Abs(bio - .24f) * 7f) * .35f);
            grit = Color.Lerp(grit, new Color(.10f, .16f, .10f), Mathf.Clamp01(1 - Mathf.Abs(bio - .40f) * 8f) * .18f);
            float wall = Mathf.InverseLerp(tuning.layout.radius, tuning.layout.radius + tuning.layout.wallStart + tuning.layout.wallRise, Mathf.Sqrt(x * x + z * z));
            var pigment = Color.Lerp(grit, new Color(.030f, .060f, .080f), wall * .7f);
            // Loose sand spills down the cargo terrace. Carry its cover across tile
            // edges so oblique work lights do not reveal the heightfield triangles.
            float fromBerth = Vector2.Distance(point, Layout.Settings.cargoBerth) - Layout.Settings.cargoBerthRadius;
            pigment.a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 27f, fromBerth));
            return pigment;
        }

        Color SurfacePigment(Vector3 p)
        {
            var xy = new Vector2(p.x,p.z);
            float slope = Mathf.Abs(OnMeshBed(xy+Vector2.right*bedSpacing).y-OnMeshBed(xy).y)
                + Mathf.Abs(OnMeshBed(xy+Vector2.up*bedSpacing).y-OnMeshBed(xy).y);
            return BedColour(p.x,p.z,OnMeshBed(xy).y,slope);
        }

        Vector3[] bedVertices;
        int bedSide;
        float bedSpacing;

        // Sample the exact two triangles rendered and used by the seabed collider.
        Vector3 OnMeshBed(Vector2 p, float lift = 0)
        {
            var grid = (p + Vector2.one * extent) / bedSpacing;
            int x = Mathf.Clamp(Mathf.FloorToInt(grid.x), 0, bedSide - 2);
            int z = Mathf.Clamp(Mathf.FloorToInt(grid.y), 0, bedSide - 2);
            float u = Mathf.Clamp01(grid.x - x), v = Mathf.Clamp01(grid.y - z);
            int a = z * bedSide + x;
            float lo = bedVertices[a].y, hi = bedVertices[a + bedSide + 1].y;
            float height = u > v ? lo * (1 - u) + bedVertices[a + 1].y * (u - v) + hi * v
                : lo * (1 - v) + bedVertices[a + bedSide].y * (v - u) + hi * u;
            return new Vector3(p.x, height + lift, p.y);
        }

        // Minimum of the rendered heightfield under a footprint. Within each grid cell the
        // two planes have extrema at the clipped corners or where their diagonal meets an edge.
        float RockFooting(Vector3 a, Vector3 b)
        {
            float x0 = (Mathf.Min(a.x,b.x) + extent) / bedSpacing;
            float x1 = (Mathf.Max(a.x,b.x) + extent) / bedSpacing;
            float z0 = (Mathf.Min(a.z,b.z) + extent) / bedSpacing;
            float z1 = (Mathf.Max(a.z,b.z) + extent) / bedSpacing;
            int last = bedSide - 2;
            float floor = float.PositiveInfinity;
            for (int z = Mathf.Clamp(Mathf.FloorToInt(z0),0,last); z <= Mathf.Clamp(Mathf.FloorToInt(z1),0,last); z++)
            for (int x = Mathf.Clamp(Mathf.FloorToInt(x0),0,last); x <= Mathf.Clamp(Mathf.FloorToInt(x1),0,last); x++)
            {
                int k = z * bedSide + x;
                float origin = bedVertices[k].y, diagonal = bedVertices[k+bedSide+1].y - origin;
                float east = bedVertices[k+1].y - origin, north = bedVertices[k+bedSide].y - origin;
                float left = Mathf.Clamp01(x0-x), right = Mathf.Clamp01(x1-x);
                float lower = Mathf.Clamp01(z0-z), upper = Mathf.Clamp01(z1-z);
                float Height(float u, float v) => origin + diagonal*Mathf.Min(u,v)
                    + east*Mathf.Max(0,u-v) + north*Mathf.Max(0,v-u);
                floor = Mathf.Min(floor, Mathf.Min(Height(left,lower),Height(right,upper)));
                floor = Mathf.Min(floor, Mathf.Min(Height(left,upper),Height(right,lower)));
                float lo = Mathf.Max(left,lower), hi = Mathf.Min(right,upper);
                if (lo <= hi) floor = Mathf.Min(floor, origin + diagonal*(diagonal < 0 ? hi : lo));
            }
            return floor - .12f;
        }

        IEnumerable<object> BuildSeabed(Transform parent)
        {
            int cells = chunks * tuning.cellsPerChunk;
            float step = 2 * extent / cells;
            int side = cells + 1;
            var points = bedVertices = new Vector3[side * side];
            bedSide = side;
            bedSpacing = step;
            var colours = new Color[side * side];
            for (int j = 0; j < side; j++)
            for (int i = 0; i < side; i++)
            {
                if (i == 0) yield return null;
                float x = -extent + i * step, z = -extent + j * step;
                points[j * side + i] = new Vector3(x, Layout.Height(x, z), z);
            }
            for (int j = 0; j < side; j++)
            for (int i = 0; i < side; i++)
            {
                if (i == 0) yield return null;
                var p = points[j * side + i];
                float slope = Mathf.Abs(p.y - points[j * side + Mathf.Min(i + 1, side - 1)].y) + Mathf.Abs(p.y - points[Mathf.Min(j + 1, side - 1) * side + i].y);
                colours[j * side + i] = BedColour(p.x, p.z, p.y, slope);
            }

            // One collider for the whole bed: creatures and salvage resolve heights against it.
            var collision = new ReefGeometry();
            for (int k = 0; k < points.Length; k++) collision.Add(points[k], colours[k]);
            for (int j = 1; j < side; j++)
            for (int i = 1; i < side; i++)
            {
                int corner = j * side + i;
                collision.Quad(corner - side - 1, corner - 1, corner, corner - side);
            }
            var bedMesh = collision.Mesh("Generated seabed collision");
            owned.Add(bedMesh);
            var bedObject = new GameObject("Generated seabed");
            bedObject.transform.SetParent(parent, false);
            Bed = bedObject.AddComponent<MeshCollider>();
            Bed.sharedMesh = bedMesh;

            // Drawn in chunks so the camera culls the parts it cannot see.
            // Use the entire heightfield for lighting. Computing each tile's normals in
            // isolation leaves a visible seam where the two copies of a border vertex meet.
            var bedNormals = bedMesh.normals;
            int per = tuning.cellsPerChunk;
            var tileNormals = new Vector3[(per + 1) * (per + 1)];
            for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                yield return null;
                var piece = new ReefGeometry();
                for (int j = 0; j <= per; j++)
                for (int i = 0; i <= per; i++)
                {
                    int k = (cz * per + j) * side + cx * per + i;
                    piece.Add(points[k], colours[k]);
                    tileNormals[j * (per + 1) + i] = bedNormals[k];
                    if (i > 0 && j > 0)
                    {
                        int corner = j * (per + 1) + i;
                        piece.Quad(corner - per - 2, corner - 1, corner, corner - per - 1);
                    }
                }
                var draw = Publish("Seabed " + cx + "," + cz, piece, coastSand, parent, false, tileNormals);
                draw.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ---- Batches ------------------------------------------------------------------------

        int ChunkOf(Vector3 p)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt((p.x + extent) / chunkSize), 0, chunks - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt((p.z + extent) / chunkSize), 0, chunks - 1);
            return cz * chunks + cx;
        }

        ReefGeometry Into(Batch batch, Vector3 at)
        {
            var key = (ChunkOf(at), batch);
            if (!batches.TryGetValue(key, out var geometry)) batches[key] = geometry = new ReefGeometry();
            return geometry;
        }

        Material MaterialFor(Batch batch)
        {
            if (batchMaterials.TryGetValue(batch,out var cached)) return cached;
            var source = batch switch
            {
                Batch.Cabin => tuning.cabinInterior ? tuning.cabinInterior : wreck,
                Batch.Rock => coastRock ? coastRock : rock,
                Batch.Limestone => coastSand,
                Batch.Arch => arch ? arch : rock,
                Batch.Wreck => wreck ? wreck : rock,
                Batch.Glow => glow ? glow : rock,
                _ => rock
            };
            if (source && source.HasProperty("_CoastRangeGroup"))
            {
                source = new Material(source) { name = source.name + " (" + batch + ")" };
                source.SetFloat("_CoastRangeGroup",Solid[(int)batch] ? 2 : 1);
                if (batch != Batch.Limestone) source.SetFloat("_SandLightWaves", 0f);
                if (batch == Batch.Growth && source.HasProperty("_EelgrassCurrent"))
                    source.SetFloat("_EelgrassCurrent", 1f);
                owned.Add(source);
            }
            batchMaterials.Add(batch,source);
            return source;
        }

        IEnumerable<object> PublishBatches(Transform parent)
        {
            foreach (var entry in batches)
            {
                yield return null;
                if (entry.Value.VertexCount == 0) continue;
                var batch = entry.Key.batch;
                var piece = Publish(batch + " " + entry.Key.chunk, entry.Value, MaterialFor(batch), parent, Solid[(int)batch]);
                var renderer = piece.GetComponent<MeshRenderer>();
                if (Solid[(int)batch])
                {
                    solids.Add((renderer, entry.Value.HasDistantShape));
                    if (batch == Batch.Rock) SquidCover.AddTo(piece);
                }
                else
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    detail.Add(renderer);
                }
            }
            batches.Clear();
        }

        GameObject Publish(string label, ReefGeometry geometry, Material material, Transform parent, bool solid, Vector3[] normals = null)
        {
            var piece = new GameObject(label);
            piece.transform.SetParent(parent, false);
            var mesh = geometry.Mesh(label, normals);
            owned.Add(mesh);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (solid)
            {
                var contact = geometry.ContactMesh(mesh);
                if (contact != mesh) owned.Add(contact);
                piece.AddComponent<MeshCollider>().sharedMesh = contact;
            }
            return piece;
        }

        // ---- Hand-off to the existing reef systems ------------------------------------------

        void RetireHandBuiltShoal()
        {
            if (retired.Count > 0) return;
            // The rebuilt hull carries four framing spires of the old cove; the greybox left
            // invisible collision boxes on the old shelf. Neither belongs to the new coast.
            var vessel = NereidVessel.Active ? NereidVessel.Active : FindAnyObjectByType<NereidVessel>();
            if (vessel)
                foreach (Transform child in vessel.transform)
                    if (child.name.StartsWith("Nearby reef spire")) retired.Add(child.gameObject);
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.name.StartsWith("Rock ") && root.TryGetComponent<BoxCollider>(out _) &&
                    (!root.TryGetComponent<MeshRenderer>(out var shell) || !shell.enabled))
                    retired.Add(root);
            foreach (var item in retired) item.SetActive(false);
        }

        void ApplyToReef()
        {
            var reef = GetComponent<NereidReef>();
            if (reef)
            {
                reef.UseGeneratedShoal(region, Bed);
                reef.SetSurfaceOpenings(Layout.SunOpenings, tuning.gardenSunlight);
            }
            var life = GetComponent<NereidWaterLife>();
            if (life) life.UseShallowGroves(groves, tuning);
            MarineSpawn.GeneratedShallowRadius = tuning.layout.radius;
            MoveCargoBerth();
        }

        void MoveCargoBerth()
        {
            var vessel = NereidVessel.Active ? NereidVessel.Active : FindAnyObjectByType<NereidVessel>();
            if (!vessel || !vessel.authoredRail || vessel.authoredRail.stops == null || vessel.authoredRail.stops.Length == 0) return;
            var marker = vessel.authoredRail.stops[0].marker;
            if (!marker) return;
            // The cage rests 1.07 m above the sand, as it did on the hand-built pad.
            var p = marker.position;
            float bed = OnMeshBed(new Vector2(p.x,p.z)).y;
            marker.position = new Vector3(p.x, bed + 1.07f, p.z);
            Shader.SetGlobalFloat("_NereidWorkLightSeabed", bed - .1f);
        }

        // ---- Drawing distance ---------------------------------------------------------------

        internal float SalvageDetailRange => tuning.detailRange;

        internal bool IsGeneratedSightBlocker(Collider collider) =>
            region && collider is MeshCollider && collider.transform.IsChildOf(region.transform);

        internal void RegisterSalvageRenderer(Renderer renderer)
        {
            if (renderer && !detail.Contains(renderer)) detail.Add(renderer);
        }

        internal void UnregisterSalvageRenderer(Renderer renderer) => detail.Remove(renderer);

        void LateUpdate()
        {
            if (!region || !region.activeInHierarchy) return;
            var look = UnderwaterLook.Instance;
            var eye = look && look.DiverCamera && look.DiverCamera.isActiveAndEnabled ? look.DiverCamera : Camera.main;
            if (!eye) return;
            if (coastSand && coastSand.GetFloat("_SandLightWaves") != tuning.sandLightWaves)
            {
                coastSand.SetFloat("_SandLightWaves", tuning.sandLightWaves);
                if (batchMaterials.TryGetValue(Batch.Limestone, out var limestone) && limestone)
                    limestone.SetFloat("_SandLightWaves", tuning.sandLightWaves);
            }
            var at = eye.transform.position;
            Shader.SetGlobalVector("_NereidCoastRanges",new Vector4(tuning.detailRange,tuning.solidRange,0,0));
            float near = tuning.detailRange * tuning.detailRange, far = tuning.solidRange * tuning.solidRange;
            foreach (var r in detail) if (r) r.enabled = (r.bounds.ClosestPoint(at) - at).sqrMagnitude < near;
            // A half-metre projected detail is about five pixels at the switch.
            // Query the nearest point of each chunk so the diver never swims into
            // a coarse arch just because its origin is across the ravine.
            float pixelsAtOneMetre = eye.pixelHeight / (2f * Mathf.Tan(eye.fieldOfView * Mathf.Deg2Rad * .5f));
            float switchDistance = pixelsAtOneMetre * .10f;
            foreach (var (surface, hasRockLod) in solids)
            {
                if (!surface) continue;
                float distanceSquared = surface.bounds.SqrDistance(at);
                surface.enabled = distanceSquared < far;
                if (!hasRockLod || !surface.enabled) continue;
                float threshold = switchDistance * (surface.forceMeshLod == 1 ? .92f : 1f);
                bool coarse = eye.orthographic ? eye.pixelHeight < 20f * eye.orthographicSize
                                               : distanceSquared > threshold * threshold;
                short lod = (short)(coarse ? 1 : 0);
                if (surface.forceMeshLod != lod) surface.forceMeshLod = lod;
            }
        }
    }
}
