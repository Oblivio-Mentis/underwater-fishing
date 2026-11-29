using UnityEngine;
using UnityEngine.Rendering;

namespace Raid.Nereid
{
    // The raid and the solitary reef hunter use the same painted, skinned Stalker.
    // This view only poses its six joints. Position, decisions and contact come from the host.
    internal sealed class ReefStalkerView : MonoBehaviour
    {
        Transform tail, tip, left, right, jaw;
        ParticleSystem wake;
        Material sediment;
        Vector3 previousPosition, previousHeading;
        float stroke, cycle, effort, bank, tailTurn, tipTurn, jawOpen, gather, closed, wakeDistance;
        int lastBite;
        bool tracking;

        public static ReefStalkerView Attach(Transform proxy)
        {
            var model = DefenseCreatureAssets.Model(DefenseSpecies.Stalker, proxy);
            if (!model) return null;
            proxy.GetComponent<MeshRenderer>().enabled = false;
            proxy.localScale = Vector3.one;
            model.name = DefenseCreatureAssets.Name(DefenseSpecies.Stalker);
            var view = model.AddComponent<ReefStalkerView>();
            view.tail = model.transform.Find("Tail");
            view.tip = model.transform.Find("Tail/TailTip");
            view.left = model.transform.Find("FinLeft");
            view.right = model.transform.Find("FinRight");
            view.jaw = model.transform.Find("Jaw");
            view.BuildWake();
            return view;
        }

        void BuildWake()
        {
            var node = new GameObject("Disturbed water");
            node.transform.SetParent(transform, false);
            wake = node.AddComponent<ParticleSystem>();
            wake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = wake.main;
            main.playOnAwake = false;
            main.maxParticles = 36;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Local;
            var emission = wake.emission;
            emission.enabled = false;
            var shape = wake.shape;
            shape.enabled = false;
            var fade = wake.colorOverLifetime;
            fade.enabled = true;
            var alpha = new Gradient();
            alpha.SetKeys(new[]{new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0), new GradientAlphaKey(.9f,.19f), new GradientAlphaKey(0,1)});
            fade.color = alpha;
            var renderer = wake.GetComponent<ParticleSystemRenderer>();
            sediment = new Material(Resources.Load<Shader>("NereidSilt")) { name = "Stalker suspended fines" };
            renderer.sharedMaterial = sediment;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            wake.Play();
        }

        public void Swim(ThreatDirector.HuntStage stage, int biteSequence, PredatorProfile profile)
        {
            var axis = transform.parent;
            float dt = Time.deltaTime;
            if (dt < .00001f || !profile) return;
            if (!tracking)
            {
                previousPosition = axis.position;
                previousHeading = axis.forward;
                lastBite = biteSequence;
                tracking = true;
            }
            var travel = axis.position - previousPosition;
            float speed = travel.magnitude / dt;
            bool attack = stage is ThreatDirector.HuntStage.Pursuit or ThreatDirector.HuntStage.Overshoot;
            bool display = stage == ThreatDirector.HuntStage.Display;
            float period = Mathf.Max(.2f, profile.strokeSeconds + profile.coastSeconds);
            cycle = Mathf.Repeat(cycle + dt / period * (attack ? 1.7f : 1), 1f);
            float powerEnd = Mathf.Clamp(profile.strokeSeconds / period, .1f, .88f);
            float power = cycle < powerEnd ? Mathf.Sin(Mathf.PI * cycle / powerEnd) : 0;
            float desired = attack ? .73f + power * .27f : display ? .16f :
                .12f + power * Mathf.Lerp(.52f, .84f, Mathf.InverseLerp(.4f, 3, speed));
            effort = Mathf.Lerp(effort, desired, 1 - Mathf.Exp(-dt * (desired > effort ? 12 : 3.1f)));
            stroke = Mathf.Repeat(stroke + dt * Mathf.Lerp(2.3f, 12f, effort), Mathf.PI * 2);
            float whip = CatchFishModel.SwimWave(stroke, .72f, effort) * Mathf.Lerp(.21f,1,effort);
            float flick = CatchFishModel.SwimWave(stroke - .56f, 1f, effort) * Mathf.Lerp(.30f,1,effort);
            float yaw = Vector3.SignedAngle(previousHeading, axis.forward, Vector3.up) / dt;
            float turning = Mathf.Clamp(-yaw * .24f, -profile.turnBank, profile.turnBank);
            bank = Mathf.Lerp(bank, turning, 1 - Mathf.Exp(-dt * 3.7f));
            tailTurn = Mathf.Lerp(tailTurn, turning, 1 - Mathf.Exp(-dt * 2.6f));
            tipTurn = Mathf.Lerp(tipTurn, tailTurn, 1 - Mathf.Exp(-dt * 2.2f));
            gather = Mathf.MoveTowards(gather,display ? 1 : 0,dt*(attack ? 7.8f : 2));
            closed = lastBite != biteSequence ? 1 : Mathf.MoveTowards(closed,0,dt*3.8f);
            transform.localRotation = Quaternion.Euler(-gather*8,0,bank+whip*4);
            tail.localRotation = Quaternion.Euler(flick*3,whip*39+gather*12+tailTurn*.74f,0);
            if (tip) tip.localRotation = Quaternion.Euler(0,flick*29-whip*7+gather*14+tipTurn*.55f,0);
            float fan = 8 + Mathf.Sin(stroke-.8f)*effort*17 + gather*23 - (attack ? 10 : 0);
            left.localRotation = Quaternion.Euler(0,bank*.15f,fan);
            right.localRotation = Quaternion.Euler(0,-bank*.15f,-fan);
            float gape = stage == ThreatDirector.HuntStage.Pursuit ? profile.strikeJawDegrees :
                gather * profile.displayJawDegrees + 1.4f + .8f * Mathf.Sin(stroke * .49f);
            jawOpen = Mathf.Lerp(jawOpen, gape, 1 - Mathf.Exp(-dt * (display ? 4 : 11)));
            jaw.localRotation = Quaternion.Euler(Mathf.Lerp(jawOpen, 0, closed), 0, 0);

            // Particles remain at their world positions after the caudal fin passes through them.
            // Emission is by distance, so a stationary animal produces no idle smoke.
            if (travel.sqrMagnitude < 9 && speed > .6f && (attack || effort > .56f))
            {
                wakeDistance += travel.magnitude;
                float interval = attack ? .36f : 1.25f;
                if (wakeDistance > interval)
                {
                    wakeDistance %= interval;
                    float side = Mathf.Sin(stroke) > 0 ? 1 : -1;
                    var fleck = new ParticleSystem.EmitParams {
                        position = axis.TransformPoint(new Vector3(.33f*side,-.17f,-1.24f)),
                        velocity = axis.TransformDirection(new Vector3(.23f*side,-.07f,-.24f)) + Vector3.right*.1f,
                        startSize = attack ? .19f : .09f, startLifetime = attack ? .82f : 1.13f,
                        startColor = attack ? new Color(.43f,.64f,.65f,.41f) : new Color(.48f,.59f,.55f,.25f)
                    };
                    wake.Emit(fleck,1);
                }
            }
            previousPosition = axis.position;
            previousHeading = axis.forward;
            lastBite = biteSequence;
        }

        void OnDisable()
        {
            tracking = false;
            wakeDistance = effort = closed = bank = gather = jawOpen = tailTurn = tipTurn = 0;
            if(wake) wake.Clear();
        }

        void OnDestroy() { if(sediment) Destroy(sediment); }
    }
}
