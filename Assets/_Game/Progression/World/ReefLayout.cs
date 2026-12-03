using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid.World
{
    public enum DungeonKind : byte { ContainerYard, FloodedStation }
    public enum ShelfForm : byte { ForkedSound, TwinRidges, DrownedBasin }
    public enum StationType : byte { PumpWell, Observatory, FreightLock }
    // Same order as Raid.FishHabitatRole.
    public enum ZoneRole : byte { Reef, Open, Shelter }

    [Serializable]
    public sealed class ReefLayoutSettings
    {
        [Header("Shape")]
        [Tooltip("Playable radius around the vessel. The current hand-built reef is 100 m.")]
        public float radius = 224f;
        public float baseHeight = -17.6f;
        public float duneAmplitude = 1.1f;
        public float shelfAmplitude = 7.5f;
        public float ridgeAmplitude = 9f;
        [Tooltip("Depth of the ravines cut between rock shelves.")]
        public float ravineDepth = 9f;
        [Tooltip("Metre height of the stacked limestone terraces.")]
        public float terraceStep = 3.1f;
        [Tooltip("Strength of rock weathering and downslope sediment transport before sites are placed.")]
        [Range(0, 1.5f)] public float weathering = 1f;
        [Tooltip("Metres beyond the playable radius where the enclosing escarpment begins to rise.")]
        public float wallStart = 10f;
        public float wallRise = 34f;
        [Tooltip("Width in metres over which the shelf current overcomes outward swimming.")]
        [Min(8)] public float boundaryBand = 32f;
        [Tooltip("Inward speed of the strongest return current in metres per second.")]
        [Min(.5f)] public float returnCurrent = 4.2f;
        public float wallHeight = 46f;

        [Header("Scoured shelf under the vessel")]
        public Vector2 plateauCentre = new(4, -22);
        public Vector2 plateauHalfSize = new(38, 50);
        [Tooltip("The hull's landing runners sit near y -11.3. The old bed was -17.5.")]
        public float plateauHeight = -21.2f;
        public float plateauBlend = 20f;
        [Tooltip("World XZ of the shallow cargo rail stop.")]
        public Vector2 cargoBerth = new(23, -28);
        [Min(2)] public float cargoBerthRadius = 4.5f;
        [Tooltip("Metres of relief in the scoured channels beneath and beside the hull.")]
        [Min(0)] public float berthScour = 5.2f;
        [Tooltip("Scale of the eroded rock shoulders flanking the mooring. The service and cage lanes stay clear.")]
        [Range(.65f, 1.35f)] public float berthOutcropScale = 1f;

        [Header("Feature counts (min, max)")]
        public Vector2Int dungeons = new(5, 9);
        public Vector2Int caves = new(8, 14);
        public Vector2Int arches = new(10, 17);
        public Vector2Int coralReefs = new(20, 30);
        public Vector2Int kelpForests = new(18, 28);
        public Vector2Int boneGardens = new(2, 4);
        public Vector2Int towers = new(20, 30);
        public Vector2Int shells = new(10, 16);
        public Vector2Int giantKelp = new(10, 17);
        public Vector2Int rifts = new(4, 6);
        public Vector2Int chains = new(4, 6);
        [Tooltip("Interior rock spine crest above the local bed, in metres.")]
        public Vector2 chainRelief = new(27, 47);
        [Tooltip("Depth of a principal fissure, in metres.")]
        public Vector2 faultDepth = new(16, 29);
        [Header("Flooded stations")]
        [Tooltip("Typical width and depth of the two-deck hall, in metres. Each station type varies this footprint.")]
        public Vector2 stationHallSize = new(26f, 19.5f);
        [Tooltip("Typical width and depth of a research wing. Service bays use a smaller section of the same kit.")]
        public Vector2 stationWingSize = new(14f, 11.5f);
        [Tooltip("Minimum and maximum ceiling height of the two-deck lift hall, in metres.")]
        public Vector2 liftHallHeight = new(11.9f, 14f);
        [Tooltip("Minimum and maximum ceiling height in the small service compartments.")]
        public Vector2 serviceRoomHeight = new(4.8f, 5.7f);
        [Tooltip("How far a flooded station sits below the surrounding bed, so its roof lies under the sand.")]
        public float stationSink = 10.5f;
        [Tooltip("Large features keep this far from the hull footprint.")]
        public float hullClearance = 34f;

        [Header("Life")]
        [Min(4)] public int fishZones = 34;
        [Min(4)] public int patrolAnchors = 20;
    }

    public struct Feature
    {
        public Vector3 position;
        public float yaw, radius, height, size;
        public int variant;
        public bool opensIntoRift;
    }

    public sealed class ContainerPlan
    {
        public Vector3 centre;
        public float yaw, length, roll;
        public bool open;
    }

    public sealed class RoomPlan
    {
        // Dungeon-local centre on the floor slab, footprint size and ceiling height.
        public Vector2 centre, size;
        public Vector2 salvageTray;
        public int exhibit;
        public bool hasGallery;
        public float galleryDeck => height * .48f;
        public Vector2 upperLocker => centre + new Vector2(size.x*.5f-1.10f, -size.y*.23f);
        public float height;
        public bool collapsed;
        // Set when an authored room prefab replaces the generated shell for this room.
        public int prefab = -1;
    }

    // A gap through a wall: dungeon-local XZ, wall normal axis (0 = X, 1 = Z), width, sill and lintel.
    public struct WallGap
    {
        public Vector2 at;
        public int axis;
        public float width, bottom, top;
    }

    public sealed class DungeonPlan
    {
        public DungeonKind kind;
        public StationType stationType;
        public RoomPlan escapeRoom;
        public Vector2 EscapeDoor => escapeRoom.centre - Vector2.up*(escapeRoom.size.y*.5f);
        // Dimensions are shared by the wall cut, the excavated rock face and both pressure liners.
        public const float EntryVestibule = 4.8f;
        public float EntryHalfWidth => stationType == StationType.FreightLock ? 3.75f : 3.28f;
        public float EntryDoorWidth => stationType == StationType.FreightLock ? 5.2f : 4.35f;
        public const float EntryDoorHeight = 3.85f;
        public const float EntrySpring = 3.45f, EntryCrown = 4.85f;
        public const float EscapeHalfWidth = 2.12f, EscapeHeight = 3.55f;
        public float EscapeSill => stationType == StationType.FreightLock ? 2.45f : 0;
        public float EscapeOutlet
        {
            get
            {
                float rear=EscapeDoor.y;
                foreach (var room in rooms) rear=Mathf.Min(rear,room.centre.y-room.size.y*.5f);
                return rear-8;
            }
        }
        public ContainerPlan lostFreight;
        public Vector2 slideHead;
        public Vector3 origin;
        public float yaw, radius;
        public readonly List<ContainerPlan> containers = new();
        public readonly List<RoomPlan> rooms = new();
        public readonly List<WallGap> gaps = new();
        // Some flooded stations drop a shaft from the pit into a buried service vault.
        public bool hasVault, inRift;
        public Vector3 vault;
        public float vaultRadius;

        public Vector3 World(float x, float y, float z) =>
            origin + Quaternion.Euler(0, yaw, 0) * new Vector3(x, y, z);
    }

    // A fault trace. Each surveyed point carries a half-width and a local cut or uplift.
    public sealed class ReefFault
    {
        public Vector2[] points;
        public float[] widths, relief;
        public bool tributary;
        internal Rect bounds;
        Vector2[] bedLine;
        float[] bedWidths, bedRelief, bend;
        Rect[] reachBounds;

        internal void SurveyBanks()
        {
            int last = points.Length - 1;
            bedLine = new Vector2[last * 3 + 1];
            bedWidths = new float[bedLine.Length];
            bedRelief = new float[bedLine.Length];
            bend = new float[bedLine.Length];
            reachBounds = new Rect[last];
            Vector2 lo = points[0], hi = lo;
            for (int j = 0; j < bedLine.Length; j++)
            {
                int i = Mathf.Min(j / 3, last - 1);
                float t = j / 3f - i;
                var a = points[i]; var b = points[i+1];
                var before = (b-points[Mathf.Max(0,i-1)]) * .5f;
                var after = (points[Mathf.Min(last,i+2)]-a) * .5f;
                bedLine[j] = Vector2.Lerp(a,b,t*t*(3-2*t)) + t*(1-t)*((1-t)*before-t*after);
                bedWidths[j] = Mathf.Lerp(widths[i], widths[i+1], t);
                bedRelief[j] = Mathf.Lerp(relief[i], relief[i+1], t);
                var margin = Vector2.one * (bedWidths[j] * 1.24f + 1);
                lo = Vector2.Min(lo, bedLine[j]-margin);
                hi = Vector2.Max(hi, bedLine[j]+margin);
            }
            for (int j=1; j<bedLine.Length-1; j++)
                bend[j] = Mathf.Clamp(Vector2.SignedAngle(bedLine[j]-bedLine[j-1],bedLine[j+1]-bedLine[j]) / 18f,-1,1);
            for(int j=0;j<last;j++)
            {
                var min=bedLine[3*j]; var max=min;
                for(int k=j*3;k<=j*3+3;k++)
                {
                    var margin=Vector2.one*(bedWidths[k]*1.24f+1);
                    min=Vector2.Min(min,bedLine[k]-margin);
                    max=Vector2.Max(max,bedLine[k]+margin);
                }
                reachBounds[j]=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            bounds = Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
        }

        internal float Sample(Vector2 p, bool ridge, out float weight)
        {
            weight = 0;
            if (!bounds.Contains(p)) return 0;
            float amount = 0;
            for (int i = 1; i < bedLine.Length; i++)
            {
                if ((i-1)%3==0 && !reachBounds[(i-1)/3].Contains(p)) { i+=2; continue; }
                var a = bedLine[i - 1];
                var edge = bedLine[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, edge) / Mathf.Max(.001f, edge.sqrMagnitude));
                var nearest = a + edge*t;
                var delta = p-nearest;
                float width = Mathf.Lerp(bedWidths[i-1],bedWidths[i],t);
                if (delta.sqrMagnitude >= width*width*1.54f) continue;
                float shore = Mathf.Sign(edge.x*delta.y-edge.y*delta.x);
                float dip = shore * Mathf.Lerp(bend[i-1], bend[i],t);
                width *= 1 + .21f*dip;
                float d = delta.magnitude/width;
                if (d>=1) continue;
                float profile;
                if (ridge) profile = (1-d*d) * (1-Mathf.SmoothStep(0,1,d));
                else
                {
                    float toe = .21f - .15f*dip;
                    float bank = Mathf.InverseLerp(toe, .90f+.07f*dip, d);
                    float bench = Mathf.SmoothStep(0,1,(bank-.18f)/.30f) * (1-Mathf.SmoothStep(0,1,(bank-.51f)/.30f));
                    profile = Mathf.Clamp01(1 - Mathf.SmoothStep(0,1,bank) - .12f*bench*(.5f-.5f*dip));
                }
                weight = Mathf.Max(weight, profile);
                amount = Mathf.Max(amount, profile * Mathf.Lerp(bedRelief[i - 1], bedRelief[i], t));
            }
            return amount;
        }
    }

    public struct LootNode
    {
        public Vector3 position;
        public int site;
        public bool electronics;
    }

    public sealed class ZonePlan
    {
        public string name;
        public ZoneRole role;
        public bool entry;
        public Vector3[] anchors;
        public float radius, ceiling;
    }

    // Everything about the first location that follows from the campaign seed. Pure data:
    // no physics, no scene. Every peer computes the same layout from the same seed.
    public sealed partial class ReefLayout
    {
        public readonly int Seed;
        public readonly ReefLayoutSettings Settings;
        public readonly List<DungeonPlan> Dungeons = new();
        public readonly List<Feature> Caves = new(), Arches = new(), CoralReefs = new(), KelpForests = new(), BoneGardens = new();
        public readonly List<Feature> Towers = new(), Shells = new(), GiantKelp = new();
        public readonly List<ReefFault> Rifts = new(), Chains = new();
        public readonly List<Feature> SurveySites = new();
        public readonly List<Feature> BerthShoulders = new();
        public readonly List<LootNode> Loot = new();
        public readonly List<ZonePlan> Zones = new();
        public ZonePlan BerthFishCircuit { get; private set; }
        public readonly List<Vector3> PatrolAnchors = new(), DarkSpots = new();
        public Vector2 FirstFork { get; private set; }
        ReefFault stationTributary;
        public readonly Vector4[] SunOpenings = new Vector4[3];

        struct BedFootprint
        {
            public Vector2 at, axis, halfSize;
            public float height, reach;
            public bool laboratory;
        }

        readonly List<BedFootprint> pads = new();

        void LevelFloor(Vector2 at, Vector2 halfSize, float yaw, float height, bool laboratory = false)
        {
            // axis follows the positive local X direction of the placed mesh.
            pads.Add(new BedFootprint { at = at, halfSize = halfSize, axis = Bearing(-yaw),
                height = height, reach = halfSize.magnitude + 12, laboratory = laboratory });
        }
        readonly List<(Vector2 at, float radius)> taken = new();
        readonly List<SwimLane> passages = new();
        readonly List<SwimLane> dockBeds = new();
        readonly List<SwimLane> channels = new();

        readonly struct SwimLane
        {
            readonly Vector2 mouth, axis, min, max;
            readonly float inverseLengthSquared;
            public readonly float y0, y1, width;

            public SwimLane(Vector2 from, Vector2 to, float startY, float endY, float halfWidth)
            {
                mouth = from;
                axis = to - from;
                inverseLengthSquared = 1f / Mathf.Max(.01f, axis.sqrMagnitude);
                y0 = startY;
                y1 = endY;
                width = halfWidth;
                min = Vector2.Min(from, to) - Vector2.one * halfWidth;
                max = Vector2.Max(from, to) + Vector2.one * halfWidth;
            }

            public bool Contains(Vector2 p, float extra, out float t, out float squared)
            {
                t = squared = 0;
                if (p.x < min.x-extra || p.y < min.y-extra || p.x > max.x+extra || p.y > max.y+extra) return false;
                var offset = p-mouth;
                t = Mathf.Clamp01(Vector2.Dot(offset, axis) * inverseLengthSquared);
                squared = (offset-t*axis).sqrMagnitude;
                float reach = width+extra;
                return squared < reach*reach;
            }
        }

        readonly List<(Vector2 at, float radius, float amplitude, bool rise)> landforms = new();
        static readonly Vector2 HullAft = new(0, -60), HullBow = new(0, 16);
        const float HullHalfWidth = 12f;

        ReefLayout(int seed, ReefLayoutSettings settings)
        {
            Seed = seed;
            Settings = settings ?? new ReefLayoutSettings();
            var geography = new ReefRandom(seed, 8321);
            Form = (ShelfForm)geography.Next(3);
            Flow = Bearing(geography.Range(-38,38) + (geography.Chance(.5f) ? 180 : 0));
            rimPhase = new ReefRandom(seed, 8327).Range(0, Mathf.PI * 2);
            ShapeLandforms();
        }

        // Mesas rise as flat-topped towers out of the reef; sinkholes drop into dark bowls.
        // Both give the map real vertical structure and are kept off the hull's plateau.
        void ShapeLandforms()
        {
            var random = new ReefRandom(Seed, 777);
            int count = random.Between(15, 21);
            for (int i = 0; i < count; i++)
            {
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    bool rise = random.Chance(.55f);
                    float radius = rise ? random.Range(13f, 30f) : random.Range(11f, 22f);
                    float amplitude = rise ? random.Range(11f, 24f) : random.Range(11f, 23f);
                    var at = random.InCircle(Settings.radius - radius - 10) ;
                    if (at.magnitude < 60 || PlateauDistance(at.x, at.y) < 1.3f) continue;
                    bool clash = false;
                    foreach (var other in landforms)
                        if (Vector2.Distance(other.at, at) < other.radius + radius + 10) { clash = true; break; }
                    if (clash) continue;
                    landforms.Add((at, radius, amplitude, rise));

                    break;
                }
            }
        }

        public static ReefLayout Generate(int seed, ReefLayoutSettings settings)
        {
            var layout = new ReefLayout(seed, settings);
            layout.PlaceRifts();
            layout.PlaceChains();
            layout.WeatherShelf();
            layout.PlaceDungeons();
            layout.PlaceSurveySites();
            layout.PlaceCaves();
            layout.PlaceArches();
            layout.PlaceCoral();
            layout.PlaceKelp();
            layout.PlaceGiantKelp();
            layout.PlaceBones();
            layout.PlaceTowers();
            layout.PlaceShells();
            layout.PlaceBerthShoulders();
            layout.PlaceZones();
            layout.PlacePatrols();
            layout.PlaceSunlight();
            return layout;
        }

        // ---- Seabed -------------------------------------------------------------------------

        // Broad biome field: near 0 a deep trough, near .4 a kelp plain, near .6 a coral shelf,
        // near 1 broken rock. Soft borders keep the regions readable without straight seams.
        public float Biome(float x, float z) =>
            ReefNoise.Fbm(x * .0026f + 11, z * .0026f - 7, Seed + 91, 3);

        public float RockMask(float x, float z)
        {
            float band = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, .72f, Biome(x, z)));
            float noise = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.48f, .68f, ReefNoise.Fbm(x * .0075f, z * .0075f, Seed + 3, 2)));
            return Mathf.Clamp01(band * .75f + noise * .5f);
        }

        public float KelpMask(float x, float z)
        {
            float band = Mathf.Exp(-Mathf.Pow((Biome(x, z) - .39f) / .08f, 2));
            float noise = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.50f, .66f, ReefNoise.Fbm(x * .0105f + 40, z * .0105f - 13, Seed + 5, 2)));
            return Mathf.Clamp01(band * .8f + noise * .6f - .18f);
        }

        public float CoralMask(float x, float z)
        {
            float band = Mathf.Exp(-Mathf.Pow((Biome(x, z) - .56f) / .075f, 2));
            float noise = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f, .64f, ReefNoise.Fbm(x * .009f + 17, z * .009f - 6, Seed + 8, 2)));
            return Mathf.Clamp01(band * .85f + noise * .45f - .12f);
        }

        public float RiftWeight(float x, float z)
        {
            var p = new Vector2(x, z);
            float best = 0;
            foreach (var rift in Rifts)
            {
                rift.Sample(p, false, out float weight);
                best = Mathf.Max(best, weight);
            }
            return best;
        }

        public float RawHeight(float x, float z) => Bedrock(x,z) + SedimentShift(x,z);

        float Bedrock(float x, float z)
        {
            var s = Settings;
            // Four biomes with soft borders: a deep trough, a kelp plain, a coral shelf and broken rock.
            float bio = Biome(x, z);
            float toKelp = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.20f, .33f, bio));
            float toCoral = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.44f, .55f, bio));
            float toRock = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, .72f, bio));
            float baseY = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(-43f, -34f, toKelp), -18.5f, toCoral), -29f, toRock);
            float h = s.baseHeight + 17.6f + baseY
                + (ReefNoise.Fbm(x * .010f, z * .010f, Seed + 13, 2) - .5f) * Mathf.Lerp(3f, 7.5f, toRock)
                + (ReefNoise.Fbm(x * .024f + 7, z * .024f, Seed + 11, 2) - .5f) * Mathf.Lerp(1.2f, 3.4f, toRock) * (s.duneAmplitude / 1.1f);
            // A shelf break cuts intermediate ledges through the middle of each biome.
            float ledge = ReefNoise.Fbm(x * .0105f + 37, z * .0105f - 11, Seed + 17, 3);
            h -= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.54f, .70f, ledge)) * Mathf.Lerp(3.5f, 7f, toRock) * (s.shelfAmplitude / 7.5f);

            float rock = RockMask(x, z);
            // Riffle ridges: sharp limestone crests over rocky ground.
            float ridge = ReefNoise.Ridged(x * .019f, z * .019f, Seed + 23);
            h += Mathf.Pow(ridge, 1.6f) * s.ridgeAmplitude * (.35f + .65f * rock) * (.6f + .8f * toRock);
            // Canyons between the shelves, with steep sides.
            float rav = ReefNoise.Ridged(x * .0125f + 23, z * .0125f - 17, Seed + 71);
            float channel = 1 - Mathf.SmoothStep(0, 1, Mathf.Abs(rav - .72f) / .22f);
            h -= s.ravineDepth * channel * (.09f + .39f * rock);
            var p = new Vector2(x, z);
            float uplift = 0, cut = 0;
            foreach (var chain in Chains) uplift = Mathf.Max(uplift, chain.Sample(p, true, out _));
            foreach (var rift in Rifts) cut = Mathf.Max(cut, rift.Sample(p, false, out _));
            h += uplift - cut + RegionalRelief(p);
            // Bedded limestone breaks into terraces, sharp on stone and soft on sand.
            float step = Mathf.Max(.1f, s.terraceStep);
            float dipPlane = .061f*x - .038f*z + 1.9f*ReefNoise.Value(x*.024f,z*.024f,Seed+56);
            float beds = (h-dipPlane)/step;
            float bedding = Mathf.Floor(beds) + Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,.81f,Mathf.Repeat(beds,1f)));
            h = Mathf.Lerp(h, dipPlane + bedding*step, .26f + .62f*Mathf.Clamp01(rock+uplift*.05f+cut*.06f));
            // Mesas and sinkholes.
            foreach (var form in landforms)
            {
                var offset = p - form.at;
                if (offset.sqrMagnitude > form.radius * form.radius * 2.8f) continue;
                float fold = ReefNoise.Value(x * .096f, z * .096f, Seed + 70) - .5f;
                float along = .82f * offset.x + .57f * offset.y;
                float across = -.57f * offset.x + .82f * offset.y;
                float d = new Vector2(along * .76f, across * 1.28f + .21f * along).magnitude + fold * form.radius * .42f;
                float w = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(form.radius * .12f, form.radius, d));
                if (w <= 0) continue;
                // A slight shelf at the rim, then a near-vertical face.
                float face = w * (.77f + .23f * Mathf.SmoothStep(0, 1, (w - .32f) / .2f));
                h += (form.rise ? 1 : -1) * form.amplitude * face * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .12f, w));
            }
            h += Mathf.Sin(x * .55f + z * .31f + 3 * ReefNoise.Value(x * .08f, z * .08f, Seed + 41)) * .12f * (1 - toCoral);

            if (p.sqrMagnitude > (s.radius-16f)*(s.radius-16f)) h += OuterCoastRelief(p);
            return h;
        }

        public float Height(float x, float z)
        {
            float h = RawHeight(x, z);
            foreach (var channel in channels)
            {
                if (!channel.Contains(new Vector2(x,z),0,out float along,out float sq)) continue;
                float channelWeight=1-Mathf.SmoothStep(0,1,Mathf.Sqrt(sq)/channel.width);
                h-=Mathf.Max(0,h-Mathf.Lerp(channel.y0,channel.y1,along))*channelWeight;
            }
            float laboratoryCeiling = float.PositiveInfinity;
            foreach (var pad in pads)
            {
                var offset = new Vector2(x, z) - pad.at;
                if (offset.sqrMagnitude > pad.reach * pad.reach) continue;
                float dx = Mathf.Abs(Vector2.Dot(offset, pad.axis)) - pad.halfSize.x;
                float dz = Mathf.Abs(offset.y * pad.axis.x - offset.x * pad.axis.y) - pad.halfSize.y;
                float d = new Vector2(Mathf.Max(0, dx), Mathf.Max(0, dz)).magnitude;
                float apron = 4f + 7f * ReefNoise.Value(x * .084f, z * .084f, Seed + 87);
                float w = 1 - Mathf.SmoothStep(0, 1, d / apron);
                if (w > 0) h = Mathf.Lerp(h, pad.height, w);
                // The vessel shelf and an adjacent cave can still grade this patch later. Keep
                // sediment below the laboratory slab, with a rising bank outside the apron.
                if (pad.laboratory) laboratoryCeiling = Mathf.Min(laboratoryCeiling, pad.height + d * 1.8f);
            }
            foreach (var passage in passages)
            {
                var point = new Vector2(x, z);
                if (!passage.Contains(point, 0, out float t, out float squared)) continue;
                float distance = Mathf.Sqrt(squared);
                float shoulder = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(passage.width * .42f, passage.width, distance));
                float bed = Mathf.Lerp(passage.y0, passage.y1, Mathf.SmoothStep(0, 1, t));
                // Grade the whole swim lane: a natural dip below the target grade would
                // otherwise leave a vertical lip between the grotto floor and the trench.
                h = Mathf.Lerp(bed, h, shoulder);
            }
            var s = Settings;
            var p = new Vector2(x, z);
            float e = PlateauDistance(x, z);
            float fade = 1 + s.plateauBlend / Mathf.Max(1f, s.plateauHalfSize.x);
            if (e < fade + .45f)
            {
                // A tidal gutter runs obliquely past the runners. Narrow inclined ribs
                // break its outer bank; both taper continuously into the regional bed.
                var d = p - s.plateauCentre;
                float drift = (ReefNoise.Value(z * .034f, 4, Seed + 442) - .5f) * 13f;
                float cross = d.x + .26f * d.y - drift;
                float trough = Mathf.Exp(-Mathf.Pow((cross + 5.5f) / 10f, 2));
                float shoulder = Mathf.Exp(-Mathf.Pow((cross - 17f) / 12f, 2));
                float strata = ReefNoise.Ridged(x * .045f + z * .024f, z * .018f, Seed + 443);
                float undulation = ReefNoise.Fbm(x * .030f, z * .031f, Seed + 444, 2) - .5f;
                float shelf = s.plateauHeight - 2f + s.berthScour *
                    (.66f * undulation - trough + shoulder * (.3f + .58f * strata));
                float coast = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.17f, fade + .45f, e));
                h = Mathf.Lerp(shelf, h, coast);
            }

            // The hull needs overhead clearance; its underside does not dictate the shape of the bed.
            float fromHull = HullDistance(p);
            if (fromHull < 13f)
            {
                float cap = s.plateauHeight - .4f - 2.4f * ReefNoise.Value(x * .059f, z * .041f, Seed + 445);
                float safe = 1 - Mathf.SmoothStep(0, 1, fromHull / 13f);
                h -= Mathf.Max(0, h - cap) * safe;
            }
            float fromCage = Vector2.Distance(p, s.cargoBerth);
            float radius = Mathf.Max(2, s.cargoBerthRadius);
            h = Mathf.Min(laboratoryCeiling, Mathf.Lerp(s.plateauHeight, h, Mathf.SmoothStep(0, 1, (fromCage - radius) / 8.5f)));
            // A station lock is built on a cut-and-fill foundation. A later plateau, trench,
            // or gallery cut must not raise the sand into its lock or lower its cave ceiling
            // under the walkable deck. The flat centre extends beyond the diagonal of a
            // seabed grid cell so the rendered triangles have the same clearance as the plan.
            foreach (var dock in dockBeds)
            {
                if (!dock.Contains(p, 0, out _, out float distanceSquared)) continue;
                float feather = Mathf.InverseLerp(6.2f, dock.width, Mathf.Sqrt(distanceSquared));
                h = Mathf.Lerp(dock.y0, h, Mathf.SmoothStep(0, 1, feather));
            }
            return h;
        }

        public float PlateauDistance(float x, float z)
        {
            var s = Settings;
            var d = new Vector2(x, z) - s.plateauCentre;
            float bend = (ReefNoise.Value(z * .025f, 2, Seed + 440) - .5f) * .46f;
            float headland = ReefNoise.Value(x * .035f, z * .029f, Seed + 441) - .5f;
            float along = (d.y - .22f * d.x) / Mathf.Max(1, s.plateauHalfSize.y);
            float across = (d.x + .22f * d.y) / Mathf.Max(1, s.plateauHalfSize.x) - bend;
            return Mathf.Sqrt(along * along + across * across) * (1f + .43f * headland);
        }

        public bool AtCargoBerth(Vector2 p, float extra) =>
            (p - Settings.cargoBerth).sqrMagnitude < Mathf.Pow(Settings.cargoBerthRadius + extra, 2);

        public static float HullDistance(Vector2 p)
        {
            var axis = HullBow - HullAft;
            float t = Mathf.Clamp01(Vector2.Dot(p - HullAft, axis) / axis.sqrMagnitude);
            return Vector2.Distance(p, HullAft + axis * t) - HullHalfWidth;
        }

        public Vector3 OnBed(Vector2 p, float lift = 0) => new(p.x, Height(p.x, p.y) + lift, p.y);

        // ---- Placement ----------------------------------------------------------------------

        bool Clear(Vector2 p, float radius, float hullGap, bool allowRift = false)
        {
            if (p.magnitude > Settings.radius - radius - 6) return false;
            if (HullDistance(p) < hullGap + radius) return false;
            if (!allowRift)
            {
                if (RiftWeight(p.x, p.y) > .16f) return false;
                foreach (var form in landforms)
                    if ((form.at - p).sqrMagnitude < Mathf.Pow(form.radius + radius + 9, 2)) return false;
            }
            if (InPassage(p, radius)) return false;
            foreach (var other in taken)
                if (Vector2.Distance(other.at, p) < other.radius + radius + 3) return false;
            return true;
        }

        public bool InPassage(Vector2 p, float radius)
        {
            foreach (var lane in passages)
                if (lane.Contains(p,radius,out _,out _)) return true;
            foreach (var lane in channels)
                if (lane.Contains(p,radius,out _,out _)) return true;
            return false;
        }

        bool Pick(ref ReefRandom random, float radius, float hullGap, out Vector2 p, int tries = 90)
        {
            for (int i = 0; i < tries; i++)
            {
                p = random.InCircle(Settings.radius);
                if (Clear(p, radius, hullGap)) return true;
            }
            p = default;
            return false;
        }

        static Vector2 Bearing(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        ReefFault Trace(Vector2 start, float bearing, int segments, float length, float width,
            float relief, bool tributary, ref ReefRandom random)
        {
            var fault = new ReefFault { points = new Vector2[segments + 1], widths = new float[segments + 1],
                relief = new float[segments + 1], tributary = tributary };
            Vector2 point = start;
            float strike = bearing;
            for (int i = 0; i <= segments; i++)
            {
                fault.points[i] = point;
                fault.widths[i] = width * random.Range(.58f, 1.36f);
                float taper = i == segments || (i == 0 && !tributary) ? .18f : 1;
                fault.relief[i] = relief * random.Range(.75f, 1.16f) * taper;
                bearing = strike + Mathf.Clamp(Mathf.DeltaAngle(strike, bearing) * .46f + random.Range(-42, 42), -58, 58);
                point += Bearing(bearing) * (length / segments * random.Range(.84f, 1.16f));
            }
            fault.SurveyBanks();
            return fault;
        }

        void PlaceRifts()
        {
            var random = new ReefRandom(Seed, 1414);
            int count = random.Between(Settings.rifts.x, Settings.rifts.y);
            float phase = Mathf.Atan2(Flow.y,Flow.x)*Mathf.Rad2Deg;
            for (int i = 0; i < count; i++)
            {
                float angle = phase + 360f * i / count + random.Range(-16, 16);
                var start = Bearing(angle) * (Settings.radius * (i==0 ? .235f : random.Range(.30f, .44f)));
                float depth = random.Range(Settings.faultDepth.x, Settings.faultDepth.y);
                var main = Trace(start, angle + random.Range(-47, 47), 8, Settings.radius * .58f,
                    random.Range(8, 14), depth, false, ref random);
                Rifts.Add(main);
                int fork = random.Between(2, 5);
                var edge = main.points[fork + 1] - main.points[fork];
                float side = random.Chance(.5f) ? 1 : -1;
                float turn = Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg + side * random.Range(39, 72);
                Rifts.Add(Trace(main.points[fork], turn, 4, Settings.radius * random.Range(.18f, .28f),
                    main.widths[fork] * .75f, main.relief[fork], true, ref random));
            }
        }

        void PlaceChains()
        {
            var random = new ReefRandom(Seed, 1415);
            int count = random.Between(Settings.chains.x, Settings.chains.y);
            float phase = random.Range(0, 360);
            for (int i = 0; i < count; i++)
            {
                float angle = phase + 360f * i / count + random.Range(-12, 12);
                float strike = angle + random.Range(55, 100);
                float length = Settings.radius * random.Range(.54f, .83f);
                var centre = Bearing(angle) * (Settings.radius * random.Range(.36f, .62f));
                Chains.Add(Trace(centre - Bearing(strike) * length * .5f, strike, 8, length,
                    random.Range(15, 25), random.Range(Settings.chainRelief.x, Settings.chainRelief.y), false, ref random));
            }
        }

        bool RiftSite(int index, float radius, out Vector2 at, out Vector2 towards, bool expedition=false)
        {
            for (int i = 0; i < Rifts.Count; i++)
            {
                var fault = Rifts[(index + i) % Rifts.Count];
                if (!fault.tributary) continue;
                int end = fault.points.Length - 1;
                towards = (fault.points[end - 1] - fault.points[end]).normalized;
                at = fault.points[end] - towards * (radius * .55f);
                if (Clear(at, radius, Settings.hullClearance, true))
                {
                    if (expedition) stationTributary=fault;
                    return true;
                }
                // A long tributary can reach the map rim. A shelf beside its last bend
                // still admits a side entrance facing across the fissure.
                var bend = fault.points[end - 1];
                var across = new Vector2(-towards.y, towards.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    at = bend + across * (side * radius * .84f);
                    if (!Clear(at, radius, Settings.hullClearance, true)) continue;
                    towards = -across * side;
                    if (expedition) stationTributary=fault;
                    return true;
                }
            }
            at = towards = default;
            return false;
        }

        void PlaceDungeons()
        {
            var random = new ReefRandom(Seed, 101);
            int count = random.Between(Settings.dungeons.x, Settings.dungeons.y);
            var kind = random.Chance(.5f) ? DungeonKind.ContainerYard : DungeonKind.FloodedStation;
            for (int i = 0; i < count; i++)
            {
                var plan = new DungeonPlan { kind = kind, yaw = random.Range(0, 360) };
                plan.radius = kind == DungeonKind.ContainerYard ? 15 : StationRadius;
                Vector2 at = default, towards = default;
                plan.inRift = kind == DungeonKind.FloodedStation && !Dungeons.Exists(d => d.inRift)
                    && RiftSite(0, plan.radius, out at, out towards,true);
                if (!plan.inRift && !Pick(ref random, plan.radius, Settings.hullClearance + 10, out at))
                {
                    if (kind != DungeonKind.FloodedStation) continue;
                    // Large labs also fit under a limestone shelf. Natural mounds may form the roof,
                    // while the hull, map rim, other sites and all existing swim lanes still exclude it.
                    bool placed = false;
                    for (int attempt = 0; attempt < 160 && !placed; attempt++)
                    {
                        at = random.InCircle(Settings.radius);
                        placed = Clear(at, plan.radius, Settings.hullClearance + 10, true) && RiftWeight(at.x, at.y) < .16f;
                    }
                    if (!placed) continue;
                }
                if (plan.inRift) plan.yaw = Mathf.Atan2(towards.x, towards.y) * Mathf.Rad2Deg;
                // A pit in the sand: the station roof lies under the surrounding bed.
                float floor = Mathf.Min(RawHeight(at.x, at.y), RawHeight(at.x + 5, at.y), RawHeight(at.x, at.y + 5),
                    RawHeight(at.x - 5, at.y), RawHeight(at.x, at.y - 5)) - Mathf.Abs(Settings.stationSink) - random.Range(0, 2.5f);
                if (plan.inRift)
                {
                    var approach = at + towards * plan.radius;
                    var trench = at + towards * (plan.radius + 6);
                    float trenchFloor = RawHeight(trench.x, trench.y);
                    floor = Mathf.Clamp(RawHeight(approach.x, approach.y), trenchFloor - 3f, trenchFloor + 1f);
                }
                else if (kind == DungeonKind.ContainerYard)
                    floor = RawHeight(at.x, at.y) - .35f;
                plan.origin = new Vector3(at.x, floor, at.y);
                taken.Add((at, plan.radius));
                if (kind == DungeonKind.ContainerYard) BuildYard(plan, ref random);
                else
                {
                    plan.stationType = (StationType)(((int)Form + Dungeons.FindAll(d=>d.kind==DungeonKind.FloodedStation).Count)%3);
                    // A change to an interior fixture or room cannot reshuffle later site reservations.
                    var interior = new ReefRandom(Seed, ReefRandom.Combine(101, i, (int)kind));
                    BuildStation(plan, ref interior);
                    if (plan.inRift && stationTributary!=null)
                    {
                        FirstFork=stationTributary.points[0];
                        Vector2 from=FirstFork;
                        for (int j=1;j<stationTributary.points.Length;j++)
                        {
                            var to=stationTributary.points[j];
                            if ((to-at).sqrMagnitude<plan.radius*plan.radius) break;
                            channels.Add(new SwimLane(from,to,RawHeight(from.x,from.y),RawHeight(to.x,to.y),5.4f));
                            from=to;
                        }
                    }
                }
                Dungeons.Add(plan);
                // Alternate, with an occasional repeat, so a map always mixes both.
                if (Dungeons.Count <= 3 || !random.Chance(.25f)) kind = kind == DungeonKind.ContainerYard ? DungeonKind.FloodedStation : DungeonKind.ContainerYard;
            }
        }

        void PlaceSurveySites()
        {
            var random = new ReefRandom(Seed, 1927);
            for (int kind = 0; kind < 3; kind++)
            {
                float radius = kind == 0 ? 10f : 5f;
                Vector2 at=default;
                bool placed=false;
                if (kind==1 && stationTributary!=null)
                {
                    // The old relay stands above the fork on a rock shoulder. Its lens marks the turn home.
                    float best=float.NegativeInfinity;
                    float forkBed=Height(FirstFork.x,FirstFork.y);
                    for (int j=0;j<36;j++)
                    {
                        var candidate=FirstFork+Bearing(j*10f)*(stationTributary.widths[0]+9);
                        if (!Clear(candidate,radius,Settings.hullClearance,true)) continue;
                        float y=RawHeight(candidate.x,candidate.y);
                        float rise=y-forkBed, obstructed=0;
                        for (int k=1;k<10;k++)
                        {
                            float t=k*.1f;
                            var sample=Vector2.Lerp(FirstFork,candidate,t);
                            obstructed=Mathf.Max(obstructed,Height(sample.x,sample.y)-(forkBed+2.3f+t*rise));
                        }
                        float score=-4*obstructed-Mathf.Abs(rise-6f);
                        if (score<=best) continue;
                        placed=true; best=score; at=candidate;
                    }
                    if (placed)
                        channels.Add(new SwimLane(FirstFork,at,forkBed-.65f,RawHeight(at.x,at.y)-.3f,4.6f));
                }
                if (!placed && !Pick(ref random, radius, Settings.hullClearance, out at, 180)) continue;
                float floor = RawHeight(at.x, at.y);
                SurveySites.Add(new Feature { position = new Vector3(at.x, floor, at.y), yaw = random.Range(0, 360), variant = kind, radius = radius });
                LevelFloor(at, new Vector2(radius * .7f, radius * .90f), SurveySites[SurveySites.Count - 1].yaw, floor);
                taken.Add((at, radius + 1));
            }
        }

        void BuildYard(DungeonPlan plan, ref ReefRandom random)
        {
            int site = Dungeons.Count;
            int count = random.Between(3, 6);
            var footprints = new List<(Vector2 at, float yaw, float length)>();
            for (int i = 0; i < count && footprints.Count < 6; i++)
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    float length = random.Chance(.6f) ? 12.2f : 6.1f;
                    float yaw = (random.Chance(.65f) ? 0 : 90) + random.Range(-14, 14);
                    var at = random.InCircle(plan.radius - 6.5f);
                    bool overlap = false;
                    foreach (var other in footprints)
                        if (Vector2.Distance(other.at, at) < (other.length + length) * .3f + 2.2f) { overlap = true; break; }
                    if (overlap) continue;
                    footprints.Add((at, yaw, length));
                    bool open = i < 2 || random.Chance(.25f);
                    float sink = random.Range(.15f, .7f);
                    var c = new ContainerPlan
                    {
                        centre = plan.World(at.x, 1.3f - sink, at.y), yaw = plan.yaw + yaw, length = length,
                        roll = random.Range(-7, 7), open = open
                    };
                    plan.containers.Add(c);
                    LevelFloor(Flat(c.centre), new Vector2(2.1f, length * .5f + 1.65f), c.yaw, plan.origin.y);
                    if (open)
                    {
                        Loot.Add(new LootNode { position = new Vector3(c.centre.x, Mathf.Max(c.centre.y - .9f, plan.origin.y + .22f), c.centre.z), site = site, electronics = random.Chance(.35f) });
                        DarkSpots.Add(c.centre);
                    }
                    // A few boxes topple onto their neighbours.
                    if (length > 7 && random.Chance(.35f))
                    {
                        plan.containers.Add(new ContainerPlan
                        {
                            centre = c.centre + Vector3.up * 2.55f + Quaternion.Euler(0, c.yaw, 0) * new Vector3(random.Range(-.6f, .6f), 0, random.Range(-2.5f, 2.5f)),
                            yaw = c.yaw + random.Range(-18, 18), length = 6.1f, roll = random.Range(-11, 11), open = false
                        });
                    }
                    break;
                }
            }
            // Follow the steepest usable slide from this yard towards the nearest eroded low.
            Vector2 yard = Flat(plan.origin), landing = default;
            float best = float.NegativeInfinity;
            for (int i=0;i<32;i++)
            {
                var p=yard+Bearing(i*11.25f)*(plan.radius+10f);
                if (!Clear(p,4,Settings.hullClearance,true)) continue;
                float drop=plan.origin.y-RawHeight(p.x,p.y);
                if (drop<1 || drop+4*RiftWeight(p.x,p.y)<=best) continue;
                best=drop+4*RiftWeight(p.x,p.y);
                landing=p;
            }
            if (best>float.NegativeInfinity)
            {
                var direction=(landing-yard).normalized;
                plan.slideHead=yard+direction*(plan.radius*.7f);
                float floor=Height(landing.x,landing.y);
                var wreck=new ContainerPlan { centre=new Vector3(landing.x,floor+.92f,landing.y),
                    yaw=Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg, roll=12, length=6.1f, open=true };
                plan.lostFreight=wreck;
                plan.containers.Add(wreck);
                LevelFloor(landing,new Vector2(2.4f,4.4f),wreck.yaw,floor);
                taken.Add((landing,5));
                Loot.Add(new LootNode { position=wreck.centre-Vector3.up*.44f,site=site,electronics=false });
            }
            // The fallen container holds one of the yard's existing salvage berths.
            for (int i = plan.lostFreight==null ? 0 : 1; i < 2; i++)
            {
                var at = random.InCircle(plan.radius - 3);
                Loot.Add(new LootNode { position = OnBed(Flat(plan.World(at.x, 0, at.y)), .25f), site = site, electronics = false });
            }
        }

        Vector2 HallSize => new(Mathf.Clamp(Settings.stationHallSize.x, 20, 36),
            Mathf.Clamp(Settings.stationHallSize.y, 16, 29));

        Vector2 WingSize => new(Mathf.Clamp(Settings.stationWingSize.x, 10, 19),
            Mathf.Clamp(Settings.stationWingSize.y, 9, 15));

        // Reserve the widest wing and the bank of rock covering it before placing other sites.
        float StationRadius => new Vector2(HallSize.x * .58f + WingSize.x * 1.10f + 5.5f,
            HallSize.y * .56f + WingSize.y * .65f).magnitude;

        static void LinkCompartments(DungeonPlan plan, RoomPlan a, RoomPlan b, int axis, float span)
        {
            int across = 1 - axis;
            float low = Mathf.Max(a.centre[across] - a.size[across] * .5f, b.centre[across] - b.size[across] * .5f);
            float high = Mathf.Min(a.centre[across] + a.size[across] * .5f, b.centre[across] + b.size[across] * .5f);
            Vector2 at = a.centre;
            at[axis] += Mathf.Sign(b.centre[axis] - a.centre[axis]) * a.size[axis] * .5f;
            at[across] = (low + high) * .5f;
            plan.gaps.Add(new WallGap { at = at, axis = axis, width = Mathf.Min(span, high - low - .8f), top = 3.65f });
        }

        RoomPlan MakeWing(bool service, ref ReefRandom random)
        {
            Vector2 size = WingSize;
            size.x *= service ? random.Range(.65f, .75f) : random.Range(.94f, 1.1f);
            size.y *= service ? random.Range(.7f, .84f) : random.Range(.93f, 1.12f);
            return new RoomPlan
            {
                size = size,
                height = service ? Mathf.Max(4.2f, random.Range(Settings.serviceRoomHeight.x, Settings.serviceRoomHeight.y))
                    : random.Range(6.8f, 8.5f),
                collapsed = !service && random.Chance(.32f)
            };
        }

        void BuildStation(DungeonPlan plan, ref ReefRandom random)
        {
            int site = Dungeons.Count;
            int count = random.Between(3, 5);
            var hallSize = Vector2.Scale(HallSize, new Vector2(random.Range(.96f, 1.07f), random.Range(.93f, 1.04f)));
            if (plan.stationType == StationType.Observatory) hallSize.x *= 1.07f;
            if (plan.stationType == StationType.FreightLock) hallSize.y *= 1.11f;
            float headroom = random.Range(Settings.liftHallHeight.x, Settings.liftHallHeight.y);
            var first = new RoomPlan { size = hallSize, height = Mathf.Max(9, headroom) +
                (plan.stationType == StationType.PumpWell ? 1.4f : 0), hasGallery = true };
            plan.rooms.Add(first);

            // Two offset wings share a cross-hatch. Swimmers can go from the main hall to the
            // service bay and around through the research wing, even in the three-room station.
            float wingSide = random.Chance(.5f) ? -1 : 1;
            var service = MakeWing(true, ref random);
            var research = MakeWing(false, ref random);
            float halfDepth = hallSize.y * .5f;
            float joint = Mathf.Clamp(halfDepth - service.size.y - random.Range(.65f, 1.8f),
                -halfDepth + 4.8f, halfDepth - 5.2f);
            service.centre = new Vector2(wingSide * (hallSize.x + service.size.x) * .5f, joint + service.size.y * .5f);
            research.centre = new Vector2(wingSide * (hallSize.x + research.size.x) * .5f, joint - research.size.y * .5f);
            plan.rooms.Add(service);
            plan.rooms.Add(research);
            LinkCompartments(plan, first, service, 0, 3.5f);
            LinkCompartments(plan, first, research, 0, 4.2f);
            LinkCompartments(plan, service, research, 1, 3.1f);

            // An observatory opens laterally towards the viewing bays. Pump houses extend down
            // their machinery axis and freight locks take either approach. Five-room sites have both.
            bool oppositeSide = plan.stationType == StationType.Observatory ||
                (plan.stationType == StationType.FreightLock && random.Chance(.5f));
            for (int k = 3; k < count; k++, oppositeSide = !oppositeSide)
            {
                var room = MakeWing(k == 4, ref random);
                if (oppositeSide)
                    room.centre = new Vector2(-wingSide * (hallSize.x + room.size.x) * .5f,
                        Mathf.Min(random.Range(-2.2f, 2.2f), halfDepth - room.size.y * .5f - .8f));
                else
                    room.centre = new Vector2(-wingSide * (hallSize.x - room.size.x) * random.Range(.15f, .43f),
                        -(hallSize.y + room.size.y) * .5f);
                plan.rooms.Add(room);
                LinkCompartments(plan, first, room, oppositeSide ? 0 : 1, 3.8f);
            }
            foreach (var room in plan.rooms)
                LevelFloor(Flat(plan.World(room.centre.x, 0, room.centre.y)), room.size * .5f + Vector2.one * 1.8f, plan.yaw, plan.origin.y, true);
            first.collapsed = false;
            // Rearmost compartment opens into the water on the far side of the cap.
            plan.escapeRoom=plan.rooms[1];
            foreach (var room in plan.rooms)
                if (room!=first && room.centre.y-room.size.y*.5f < plan.EscapeDoor.y) plan.escapeRoom=room;
            plan.escapeRoom.height=Mathf.Max(plan.escapeRoom.height,plan.EscapeSill+DungeonPlan.EscapeHeight+.75f);
            var exit=plan.EscapeDoor;
            var inside=Flat(plan.World(exit.x,0,exit.y+.25f));
            var outside=Flat(plan.World(exit.x,0,plan.EscapeOutlet-6f));
            passages.Add(new SwimLane(inside,outside,plan.origin.y-.1f,Mathf.Min(plan.origin.y+plan.EscapeSill+.3f,
                RawHeight(outside.x,outside.y)),5f));
            // Keep the full vestibule and the outer rock portal level. Only start the grade beyond
            // the portal, especially at a rift where its far bank may be metres above the room floor.
            float entryZ = first.size.y * .5f;
            var sill = Flat(plan.World(0, 0, entryZ));
            var apron = Flat(plan.World(0, 0, entryZ + DungeonPlan.EntryVestibule + 3.8f));
            var lip = Flat(plan.World(0, 0, plan.inRift ? plan.radius + 6 : entryZ + 18));
            // Extend the docking formation past the tip of the ramp and through the terminal
            // cave reach. The radial feather grades gradually back into the open-water floor.
            var dockEnd = Flat(plan.World(0,0,entryZ + 13.5f));
            var lockBed = plan.origin.y - .16f;
            dockBeds.Add(new SwimLane(sill,dockEnd,lockBed,lockBed,13.2f));
            passages.Add(new SwimLane(sill, apron, plan.origin.y, plan.origin.y, 5.5f));
            passages.Add(new SwimLane(apron, lip, plan.origin.y, RawHeight(lip.x, lip.y), 5.5f));
            // One way in from the sea, and windows on outer walls.
            foreach (var room in plan.rooms)
            {
                for (int side = 0; side < 4; side++)
                {
                    int axis = side < 2 ? 0 : 1;
                    float sign = side % 2 == 0 ? 1 : -1;
                    var at = room.centre + (axis == 0 ? new Vector2(sign * room.size.x * .5f, 0) : new Vector2(0, sign * room.size.y * .5f));
                    if (Shared(plan, room, at, axis)) continue;
                    if (room==plan.escapeRoom && side==3)
                        plan.gaps.Add(new WallGap { at=at,axis=axis,width=DungeonPlan.EscapeHalfWidth*2-.48f,bottom=plan.EscapeSill,top=plan.EscapeSill+DungeonPlan.EscapeHeight-.25f });
                    else if (room == first && side == 2)
                        plan.gaps.Add(new WallGap { at = at, axis = axis, width = plan.EntryDoorWidth, bottom = 0, top = DungeonPlan.EntryDoorHeight });
                    else if (random.Chance(.55f))
                    {
                        Vector2 tangent = axis == 0 ? Vector2.up : Vector2.right;
                        Vector2 window = at + tangent * random.Range(-1, 1);
                        float width = random.Range(1.4f, 2.4f);
                        // A neighbouring bay may share only part of this wall. Its cross-hatch
                        // must stay clear of glazing and frames on either face of the bulkhead.
                        if (Shared(plan, room, window + tangent * (width * .5f + .2f), axis) ||
                            Shared(plan, room, window - tangent * (width * .5f + .2f), axis)) continue;
                        plan.gaps.Add(new WallGap { at = window, axis = axis, width = width, bottom = 1.4f, top = 2.9f });
                    }
                }
                // Choose a corner with the most clearance from hatches, keeping the swim line free.
                float clearance = -1;
                for (int corner = 0; corner < 4; corner++)
                {
                    var offset = new Vector2((corner % 2 == 0 ? 1 : -1) * (room.size.x * .5f - 1.65f),
                        (corner < 2 ? 1 : -1) * (room.size.y * .5f - 1.65f));
                    var candidate = room.centre + offset;
                    float nearest = 10000;
                    foreach (var gap in plan.gaps)
                        if (gap.bottom < .2f) nearest = Mathf.Min(nearest, (candidate - gap.at).sqrMagnitude);
                    if (nearest <= clearance) continue;
                    clearance = nearest;
                    room.salvageTray = candidate;
                }
                room.exhibit = (1 + (int)plan.stationType*2 + plan.rooms.IndexOf(room)) % 3;
                Loot.Add(new LootNode { position = plan.World(room.salvageTray.x, 1.18f, room.salvageTray.y), site = site, electronics = room.exhibit != 1 });
                if (room.hasGallery)
                    Loot.Add(new LootNode { position = plan.World(room.upperLocker.x, room.galleryDeck + 1.04f, room.upperLocker.y), site = site, electronics = true });
                DarkSpots.Add(plan.World(room.centre.x, 1.4f, room.centre.y));
            }
            Loot.Add(new LootNode { position = OnBed(Flat(plan.World(random.Range(-4, 4), 0, plan.radius - 3)), .25f), site = site, electronics = false });
            // Two stations in three drop a service vault from the pit floor: a hatch, a shaft and
            // a lit room buried under the bed. It is the reason to swim into the pit.
            if (plan.stationType==StationType.PumpWell || random.Chance(.50f))
            {
                for (int attempt = 0; attempt < 24 && !plan.hasVault; attempt++)
                {
                    var local = new Vector2((random.Chance(.5f) ? -1 : 1) * random.Range(8.5f, first.size.x * .5f + 2f),
                        first.size.y * .5f + random.Range(10f, 13f));
                    // Keep the 4.6 m vault and its excavation clear of the main approach.
                    // Otherwise the vault can pull the seabed and cave lining under the lock.
                    float toDockZ = local.y - Mathf.Clamp(local.y,entryZ,entryZ+13.5f);
                    if (local.x*local.x + toDockZ*toDockZ < 12f*12f) continue;
                    bool clear = true;
                    foreach (var room in plan.rooms)
                    {
                        var delta = local - room.centre;
                        var toWall = new Vector2(Mathf.Max(0, Mathf.Abs(delta.x) - room.size.x * .5f),
                            Mathf.Max(0, Mathf.Abs(delta.y) - room.size.y * .5f));
                        if (toWall.sqrMagnitude < 6.5f * 6.5f) { clear = false; break; }
                    }
                    if (!clear) continue;
                    var world = plan.World(local.x, 0, local.y);
                    float drop = random.Range(9f, 12f);
                    plan.hasVault = true;
                    plan.vault = new Vector3(world.x, plan.origin.y - drop, world.z);
                    plan.vaultRadius = 4.6f;
                    // Cut the well into the bed; the vault shell built over it roofs the room.
                    LevelFloor(Flat(world), Vector2.one * (plan.vaultRadius + 1.2f), 0, plan.vault.y - .18f, true);
                    Loot.Add(new LootNode { position = plan.vault + Vector3.up * .7f, site = site, electronics = true });
                    DarkSpots.Add(plan.vault + Vector3.up * 1.6f);
                }
            }
        }

        static bool OnWall(RoomPlan room, Vector2 at, int axis)
        {
            const float tolerance = .05f;
            if (axis == 0)
                return Mathf.Abs(Mathf.Abs(at.x - room.centre.x) - room.size.x * .5f) < tolerance && Mathf.Abs(at.y - room.centre.y) < room.size.y * .5f;
            return Mathf.Abs(Mathf.Abs(at.y - room.centre.y) - room.size.y * .5f) < tolerance && Mathf.Abs(at.x - room.centre.x) < room.size.x * .5f;
        }

        static bool Shared(DungeonPlan plan, RoomPlan self, Vector2 at, int axis)
        {
            foreach (var room in plan.rooms)
                if (room != self && OnWall(room, at, axis)) return true;
            return false;
        }

        public sealed class CaveRoute
        {
            public Vector3[] floor;
            public float[] widths, heights;
            public bool splitLevel, leadsToStation;
        }

        public readonly List<CaveRoute> CaveRoutes = new();

        void PlaceCaves()
        {
            var random = new ReefRandom(Seed, 202);
            var station = Dungeons.Find(d => d.inRift && d.kind == DungeonKind.FloodedStation);
            if (station != null)
            {
                float door = station.rooms[0].size.y*.5f;
                var roof = station.World(0,0,door+17);
                var site = new Feature {position=roof, yaw=station.yaw, radius=7.8f, height=6.9f, variant=0, opensIntoRift=true};
                // This gallery uses the already reserved entrance channel. Its inner lip ends in
                // the water outside the station door, leaving the full trigger and door stroke free.
                var line = new[] {station.World(.8f,0,door+31),station.World(.2f,0,door+24),
                    station.World(1.7f,0,door+19),station.World(2.4f,0,door+14),
                    station.World(.6f,0,door+9),station.World(0,0,door+DungeonPlan.EntryVestibule+.85f)};
                for (int j=0; j<line.Length; j++)
                {
                    float approach = 1-j/(float)(line.Length-1);
                    float natural = RawHeight(line[j].x,line[j].z);
                    line[j].y += Mathf.Clamp(natural-roof.y,-3f,4f)*approach*approach;
                }
                AddCave(site,line,true);
            }
            int count = random.Between(Settings.caves.x,Settings.caves.y);
            for (int i = Caves.Count; i < count; i++)
            {
                float span = random.Range(5.3f,8.2f);
                float reserve = span*2.35f;
                Vector2 at=default, outward=default;
                bool inRift = i%3==0 && Rifts.Count>0 && RiftSite(random.Next(Rifts.Count),reserve,out at,out outward);
                if (!inRift)
                {
                    if (!Pick(ref random,reserve,Settings.hullClearance+5,out at)) continue;
                    outward = Bearing(random.Range(0,360));
                }
                var cross = new Vector2(-outward.y,outward.x);
                float curl=random.Range(-.57f,.57f)*span;
                var centre=OnBed(at);
                var site=new Feature {position=centre, radius=span, height=random.Range(4.9f,7.8f),
                    yaw=Mathf.Atan2(outward.x,outward.y)*Mathf.Rad2Deg, variant=i, opensIntoRift=inRift};
                var line=new Vector3[6];
                for(int j=0;j<line.Length;j++)
                {
                    float t=j/(float)(line.Length-1);
                    var p=at+outward*((1-2*t)*span*1.52f)+cross*(curl*Mathf.Sin(t*Mathf.PI*1.65f));
                    float y=centre.y+Mathf.Clamp(RawHeight(p.x,p.y)-centre.y,-3.8f,3.8f)
                        - (i%2==0?2.8f:1.3f)*Mathf.Sin(t*Mathf.PI);
                    line[j]=new Vector3(p.x,y,p.y);
                }
                AddCave(site,line,false);
                if(random.Chance(.75f))
                    Loot.Add(new LootNode {position=line[3]+Vector3.up*.29f,site=-1-i,electronics=random.Chance(.5f)});
            }
        }

        void AddCave(Feature site,Vector3[] floor,bool station)
        {
            var route = new CaveRoute {floor=floor, widths=new float[floor.Length], heights=new float[floor.Length],
                splitLevel=!station && site.variant%2==0, leadsToStation=station};
            for(int j=0;j<floor.Length;j++)
            {
                float t=j/(float)(floor.Length-1);
                float chamber=Mathf.Sin(t*Mathf.PI);
                float neck = j==2 ? .64f : 1f;
                route.widths[j]=site.radius*Mathf.Lerp(.51f,1f,chamber)*neck;
                if(station && j==0) route.widths[j]=site.radius*.98f;
                route.heights[j]=site.height*Mathf.Lerp(.76f,route.splitLevel?1.38f:1f,chamber)*Mathf.Lerp(.87f,1f,neck);
                if (station && j == floor.Length - 1)
                {
                    // The natural cave flares around the docking gantry and its exterior lamps.
                    route.widths[j] = Mathf.Max(route.widths[j], 6.1f);
                    route.heights[j] = Mathf.Max(route.heights[j], 6.4f);
                }
                if(j>0)
                {
                    float width=Mathf.Max(route.widths[j-1],route.widths[j])+1.5f;
                    passages.Add(new SwimLane(Flat(floor[j-1]),Flat(floor[j]),floor[j-1].y,floor[j].y,width));
                }
                taken.Add((Flat(floor[j]),route.widths[j]+1.5f));
            }
            // Grade both approaches out into open water instead of sealing a mouth against a bank.
            for(int end=0;end<2;end++)
            {
                int j=end==0?0:floor.Length-1;
                Vector2 mouth=Flat(floor[j]);
                if (station && end==1) continue;
                var outer=mouth+(mouth-Flat(floor[j+(end==0?1:-1)])).normalized*8;
                passages.Add(new SwimLane(mouth,outer,floor[j].y,RawHeight(outer.x,outer.y),route.widths[j]+1.4f));
            }
            Caves.Add(site);
            CaveRoutes.Add(route);
            DarkSpots.Add(floor[3]+Vector3.up*1.4f);
        }

        void PlaceArches()
        {
            var random = new ReefRandom(Seed, 303);
            int count = random.Between(Settings.arches.x, Settings.arches.y);
            if (Chains.Count == 0) return;
            for (int i = 0; i < count; i++)
            {
                float span = i % 3 == 0 ? random.Range(21, 28) : random.Range(13, 20);
                // Follow the strike of an existing ridge; the passage crosses the buttress.
                Vector2 at = default, through = default;
                float reserve = span * .82f + 4f;
                bool found = false;
                for (int attempt = 0; attempt < 96 && !found; attempt++)
                {
                    var chain = Chains[random.Next(Chains.Count)];
                    int k = random.Next(chain.points.Length - 1);
                    var strike = (chain.points[k+1] - chain.points[k]).normalized;
                    through = new Vector2(-strike.y, strike.x);
                    at = Vector2.Lerp(chain.points[k], chain.points[k+1], random.Value())
                        + through * chain.widths[k] * random.Range(-.65f, .65f);
                    var approach = through * (span*.49f+9f);
                    found = Clear(at, reserve, Settings.hullClearance, true)
                        && Clear(at+approach, span*.44f, Settings.hullClearance, true)
                        && Clear(at-approach, span*.44f, Settings.hullClearance, true);
                }
                if (!found) continue;
                float halfDepth = span * .49f;
                var entry = at + through * (halfDepth + 3);
                var exit = at - through * (halfDepth + 3);
                float height = span * random.Range(.43f, .56f);
                var entryLip = entry + through * 6f;
                var exitLip = exit - through * 6f;
                float rockRoof = RawHeight(at.x, at.y);
                // The bore goes below the existing crest. The approaches descend from both flanks.
                for (int step = 0; step <= 8; step++)
                {
                    var point = at + through * ((step*.25f - 1f) * halfDepth);
                    rockRoof = Mathf.Min(rockRoof, RawHeight(point.x,point.y));
                }
                float crownGrade = rockRoof - height - 1.2f;
                float y0 = Mathf.Min(RawHeight(entry.x, entry.y), crownGrade);
                float y1 = Mathf.Clamp(Mathf.Min(RawHeight(exit.x, exit.y), crownGrade),y0-2.5f,y0+2.5f);
                float width = span * .44f;
                passages.Add(new SwimLane(entryLip,entry,RawHeight(entryLip.x,entryLip.y),y0,width));
                passages.Add(new SwimLane(exitLip,exit,RawHeight(exitLip.x,exitLip.y),y1,width));
                passages.Add(new SwimLane(entry, exit, y0, y1, width));
                var arch = new Feature { position = OnBed(at), yaw = Mathf.Atan2(through.x, through.y) * Mathf.Rad2Deg,
                    radius = span * .5f, height = height, size = halfDepth, variant = i };
                Arches.Add(arch);
                taken.Add((at, reserve));
                DarkSpots.Add(arch.position + Vector3.up * 1.1f);
            }
        }

        void PlaceCoral()
        {
            var random = new ReefRandom(Seed, 404);
            int count = random.Between(Settings.coralReefs.x, Settings.coralReefs.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(5, 10);
                if (!Pick(ref random, size, Settings.hullClearance - 6, out var at)) continue;
                CoralReefs.Add(new Feature { position = OnBed(at), radius = size, yaw = random.Range(0, 360), variant = random.Next(3) });
                taken.Add((at, size * .8f));
            }
        }

        void PlaceKelp()
        {
            var random = new ReefRandom(Seed, 505);
            int count = random.Between(Settings.kelpForests.x, Settings.kelpForests.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(16, 34);
                Vector2 at = default;
                bool found = false;
                for (int attempt = 0; attempt < 8 && !found; attempt++)
                    found = PickKelpBank(ref random, size, out at) && (KelpMask(at.x, at.y) > .15f || attempt > 4);
                if (!found) continue;
                // Elongated stands along the current. Size is the long half-axis.
                var flow=Current(at);
                KelpForests.Add(new Feature { position = OnBed(at), radius = size, size = random.Range(.45f, .8f), yaw = Mathf.Atan2(flow.x,flow.y)*Mathf.Rad2Deg, variant = i });
                taken.Add((at, size * .55f));
            }
        }

        // A stand may grow along a fissure bank or the toe of a ridge. Reserve its core;
        // individual holdfasts are clipped against doors, swim lanes and cave interiors.
        bool PickKelpBank(ref ReefRandom random,float size,out Vector2 at)
        {
            for(int i=0;i<60;i++)
            {
                at=random.InCircle(Settings.radius-size);
                if(Clear(at,size*.36f,Settings.hullClearance-2,true)) return true;
            }
            at=default;
            return false;
        }

        void PlaceTowers()
        {
            var random = new ReefRandom(Seed, 1111);
            int count = random.Between(Settings.towers.x, Settings.towers.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(3f, 7.5f);
                if (!Pick(ref random, size + 1.2f, Settings.hullClearance + 4, out var at, 160)) continue;
                Towers.Add(new Feature
                {
                    position = OnBed(at, -.6f), radius = size, height = random.Range(15f, 37f),
                    yaw = random.Range(0, 360), variant = random.Next(3), size = random.Range(.55f, 1f)
                });
                taken.Add((at, size + 1.5f));
                if (random.Chance(.45f))
                    Loot.Add(new LootNode { position = OnBed(at + random.InCircle(size * .6f), .25f), site = -100 - i, electronics = random.Chance(.4f) });
            }
        }

        void PlaceShells()
        {
            var random = new ReefRandom(Seed, 1212);
            int count = random.Between(Settings.shells.x, Settings.shells.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(2.4f, 5.6f);
                if (!Pick(ref random, size + 2, Settings.hullClearance - 8, out var at)) continue;
                Shells.Add(new Feature { position = OnBed(at, -.2f), radius = size, yaw = random.Range(0, 360), variant = random.Next(2) });
                taken.Add((at, size + 1));
                DarkSpots.Add(OnBed(at, 1.1f));
            }
        }

        void PlaceGiantKelp()
        {
            var random = new ReefRandom(Seed, 1313);
            int count = random.Between(Settings.giantKelp.x, Settings.giantKelp.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(11, 20);
                Vector2 at = default;
                bool found = false;
                for (int attempt = 0; attempt < 18 && !found; attempt++)
                    found = PickKelpBank(ref random, size, out at) && (KelpMask(at.x, at.y) > .1f || attempt > 8);
                if (!found) continue;
                GiantKelp.Add(new Feature
                {
                    position = OnBed(at), radius = size, size = random.Range(.5f, .85f),
                    yaw = Mathf.Atan2(Current(at).x,Current(at).y)*Mathf.Rad2Deg, height = random.Range(20f, 36f), variant = i
                });
                taken.Add((at, size * .6f));

            }
        }

        void PlaceBones()
        {
            var random = new ReefRandom(Seed, 606);
            int count = random.Between(Settings.boneGardens.x, Settings.boneGardens.y);
            for (int i = 0; i < count; i++)
            {
                float size = random.Range(9, 13);
                if (!Pick(ref random, size * .6f, Settings.hullClearance + 8, out var at)) continue;
                BoneGardens.Add(new Feature { position = OnBed(at), radius = size, yaw = random.Range(0, 360), variant = i });
                taken.Add((at, size * .6f));
                DarkSpots.Add(OnBed(at, 1));
            }
        }

        // A mooring lies between two eroded banks. Four separate groups leave long
        // working gaps on both sides; no extra rocks participate in the landmark lottery.
        void PlaceBerthShoulders()
        {
            for (int i = 0; i < 4; i++)
            {
                var random = new ReefRandom(Seed, ReefRandom.Combine(19273, i));
                float side = i < 2 ? 1f : -1f;
                bool forward = i % 2 == 0;
                float scale = Mathf.Clamp(Settings.berthOutcropScale, .65f, 1.35f);
                float radius = random.Range(forward ? 4.1f : 2.8f, forward ? 5.1f : 3.9f) * scale;
                for (int attempt = 0; attempt < 42; attempt++)
                {
                    float reach = forward ? random.Range(.76f, 1.07f) : random.Range(.1f, .51f);
                    var p = Vector2.LerpUnclamped(HullAft, HullBow, reach) +
                        Vector2.right * side * (HullHalfWidth + random.Range(10.5f, 22.8f));
                    float footprint = radius * 2f + 1.4f;
                    if (AtCargoBerth(p, footprint + 3f) || !Clear(p, footprint, 2.5f, true)) continue;
                    float rise = Mathf.Abs(Height(p.x + radius, p.y) - Height(p.x - radius, p.y));
                    if (rise > 1.55f * radius) continue;
                    float turn = random.Range(-28f, 28f) + (side < 0f ? 180f : 0f);
                    BerthShoulders.Add(new Feature {
                        position = OnBed(p), yaw = turn, radius = radius,
                        height = radius * random.Range(forward ? .72f : .52f, forward ? .94f : .74f),
                        size = radius * random.Range(.59f,.78f), variant = i
                    });
                    break;
                }
            }
        }

        // Preserve the outer arrival arc of the original habitat, then let its fish
        // cruise along the inshore bank before returning offshore. The existing
        // visibility and clearance checks still decide where a fish can enter.
        void FollowBerthBank(ZonePlan zone)
        {
            int index = BerthShoulders.FindIndex(site => site.variant == 0);
            if (index < 0) return;
            var shoulder = BerthShoulders[index];
            var p = Flat(shoulder.position);
            float inside = p.x + shoulder.size + 3f;
            float outer = Mathf.Max(p.x + 23f, 50f);
            var anchors = new[] {
                new Vector2(outer, p.y - 17f), new Vector2(outer + 4f, p.y - 3f),
                new Vector2(outer - 3f, p.y + 10f), new Vector2(inside + 1.8f, p.y + 5.5f),
                new Vector2(inside, p.y - 5f), new Vector2(inside + 4f, p.y - 13f)
            };
            var route = new Vector3[anchors.Length];
            float top = float.NegativeInfinity;
            for (int i = 0; i < anchors.Length; i++)
            {
                var at = anchors[i];
                if (HullDistance(at) < 15f || AtCargoBerth(at, 5f) ||
                    at.magnitude > Settings.radius - 6f || InPassage(at, 2f)) return;
                // Pelagic fish cruise above the bank lip. A deep fault may cut the outer
                // bed tens of metres below the berth, while its fish still feed in midwater.
                float across = Mathf.InverseLerp(outer, inside, at.x);
                float midwater = Settings.plateauHeight + Mathf.Lerp(-3.5f, 7f, across);
                route[i] = OnBed(at, 4.1f);
                route[i].y = Mathf.Max(route[i].y, midwater);
                top = Mathf.Max(top, route[i].y);
            }
            zone.anchors = route;
            zone.ceiling = top + 7f;
            BerthFishCircuit = zone;
        }

        // ---- Life ---------------------------------------------------------------------------

        ZonePlan Ring(string name, ZoneRole role, Vector2 centre, float ringRadius, float lift, ref ReefRandom random, int points = 5)
        {
            var anchors = new Vector3[points];
            float start = random.Range(0, 6.283f);
            float top = float.NegativeInfinity;
            for (int i = 0; i < points; i++)
            {
                float angle = start + i * 6.283f / points + random.Range(-.25f, .25f);
                var flow=Current(centre);
                var across=new Vector2(-flow.y,flow.x);
                var orbit=flow*Mathf.Cos(angle) + across*(Mathf.Sin(angle)*(role==ZoneRole.Open ? .82f : .54f));
                var p = centre + (orbit + flow*(role==ZoneRole.Open ? 0 : .74f))*ringRadius*random.Range(.8f,1.15f);
                if (p.magnitude > Settings.radius - 4) p = p.normalized * (Settings.radius - 4);
                anchors[i] = OnBed(p, lift);
                top = Mathf.Max(top, anchors[i].y);
            }
            return new ZonePlan { name = name, role = role, anchors = anchors, radius = 2.4f, ceiling = top + 7 };
        }

        void PlaceZones()
        {
            var random = new ReefRandom(Seed, 707);
            int limit = Mathf.Min(Settings.fishZones, 24);
            // A small school always works the water just beyond the hull's arrival clearance.
            var entryA = Ring("Plateau rim, starboard bow", ZoneRole.Open, new Vector2(48, -12), 7, 2.6f, ref random);
            var entryB = Ring("Plateau rim, starboard quarter", ZoneRole.Reef, new Vector2(47, -44), 7, 2.4f, ref random);
            var entryC = Ring("Plateau rim, port", ZoneRole.Open, new Vector2(-44, -26), 7, 2.6f, ref random);
            FollowBerthBank(entryA);
            entryA.entry = entryB.entry = true;
            Zones.Add(entryA); Zones.Add(entryB); Zones.Add(entryC);
            // Spend the habitat budget in rounds so high coral or kelp counts cannot crowd out shelters.
            for (int i = 0; i < limit && Zones.Count < limit - 2; i++)
            {
                if (i < CoralReefs.Count && Zones.Count < limit - 2) { var v = CoralReefs[i]; Zones.Add(Ring("Coral reef", ZoneRole.Reef, Flat(v.position), v.radius + 3.5f, 2.2f, ref random)); }
                if (i < GiantKelp.Count && Zones.Count < limit - 2) { var v = GiantKelp[i]; Zones.Add(Ring("Giant kelp canopy", ZoneRole.Reef, Flat(v.position), v.radius * .8f, v.height * .45f, ref random)); }
                if (i < Caves.Count && Zones.Count < limit - 2) { var v = Caves[i]; Zones.Add(Ring("Cave mouth", ZoneRole.Shelter, Flat(v.position), v.radius + 3f, 2.2f, ref random, 4)); }
                if (i < Dungeons.Count && Zones.Count < limit - 2) { var v = Dungeons[i]; Zones.Add(Ring("Salvage perimeter", ZoneRole.Shelter, Flat(v.origin), v.radius + 4, 3f, ref random)); }
                if (i < Arches.Count && Zones.Count < limit - 2) { var v = Arches[i]; Zones.Add(Ring("Fault arch", ZoneRole.Shelter, Flat(v.position), v.radius * 2 + 5, 3f, ref random)); }
            }
            for (int i = 0; i < 6 && Zones.Count < limit; i++)
                if (Pick(ref random, 6, Settings.hullClearance, out var open, 40))
                    Zones.Add(Ring("Open sand", ZoneRole.Open, open, 9, 3.6f, ref random));
        }

        void PlacePatrols()
        {
            var random = new ReefRandom(Seed, 808);
            int count = Settings.patrolAnchors;
            float outer = Settings.radius - 14, inner = 52;
            for (int i = 0; i < count; i++)
            {
                // Fibonacci spread over the ring, so the patrol covers the whole map.
                float t = (i + .5f) / count;
                float r = Mathf.Sqrt(Mathf.Lerp(inner * inner, outer * outer, t));
                float angle = i * 2.39996f + random.Range(-.3f, .3f) + Seed % 7;
                var p = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                // Keep the angular spread, but favour the upstream edge of a nearby canopy or fault.
                Vector2 nearest=p;
                float best=68f*68f;
                void Consider(Vector2 at)
                {
                    if (at.magnitude>=outer || HullDistance(at)<Settings.hullClearance+10 || InPassage(at,4)) return;
                    float sq=(at-p).sqrMagnitude;
                    if (sq<best) { best=sq; nearest=at; }
                }
                foreach (var forest in GiantKelp)
                {
                    var centre=Flat(forest.position);
                    Consider(centre-Current(centre)*(forest.radius+7));
                }
                foreach (var rift in Rifts)
                    for (int j=1;j<rift.points.Length-1;j+=2)
                        Consider(rift.points[j]-Current(rift.points[j])*(rift.widths[j]+3));
                p=nearest;
                PatrolAnchors.Add(OnBed(p, random.Range(5, 8)));
            }
        }

        static Vector2 SunIntercept(Vector3 position) =>
            Flat(position) + new Vector2(.49f,.21f) * ((position.y + 17f) / .84f);

        public bool IsSunlitGarden(Feature site)
        {
            var intercept = SunIntercept(site.position);
            foreach (var opening in SunOpenings)
                if (opening.z > 0 && (new Vector2(opening.x,opening.y)-intercept).sqrMagnitude < .01f) return true;
            return false;
        }

        void PlaceSunlight()
        {
            var nearest = new List<Feature>(CoralReefs);
            nearest.Sort((a, b) => Flat(a.position).sqrMagnitude.CompareTo(Flat(b.position).sqrMagnitude));
            if (GiantKelp.Count > 0)
            {
                var forest = GiantKelp[0];
                foreach (var other in GiantKelp)
                    if (Flat(other.position).sqrMagnitude < Flat(forest.position).sqrMagnitude) forest = other;
                nearest.Insert(Mathf.Min(1, nearest.Count), forest);
            }
            for (int i = 0; i < SunOpenings.Length; i++)
            {
                if (i >= nearest.Count) { SunOpenings[i] = Vector4.zero; continue; }
                var site = nearest[i];
                // Project the real seabed to the -17 m reference plane used by the water shaders.
                // Otherwise the lit patch misses a garden on a high terrace or deep channel.
                var intercept = SunIntercept(site.position);
                SunOpenings[i] = new Vector4(intercept.x, intercept.y, site.radius * 1.05f, site.radius * .78f);
            }
        }

        static Vector2 Flat(Vector3 p) => new(p.x, p.z);

        // Stable digest of the generated content. Host and clients compare it.
        public ulong Fingerprint()
        {
            ulong hash = 1469598103934665603UL;
            void Add(float value) { unchecked { hash = (hash ^ (ulong)(long)Mathf.Round(value * 1000)) * 1099511628211UL; } }
            void Point(Vector3 p) { Add(p.x); Add(p.y); Add(p.z); }
            foreach (var d in Dungeons) { Point(d.origin); Add(d.yaw); Add((float)d.kind); Add(d.containers.Count); Add(d.rooms.Count); Add(d.gaps.Count); }
            foreach (var list in new[] { Caves, Arches, CoralReefs, KelpForests, BoneGardens, Towers, Shells, GiantKelp, SurveySites })
                foreach (var f in list) { Point(f.position); Add(f.radius); Add(f.yaw); }
            foreach (var shoulder in BerthShoulders) { Point(shoulder.position); Add(shoulder.radius); Add(shoulder.height); Add(shoulder.yaw); }
            Add(rimPhase); Add(Settings.boundaryBand); Add(Settings.returnCurrent);
            foreach(var cave in CaveRoutes)
                for(int i=0;i<cave.floor.Length;i++) { Point(cave.floor[i]); Add(cave.widths[i]); Add(cave.heights[i]); }
            foreach (var faults in new[] { Chains, Rifts })
                foreach (var f in faults)
                    for (int i = 0; i < f.points.Length; i++)
                    { Add(f.points[i].x); Add(f.points[i].y); Add(f.widths[i]); Add(f.relief[i]); }
            foreach (var n in Loot) Point(n.position);
            foreach (var z in Zones) foreach (var a in z.anchors) Point(a);
            foreach (var p in PatrolAnchors) Point(p);
            for (int x = -150; x <= 150; x += 25)
                for (int z = -150; z <= 150; z += 25) Add(Height(x, z));
            return hash;
        }
    }
}
