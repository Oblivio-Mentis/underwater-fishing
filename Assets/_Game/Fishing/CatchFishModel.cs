using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    /// <summary>Shared silhouettes for live fish, held catches and the shoal inside the recovery cage.</summary>
    public sealed partial class CatchFishModel : MonoBehaviour
    {
        private sealed class Shape
        {
            public Mesh body, tail, deformBody;
            public Vector3[] restVertices, bodyRings;
            public int[] firstVertexAtPosition;

            public void PrepareSpine()
            {
                if (firstVertexAtPosition != null) return;
                restVertices ??= body.vertices;
                firstVertexAtPosition = new int[restVertices.Length];
                var lookup = new Dictionary<Vector3, int>(restVertices.Length);
                for (int i = 0; i < restVertices.Length; i++)
                {
                    if (!lookup.TryGetValue(restVertices[i], out int first))
                    {
                        first = i;
                        lookup.Add(restVertices[i], i);
                    }
                    firstVertexAtPosition[i] = first;
                }
            }

            public Material[] colors, wildColors, catchColors;
            public int[] faces;
        }
        // Procedural spine: a travelling wave from head to tail plus a C-bend into the turn.
        // The collider keeps the rest mesh; the harpoon anchor is displaced by the same function
        // on every peer (see HarpoonContact.ResolveOn), so the bolt rides the bent body.
        private Shape shape;
        private TripoSwimRig importedRig;
        internal bool HasSkinFeedback => UsesGpuSpine || importedRig;
        private Mesh spineMesh;
        private Vector3[] spineWork;
        private float wavePhase, waveAmplitude, bendCurve, yawRate, strokeClock;
        private Quaternion tailFrame=Quaternion.identity;
        private bool clockStarted;
        private Vector3 lastHeading, lastAnchorForBend;
        private bool hasHeading;
        private const float HeadZ = .52f, TailZ = -.47f;
        private static readonly int FreeStrokeId = Shader.PropertyToID("_FreeStroke");
        private static readonly int SpineId = Shader.PropertyToID("_Spine");
        private static readonly int SkinFlashId = Shader.PropertyToID("_FishFlash");
        private static readonly int StripeTintId = Shader.PropertyToID("_StripeTint");
        private MeshRenderer spineRenderer, tailRenderer;
        private MeshFilter spineFilter;
        private MaterialPropertyBlock skinProperties;
        private bool skinDirty;
        internal bool UsesGpuSpine => spineRenderer != null;

        private static readonly Dictionary<string, Shape> Shapes = new();
        private Transform tail;
        public Transform Tail => tail;
        internal Mesh RestBody => shape.body;
        public long CargoId { get; internal set; }
        private float phase, speedWeight, hitRecoil;
        private int seenHook;
        private long lastVisualCatch;
        private bool sampledHooks;
        private Vector3 lastPosition;
        private bool ray;
        private FishActor actor;
        private float escapeAt = -1;
        private Vector3 escapeDirection;
        private float escapeRadius;
        private bool escapeBlocked;

        public static bool Supports(string species) => species == "Lanternfish" || species == "Bristlefish"
            || species == "Needlefish" || species == "Sailray";

        public static GameObject Create(Transform parent, string species, long cargoId = 0, bool wildAppearance = false)
        {
            if (!Supports(species)) species = "Lanternfish";
            var prefab=TripoSwimRig.Prefab(species);
            if (prefab)
            {
                var specimen=Instantiate(prefab,parent,false);
                var rig=specimen.GetComponent<TripoSwimRig>();
                var fish=specimen.AddComponent<CatchFishModel>();
                fish.importedRig=rig;
                if (!Shapes.TryGetValue(species,out fish.shape) || fish.shape.body!=specimen.GetComponent<MeshFilter>().sharedMesh)
                {
                    var mesh=specimen.GetComponent<MeshFilter>().sharedMesh;
                    Shapes[species]=fish.shape=new Shape { body=mesh,bodyRings=rig.flankRings,restVertices=mesh.vertices };
                }
                fish.skinProperties=new MaterialPropertyBlock();
                fish.tail=specimen.transform.Find("Caudal fin");
                fish.Configure(parent,species,cargoId,wildAppearance);
                return specimen;
            }
            if (!Shapes.TryGetValue(species, out var shape) || shape.body == null)
                Shapes[species] = shape = Build(species);
            var live=parent==null?null:parent.GetComponent<FishActor>();
            var finish=live!=null || wildAppearance?shape.wildColors: cargoId>0?shape.catchColors:null;
            finish ??= shape.colors;
            bool gpuSpine = finish.Length > 0 && finish[0].HasProperty(SpineId);
            if(gpuSpine && !shape.deformBody)
            {
                shape.deformBody=Instantiate(shape.body);
                shape.deformBody.name=shape.body.name+" / shader spine";
                shape.deformBody.hideFlags=HideFlags.DontSave;
                // Enclose the full lateral wave, turn bend and fin motion for renderer culling.
                var bounds=shape.body.bounds;
                bounds.Expand(new Vector3(1.24f,.40f,0));
                shape.deformBody.bounds=bounds;
            }
            var body = MakePart(species, parent, gpuSpine?shape.deformBody:shape.body, finish);
            var model = body.AddComponent<CatchFishModel>();
            model.shape = shape;
            model.spineFilter = body.GetComponent<MeshFilter>();
            model.tail = MakePart("Caudal fin", body.transform, shape.tail, finish).transform;
            if(gpuSpine)
            {
                model.spineRenderer=body.GetComponent<MeshRenderer>();
                model.tailRenderer=model.tail.GetComponent<MeshRenderer>();
                model.skinProperties=new MaterialPropertyBlock();
            }
            model.tail.localPosition = Vector3.back * .43f;
            model.Configure(parent,species,cargoId,wildAppearance);
            return body;
        }

        void Configure(Transform parent,string species,long cargoId,bool wildAppearance)
        {
            CargoId = cargoId;
            phase = wildAppearance?0:cargoId>0?(cargoId%8191)/8191f*Mathf.PI*2:Random.value * 6.28f;
            actor = parent?parent.GetComponent<FishActor>():null;
            ray = species == "Sailray";
            strokeType=species switch {"Needlefish"=>StrokeType.Needle,"Bristlefish"=>StrokeType.Bristle,
                "Sailray"=>StrokeType.Sail,_=>StrokeType.Lantern};
            if (cargoId>0 && RaidWorld.Instance && RaidWorld.Instance.IsBlastCatch(cargoId)) SetDead();
            presentation=CreatureVfxRig.GetOrBind(transform,species).Profile;
        }

        public static void Release(string species, Vector3 position, Quaternion facing)
        {
            var model = Create(null, species).GetComponent<CatchFishModel>();
            model.escapeAt = Time.time;
            model.escapeDirection = facing * new Vector3(Random.Range(-.6f,.6f),.18f,1).normalized;
            var bodyBounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            var tailBounds = model.tail.GetComponent<MeshFilter>().sharedMesh.bounds;
            model.escapeRadius = .65f * Mathf.Max(bodyBounds.center.magnitude + bodyBounds.extents.magnitude,
                model.tail.localPosition.magnitude + tailBounds.center.magnitude + tailBounds.extents.magnitude);
            var start = position + model.escapeDirection * .55f;
            if (!FishActor.ReleasedFishPathClear(position, start, model.escapeRadius))
            {
                model.gameObject.SetActive(false);
                Destroy(model.gameObject);
                return;
            }
            model.transform.SetPositionAndRotation(start, Quaternion.LookRotation(model.escapeDirection));
            model.transform.localScale = Vector3.one * .65f;
        }

        private static GameObject MakePart(string label, Transform parent, Mesh mesh, Material[] materials)
        {
            var part = new GameObject(label);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return part;
        }

        // The same scaled rings built the actual fish silhouette. Follow their deformed skin
        // around the aft body, including on a thin needlefish or a flattened sailray.
        internal Vector3 RearSurface(float along, float angle, float clearance)
        {
            float z=Mathf.Lerp(-.025f,-.46f,Mathf.Clamp01(along));
            var rings=shape.bodyRings;
            int i=1;
            while (i<rings.Length-1 && rings[i].x<z) ++i;
            Vector3 ring=Vector3.Lerp(rings[i-1],rings[i],Mathf.InverseLerp(rings[i-1].x,rings[i].x,z));
            ring.y+=clearance; ring.z+=clearance;
            return transform.TransformPoint(Displace(Point(ring,angle)));
        }

        public Vector3 Displace(Vector3 local)
        {
            var rest=local;
            float t = Mathf.Clamp01((HeadZ - local.z) / (HeadZ - TailZ));
            float wave = SwimWave(wavePhase,t,waveAmplitude);
            float t2=t*t;
            float bend = bendCurve*t2 + curl*t*t*(2.2f-1.2f*t);
            local.z += Mathf.Abs(bend)*.31f*t;
            if (ray)
            {
                // A ray ripples its wings vertically and barely bends its short body.
                float span=Mathf.Clamp01(Mathf.Abs(local.x)/.90f);
                local.y += (Mathf.Sin(wavePhase-span*2.9f-t*.9f)*waveAmplitude*2.4f
                    + Mathf.Sin(wavePhase*.5f+Mathf.Sign(local.x))*.015f*gesture)*span*span;
                local.z += waveAmplitude*.39f*span*Mathf.Cos(wavePhase-span*2.7f);
                local.x += wave * .25f + bend * .6f;
                return StrokePosition(rest,local,t);
            }
            local.x += wave + bend;
            // Pectoral fins flap up and down out of phase with the tail beat.
            float fin = Mathf.Clamp01((Mathf.Abs(local.x) - .22f) / .18f);
            if (fin > 0)
            {
                float paddle=Mathf.Sin(wavePhase*.82f+Mathf.Sign(local.x)*.72f);
                local.y+=(.061f*gesture*paddle + .045f*(finSpread-.5f))*fin;
                local.z+=.043f*gesture*Mathf.Cos(wavePhase*.82f)*fin;
            }
            return StrokePosition(rest,local,t);
        }

        public static float SwimWave(float phase,float along,float amplitude)
        {
            float envelope=.08f+along*along*(.3f+.7f*along);
            return Mathf.Sin(phase-along*3.1f)*amplitude*envelope;
        }

        internal void SetSkinFlash(float amount)
        {
            skinProperties.SetFloat(SkinFlashId,amount);
            skinDirty=true;
        }

        internal void EnableSpecimenInspection()
        {
            if (importedRig) Nereid.NereidSpecimenInspection.MakeInspectable(importedRig.skin,skinProperties);
        }

        internal void SetSkinTint(Color color,float blend)
        {
            if(importedRig)
            {
                color.a=blend;
                skinProperties.SetColor(StripeTintId,color);
                skinDirty=true;
                return;
            }
            var stripe=Color.Lerp(shape.wildColors[1].GetColor("_BaseColor"),color,blend);
            stripe.a=1;
            skinProperties.SetColor(StripeTintId,stripe);
            skinDirty=true;
        }

        private void DeformSpine()
        {
            if (shape == null || shape.body == null) return;
            if(importedRig)
            {
                if(skinDirty) { importedRig.skin.SetPropertyBlock(skinProperties); skinDirty=false; }
            }
            else if(UsesGpuSpine)
            {
                // Free swimming uses the shared GPU mesh. Loaded strokes use the
                // articulated CPU spine so rendered motion matches the contact samples.
                if (skinDirty)
                {
                    skinProperties.SetVector(SpineId, Vector4.zero);
                    skinProperties.SetVector(FreeStrokeId, Vector4.zero);
                    tailRenderer.SetPropertyBlock(skinProperties);
                    skinDirty = false;
                }
                bool gpuPose = strokeBlend < .002f;
                skinProperties.SetVector(SpineId, gpuPose ? new Vector4(wavePhase, waveAmplitude, bendCurve, ray ? 1 : 0) : Vector4.zero);
                skinProperties.SetVector(FreeStrokeId, gpuPose ? new Vector4(curl, gesture, finSpread, 1) : Vector4.zero);
                spineRenderer.SetPropertyBlock(skinProperties);
                if (gpuPose && spineFilter.sharedMesh != shape.deformBody) spineFilter.sharedMesh = shape.deformBody;
                if (!gpuPose) DeformCpuSpine();
            }
            else DeformCpuSpine();
            // The hinged caudal fin sits on the displaced spine end and follows its slope.
            Vector3 root = Displace(Vector3.back * .43f), ahead = Displace(Vector3.back * .33f);
            tail.localPosition = root;
            // The caudal wrist pitches and rolls on hard strokes; its crease stays normal to the
            // deformed cross section. FishModel.Tail carries both the visible fin and its collider.
            var up=Displace(Vector3.back*.43f+Vector3.up*.025f)-root;
            tailFrame=Quaternion.LookRotation((ahead-root).normalized,up.normalized);
        }

        private void DeformCpuSpine()
        {
            if (spineMesh == null)
            {
                shape.PrepareSpine();
                spineMesh = Instantiate(shape.body);
                spineMesh.name = shape.body.name + " / spine";
                spineMesh.hideFlags = HideFlags.DontSave;
                spineMesh.MarkDynamic();
                spineWork = new Vector3[shape.restVertices.Length];
            }
            if (spineFilter.sharedMesh != spineMesh) spineFilter.sharedMesh = spineMesh;
            var rest = shape.restVertices;
            // Flat-shaded triangles duplicate corners for their normals and materials.
            // Keep every original corner/triangle ID for contacts, but bend each position once.
            var sources = shape.firstVertexAtPosition;
            for (int i = 0; i < rest.Length; i++)
            {
                int first = sources[i];
                spineWork[i] = first == i ? Displace(rest[i]) : spineWork[first];
            }
            spineMesh.vertices = spineWork;
            spineMesh.RecalculateNormals();
            spineMesh.bounds = new Bounds(shape.body.bounds.center,shape.body.bounds.size+new Vector3(1.8f,.95f,.8f));
        }

        private void LateUpdate()
        {
            if (actor != null && (!actor.InHabitat || actor.IsStowed || actor.Mode==FishMode.Transported)) return;
            if (escapeAt >= 0)
            {
                float age = Time.time - escapeAt;
                if (age >= 2.3f) { Destroy(gameObject); return; }
                var next = transform.position + escapeDirection * ((2.2f + Mathf.Sin(age*6)*.15f)*Time.deltaTime);
                if (!escapeBlocked && FishActor.ReleasedFishPathClear(transform.position, next, escapeRadius)) transform.position = next;
                else if (!escapeBlocked)
                {
                    escapeBlocked = true;
                    age = Mathf.Max(age, 1.8f);
                    escapeAt = Time.time - age;
                }
                transform.localScale = Vector3.one * (.65f*Mathf.Clamp01(2.3f-age));
            }
            bool burst = escapeAt >= 0 || actor != null && (actor.Mode == FishMode.Struggling || actor.Mode == FishMode.Escaped || actor.Startled);
            // Actual travel speed drives tail frequency and amplitude; a hover barely moves, a surge whips.
            float dt=Mathf.Max(Time.deltaTime,.0001f);
            // On the host the body glides between fixed steps; everywhere else the parent is already smooth.
            Vector3 presentedPosition = transform.position; Quaternion presentedRotation = transform.rotation;
            bool presented = actor != null && actor.PresentedPose(out presentedPosition, out presentedRotation);
            if (presented) transform.position = presentedPosition;
            Vector3 anchor=presented?presentedPosition:transform.parent==null?transform.position:transform.parent.position;
            float travel=Vector3.Distance(anchor,lastPosition)/dt;
            lastPosition=anchor;
            if(actor!=null)
            {
                var behaviour=actor.Behaviour;
                float wanted=Mathf.InverseLerp(.25f,4.5f,travel);
                if(behaviour==FishBehaviour.Hover||behaviour==FishBehaviour.Weakened)wanted*=.55f;
                if(behaviour==FishBehaviour.Surge||behaviour==FishBehaviour.Flee||behaviour==FishBehaviour.LastEscape)wanted=Mathf.Max(wanted,.85f);
                speedWeight=Mathf.MoveTowards(speedWeight,Mathf.Clamp01(wanted),dt*4f);
                long capture = actor.CargoId;
                if (sampledHooks && capture == lastVisualCatch && actor.HookSequence > seenHook)
                    hitRecoil = 1;
                seenHook = actor.HookSequence;
                lastVisualCatch = capture;
                sampledHooks = true;
            }
            hitRecoil=Mathf.MoveTowards(hitRecoil,0,dt*4.2f);
            // The C-bend follows the curvature of the actual path, not the object's yaw: a fish
            // that is pulled sideways by a line bends into that drift, and a snapped rotation
            // from the network does not kink the body for a frame.
            Vector3 travelDir = anchor - lastAnchorForBend;
            float travelLen = travelDir.magnitude;
            if (travelLen > .004f)
            {
                travelDir /= travelLen;
                if (hasHeading)
                {
                    float signed = Vector3.SignedAngle(lastHeading, travelDir, Vector3.up);
                    float rate = Mathf.Clamp(signed / Mathf.Max(dt, .008f), -360, 360);
                    yawRate = Mathf.Lerp(yawRate, rate, 1 - Mathf.Exp(-dt * 4));
                }
                lastHeading = Vector3.Slerp(hasHeading ? lastHeading : travelDir, travelDir, 1 - Mathf.Exp(-dt * 12));
                hasHeading = true;
                lastAnchorForBend = anchor;
            }
            else yawRate = Mathf.Lerp(yawRate, 0, 1 - Mathf.Exp(-dt * 4));
            float clock=Time.time, offset=phase;
            if(actor!=null && (actor.IsServerInitialized || actor.IsClientInitialized))
            {
                // All peers articulate the collider and the fin holding the bolt at the same network phase,
                // but the shared clock is only a slow drift reference: the stroke itself advances by frame time,
                // so a tick correction never snaps the tail.
                var timer=actor.TimeManager;
                float shared=(float)(timer.TicksToTime(timer.Tick)+timer.GetTickElapsedAsDouble());
                if(!clockStarted){strokeClock=shared;clockStarted=true;}
                strokeClock+=Time.deltaTime;
                float drift=shared-strokeClock;
                strokeClock+=Mathf.Abs(drift)>.6f?drift:drift*(1-Mathf.Exp(-dt*1.2f));
                clock=strokeClock;
                offset=actor.ObjectId*2.39996f;
            }
            var state=actor?actor.Behaviour:escapeAt>=0?FishBehaviour.Flee:CargoId!=0?CargoPhase:FishBehaviour.Cruise;
            if (state==FishBehaviour.None) state=burst?FishBehaviour.Flee:FishBehaviour.Cruise;
            float steering=Mathf.Clamp(-yawRate/110f,-1,1)*(ray?.18f:.30f)*Mathf.Clamp01(travel/.6f);
            if (hitRecoil>0) steering+=Mathf.Sin(hitRecoil*Mathf.PI)*.12f*(presentation?presentation.hitResponse:1);
            AnimatePresentation(state,clock,offset,dt,actor?actor.Tension:0,steering);
            if(actor)
            {
                var roll=Quaternion.Euler(headPitch,0,bodyRoll);
                if(presented)transform.rotation=presentedRotation*roll;
                else transform.localRotation=roll;
            }
        }

        private void OnDestroy()
        {
            if (!spineMesh) return;
            if (Application.isPlaying) Destroy(spineMesh);
            else DestroyImmediate(spineMesh);
        }

        private static readonly string[] PigmentSlots = { "_Dorsal", "_Stripe", "_Belly", "_Fin", "_Lens" };

        private static Shape Build(string species)
        {
            bool ray = species == "Sailray", needle = species == "Needlefish", bristle = species == "Bristlefish";
            // Back, pale lateral stripe, belly, translucent-looking fins and photophores.
            var palette = ray ? new[] {"263D61","4B90AC","9ECAC2","3D6381","BEFFE7"}
                : needle ? new[] {"144749","ABD567","B2CEAE","398464","FFE398"}
                : bristle ? new[] {"57362E","D88A45","CBAD79","9D5537","FFD571"}
                : new[] {"214C60","56C4CA","ACD8CD","39798C","9BFFF2"};
            var skin = Resources.Load<Material>("CatchSkins/" + species);
            var wetShader=skin ? skin.shader : Resources.Load<Shader>("NereidFishSkin");
            var shader=wetShader ? wetShader : Shader.Find("Universal Render Pipeline/Lit");
            var colors=new Material[palette.Length];
            var loaded=wetShader ? new Material[palette.Length] : null;
            for (int i=0;i<colors.Length;i++)
            {
                ColorUtility.TryParseHtmlString("#"+palette[i],out var pigment);
                if (skin) pigment=skin.GetColor(PigmentSlots[i]);
                var material=skin ? new Material(skin) : new Material(shader);
                material.name=species+" / "+PigmentSlots[i].Substring(1);
                material.hideFlags=HideFlags.DontSave;
                material.SetColor("_BaseColor",pigment);
                // Pigment in the body is reflective. Only the eye and photophore submesh emits light.
                material.SetColor("_EmissionColor",i==4 ? pigment*(species=="Lanternfish"?.59f:.19f) : Color.black);
                colors[i]=material;
                if(wetShader)
                {
                    material.SetFloat("_SkinRole",i);
                    material.enableInstancing=SystemInfo.supportsInstancing;
                    loaded[i]=new Material(material){name=species+" / transported "+PigmentSlots[i].Substring(1),hideFlags=HideFlags.DontSave};
                    loaded[i].SetFloat("_CargoLighting",1);
                }
                else if(i==4) material.EnableKeyword("_EMISSION");
            }

            var body = new Geometry();
            Vector3[] rings = {
                new(-.47f,.035f,.04f), new(-.35f,.11f,.12f), new(-.15f,.21f,.22f),
                new(.1f,.23f,.24f), new(.30f,.19f,.19f), new(.46f,.105f,.09f), new(.52f,.015f,.014f)
            };
            float width = ray ? 1.36f : needle ? .56f : bristle ? 1.21f : 1f;
            float height = ray ? .31f : needle ? .54f : bristle ? 1.18f : .89f;
            for (int ring = 0; ring < rings.Length; ring++)
            {
                rings[ring].y *= width;
                rings[ring].z *= height;
                if (needle && ring >= 5) rings[ring] = new Vector3(ring == 5 ? .5f : .78f, ring == 5 ? .027f : .006f, .012f);
            }
            const int segments = 12;
            for (int ring = 0; ring < rings.Length - 1; ring++)
                for (int side = 0; side < segments; side++)
                {
                    float a = side * 2f * Mathf.PI / segments, b = (side + 1) * 2f * Mathf.PI / segments;
                    float level = Mathf.Sin((a + b) * .5f);
                    int color = level < -.48f ? 2 : level < .12f ? 1 : 0;
                    body.Quad(Point(rings[ring], a), Point(rings[ring], b), Point(rings[ring+1], b), Point(rings[ring+1], a), color);
                }

            // Close the nose and tail rings so an axial harpoon shot hits the visible silhouette.
            for(int side=0;side<segments;side++)
            {
                float a=side*Mathf.PI*2/segments, b=(side+1)*Mathf.PI*2/segments;
                body.Fin(Vector3.forward*rings[0].x,Point(rings[0],b),Point(rings[0],a),0);
                var nose=rings[rings.Length-1];
                body.Fin(Vector3.forward*nose.x,Point(nose,a),Point(nose,b),0);
            }

            foreach (int sign in new[] {-1,1})
            {
                if (bristle)
                {
                    // Two copper bars wrap around the shoulder instead of sitting flat across its flank.
                    for (int band = 2; band <= 3; band++)
                    {
                        Vector3 shoulder = rings[band];
                        shoulder.y *= 1.017f;
                        shoulder.z *= 1.017f;
                        float previous = .08f;
                        for (int step = 1; step <= 4; step++)
                        {
                            float angle = previous + .20f;
                            Vector3 p = Point(shoulder, sign > 0 ? previous : Mathf.PI - previous);
                            Vector3 q = Point(shoulder, sign > 0 ? angle : Mathf.PI - angle);
                            p.z -= .072f * previous;
                            q.z -= .072f * angle;
                            var edge = Vector3.forward * .017f;
                            body.Fin(p-edge, q-edge, q+edge, 1);
                            body.Fin(p-edge, q+edge, p+edge, 1);
                            previous = angle;
                        }
                    }
                }
                if (ray)
                {
                    Vector3 front = new(sign*.14f,.005f,.36f), peak = new(sign*.39f,.075f,.02f);
                    Vector3 tip = new(sign*.91f,-.01f,-.24f), heel = new(sign*.2f,-.03f,-.36f);
                    body.Wing(front, peak, tip, 1);
                    body.Wing(front, tip, heel, 0);
                    body.Wing(heel, tip, new Vector3(sign*.46f,-.04f,-.41f), 3);
                    for (int spot = 0; spot < 4; spot++)
                        body.Gem(new Vector3(sign*(.28f+spot*.065f), .055f-spot*.008f, -.08f-spot*.037f), .018f, 4);
                }
                else body.Fin(new Vector3(sign*.13f*width,0,.18f),new Vector3(sign*.40f*width,-.11f,-.20f),new Vector3(sign*.12f*width,-.055f,-.07f),3);
                // A dark socket and smaller reflective iris preserve the gaze without lighting the head.
                var eye=new Vector3(sign*.177f*width,.067f*height,.30f);
                body.Gem(eye,ray?.049f:needle?.023f:.032f,0);
                body.Gem(eye+Vector3.right*sign*(ray?.031f:needle?.014f:.020f),ray?.022f:needle?.011f:.014f,4);
                if(!ray)
                {
                    var gill=new Vector3(sign*.202f*width,-.018f*height,.205f);
                    body.Fin(gill+new Vector3(0,.073f*height,.025f),gill+new Vector3(sign*.014f,0,-.021f),
                        gill+new Vector3(0,-.065f*height,.008f),3);
                }
                if (!bristle && !needle && !ray)
                    for (int spot=0; spot<5; spot++)
                        body.Gem(new Vector3(sign*(.20f-.007f*Mathf.Abs(spot-2)), -.07f, .19f-spot*.07f), .016f, 4);
            }

            if (bristle)
            {
                for (int spine=0; spine<6; spine++)
                {
                    float z=.28f-spine*.088f, h=.23f-.018f*Mathf.Abs(spine-2);
                    body.Fin(new Vector3(0,h,z+.03f),new Vector3(0,h+.14f,z-.07f),new Vector3(0,h-.01f,z-.09f),1);
                }
            }
            else if (!ray) body.Fin(new Vector3(0,.14f*height,.12f),new Vector3(0,.34f*height,-.2f),new Vector3(0,.08f*height,-.32f),3);

            var tail = new Geometry();
            if (ray)
            {
                tail.Fin(new Vector3(-.035f,.013f,0),new Vector3(.018f,0,-.54f),new Vector3(.04f,-.015f,0),3);
                tail.Fin(new Vector3(-.012f,0,-.38f),new Vector3(.006f,.08f,-.69f),new Vector3(.014f,0,-.48f),1);
            }
            else foreach (int sign in new[]{-1,1})
            {
                var baseEdge=new Vector3(0,sign*.045f,.015f);
                var tip=new Vector3(0,sign*(needle?.16f:bristle?.25f:.22f),needle?-.34f:-.30f);
                var seam=new Vector3(.011f,sign*.092f,-.174f);
                var notch=new Vector3(0,sign*.031f,bristle?-.21f:-.17f);
                tail.Fin(baseEdge,tip,seam,3);
                tail.Fin(tip,notch,seam,1);
                tail.Fin(notch,baseEdge,seam,3);
            }
            return new Shape {bodyRings=rings,body=body.Mesh(species), tail=tail.Mesh(species + " tail"), colors=colors,wildColors=colors,catchColors=loaded};
        }

        private static Vector3 Point(Vector3 ring, float angle) =>
            new(Mathf.Cos(angle)*ring.y, Mathf.Sin(angle)*ring.z, ring.x);

        private sealed class Geometry
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<int>[] triangles = {new(),new(),new(),new(),new()};

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, int color)
            {
                int start=vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                triangles[color].Add(start); triangles[color].Add(start+1); triangles[color].Add(start+2);
            }

            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int color)
            {Triangle(a,b,c,color); Triangle(a,c,d,color);}

            public void Fin(Vector3 a,Vector3 b,Vector3 c,int color)
            {Triangle(a,b,c,color); Triangle(c,b,a,color);}

            // Splitting each existing planar triangle preserves the exact rest silhouette and provides
            // intermediate joints across a wing. Both its visual skin and the rest collider use these faces.
            public void Wing(Vector3 a,Vector3 b,Vector3 c,int color)
            {
                const int strips=4;
                Vector3 Point(int i,int j)=>a+(b-a)*(i/(float)strips)+(c-a)*(j/(float)strips);
                for(int i=0;i<strips;i++)for(int j=0;i+j<strips;j++)
                {
                    var start=Point(i,j);var next=Point(i+1,j);var up=Point(i,j+1);
                    Fin(start,next,up,color);
                    if(i+j+1<strips)Fin(next,Point(i+1,j+1),up,color);
                }
            }

            public void Gem(Vector3 p,float radius,int color)
            {
                Vector3 up=Vector3.up*radius, right=Vector3.right*radius, front=Vector3.forward*radius;
                foreach(float sign in new[]{-1f,1f})
                {
                    Vector3 pole=p+sign*up;
                    Fin(pole,p+right,p+front,color); Fin(pole,p+front,p-right,color);
                    Fin(pole,p-right,p-front,color); Fin(pole,p-front,p+right,color);
                }
            }

            public Mesh Mesh(string label)
            {
                var mesh = new Mesh {name=label, hideFlags=HideFlags.DontSave};
                mesh.SetVertices(vertices);
                mesh.SetUVs(1,vertices); // Undeformed pigment coordinates stay attached during a stroke.
                mesh.subMeshCount=triangles.Length;
                for(int i=0;i<triangles.Length;i++) mesh.SetTriangles(triangles[i],i);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
