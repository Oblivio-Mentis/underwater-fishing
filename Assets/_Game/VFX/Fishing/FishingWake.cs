using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Vfx
{
    internal enum AttackWaterMotion { Compression=4, Impact=5, Intake=6, Exhaust=7, TailRoll=8, SchoolRoll=9 }

    // World-space pressure packets. All fish share a single mesh submission and the camera's existing colour copy.
    [DefaultExecutionOrder(210)]
    public sealed class FishingWake : MonoBehaviour
    {
        const int LocalCapacity = 20;
        const int Capacity = LocalCapacity + 8;
        const int Reserve = 4;
        struct Vortex
        {
            public Vector3 center, heading, across, up;
            public float start, life, radius, length, bend, phase, travel, visibility;
            public int form;
            public Vector3 drift;
            public bool important;
        }

        static FishingWake live;
        static readonly int CenterId = Shader.PropertyToID("_WakeCenter");
        static readonly int AcrossId = Shader.PropertyToID("_WakeAcross");
        static readonly int UpId = Shader.PropertyToID("_WakeUp");
        static readonly int HeadingId = Shader.PropertyToID("_WakeHeading");
        static readonly int FlowId = Shader.PropertyToID("_WakeFlow");
        readonly Vortex[] packets = new Vortex[Capacity];
        readonly Vector4[] centers = new Vector4[Capacity], across = new Vector4[Capacity],
            up = new Vector4[Capacity], headings = new Vector4[Capacity], flow = new Vector4[Capacity];
        MeshRenderer field;
        MaterialPropertyBlock block;
        Mesh proxies;
        Camera eye;
        int serial;
        bool pending;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        static bool studyVisible = true;
        public static bool VisibleForStudy
        {
            get => studyVisible;
            set { studyVisible = value; if (live && live.field) live.field.enabled = value && live.pending; }
        }
#endif
        static bool optical = true, current = true;
        static readonly int HideOptics = Shader.PropertyToID("_RaidHideFishingOptics");
        static readonly int HideCurrent = Shader.PropertyToID("_RaidHideFishingCurrent");

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static bool FlowForStudy
        {
            get => current;
            set { current = value; Shader.SetGlobalFloat(HideCurrent, value ? 0 : 1); }
        }
        public static bool RefractionForStudy
        {
            get => optical;
            set { optical = value; Shader.SetGlobalFloat(HideOptics, value ? 0 : 1); }
        }
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ReadOptics()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool Enabled(string option)
            {
                int i = System.Array.IndexOf(args, option);
                return i < 0 || i+1 >= args.Length || !string.Equals(args[i+1], "off", System.StringComparison.OrdinalIgnoreCase);
            }
            optical=Enabled("-raid-fishing-refraction");
            current=Enabled("-raid-fishing-flow");
            Shader.SetGlobalFloat(HideOptics, optical ? 0 : 1);
            Shader.SetGlobalFloat(HideCurrent, current ? 0 : 1);
        }

        // One packet of displaced water leaves the fin together with the entrained air.
        // School members use short, weak packets and never take a priority slot from a catch.
        internal static void SwimPulse(Vector3 fin,Vector3 flow,Vector3 across,Vector3 velocity,float radius,float power)
        {
            var look=FishingArt.Active;
            float width=radius*look.wakeWidth;
            Emit(fin,flow,across,width,width*(1.8f+power)*look.wakeLength,
                look.deflection*power,look.duration*(.38f+.34f*power),false,look.wakeForm,
                look.travelSpeed,look.currentVisibility*(.32f+.54f*power));
            WaterFx.Emit(WaterFxKind.FlankBubbleCluster,fin,flow,power,velocity*.47f,
                Mathf.Clamp(radius*1.65f,.15f,1.6f)*look.bubbleSize,fishing:look.Air(1,false,.66f));
        }

        // A swimming predator rolls up a compact vortex at the outer edge of the stroke.
        // Its water and entrained bubbles detach in world space while the animal glides on.
        internal static void RaiderPulse(Vector3 fin,Vector3 flow,Vector3 flank,Vector3 velocity,float radius,float power)
        {
            if(power<=0)return;
            var look=FishingArt.Active;
            float span=Mathf.Clamp(radius*look.wakeWidth,.28f,2.1f);
            TailStroke(fin,flow,flank,velocity,span,power,false);
            var air=look.Air(1,false,.68f);
            air.count=power>.78f?2:1;
            WaterFx.Emit(WaterFxKind.ShoalBubbleCluster,fin,flow,power,velocity*.16f,
                Mathf.Clamp(span*1.35f,.28f,1.24f)*look.bubbleSize,fishing:air);
        }

        internal static void TailStroke(Vector3 fin,Vector3 flow,Vector3 flank,Vector3 velocity,float span,float power,bool priority)
        {
            var look=FishingArt.Active;
            float width=span*(1.7f+.62f*power);
            Enqueue(fin,flow,flank,width,width*1.52f,look.deflection*(1.5f+power)*width,
                look.duration*Mathf.Lerp(1.45f,2.1f,power),priority,(int)AttackWaterMotion.TailRoll,
                1,look.currentVisibility*(.95f+.62f*power),velocity*.11f,98f);
        }

        internal static void SchoolRoll(Vector3 tail,Vector3 heading,Vector3 flank,float span,float strength,float viewDistance)
        {
            var look=FishingArt.Active;
            Enqueue(tail,-heading,flank,span,span*1.9f,look.deflection*span*1.52f,
                3.65f,false,(int)AttackWaterMotion.SchoolRoll,1,look.currentVisibility*strength,
                heading*(span*.15f),viewDistance);
        }

        public static void Emit(Vector3 point, Vector3 push, Vector3 fishForward, float radius, float length,
            float bend, float lifetime, bool priority, FishingWaterForm form=FishingWaterForm.Ribbon, float travel=1f, float visibility=.9f)
        {
            Enqueue(point,push,fishForward,radius,length,bend,lifetime,priority,(int)form,travel,visibility,Vector3.zero,28f);
        }

        internal static void PredatorImpulse(AttackWaterMotion motion, Vector3 point, Vector3 flow, Vector3 flank,
            float width, float depth, float strength, float seconds)
        {
            var look=FishingArt.Active;
            var library=WaterFx.Library;
            Enqueue(point,flow,flank,width*look.wakeWidth,depth,look.deflection*strength,seconds,false,
                (int)motion,1,look.currentVisibility*strength,library?library.current:Vector3.zero,46f);
        }

        static void Enqueue(Vector3 point,Vector3 push,Vector3 fishForward,float radius,float length,float bend,
            float lifetime,bool priority,int form,float travel,float visibility,Vector3 drift,float maxRange)
        {
            if ((!optical && !current) || !WaterFx.PresentationEnabled || (bend <= 0 && visibility <= 0) || radius <= 0 || length <= 0 || lifetime <= 0 ||
                !Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !WaterFx.WaterAt(point)) return;
            if (!live)
            {
                var material = FishingArt.WakeMaterial;
                if (!material || !material.shader.isSupported || !(GraphicsSettings.currentRenderPipeline is UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline)
                    || !pipeline.supportsCameraOpaqueTexture) return;
                live = new GameObject("Fishing water displacement").AddComponent<FishingWake>();
                live.Initialize(material);
            }
            live.Add(point,push,fishForward,radius,length,bend,lifetime,priority,form,travel,visibility,drift,maxRange);
        }

        void Add(Vector3 point, Vector3 push, Vector3 fishForward, float radius, float length, float bend, float life, bool important, int form, float travel, float visibility,Vector3 drift,float maxRange)
        {
            if (!eye || !eye.isActiveAndEnabled) eye = Camera.main;
            if (!eye || (eye.transform.position - point).sqrMagnitude > maxRange*maxRange) return;
            float now = Time.time, best = float.NegativeInfinity;
            bool bank=form==(int)AttackWaterMotion.SchoolRoll;
            int slot=-1, first=bank?LocalCapacity:0, limit=bank?Capacity:important?LocalCapacity:LocalCapacity-Reserve;
            bool strike = form==(int)AttackWaterMotion.Compression || form==(int)AttackWaterMotion.Impact;
            for (int i = first; i < limit; ++i)
            {
                var old = packets[i];
                if (old.life <= 0 || now >= old.start + old.life) { slot = i; break; }
                if (old.important && !important) continue;
                float fraction = (now - old.start) / old.life;
                bool ambientCanYield = strike && old.form<(int)AttackWaterMotion.Compression;
                if ((important || ambientCanYield || fraction > .69f) && fraction - (old.important ? 1 : 0) > best)
                { slot = i; best = fraction - (old.important ? 1 : 0); }
            }
            if (slot < 0) return;
            Vector3 z = push.sqrMagnitude > .001f ? push.normalized : Vector3.up;
            Vector3 x = Vector3.ProjectOnPlane(-fishForward,z);
            if (x.sqrMagnitude < .01f) x = Vector3.Cross(Mathf.Abs(z.y) > .9f ? Vector3.right : Vector3.up, z);
            x.Normalize();
            packets[slot] = new Vortex
            {
                center=point, heading=z, across=x, up=Vector3.Cross(z,x), start=now, life=life,
                radius=radius, length=length, bend=bend, phase=(++serial%29)*.83f, important=important, form=form, travel=Mathf.Max(.1f,travel), visibility=Mathf.Max(0,visibility), drift=drift
            };
            pending = true;
        }

        void LateUpdate()
        {
            if (!pending) return;
            bool any = false;
            Bounds bounds = default;
            float now = Time.time;
            for (int i = 0; i < Capacity; ++i)
            {
                var p = packets[i];
                float t = p.life > 0 ? (now-p.start)/p.life : 1;
                if (t >= 1) { flow[i] = Vector4.zero; continue; }
                float expand = Mathf.Lerp(.67f, 1.28f, t);
                float wide = p.radius * expand;
                float deep = p.length * Mathf.Lerp(.64f, 1.17f, t);
                var c = p.center + p.heading*p.length*(.19f + .76f*t*p.travel) + p.across*p.radius*t*.36f + Vector3.up*(.07f*t);
                if(p.form>=(int)AttackWaterMotion.Compression)
                {
                    float advanced=t*(2-t);
                    switch((AttackWaterMotion)p.form)
                    {
                        case AttackWaterMotion.Compression:
                            wide=p.radius*Mathf.Lerp(.78f,1.12f,t);
                            deep=p.length*Mathf.Lerp(.43f,.22f,t);
                            c=p.center+p.heading*(p.length*.18f*t);
                            break;
                        case AttackWaterMotion.Impact:
                            wide=p.radius*Mathf.Lerp(.27f,1.48f,advanced);
                            deep=p.length*Mathf.Lerp(.25f,.50f,t);
                            c=p.center+p.heading*(p.length*(.22f+.73f*advanced));
                            break;
                        case AttackWaterMotion.Intake:
                            wide=p.radius*Mathf.Lerp(1f,.31f,t*t);
                            deep=p.length*Mathf.Lerp(.29f,.14f,t);
                            c=p.center+p.heading*(p.length*t*t);
                            break;
                        case AttackWaterMotion.TailRoll:
                        case AttackWaterMotion.SchoolRoll:
                            wide=p.radius*Mathf.Lerp(.46f,1.32f,advanced);
                            deep=p.length*Mathf.Lerp(.61f,1.18f,t);
                            c=p.center+p.heading*p.length*(.15f+.86f*advanced)+p.across*p.radius*(.24f*t);
                            break;
                        default: // Mantle jet or the first kick of a departing carrier.
                            wide=p.radius*Mathf.Lerp(.56f,1.16f,t);
                            deep=p.length*Mathf.Lerp(.38f,.70f,t);
                            c=p.center+p.heading*(p.length*(.32f+advanced));
                            break;
                    }
                    c+=p.drift*(t*p.life);
                }
                centers[i] = new Vector4(c.x,c.y,c.z,t);
                across[i] = Axis(p.across,wide);
                up[i] = Axis(p.up,wide*.78f);
                headings[i] = Axis(p.heading,deep);
                flow[i] = new Vector4(p.bend, p.phase, p.form, p.visibility);
                var span = new Bounds(c,Vector3.one*(2*(wide*1.78f+deep)));
                if (any) bounds.Encapsulate(span); else bounds=span;
                any=true;
            }
            pending=any;
            field.enabled=any;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            field.enabled &= studyVisible;
#endif
            if (!any) return;
            proxies.bounds = bounds;
            block.SetVectorArray(CenterId,centers);
            block.SetVectorArray(AcrossId,across);
            block.SetVectorArray(UpId,up);
            block.SetVectorArray(HeadingId,headings);
            block.SetVectorArray(FlowId,flow);
            field.SetPropertyBlock(block);
        }

        static Vector4 Axis(Vector3 dir, float extent) => new Vector4(dir.x*extent,dir.y*extent,dir.z*extent,1/(extent*extent));

        void Initialize(Material material)
        {
            // One closed box per slot bounds rasterization. The shader ray-marches no steps:
            // it intersects the analytic ellipsoid between the near plane and the first opaque surface.
            // Wet suspended inclusions travel with each packet. They are closed, elongated
            // octahedra with world-space axes; no particle emitter or facing card is required.
            const int grains = 22;
            int boxVertices=Capacity*8, boxIndices=Capacity*36;
            var vertices = new Vector3[boxVertices+Capacity*grains*6];
            var index = new Vector2[vertices.Length];
            var triangles = new int[boxIndices+Capacity*grains*24];
            int[] faces = { 0,2,3,0,3,1,4,5,7,4,7,6,0,4,6,0,6,2,1,3,7,1,7,5,0,1,5,0,5,4,2,6,7,2,7,3 };
            Vector3[] corners = {Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
            int[] grainFaces = {0,2,4,4,2,1,1,2,5,5,2,0,4,3,0,1,3,4,5,3,1,0,3,5};
            for (int i=0;i<Capacity;++i)
            {
                for (int j=0;j<8;++j)
                {
                    vertices[i*8+j]=new Vector3((j&1)*2-1,(j&2)-1,((j&4)>>1)-1);
                    index[i*8+j]=new Vector2(i,0);
                }
                for (int j=0;j<36;++j) triangles[i*36+j]=i*8+faces[j];
                for (int n=0;n<grains;++n)
                {
                    int v=boxVertices+(i*grains+n)*6, tri=boxIndices+(i*grains+n)*24;
                    for (int j=0;j<6;++j) { vertices[v+j]=corners[j]; index[v+j]=new Vector2(i,n+1); }
                    for (int j=0;j<24;++j) triangles[tri+j]=v+grainFaces[j];
                }
            }
            proxies=new Mesh { name="Water displacement bounds" };
            proxies.vertices=vertices; proxies.uv=index; proxies.triangles=triangles;
            gameObject.AddComponent<MeshFilter>().sharedMesh=proxies;
            field=gameObject.AddComponent<MeshRenderer>();
            field.sharedMaterial=material;
            field.shadowCastingMode=ShadowCastingMode.Off;field.receiveShadows=false;
            field.lightProbeUsage=LightProbeUsage.Off;field.reflectionProbeUsage=ReflectionProbeUsage.Off;
            field.allowOcclusionWhenDynamic=false;
            field.enabled=false;
            block=new MaterialPropertyBlock();
        }

        void OnDestroy()
        {
            if (live==this) live=null;
            if (proxies) Destroy(proxies);
        }
    }
}
