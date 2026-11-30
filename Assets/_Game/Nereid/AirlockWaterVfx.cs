using Raid.Vfx;
using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    // Local VFX for the pressure lock cycle: refractive discharge and spray while the chamber floods,
    // an intake vortex with streaks while it drains, and hanging mist after a cycle.
    // Purely visual, driven by the replicated airlock phase and level.
    public sealed class AirlockWaterVfx : MonoBehaviour
    {
        Vector3 Outlet, Intake;
        Transform root;
        ParticleSystem jet, spray, vortex, mist;
        ParticleSystem.EmissionModule jetEmission, sprayEmission, vortexEmission, mistEmission;
        Material particleMaterial;
        Texture2D softDisc;
        float shownPhase = -1f, nextPockets;

        public static AirlockWaterVfx Install(Transform chamber)
        {
            var go = new GameObject("Pressure lock water VFX");
            go.transform.SetParent(chamber, false);
            var vfx = go.AddComponent<AirlockWaterVfx>();
            vfx.root = chamber;
            var doors = chamber.GetComponent<NereidPressureDoors>();
            vfx.Outlet = doors && doors.floodOutlet ? chamber.InverseTransformPoint(doors.floodOutlet.position) : PressureTransferFlow.DefaultOutlet;
            vfx.Intake = doors && doors.drainIntake ? chamber.InverseTransformPoint(doors.drainIntake.position) : PressureTransferFlow.DefaultIntake;
            vfx.Build();
            return vfx;
        }

        Material ParticleMaterial()
        {
            if (particleMaterial == null)
            {
                var template = Resources.Load<Material>("LockSpray");
                particleMaterial = new Material(template) { name = "Lock spray" };
                particleMaterial.SetTexture("_BaseMap", SoftDisc());
            }
            return particleMaterial;
        }

        Texture2D SoftDisc()
        {
            if (softDisc != null) return softDisc;
            const int size = 32;
            softDisc = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float dx = (2f * x + 1) / size - 1, dy = (2f * y + 1) / size - 1;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = 1 - Mathf.SmoothStep(.25f, 1f, r);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            softDisc.SetPixels32(px); softDisc.Apply(false, true);
            return softDisc;
        }

        ParticleSystem Make(string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = ParticleMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            return ps;
        }

        // Unity simulates each XYZ triplet in one curve mode. Inactive axes must
        // use TwoConstants as well, even when both ends of their range are zero.
        static void PressureVelocity(ParticleSystem system,float minimum,float maximum,float spinMin=0,float spinMax=0)
        {
            var module=system.velocityOverLifetime;
            var zero=new ParticleSystem.MinMaxCurve(0,0);
            module.space=ParticleSystemSimulationSpace.Local;
            module.x=zero;module.y=new ParticleSystem.MinMaxCurve(minimum,maximum);module.z=zero;
            module.orbitalX=zero;module.orbitalY=new ParticleSystem.MinMaxCurve(spinMin,spinMax);module.orbitalZ=zero;
            module.enabled=true;
        }

        void Build()
        {
            // The filling jet: dense droplets arcing from the nozzle into the rising surface.
            jet = Make("Flood jet", Outlet);
            var main = jet.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.35f, .8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(.012f, .034f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.66f, .86f, .88f, .23f), new Color(.86f, .97f, .98f, .45f));
            main.maxParticles = 160;
            var shape = jet.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 9; shape.radius = .05f; shape.rotation = new Vector3(78, 0, 0);
            var gravity = jet.limitVelocityOverLifetime; gravity.enabled = false;
            PressureVelocity(jet,-4.2f,-2.4f);
            var drag = jet.forceOverLifetime; drag.enabled = true; drag.space = ParticleSystemSimulationSpace.Local; drag.y = new ParticleSystem.MinMaxCurve(0, 0);
            jetEmission = jet.emission; jetEmission.rateOverTime = 0;

            // Splash where the jet lands on the surface.
            spray = Make("Flood splash", Outlet);
            main = spray.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.3f, .7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.5f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.018f, .05f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.72f, .9f, .91f, .55f), new Color(.94f, .99f, .99f, .8f));
            main.maxParticles = 120;
            shape = spray.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 55; shape.radius = .12f; shape.rotation = new Vector3(-90, 0, 0);
            PressureVelocity(spray,.2f,1.2f);
            sprayEmission = spray.emission; sprayEmission.rateOverTime = 0;

            // Draining: a rotating vortex ring and upward streaks over the intake.
            vortex = Make("Drain vortex", Intake + Vector3.up * .12f);
            main = vortex.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.28f, .55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.7f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(.012f, .028f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.6f, .82f, .85f, .5f), new Color(.9f, .98f, .99f, .75f));
            main.maxParticles = 110;
            shape = vortex.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = .17f; shape.radiusThickness = .4f;
            PressureVelocity(vortex,-.5f,-.1f,2.8f,4.4f);
            vortexEmission = vortex.emission; vortexEmission.rateOverTime = 0;

            // Thin hanging mist in the chamber during and shortly after a cycle.
            mist = Make("Chamber mist", new Vector3(4.3f, 1.3f, 0));
            main = mist.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.06f, .28f);
            main.startSize = new ParticleSystem.MinMaxCurve(.5f, 1.5f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(.55f, .7f, .72f, .05f), new Color(.7f, .84f, .85f, .12f));
            main.maxParticles = 40;
            shape = mist.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(7.4f, 1.6f, 5.4f);
            var velocity = mist.velocityOverLifetime; velocity.y = .04f; velocity.enabled = true;
            mistEmission = mist.emission; mistEmission.rateOverTime = 0;
            jet.Play();spray.Play();vortex.Play();mist.Play();
        }

        public void Present(AirlockPhase phase, float surfaceY)
        {
            int mode = phase == AirlockPhase.Flooding ? 1 : phase == AirlockPhase.Draining ? -1 : 0;
            if(mode>0 && surfaceY>.33f && Time.time>=nextPockets)
            {
                var entry = surfaceY > Outlet.y ? Outlet + Vector3.back * .2f :
                    new Vector3(Outlet.x, surfaceY - .07f, Outlet.z - 1.85f * PressureTransferFlow.FlightTime(Outlet.y - surfaceY));
                WaterFx.Emit(WaterFxKind.LargeBubbles,root.TransformPoint(entry),root.up,.44f);
                WaterFx.Emit(WaterFxKind.MicroBubbles, root.TransformPoint(entry), root.up, .46f);
                nextPockets=Time.time+.44f;
            }
            float airGap = mode > 0 ? Mathf.InverseLerp(-.05f, .27f, Outlet.y - surfaceY) : 0f;
            jetEmission.rateOverTime = 13f * airGap;
            sprayEmission.rateOverTime = 19f * airGap;
            if (mode == shownPhase) { FollowSurface(surfaceY, mode); return; }
            shownPhase = mode;
            vortexEmission.rateOverTime = mode < 0 ? 24 : 0;
            mistEmission.rateOverTime = mode != 0 ? 9 : 0;
            FollowSurface(surfaceY, mode);
        }

        void FollowSurface(float surfaceY, int mode)
        {
            if (mode <= 0) return;
            float h = Mathf.Max(.05f, surfaceY);
            var local = new Vector3(Outlet.x, h, Outlet.z - 1.85f * PressureTransferFlow.FlightTime(Outlet.y - h));
            spray.transform.localPosition = local;
        }

        void OnDestroy()
        {
            if (particleMaterial != null) Destroy(particleMaterial);
            if (softDisc != null) Destroy(softDisc);
        }
    }
}
