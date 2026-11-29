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
        float stroke, effort, bank, gather, closed, wakeDistance;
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

        public void Swim(ThreatDirector.HuntStage stage, int biteSequence)
        {
            var axis = transform.parent;
            float dt = Time.deltaTime;
            if (dt < .00001f) return;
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
            float beatThenCoast = Mathf.SmoothStep(.24f, 1f, .5f + .5f * Mathf.Sin(Time.time * 1.46f + axis.position.y * .18f));
            float desired = attack ? 1 : display ? .24f : Mathf.Lerp(.25f,.78f,Mathf.InverseLerp(.25f,4,speed)) * beatThenCoast;
            effort = Mathf.MoveTowards(effort, desired, dt * (attack ? 4.8f : 1.8f));
            stroke = Mathf.Repeat(stroke + dt * Mathf.Lerp(1.9f,12,effort), Mathf.PI * 2);
            float whip = CatchFishModel.SwimWave(stroke,.79f,effort);
            float flick = CatchFishModel.SwimWave(stroke,1,effort);
            float yaw = Vector3.SignedAngle(previousHeading,axis.forward,Vector3.up) / dt;
            bank = Mathf.Lerp(bank,Mathf.Clamp(-yaw*.19f,-27,27),1-Mathf.Exp(-dt*4));
            gather = Mathf.MoveTowards(gather,display ? 1 : 0,dt*(attack ? 7.8f : 2));
            closed = lastBite != biteSequence ? 1 : Mathf.MoveTowards(closed,0,dt*3.8f);
            transform.localRotation = Quaternion.Euler(-gather*8,0,bank+whip*4);
            tail.localRotation = Quaternion.Euler(flick*3,whip*45+gather*14-bank*.44f,0);
            if (tip) tip.localRotation = Quaternion.Euler(0,flick*32-whip*7+gather*16,0);
            float fan = 8 + Mathf.Sin(stroke-.8f)*effort*17 + gather*23 - (attack ? 10 : 0);
            left.localRotation = Quaternion.Euler(0,bank*.15f,fan);
            right.localRotation = Quaternion.Euler(0,-bank*.15f,-fan);
            jaw.localRotation = Quaternion.Euler(Mathf.Lerp(4+gather*26+(attack ? 18 : 0),-4,closed),0,0);

            // Particles remain at their world positions after the caudal fin passes through them.
            // Emission is by distance, so a stationary animal produces no idle smoke.
            if (travel.sqrMagnitude < 9 && speed > .6f)
            {
                wakeDistance += travel.magnitude;
                float interval = attack ? .28f : .79f;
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
            wakeDistance = effort = closed = bank = gather = 0;
            if(wake) wake.Clear();
        }

        void OnDestroy() { if(sediment) Destroy(sediment); }
    }
}
