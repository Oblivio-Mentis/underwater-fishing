using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    // Presentation for the one local eye. World-space leaves and specks move in their vertex shaders.
    [DefaultExecutionOrder(540)]
    public sealed class NereidWaterLife : MonoBehaviour
    {
        [SerializeField] Transform shallowBeds, deepBeds;
        [SerializeField] MeshRenderer[] clouds = new MeshRenderer[4];
        readonly List<MeshRenderer>[] groves = {new(),new()};
        readonly Vector4[] swimmers = new Vector4[5];
        [SerializeField] NereidWaterTuning tuning;
        [SerializeField] Material kelp, specks;
        [SerializeField] Vector3 firstHoldfast;
        public Vector3 FirstHoldfast => firstHoldfast;
        public bool ShowingSuspension => clouds[0] != null && clouds[0].enabled;
        public int VisibleGroves { get; private set; }
        internal Material KelpMaterial => kelp;
        internal NereidWaterTuning Tuning => tuning;
        ProceduralReefTuning coastTuning;
        static readonly int KelpRangeId = Shader.PropertyToID("_KelpDrawRange");

        // The generated first location brings its own laminaria; they share the runtime material.
        internal void UseShallowGroves(List<MeshRenderer> generated, ProceduralReefTuning coast)
        {
            coastTuning = coast;
            foreach (var r in groves[0]) if (r) r.enabled = false;
            groves[0].Clear();
            groves[0].AddRange(generated);
            foreach (var r in generated) if (r && kelp) r.sharedMaterial = kelp;
        }

        bool runtimeMaterials;

        void Awake()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) { enabled=false; return; }
            if (!shallowBeds || !deepBeds || !kelp || !specks || !tuning) { enabled=false; return; }
            shallowBeds.GetComponentsInChildren(true,groves[0]);
            deepBeds.GetComponentsInChildren(true,groves[1]);
            kelp = new Material(kelp);
            specks = new Material(specks);
            runtimeMaterials=true;
            foreach (var region in groves)
                foreach (var renderer in region) renderer.sharedMaterial=kelp;
            foreach (var cloud in clouds) if (cloud) cloud.sharedMaterial=specks;
            kelp.SetFloat("_BendRadius", tuning.bendRadius);
            kelp.SetFloat("_BendMetres", tuning.bendMetres);
            BuildSuspendedLayers();
        }

        Mesh layeredMesh;
        static readonly int EyeWakeId = Shader.PropertyToID("_EyeWake");
        Vector3 lastEye, eyeWake;

        // One mesh carries three distributions of suspended matter. Layer parameters
        // ride in the vertex colour, so the whole sea is still a single draw call.
        void BuildSuspendedLayers()
        {
            if (clouds.Length == 0 || clouds[0] == null) return;
            layeredMesh = LayeredFlakeMesh(tuning);
            var filter = clouds[0].GetComponent<MeshFilter>();
            if (filter != null) filter.sharedMesh = layeredMesh;
            clouds[0].sharedMaterial = specks;
            clouds[0].transform.position = Vector3.zero;
            for (int i = 1; i < clouds.Length; i++)
                if (clouds[i] != null) clouds[i].enabled = false;
        }

        Mesh LayeredFlakeMesh(NereidWaterTuning t)
        {
            int near = Mathf.Max(16, t.nearFlakes);
            int mid = Mathf.Max(32, t.midFlakes);
            int far = Mathf.Max(0, t.farFlakes);
            int total = near + mid + far;
            var positions = new Vector3[total * 4];
            var uv = new Vector2[total * 4];
            var shape = new Vector2[total * 4];
            var colors = new Color[total * 4];
            var indices = new int[total * 6];
            var random = new System.Random(71237);
            float Sample(float low, float high) => low + (high - low) * (float)random.NextDouble();
            int n = 0;
            void Layer(int count, int clusters, float extent, float spread, float minRadius, float maxRadius, Color parameters)
            {
                // Suspended matter collects in loose clumps and strands, never an even field.
                clusters = Mathf.Max(1, Mathf.Min(clusters, count));
                var centres = new Vector3[clusters];
                for (int c = 0; c < clusters; c++)
                    centres[c] = new Vector3(Sample(0, 1), Sample(0, 1), Sample(0, 1));
                for (int i = 0; i < count; i++)
                {
                    var centre = centres[i % clusters];
                    var jitter = new Vector3(Sample(-.5f, .5f), Sample(-.5f, .5f), Sample(-.5f, .5f));
                    var seed = new Vector3(
                        Mathf.Repeat(centre.x + jitter.x * spread, 1f),
                        Mathf.Repeat(centre.y + jitter.y * spread, 1f),
                        Mathf.Repeat(centre.z + jitter.z * spread, 1f));
                    // Mostly small grains, a few large flecks.
                    float pick = Sample(0, 1);
                    var radius = new Vector2(Mathf.Lerp(minRadius, maxRadius, pick * pick * pick), extent);
                    for (int j = 0; j < 4; j++)
                    {
                        positions[n * 4 + j] = seed;
                        uv[n * 4 + j] = new Vector2(j == 0 || j == 3 ? -1 : 1, j < 2 ? -1 : 1);
                        shape[n * 4 + j] = radius;
                        colors[n * 4 + j] = parameters;
                    }
                    int k = n * 6, v = n * 4;
                    indices[k] = v; indices[k + 1] = v + 1; indices[k + 2] = v + 2;
                    indices[k + 3] = v; indices[k + 4] = v + 2; indices[k + 5] = v + 3;
                    n++;
                }
            }
            // Colour: x alpha, y lamp response, z drift speed, w near fade in metres.
            Layer(near, 44, t.nearExtent, .045f, .007f, .040f, new Color(1.05f, 1.05f, 1.10f, .75f));
            Layer(mid, 96, t.midExtent, .020f, .0025f, .011f, new Color(.80f, .85f, .85f, .42f));
            Layer(far, 14, t.farExtent, .035f, .020f, .065f, new Color(.26f, .08f, .55f, .55f));
            var mesh = new Mesh
            {
                name = "Suspended water layers",
                vertices = positions,
                uv = uv,
                uv2 = shape,
                colors = colors,
                triangles = indices,
                bounds = new Bounds(Vector3.zero, Vector3.one * (t.farExtent * 2f + 2f))
            };
            return mesh;
        }

#if UNITY_EDITOR
        readonly System.Random random = new(14029);
        float Sample(float low, float high) => Mathf.Lerp(low, high, (float)random.NextDouble());

        internal void Build(MeshCollider shallowBed,MeshCollider deepBed)
        {
            tuning = Resources.Load<NereidWaterTuning>("NereidWaterTuning");
            kelp = MaterialFor("NereidTallKelp");
            specks = MaterialFor("NereidSuspension");
            if (!tuning || !kelp || !specks) { enabled = false; return; }
            kelp.SetFloat("_BendRadius", tuning.bendRadius);
            kelp.SetFloat("_BendMetres", tuning.bendMetres);
            shallowBeds=new GameObject("Laminaria beds").transform;
            shallowBeds.SetParent(shallowBed.transform.parent,false);
            deepBeds=new GameObject("Rift holdfasts").transform;
            deepBeds.SetParent(deepBed.transform.parent,false);
            foreach (var zone in tuning.groves) Plant(zone,shallowBed,false);
            foreach (var zone in tuning.deepGroves) Plant(zone,deepBed,true);

            var nearMesh = FlakeMesh(tuning.localFlakes, tuning.localExtent);
            clouds[0] = Draw("Drifting organic fines around mask", nearMesh, specks, Vector3.zero);
            var farMesh = FlakeMesh(tuning.lampFlakes, tuning.lampExtent);
            Vector3[] positions = {new(22,-10,-28), new(17,-11,-15), new(19,-11,-40)};
            for (int i = 0; i < positions.Length; i++)
                clouds[i+1] = Draw("Suspension beneath work lamp", farMesh, specks, positions[i]);
        }

        Material MaterialFor(string resource)
        {
            var shader = Resources.Load<Shader>(resource);
            if (!shader) { Debug.LogError("Unavailable water shader " + resource); return null; }
            var m = new Material(shader) {name = resource};
            return m;
        }

        MeshRenderer Draw(string label, Mesh mesh, Material material, Vector3 at)
        {
            var node = new GameObject(label);
            node.transform.SetParent(transform, false);
            node.transform.position = at;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.enabled = false;
            return renderer;
        }

        void Plant(Vector4 zone,MeshCollider bottom,bool deep)
        {
            var centre = new Vector3(zone.x, 0, zone.y);
            var geometry = new ReefGeometry();
            var midribs = new List<Vector3>();
            int plants = 0;
            int count=deep?Mathf.Max(3,tuning.holdfastsPerBank/3):tuning.holdfastsPerBank;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < count; i++)
            {
                // Two broken banks leave a sightline along the grove rather than a solid wall.
                float x = zone.x + Sample(tuning.passageHalfWidth, zone.w)*side;
                float z = zone.y + zone.z*(2*(i+Sample(.05f,.95f))/count-1);
                if (NereidSalvage.Reserved(x,z) ||
                    !bottom.Raycast(new Ray(new Vector3(x,16,z), Vector3.down), out var hit, 60) ||
                    hit.normal.y < .72f) continue;
                if (!deep && firstHoldfast == Vector3.zero) firstHoldfast = hit.point;
                plants++;
                var root = hit.point-centre;
                float height = deep?Sample(1.6f,3.65f):Sample(tuning.bladeHeight.x,tuning.bladeHeight.y);
                float angle = Sample(0,6.283f);
                float warm = Sample(0,1);
                for (int j=0; j<(deep?2:3); j++)
                    Blade(geometry,midribs,root,height*(j==0?1:Sample(.63f,.91f)),angle+j*2.1f,warm,deep);
            }
            if (plants == 0) return;
            var mesh = geometry.Mesh("Ribbed laminaria bank");
            mesh.SetUVs(1, midribs);
            var bounds = mesh.bounds;
            bounds.Expand(2*(tuning.bendMetres+.5f));
            mesh.bounds = bounds;
            var grove=Draw(deep?"Sporadic rift holdfasts":"Tall laminaria grove",mesh,kelp,centre);
            grove.transform.SetParent(deep?deepBeds:shallowBeds,true);
            grove.enabled=true;
        }

        void Blade(ReefGeometry g,List<Vector3> midribs,Vector3 root,float height,float angle,float warm,bool deep)
        {
            var heading = new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            float wide = deep?Sample(.095f,.18f):Sample(.21f,.39f);
            var shade = deep?Color.Lerp(new Color(.046f,.131f,.139f),new Color(.109f,.139f,.125f),warm):
                Color.Lerp(new Color(.048f,.195f,.102f),new Color(.225f,.208f,.064f),warm);
            const int segments = 17;
            for (int row=0; row<=segments; row++)
            {
                float h = row/(float)segments;
                float blade = Mathf.SmoothStep(0, 1, (h-.12f)*5);
                float shoulder=Mathf.Sin(h*Mathf.PI)*(1+.19f*Mathf.Sin(h*31+angle));
                float rip=(deep?.26f:.11f)*Mathf.Pow(Mathf.Max(0,Mathf.Sin(h*24+angle)),4);
                float breadth = wide*(.037f+blade*shoulder*(1-rip));
                var across = Quaternion.AngleAxis(46*Mathf.Sin(6*h+angle),Vector3.up)*Vector3.Cross(Vector3.up,heading);
                var mid = root+Vector3.up*height*(h-.14f*h*h*h)+heading*height*(.07f*h+.30f*h*h*h);
                mid += across*(height*.078f*Mathf.Sin(h*8+angle)*h);
                var col = Color.Lerp(shade*.41f,shade,h)*Mathf.Lerp(.84f,1.09f,.5f+.5f*Mathf.Sin(h*43+angle*.4f));
                col.a = h; // Bend weight; the holdfast stays attached to its rock.
                var rib = col; rib.r *= 1.45f; rib.g *= 1.29f;
                float ripple = .069f*blade*Mathf.Sin(h*44+angle);
                int a = g.Add(mid-across*breadth+heading*ripple,col);
                g.Add(mid+heading*breadth*.34f,rib);
                g.Add(mid+across*breadth*(1+.19f*Mathf.Sin(row+angle))-heading*ripple,col);
                for (int i=0; i<3; i++) midribs.Add(mid);
                if (row == 0) continue;
                g.Quad(a-3,a,a+1,a-2);
                g.Quad(a-2,a+1,a+2,a-1);
            }
        }

        Mesh FlakeMesh(int count, float extent)
        {
            var pos = new Vector3[count*4];
            var uv = new Vector2[count*4];
            var shape = new Vector2[count*4];
            var idx = new int[count*6];
            for (int i=0; i<count; i++)
            {
                var seed = new Vector3(Sample(0,1),Sample(0,1),Sample(0,1));
                var radius = new Vector2(Sample(.004f,.014f),extent);
                for (int j=0; j<4; j++)
                {
                    pos[i*4+j] = seed;
                    uv[i*4+j] = new Vector2(j==0||j==3?-1:1, j<2?-1:1);
                    shape[i*4+j] = radius;
                }
                int k = i*6, v = i*4;
                idx[k]=v; idx[k+1]=v+1; idx[k+2]=v+2; idx[k+3]=v; idx[k+4]=v+2; idx[k+5]=v+3;
            }
            var mesh = new Mesh {name="Suspended detritus", vertices=pos, uv=uv, uv2=shape, triangles=idx,
                bounds=new Bounds(Vector3.zero,Vector3.one*(extent+.2f))};
            return mesh;
        }

#endif

        void LateUpdate()
        {
            var look = UnderwaterLook.Instance;
            var eye = look != null ? look.DiverCamera : null;
            bool wet = eye != null && eye.isActiveAndEnabled && look.EyeSubmerged;
            bool deep=RaidWorld.Instance!=null && RaidWorld.Instance.CurrentDepth>=2;
            bool coast = !deep && coastTuning;
            float range = coast ? coastTuning.kelpRange : tuning.kelpVisibility * (deep ? .72f : 1f);
            bool visible = eye && eye.isActiveAndEnabled && (wet || coast);
            var eyePosition = visible ? eye.transform.position : Vector3.zero;
            float detailRange = range*.45f;
            kelp.SetFloat(KelpRangeId,coast ? range : 0f);
            VisibleGroves = 0;
            for(int region=0;region<groves.Length;region++)
            foreach(var r in groves[region])
            {
                bool activeRegion = visible && region==(deep?1:0);
                float distanceSquared = activeRegion ? r.bounds.SqrDistance(eyePosition) : float.PositiveInfinity;
                bool show = distanceSquared < range*range;
                if (coast && region == 0 && show)
                {
                    short lod = distanceSquared < detailRange*detailRange ? (short)0 : (short)1;
                    if (r.forceMeshLod != lod) r.forceMeshLod = lod;
                }
                if (r.enabled != show) r.enabled = show;
                if(r.enabled)VisibleGroves++;
            }
            if (clouds.Length > 0 && clouds[0] != null)
            {
                clouds[0].enabled = wet;
                if (wet)
                {
                    var eyeNow = eye.transform.position;
                    // The diver's own stroke parts the fines in front of the mask.
                    float dt = Mathf.Max(Time.deltaTime, .0001f);
                    var velocity = (eyeNow - lastEye) / dt;
                    if (velocity.sqrMagnitude > 36f) velocity = Vector3.zero; // teleports and respawns
                    eyeWake = Vector3.Lerp(eyeWake, velocity, 1f - Mathf.Exp(-dt * 4f));
                    lastEye = eyeNow;
                    clouds[0].transform.position = eyeNow;
                    specks.SetVector(EyeWakeId, new Vector4(eyeWake.x, eyeWake.y, eyeWake.z, 0));
                }
            }
            for (int i = 1; i < clouds.Length; i++)
                if (clouds[i] != null) clouds[i].enabled = false;
            if (wet)
            {
                // Fine detritus collects below the shelf edge and in the lee of the kelp.
                // The same camera-relative mesh represents all three conditions.
                var pos=eye.transform.position;
                float bottom=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-8,-17,pos.y));
                float lee=tuning.shallowDensity;
                if(!deep)
                {
                    float nearest=float.PositiveInfinity;
                    foreach(var grove in groves[0])
                        if(grove.enabled) nearest=Mathf.Min(nearest,grove.bounds.SqrDistance(pos));
                    lee*=Mathf.Clamp01(.56f+.29f*bottom+.15f/(1+.12f*nearest));
                }
                specks.SetFloat("_Density",deep?tuning.deepDensity:lee);
                specks.SetFloat("_DeepWater",deep?1:0);
                var lockRoom = NereidAirlock.Active;
                specks.SetFloat("_Waterline", lockRoom != null && lockRoom.Contains(eye.transform.position)
                    ? lockRoom.WaterHeight : 10000f);
            }
            if (VisibleGroves == 0) return;
            var root = UI.UiRoot.Instance;
            int n = 0;
            if (root != null)
            {
                foreach (var d in root.Context.Players)
                {
                    if (!d || d.IsInside || d.IsDead) continue;
                    var p = d.transform.position;
                    swimmers[n++] = new Vector4(p.x,p.y,p.z,1);
                    if (n == swimmers.Length) break;
                }
            }
            for (int i=n; i<swimmers.Length; i++) swimmers[i] = Vector4.zero;
            kelp.SetVectorArray("_KelpSwimmers",swimmers);
            var hunter = ThreatDirector.Instance;
            Vector4 body = Vector4.zero;
            if (hunter && hunter.AnglerPresent)
            {
                var position = hunter.ReefHunterDisplayPosition;
                body = new Vector4(position.x,position.y,position.z,1);
                kelp.SetVector("_KelpHunterForward",hunter.ReefHunterHeading);
            }
            kelp.SetVector("_KelpHunter",body);
        }

        void OnDisable()
        {
            foreach(var region in groves)
            foreach(var r in region)
                if(r)r.enabled=false;
            foreach (var r in clouds) if (r) r.enabled = false;
            VisibleGroves = 0;
        }

        void OnDestroy()
        {
            if (runtimeMaterials) { Destroy(kelp); Destroy(specks); }
            if (layeredMesh != null) Destroy(layeredMesh);
        }
    }
}
