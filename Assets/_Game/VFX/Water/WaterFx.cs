using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Raid.Vfx
{
    // All clients simulate a small set of native world-space systems. Producers feed confirmed
    // contacts or local anatomical motion; detached particles live independently of their source.
    public sealed class WaterFx : MonoBehaviour
    {
        static readonly Dictionary<Scene,WaterFx> previews=new();
        static WaterFx runtime;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static event System.Action<WaterFxKind,Vector3,int> Emitted;
        static readonly bool suppressed=EffectsSuppressed();
        static bool EffectsSuppressed()
        {
            var args=System.Environment.GetCommandLineArgs();
            int at=System.Array.IndexOf(args,"-raid-vfx-effects");
            return at>=0 && at+1<args.Length && string.Equals(args[at+1],"off",System.StringComparison.OrdinalIgnoreCase);
        }
#else
        const bool suppressed=false;
#endif
        static WaterFxLibrary catalog;
        readonly Dictionary<WaterFxKind,ParticleSystem> pools=new();
        readonly Dictionary<WaterFxKind,WaterFxLibrary.Style> styles=new();
        static readonly RaycastHit[] groundHits=new RaycastHit[12];
        static readonly List<ParticleSystemVertexStream> streams=new() {
            ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Normal,
            ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV
        };
        Camera viewer;
        int lastFrame=-1, remaining;
        uint randomState=0x697efa23;
        bool preview;

        public static bool PresentationEnabled => !suppressed;
        public static WaterFxLibrary Library => catalog ? catalog : catalog=Resources.Load<WaterFxLibrary>("Water FX library");

        public static void Emit(WaterFxKind kind,Vector3 position,Vector3 direction,float intensity=1,Vector3 inheritedVelocity=default,float scale=1,float sourceRadius=0,bool disc=false)
        {
            if(suppressed || !Application.isPlaying || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || intensity<=0 || scale<=0)return;
            if(!runtime)runtime=Create(SceneManager.GetActiveScene(),false);
            if(runtime)runtime.Spawn(kind,position,direction,intensity,inheritedVelocity,scale,sourceRadius,disc);
        }

        public static bool Ground(Vector3 point,Vector3 impulse,float intensity=1,float reach=1.2f)
        {
            if(suppressed || intensity<=0 || reach<=0 || !WaterAt(point))return false;
            int hits=Physics.RaycastNonAlloc(point+Vector3.up*.04f, Vector3.down,groundHits,reach+.04f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float distance=float.PositiveInfinity;
            Collider surface=null;
            RaycastHit contact=default;
            for(int i=0;i<hits;i++)
            {
                var hit=groundHits[i];
                if(!hit.collider || hit.distance>=distance || hit.collider.GetComponentInParent<FishActor>() || hit.collider.GetComponentInParent<DiverMotor>())continue;
                distance=hit.distance;surface=hit.collider;contact=hit;
            }
            if(!surface || contact.normal.y<.4f)return false;
            var reef=surface.GetComponentInParent<Nereid.NereidReef>();
            if(!(surface is TerrainCollider) && (!reef || surface!=reef.Seabed))return false;
            var direction=Vector3.ProjectOnPlane(impulse,contact.normal)+contact.normal*.35f;
            Emit(WaterFxKind.Silt,contact.point+contact.normal*.04f,direction,intensity);
            return true;
        }

        public static bool WaterAt(Vector3 point)
        {
            var chamber=Nereid.NereidAirlock.Active;
            if(chamber && chamber.Contains(point))return chamber.IsSubmerged(point);
            var vessel=Nereid.NereidVessel.Active;
            var track=vessel?vessel.authoredRail:null;
            return !vessel || !vessel.ContainsSealed(point) || track && track.InsideAquarium(point);
        }

        public static void EmitPreview(Scene scene,WaterFxKind kind,Vector3 position,Vector3 direction,float intensity=1,Vector3 inheritedVelocity=default,float scale=1)
        {
            if(!scene.IsValid() || !scene.isLoaded || intensity<=0 || scale<=0)return;
            if(!previews.TryGetValue(scene,out var fx) || !fx)
                previews[scene]=fx=Create(scene,true);
            if(fx)fx.Spawn(kind,position,direction,intensity,inheritedVelocity,scale);
        }

        public static void StepPreview(Scene scene,float dt)
        {
            if(!scene.IsValid() || !previews.TryGetValue(scene,out var fx) || !fx || dt<=0)return;
            fx.remaining=Library.frameBudget;
            foreach(var system in fx.pools.Values)system.Simulate(Mathf.Min(dt,.12f),false,false,false);
        }

        public static void ClearPreview(Scene scene)
        {
            if(!scene.IsValid() || !previews.Remove(scene,out var fx) || !fx)return;
            if(Application.isPlaying)Destroy(fx.gameObject);
            else DestroyImmediate(fx.gameObject);
        }

        static WaterFx Create(Scene scene,bool preview)
        {
            if(!Library || !scene.IsValid() || !scene.isLoaded)return null;
            var root=new GameObject(preview?"Preview water impulses":"Water impulses");
            if(preview)root.hideFlags=HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(root,scene);
            var fx=root.AddComponent<WaterFx>();
            fx.preview=preview;fx.remaining=Library.frameBudget;
            foreach(var style in Library.styles)if(style!=null && style.material)fx.styles[style.kind]=style;
            return fx;
        }

        float Random01()
        {
            randomState^=randomState<<13;randomState^=randomState>>17;randomState^=randomState<<5;
            return (randomState>>8)*(1f/16777216f);
        }
        float Between(Vector2 range)=>Mathf.Lerp(range.x,range.y,Random01());
        void Spawn(WaterFxKind kind,Vector3 position,Vector3 direction,float strength,Vector3 inherited,float scale,float sourceRadius=0,bool disc=false)
        {
            if(!styles.TryGetValue(kind,out var style) || !preview && style.needsWater && !WaterAt(position))return;
            float lod=1f;
            if(!preview)
            {
                if(!viewer || !viewer.isActiveAndEnabled)viewer=Camera.main;
                if(!viewer)return;
                float distance=Vector3.Distance(position,viewer.transform.position);
                if(distance>=style.visibleDistance)return;
                lod=Mathf.Lerp(1,.24f,Mathf.InverseLerp(style.visibleDistance*.37f,style.visibleDistance,distance));
            }
            if(lastFrame!=Time.frameCount){lastFrame=Time.frameCount;remaining=Library.frameBudget;}
            int count=Mathf.Min(remaining,Mathf.Max(1,Mathf.RoundToInt(style.count*strength*lod)));
            if(count<=0)return;
            if(!pools.TryGetValue(kind,out var pool))pools[kind]=pool=Make(style);
            count=Mathf.Min(count,Mathf.Max(0,style.capacity-pool.particleCount));
            remaining-=count;
            Vector3 axis=direction.sqrMagnitude>.00001f?direction.normalized:Vector3.up;
            for(int i=0;i<count;i++)
            {
                var diffuse=new Vector3(Random01()-.5f,Random01()-.5f,Random01()-.5f);
                var push=(axis+diffuse*style.spread*2).normalized;
                Vector3 patch=Vector3.ProjectOnPlane(diffuse,axis)*Mathf.Max(0,sourceRadius)*1.65f;
                if(disc)push=(axis*.3f+Vector3.ProjectOnPlane(push,axis)).normalized;
                float size=Between(style.size)*scale;
                float value=.83f+Random01()*.17f;
                var tint=style.tint;
                tint.r*=value;tint.g*=value;tint.b*=value;tint.a*=.76f+Random01()*.24f;
                var emit=new ParticleSystem.EmitParams{
                    position=position+patch+diffuse*Mathf.Min(.035f*scale,size*.30f),
                    velocity=push*Between(style.speed)*Mathf.Sqrt(Mathf.Clamp(strength,.22f,3))+Vector3.ClampMagnitude(inherited,12)*style.inheritance,
                    startSize3D=style.axes*size,startLifetime=Between(style.lifetime),
                    rotation3D=style.mesh?new Vector3(Random01()*26,Random01()*360,Random01()*28):new Vector3(0,0,Random01()*360),
                    startColor=tint,randomSeed=(uint)(Random01()*16777214)+1};
                pool.Emit(emit,1);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(count>0 && !preview)Emitted?.Invoke(kind,position,count);
#endif
        }

        ParticleSystem Make(WaterFxLibrary.Style style)
        {
            var go=new GameObject(style.name);
            go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.playOnAwake=false;main.loop=true;main.startSpeed=0;main.startSize3D=true;
            main.maxParticles=style.capacity;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var shape=ps.shape;shape.enabled=false;var emission=ps.emission;emission.enabled=false;
            var drift=ps.velocityOverLifetime;drift.enabled=true;drift.space=ParticleSystemSimulationSpace.World;
            var current=Library.current*style.current;drift.x=current.x;drift.y=style.rise+current.y;drift.z=current.z;
            var limit=ps.limitVelocityOverLifetime;limit.enabled=true;limit.drag=style.drag;limit.multiplyDragByParticleSize=false;limit.multiplyDragByParticleVelocity=false;
            var noise=ps.noise;noise.enabled=style.curl>.001f;noise.quality=ParticleSystemNoiseQuality.Low;
            noise.strength=style.curl;noise.frequency=.58f;noise.scrollSpeed=.22f;
            var fade=ps.colorOverLifetime;fade.enabled=true;var g=new Gradient();
            g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,Mathf.Clamp(style.fadeIn,.005f,.43f)),
                    new GradientAlphaKey(.83f,Mathf.Clamp(style.fadeOut,.45f,.90f)),new GradientAlphaKey(0,1)});
            fade.color=g;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=style.material;
            renderer.renderMode=style.mesh?ParticleSystemRenderMode.Mesh:ParticleSystemRenderMode.Billboard;
            if(style.mesh)renderer.mesh=style.mesh;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.sortMode=ParticleSystemSortMode.Distance;
            renderer.SetActiveVertexStreams(streams);
            // In an isolated PreviewScene a stopped native system drops the first Emit until initialized.
            if(preview)ps.Simulate(0,false,true,false);
            else ps.Play(false);
            return ps;
        }

        void OnDestroy()
        {
            if(runtime==this)runtime=null;
        }
    }
}
