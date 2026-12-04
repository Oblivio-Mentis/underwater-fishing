#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using Raid.Nereid;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable RecordArmorRecovery(HarpoonShotFx bolt, Camera eye, HarpoonTool tool, string folder, Report report)
        {
            bool sawReturn = false;
            int bounceFrames = 0;
            float bounceStart = -1, bounceEnd = -1, sideTravel = 0, clearance = 0, knotError = 0;
            Vector3 impact = bolt.ServerShotEndpoint;
            Vector3 normal = tool.LastShotNormal.normalized;
            using (var trace = new StreamWriter(Path.Combine(folder, "armor.csv")))
            {
                trace.WriteLine("time,phase,tipX,tipY,tipZ,nockX,nockY,nockZ,screenX,screenY,knotError");
                float deadline = Time.unscaledTime + 2f;
                while (Time.unscaledTime < deadline && bolt.Phase != HarpoonShotFx.CablePhase.Idle)
                {
                    // Camera motion and the world-space line have both been applied to this frame.
                    await Awaitable.EndOfFrameAsync();
                    if (bolt.Phase == HarpoonShotFx.CablePhase.Idle) break;
                    Vector3 tip = bolt.BoltPoint, knot = bolt.LineKnot;
                    Vector3 view = eye.WorldToViewportPoint(tip);
                    trace.WriteLine(FormattableString.Invariant($"{Time.realtimeSinceStartupAsDouble:F6},{bolt.Phase},{tip.x:F4},{tip.y:F4},{tip.z:F4},{knot.x:F4},{knot.y:F4},{knot.z:F4},{view.x:F5},{view.y:F5},{Vector3.Distance(knot, bolt.CableEnd):F6}"));
                    if (bolt.Phase == HarpoonShotFx.CablePhase.Ricocheting)
                    {
                        if (bounceFrames == 0) bounceStart = Time.unscaledTime;
                        bounceEnd = Time.unscaledTime;
                        bounceFrames++;
                        Vector3 skip = tip - impact;
                        sideTravel = Mathf.Max(sideTravel, Vector3.ProjectOnPlane(skip, normal).magnitude);
                        clearance = Mathf.Max(clearance, Vector3.Dot(skip, normal));
                        knotError = Mathf.Max(knotError, Vector3.Distance(knot, bolt.CableEnd));
                    }
                    sawReturn |= bolt.Phase == HarpoonShotFx.CablePhase.Retracting;
                    await Awaitable.NextFrameAsync();
                }
            }
            report.Check(bounceFrames >= 3 && bounceEnd - bounceStart >= .20f && sideTravel > .40f
                && clearance > .16f && knotError < .001f,
                $"Armor skip before reeling: {bounceFrames} frames, {bounceEnd - bounceStart:F3} s, " +
                $"across plate {sideTravel:F3} m, outward {clearance:F3} m, knot error {knotError:F6} m.");
            report.Check(sawReturn && bolt.Phase == HarpoonShotFx.CablePhase.Idle && !tool.HasDefenseLine,
                "The deflected shot returned to the loaded weapon without a new line.");
            int arg = Array.IndexOf(Environment.GetCommandLineArgs(), "-raid-review-record");
            if (arg >= 0)
            {
                var recording = Environment.GetCommandLineArgs()[arg + 1];
                await Awaitable.WaitForSecondsAsync(.55f);
                File.WriteAllText(Path.Combine(recording, "finish.request"), "stop");
                await Wait(() => File.Exists(Path.Combine(recording, "capture-end.tsv")), "recorded armor recovery", 20);
            }
        }

        static async Awaitable SurfaceShots(Report report,string folder)
        {
            await Wait(() => !UI.UiInputGate.WorldLoading && UI.UiRoot.Instance.Page == UI.UiPage.None
                && UI.UiRoot.Instance.Context.Player.LocalViewReady && RaidWorld.Instance.View != null,
                "playable underwater world and uncovered camera", 90);
            var world=RaidWorld.Instance;
            var host=UI.UiRoot.Instance.Context.Player;
            var tool=host.GetComponent<HarpoonTool>();
            var field=UnityEngine.Object.FindAnyObjectByType<DefenseFieldView>();
            tool.DefenseFixtureSelect(0);
            await Wait(()=>tool.ActiveSlot==0,"equipped harpoon");
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-raid-harpoon-deflections") >= 0)
            {
                var deckEye = NereidDeckNavigation.CrewSpawn(host.OwnerId, world.transform.position) + Vector3.up * .60f;
                await Shoot(deckEye, deckEye + Vector3.up * 3f, "03-metal");
                report.Check(tool.LastShotSurface == HarpoonSurface.Metal && !tool.HasDefenseLine,
                    "Server confirmed an unhooked hull contact.");

                var director = world.threats;
                report.Check(director.DefenseFixtureBegin(.7f, 6000), "Started isolated rammer encounter.");
                director.DefenseFixtureForceAssault();
                director.DefenseFixturePauseGroups();
                report.Check(director.DefenseFixtureOpenWaterDuel(DefenseSpecies.Rammer, host, 8, out int id, standOff: 30f),
                    "Staged the plated predator in open water.");
                var camera = host.GetComponentInChildren<Camera>();
                await Wait(() => camera.GetComponentInChildren<HarpoonShotFx>() != null, "owned weapon presentation", 3);
                var bolt = camera.GetComponentInChildren<HarpoonShotFx>();
                int accepted = bolt.AcceptedShotCount;
                int before = tool.ShotSequence;
                float deadline = Time.unscaledTime + 6f;
                while (Time.unscaledTime < deadline && tool.ShotSequence == before)
                {
                    if (director.TryDefenseSurface(id, out var animal))
                    {
                        Vector3 eye = animal.position + animal.forward * 5.2f;
                        host.Teleport(eye - Vector3.up * .6f);
                        host.LookAtConsole(animal.position);
                        Physics.SyncTransforms();
                        if (HarpoonTool.AimCast(tool.tuning, tool.FishingAnchor, host.AimDirection, out var hit)
                            && hit.collider.name == "Defense target" && hit.collider.transform.InverseTransformPoint(hit.point).z > .49f
                            && Vector3.Dot(hit.normal, hit.collider.transform.forward) > .3f
                            && Physics.Raycast(camera.transform.position, hit.point - camera.transform.position,
                                out var visible, tool.FishingRange, tool.tuning.hitMask, QueryTriggerInteraction.Ignore)
                            && visible.collider == hit.collider)
                            tool.DefenseFixtureFire();
                    }
                    await Awaitable.NextFrameAsync();
                }
                await Wait(() => bolt.AcceptedShotCount > accepted, "observed forehead shot", 2);
                report.Check(tool.ShotSequence == before + 1 && tool.LastShotSurface == HarpoonSurface.Armor && !tool.HasDefenseLine,
                    $"Forehead hit, shot {before} to {tool.ShotSequence}, surface {tool.LastShotSurface}, attached {tool.HasDefenseLine}.");
                await RecordArmorRecovery(bolt, camera, tool, folder, report);
                report.phase = "done";
                return;
            }
            Vector3 contact=default,stand=default;
            bool lane=false;
            for(int i=0;i<48 && !lane;i++)
            {
                var outward=Quaternion.AngleAxis(i*15,Vector3.up)*field.transform.right;
                var point=field.ContactFrame(field.transform.position+outward*10+Vector3.down*(2+i/24),out var normal);
                var eye=point+normal*3;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,eye-Vector3.up*.6f,.65f))continue;
                if(Physics.Linecast(eye,point-normal*.36f,out _,tool.tuning.hitMask,QueryTriggerInteraction.Ignore))continue;
                contact=point;stand=eye;lane=true;
            }
            report.Check(lane,"Found open water and a clear physical lane through the permeable membrane.");
            int impulses=0;
            void Transit(WaterFxKind k,Vector3 p,int n){if(k==WaterFxKind.Energy && Vector3.Distance(p,contact)<1)impulses+=n;}
            WaterFx.Emitted+=Transit;
            try { await Shoot(stand,contact,"01-field-crossing"); } finally {WaterFx.Emitted-=Transit;}
            report.Check(impulses>0,$"Actual shot crossed the membrane and produced {impulses} local energy particles.");
            lane=false;
            var reef=UnityEngine.Object.FindAnyObjectByType<NereidReef>();
            Collider selectedRock = null;
            foreach(var rock in reef.GetComponentsInChildren<Collider>())
            {
                if(lane)break;
                if(!rock.enabled || rock.isTrigger || rock is TerrainCollider || rock==reef.Seabed)continue;
                var bounds=rock.bounds;
                for(int i=0;i<10 && !lane;i++)
                {
                    var side=(Quaternion.AngleAxis(36*i,Vector3.up)*Vector3.forward+Vector3.up*.2f).normalized;
                    var eye=bounds.center+side*(bounds.extents.magnitude+2f);
                    if(!MarineSpawn.InOpenWater(world.CurrentDepth,eye-Vector3.up*.6f,.65f))continue;
                    if(!HarpoonTool.AimCast(tool.tuning,eye,-side,out var hit) || hit.collider!=rock || hit.distance<1.5f)continue;
                    stand=eye;contact=hit.point;selectedRock=rock;lane=true;
                }
            }
            report.Check(lane,"Found a reachable rock face hit by the physical harpoon ray.");
            int rockFlecks=0;
            void Impact(WaterFxKind k,Vector3 p,int n){if(k==WaterFxKind.Impact && Vector3.Distance(p,contact)<1.1f)rockFlecks+=n;}
            WaterFx.Emitted+=Impact;
            try{await Shoot(stand,contact,"02-rock-contact",selectedRock);}finally{WaterFx.Emitted-=Impact;}
            report.Check(tool.LastShotSurface==HarpoonSurface.Reef && rockFlecks>0,
                $"Expected a reef face, server surface {tool.LastShotSurface}, {rockFlecks} local impact particles at {contact}.");
            report.phase="done";

            async Awaitable Shoot(Vector3 eye,Vector3 aim,string name,Collider expected = null)
            {
                host.Teleport(eye-Vector3.up*.60f);
                float ready=Time.unscaledTime+1f;
                while(Time.unscaledTime<ready)
                {
                    host.LookAtConsole(aim);
                    await Awaitable.NextFrameAsync();
                }
                host.LookAtConsole(aim);Physics.SyncTransforms();
                if (expected)
                {
                    float deadline = Time.unscaledTime + 4f;
                    bool aligned = false;
                    while (Time.unscaledTime < deadline)
                    {
                        host.Teleport(eye - Vector3.up * .60f);
                        host.LookAtConsole(aim);
                        Physics.SyncTransforms();
                        if (HarpoonTool.AimCast(tool.tuning, tool.FishingAnchor, host.AimDirection, out var hit, tool.FishingRange)
                            && hit.collider == expected && Vector3.Distance(hit.point, aim) < .75f)
                        { aligned = true; break; }
                        await Awaitable.NextFrameAsync();
                    }
                    report.Check(aligned, $"Server aim on {expected.name} from {tool.FishingAnchor} toward {aim} before firing.");
                }
                int prior=tool.ShotSequence;
                bool observed = false;
                Vector3 origin = default, endpoint = default;
                void Observe(Vector3 from, Vector3 to) { origin = from; endpoint = to; observed = true; }
                tool.ShotVisual += Observe;
                try
                {
                    tool.DefenseFixtureFire();
                    await Wait(() => tool.ShotSequence > prior && observed, "server accepted " + name, 2);
                }
                finally { tool.ShotVisual -= Observe; }
                await Awaitable.WaitForSecondsAsync(.16f);
                report.checks.Add($"Observed {name} via {tool.LastShotSurface}, origin {origin}, endpoint {endpoint}, target {aim}.");
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,name+".png"));
                await Awaitable.WaitForSecondsAsync(1);
            }
        }
    }
}
#endif
