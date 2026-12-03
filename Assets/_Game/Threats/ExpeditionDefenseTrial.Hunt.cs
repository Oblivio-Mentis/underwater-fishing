#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable FilmSquidGrip(Report report, string folder)
        {
            var director = RaidWorld.Instance.threats;
            var observer = UI.UiRoot.Instance.Context.Player;
            UI.UiRoot.Instance.ShowPage(UI.UiPage.None);
            observer.CameraImpulse.BeginBackgroundQa(30);
            DiverMotor captive = null;
            foreach (var player in DiverMotor.ServerDivers)
                if (player && player != observer) captive = player;
            report.Check(captive && director.DefenseFixtureBegin(.75f, 6000), "Independent diver and active field.");
            director.DefenseFixtureForceAssault();
            director.DefenseFixturePauseGroups();
            report.Check(director.DefenseFixtureOpenWaterDuel(DefenseSpecies.Abductor, captive, 3, out int id),
                "A live squid enters an open-water encounter.");
            await Wait(() => director.TryDefenseSurface(id, out var model) && model.GetComponent<SquidArmMotion>(), "visible skinned squid");
            director.TryDefenseSurface(id, out var surface);
            var motion = surface.GetComponent<SquidArmMotion>();
            report.Check(motion && motion.ChainCount >= 8, $"The playable squid drives {motion?.ChainCount} articulated chains.");
            var away = Vector3.ProjectOnPlane(captive.transform.position - surface.position, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, away);
            // Put the observer level with the squid, facing its open crown.
            var observerSpot = surface.position + side * 5 + away * 7;
            if (MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth, observerSpot, .65f))
                observer.Teleport(observerSpot);
            await Awaitable.NextFrameAsync();
            observer.LookAtConsole(surface.position);
            await Awaitable.WaitForSecondsAsync(.24f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder, "swim.png"), 1600);
            report.Check(captive.RaidGripVisual == id || director.DefenseFixtureCapture(captive), "The encounter attaches the squid to the designated diver.");
            await Wait(() => captive.RaidGripVisual == id, "captive replication", 4);
            await Wait(() => director.DefenseFixtureTongueWrap(id,out _,out _), "wrapped diving suit");
            observer.LookAtConsole(surface.position);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder, "loaded-arms.png"), 1600);
            var victimStart = captive.transform.position;
            var rescuer = victimStart + side * 3.7f + away * 1.65f;
            if (MarineSpawn.InOpenWater(RaidWorld.Instance.CurrentDepth, rescuer, .65f)) observer.Teleport(rescuer);
            await Awaitable.NextFrameAsync();
            observer.LookAtConsole(captive.transform.position + Vector3.up*.29f);
            await Awaitable.WaitForSecondsAsync(.18f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder, "rescue-view.png"), 1600);
            await Wait(() => File.Exists(Path.Combine(folder, "captive.png")) &&
                Vector3.Distance(victimStart, captive.transform.position) > .5f, "captured client view and tow", 6);
            report.peers = DiverMotor.ServerDivers.Count;
            report.Check(!captive.IsDead && captive.RaidGripVisual == id, "Both cameras witnessed the same live capture and tow.");
            report.phase = "done";
        }

        static async Awaitable NaturalDiverHunt(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var team=world.Team;
            var d=world.threats;
            var ui=UI.UiRoot.Instance.Context;
            var diver=ui.Player;
            report.peers=DiverMotor.ServerDivers.Count;
            report.Check(report.peers==1,"The exposed player is alone.");
            ReportPhase("missed meal and open-water hunt",report,folder);
            team.dayElapsed=team.dayMaxTime;
            await Wait(()=>team.gamePhase==GameCyclePhase.Feeding,"opening the ordinary feeding window");
            team.feedingStartRemaining=.05f;
            await Wait(()=>d.Defense.phase==DefensePhase.Warning,"a missed meal started an ordinary defense");
            await Wait(()=>d.DefenseCountdown<7,"incoming school",55);

            var flank=Vector3.ProjectOnPlane(d.Defense.approachEnd-d.DefenseCenter,Vector3.up).normalized;
            bool placed=false;
            for(int i=0;i<16;i++)
            {
                var spot=d.DefenseCenter+Quaternion.AngleAxis(i*22.5f,Vector3.up)*flank*34;
                if(!MarineSpawn.Floor(world.CurrentDepth,spot,out var bed))continue;
                spot.y=Mathf.Max(d.DefenseCenter.y-1.4f,bed.point.y+3);
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,spot,.9f))continue;
                diver.Teleport(spot);
                placed=true;
                break;
            }
            report.Check(placed && !diver.IsInside,"The diver is fishing in exposed water 34 m from the bay.");
            bool warned=false,windup=false,tongue=false;
            int hunter=0;
            float firstDistance=0,closest=float.PositiveInfinity;
            double logAt=0;
            await Wait(()=>
            {
                for(int i=0;i<d.DefenseActorCount;i++)
                {
                    var actor=d.DefenseActorAt(i);
                    if(actor.ocean || actor.kind!=DefenseSpecies.Abductor || actor.group<=0)continue;
                    if(hunter>0 && actor.id!=hunter)continue;
                    if(hunter==0 && actor.huntedOwnerPlusOne!=diver.OwnerId+1)continue;
                    float range=Vector3.Distance(actor.position,diver.transform.position);
                    if(hunter==0){hunter=actor.id;firstDistance=range;}
                    warned|=d.RaidHunterTargets(diver.OwnerId) && UI.HudWarnings.AttackNearby(ui) && !diver.IsTrapped;
                    windup|=actor.pose==AttackerPose.Windup && actor.tongueAim!=Vector3.zero;
                    tongue|=actor.pose==AttackerPose.Tongue;
                    closest=Mathf.Min(closest,range);
                    diver.LookAtConsole(actor.position);
                    if(d.DefenseClock>=logAt)
                    {
                        Debug.Log($"[NaturalHunt] wave {actor.group} hunter {actor.id} {actor.pose} range {range:F1} m, warning {warned}.");
                        logAt=d.DefenseClock+1;
                    }
                }
                return hunter>0 && diver.RaidCaptive==hunter || d.Defense.breached || d.Defense.phase==DefensePhase.Recovery;
            },"a spontaneous sortie found and captured the diver",95);
            report.Check(hunter>0 && diver.RaidCaptive==hunter && d.Defense.phase==DefensePhase.Assault && !d.Defense.breached,
                $"A naturally promoted squid caught the exterior diver with an intact field. Hunter {hunter}, wave {d.Defense.wave}, budget {d.Defense.budget}.");
            report.Check(warned && windup && tongue,$"Personal HUD warning, visible windup and tongue preceded the grip. Range {firstDistance:F1} to {closest:F1} m.");
            var grabbed=diver.transform.position;
            await Wait(()=>Vector3.Distance(diver.transform.position,grabbed)>1.0f,"the grip physically displaces the diver",4);
            report.Check(diver.CanBreakRaidGrip && Vector3.Distance(grabbed,d.DefenseCenter)>22,
                $"The squid pulled its victim in open water {Vector3.Distance(grabbed,d.DefenseCenter):F1} m from the bay.");
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"natural-diver-grip.png"));
            var rescue=diver.GetComponent<RescueTool>();
            rescue.QaStruggle(3);
            await Wait(()=>rescue.DisplayProgress>.1f,"ordinary F struggle input",2);
            await Wait(()=>!diver.IsTrapped && diver.RaidCaptive==0,"animated solo release",4);
            report.Check(!diver.IsDead && !diver.CanBeRaidCaptive,"Escaped alive with post-rescue immunity.");
            report.phase="done";
        }
    }
}
#endif
