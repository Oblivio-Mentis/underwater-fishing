#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    // Opt-in measurements in the live local test world. A passive peer never changes the scene.
    internal sealed class WorldAcousticsTrial : MonoBehaviour
    {
        [Serializable]
        sealed class Sample
        {
            public string phase;
            public float water, eyeWetness, openSeaWetness, cabinWetness;
            public bool cabinDoorBlocked, seaDoorBlocked, hullBlocked;
        }
        [Serializable]
        sealed class Report
        {
            public string role, rockCollider, hullCollider, lastAction;
            public Vector3 hullDryPoint, hullWetPoint;
            public bool rockBlocked, pressureRan;
            public int preemptions, dangerStarts, requestedShots, audibleShots;
            public float largestChamberWetnessStep;
            public List<Sample> samples = new();
        }

        readonly RaycastHit[] scratch = new RaycastHit[32];
        readonly Report report = new();
        WorldSoundPool pool;
        string output;
        bool drive, stress, started, sampledWet;
        float nextWrite, previousWet, nextSample;
        int injectedHarpoons;
        NereidAirlock chamber;

        internal static void Attach(WorldSoundPool owner)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-raid-acoustics-qa");
            if (i < 0 || i + 1 >= args.Length || args[i+1].StartsWith("-")) return;
            var trial = owner.gameObject.AddComponent<WorldAcousticsTrial>();
            trial.pool = owner;
            trial.output = Path.GetFullPath(args[i+1]);
            trial.drive = Array.IndexOf(args, "-raid-acoustics-cycle") >= 0;
            trial.stress = Array.IndexOf(args, "-raid-acoustics-stress") >= 0;
        }

        void LateUpdate()
        {
            var app = UI.UiRoot.Instance;
            var world = RaidWorld.Instance;
            if (!app || !world || !app.Context.Player || app.Context.Session == null ||
                app.Context.Session.SteamMode || UI.UiInputGate.WorldLoading || !world.IsClientInitialized) return;
            chamber = NereidAirlock.Active;
            if (!chamber) return;
            if (!started)
            {
                started = true;
                report.role = world.IsServerInitialized ? "host" : "client";
                MeasureSolids();
                if (stress) StartCoroutine(Pressure());
                if (drive && world.IsServerInitialized) StartCoroutine(Cycle(world, app.Context.Player));
            }
            Vector3 eye = chamber.transform.TransformPoint(new Vector3(4, 1.65f, .2f));
            float wet = WorldAcoustics.Wetness(eye);
            if (sampledWet) report.largestChamberWetnessStep = Mathf.Max(report.largestChamberWetnessStep, Mathf.Abs(previousWet-wet));
            previousWet = wet;
            sampledWet = true;
            if (Time.unscaledTime >= nextSample && report.samples.Count < 120)
            {
                nextSample = Time.unscaledTime + .5f;
                var t = chamber.transform;
                report.samples.Add(new Sample {
                    phase=world.Airlock.Phase.ToString(), water=world.Airlock.Water, eyeWetness=wet,
                    cabinWetness=WorldAcoustics.Wetness(t.TransformPoint(new Vector3(-1,1.65f,0))),
                    openSeaWetness=WorldAcoustics.Wetness(t.TransformPoint(new Vector3(13,1.65f,0))),
                    cabinDoorBlocked=AcrossDoor(0), seaDoorBlocked=AcrossDoor(8.65f),
                    hullBlocked=!string.IsNullOrEmpty(report.hullCollider)
                });
            }
            if (Time.unscaledTime >= nextWrite)
            {
                nextWrite = Time.unscaledTime + 1;
                Save();
            }
        }

        bool AcrossDoor(float x)
        {
            Vector3 a = chamber.transform.TransformPoint(new Vector3(x-1.3f,1.65f,.2f));
            Vector3 b = chamber.transform.TransformPoint(new Vector3(x+1.3f,1.65f,.2f));
            return WorldAcoustics.Obstructed(a, b, scratch);
        }

        void MeasureSolids()
        {
            var vessel = NereidVessel.Active;
            if (vessel) MeasureHull(vessel);
            var reef = ProceduralReef.Active;
            if (!reef) return;
            foreach (var rock in reef.GetComponentsInChildren<MeshCollider>())
            {
                if (rock.isTrigger || !rock.enabled || !rock.name.StartsWith("Rock ",StringComparison.OrdinalIgnoreCase) || !rock.sharedMesh) continue;
                // Vertex positions lie on the generated boulder mesh, unlike its chunk's bounding-box centre.
                var mesh=rock.sharedMesh;
                if (!mesh.isReadable) continue;
                var vertices=mesh.vertices;
                var indices=mesh.triangles;
                for (int i=0; i+2<indices.Length && i<192; i+=3)
                {
                    Vector3 a=rock.transform.TransformPoint(vertices[indices[i]]);
                    Vector3 b=rock.transform.TransformPoint(vertices[indices[i+1]]);
                    Vector3 c=rock.transform.TransformPoint(vertices[indices[i+2]]);
                    Vector3 normal=Vector3.Cross(b-a,c-a);
                    if (normal.sqrMagnitude < .24f) continue;
                    Vector3 centre=(a+b+c)/3, span=normal.normalized * 1.4f;
                    if (!rock.Raycast(new Ray(centre+span,-span.normalized),out _,span.magnitude*2)) continue;
                    if (!WorldAcoustics.Obstructed(centre+span,centre-span,scratch)) continue;
                    report.rockBlocked=true;report.rockCollider=rock.name;return;
                }
            }
        }

        void MeasureHull(NereidVessel vessel)
        {
            // Probe the authored dry/wet boundary from the ocean side. The outer rooms use
            // MeshColliders named for individual modular panels, not a single named hull box.
            var t = vessel.transform;
            foreach (float y in new[] {1.5f, 2.8f, 4.5f})
            for (float z=-30f; z<=18; z+=2.5f)
            for (int sign=-1; sign<=1; sign+=2)
            {
                var axis = sign*t.right;
                var inside = t.TransformPoint(new Vector3(0,y,z));
                if (WorldAcoustics.Wetness(inside) > .01f || chamber.Contains(inside)) continue;
                var outside = inside + axis*40f;
                var faces = Physics.RaycastAll(outside, -axis, 40f, 1, QueryTriggerInteraction.Ignore);
                foreach (var face in faces)
                {
                    if (!face.transform.IsChildOf(t) || face.transform.IsChildOf(chamber.transform)) continue;
                    foreach (float span in new[] {.7f, 1.4f, 2.5f, 4f})
                    {
                        var a=face.point-axis*span;
                        var b=face.point+axis*span;
                        if (WorldAcoustics.Wetness(a) > .01f || WorldAcoustics.Wetness(b) < .99f ||
                            !WorldAcoustics.Obstructed(b,a,scratch) ||
                            !face.collider.Raycast(new Ray(b,-axis),out _,span*2)) continue;
                        report.hullCollider=face.collider.name;
                        report.hullDryPoint=a;report.hullWetPoint=b;
                        return;
                    }
                }
            }
        }

        IEnumerator Cycle(RaidWorld world,DiverMotor owner)
        {
            yield return new WaitForSecondsRealtime(1.5f);
            var original=owner.transform.position;
            foreach(int index in new[]{2,1})
            {
                var pad=chamber.GetPad(index);
                if (!pad || !world.Airlock.CanRequest(pad.Sea)) break;
                var facing=index==1?Vector3.right:Vector3.left;
                owner.Teleport(pad.transform.position+facing*1.25f-Vector3.up*.6f);
                Physics.SyncTransforms();
                owner.LookAtConsole(pad.transform.position);
                yield return new WaitForSecondsRealtime(.32f);
                var direction=(pad.transform.position-owner.transform.position-Vector3.up*.6f).normalized;
                if (!chamber.ValidatePress(owner,(byte)index,direction,out _))
                {
                    report.lastAction="pad sightline rejected";break;
                }
                world.RequestAirlockPad((byte)index,direction);
                yield return new WaitForSecondsRealtime(.3f);
                owner.Teleport(chamber.transform.TransformPoint(new Vector3(4,1.4f,1)));
                float end=Time.realtimeSinceStartup+22;
                var target=pad.Sea ? AirlockPhase.OuterOpen : AirlockPhase.InnerOpen;
                while (world.Airlock.Phase!=target && Time.realtimeSinceStartup<end) yield return null;
                if (world.Airlock.Phase!=target) {report.lastAction="pressure cycle timeout";break;}
                report.lastAction=target.ToString();
                yield return new WaitForSecondsRealtime(1.2f);
            }
            owner.Teleport(original);
            Save();
        }

        IEnumerator Pressure()
        {
            yield return null;
            var camera=Camera.main;
            if (!camera) yield break;
            Vector3 point=camera.transform.position+camera.transform.forward*1.5f;
            int starts=pool.Starts[(int)WorldSound.FieldImpact];
            int preemptions=pool.Preemptions;
            int harpoons=pool.Starts[(int)WorldSound.HarpoonWake];
            foreach(var id in new[]{WorldSound.FishTug, WorldSound.GearWake, WorldSound.PredatorCall, WorldSound.WaterlineCrossing,
                WorldSound.FeedingWake, WorldSound.HarpoonWake, WorldSound.FieldImpact})
                for(int n=0;n<5;n++)pool.Shot(id,point,.08f);
            report.dangerStarts=pool.Starts[(int)WorldSound.FieldImpact]-starts;
            injectedHarpoons=pool.Starts[(int)WorldSound.HarpoonWake]-harpoons;
            report.preemptions=pool.Preemptions-preemptions;
            report.pressureRan=true;
            Save();
        }

        void Save()
        {
            if (!started) return;
            report.requestedShots=pool.ShotRequests[(int)WorldSound.HarpoonWake]-(report.pressureRan?5:0);
            report.audibleShots=pool.Starts[(int)WorldSound.HarpoonWake]-injectedHarpoons;
            try { File.WriteAllText(output,JsonUtility.ToJson(report,true)); }
            catch (Exception error) { Debug.LogWarning("AUDIO-01 acoustic report: "+error.Message);enabled=false; }
        }
        void OnDisable(){if(started && pool)Save();}
    }
}
#endif
