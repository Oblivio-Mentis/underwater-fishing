#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable Counterplay(Report report,string folder,bool remora)
        {
            var world=RaidWorld.Instance;
            var d=world.threats;
            var host=UI.UiRoot.Instance.Context.Player;
            var tool=host.GetComponent<HarpoonTool>();
            report.peers=DiverMotor.ServerDivers.Count;
            if(!d.DefenseFixtureBegin(.7f,6000))throw new InvalidOperationException("Could not stage defense.");
            d.DefenseFixtureForceAssault();
            d.DefenseFixturePauseGroups();
            int escort=0;
            if(remora)
            {
                if(!d.DefenseFixtureSpawn(DefenseSpecies.Remora,false,1,8))throw new InvalidOperationException("No remora entry.");
                await Wait(()=>d.DefenseActorCount==1 && d.DefenseActorAt(0).shieldAttached,"attached jaw",16);
                var pad=d.DefenseActorAt(0);
                escort=d.StageCounterplayWing(pad.id);
                host.Teleport(pad.position+(pad.position-pad.shieldContact).normalized*2.8f-Vector3.up*.48f);
                host.LookAtConsole(pad.position);
                await Awaitable.WaitForSecondsAsync(.18f);
                tool.DefenseFixtureFire();
                await Wait(()=>tool.HasDefenseLine && tool.AttachedContact.defenseId==pad.id,"harpoon attached to the pad",3);
                int before=tool.CatchCount;
                bool wind=true;
                await Wait(()=>
                {
                    if(tool.LineTension>.71f)wind=false;
                    if(tool.LineTension<.40f)wind=true;
                    tool.DefenseFixtureWind(wind && tool.HasDefenseLine);
                    return !tool.HasDefenseLine && tool.CatchCount==before+1;
                },"the diver tore the pad free",15);
                tool.DefenseFixtureWind(false);
            }
            else await LandHunter(folder,report,d,host,tool,DefenseSpecies.Rammer,id=>escort=d.StageCounterplayWing(id));

            var landedAt=d.DefenseClock;
            var checkpoint=TeamSave.Load(Path.Combine(folder,"campaign.json"),world.progression).ongoingDefense;
            var reason=remora?RepelledThreat.LatchedRemora:RepelledThreat.Rammer;
            report.Check(checkpoint!=null && checkpoint.repelled==reason,"The landed catch and the defended side share a valid campaign checkpoint.");
            await Wait(()=>d.TryDefenseFight(escort,out var wing) && wing.pose==AttackerPose.Retreat,"the unhooked escort broke away",2);
            report.Check(!d.Defense.formingSortie && d.Defense.wave==1,"The crew gets a quiet interval after removing the lead attacker.");
            await Wait(()=>d.Defense.formingSortie,"the new flank was signalled",32);
            var earliest=d.Defense.sortieAt;
            report.Check(d.DefenseClock-landedAt>=3f && earliest-d.DefenseClock>=Math.Min(d.defenseTuning.lateGroupGap,4)-.20,
                "The quiet period is followed by a full warning from the new sector.");
            await Wait(()=>d.Defense.wave==2 && !d.Defense.formingSortie,"the flanking pair actually launched",34);
            await Wait(()=>d.CountCounterplayWing(2)>0,"replicated flanking swimmers",3);
            var course=d.Defense.sortieFocusPoint-d.DefenseCenter;
            float turn=Mathf.Abs(Mathf.DeltaAngle(checkpoint.defendedBearing,Mathf.Atan2(course.x,course.z)*Mathf.Rad2Deg));
            report.Check(turn>=64.9f && d.CountCounterplayWing(2)<=2 && d.DefenseClock+.15>=earliest,
                FormattableString.Invariant($"The next wing crossed from {turn:F1} degrees off the defended sector and respected its warning."));
            for(int i=0;i<d.DefenseActorCount;i++)
            {
                var fish=d.DefenseActorAt(i);
                if(fish.group==2)report.Check(fish.kind is not (DefenseSpecies.Rammer or DefenseSpecies.Abductor) &&
                    (!remora || fish.kind!=DefenseSpecies.Remora),"The flanking wing uses scouts and infiltrators.");
            }
            report.Check(world.Team.ongoingDefense.repelled==RepelledThreat.None && d.Defense.budget==checkpoint.budget &&
                d.Defense.spent<=checkpoint.budget,"The response was spent once within the original budget.");
            if(report.peers>1)
            {
                string path=Path.Combine(folder,"guest.json");
                await Wait(()=>
                {
                    if(!File.Exists(path))return false;
                    try
                    {
                        var guest=JsonUtility.FromJson<Report>(File.ReadAllText(path));
                        return guest!=null && guest.sorties>=2 && (guest.regroupMask&2)!=0;
                    }
                    catch(IOException){return false;}
                },"a second peer observed the same flank warning and release",8);
            }
            report.phase="done";
        }
    }

    public sealed partial class ThreatDirector
    {
        internal int StageCounterplayWing(int leadId)
        {
            var lead=attackers.Find(a=>a.data.id==leadId);
            if(lead==null || !DefenseFixtureSpawn(DefenseSpecies.Thief,false,1,14))
                throw new InvalidOperationException("Could not stage the screening fish.");
            var escort=attackers[^1];
            lead.sortieMember=escort.sortieMember=true;
            lead.data.group=escort.data.group=groupSerial=1;
            lead.sortieBearing=escort.sortieBearing=Vector3.ProjectOnPlane(lead.data.position-DefenseCenter,Vector3.up).normalized;
            escort.sortieRank=1;
            escort.finishedPass=true;
            nextGroupAt=DefenseClock+13;
            var raid=Defense;
            raid.wave=1;
            raid.sortieFocusPoint=lead.data.position;
            defenseState.Value=raid;
            PublishAttackers();
            return escort.data.id;
        }

        internal int CountCounterplayWing(int group)
        {
            int count=0;
            foreach(var a in defenseActors)if(a.group==group && !a.ocean)count++;
            return count;
        }
    }
}
#endif
