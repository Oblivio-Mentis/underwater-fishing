using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        DiverMotor lastImpactVictim;
        Vector3 lastImpactSource;
        int localImpactSequence;

        DiverMotor VisibleQuarry(DefenseAttacker actor)
        {
            var data=actor.data;
            if(data.victim>=0 || actor.attached || actor.seekingStock || actor.fleeingOcean)return null;
            if(data.pose is not (AttackerPose.Approach or AttackerPose.Windup or AttackerPose.Strike or AttackerPose.Tongue)
                && !actor.flankingDiver && !actor.ramTurning)return null;
            var prey=actor.hookCounter?actor.hookCounterTarget:actor.target;
            if(!prey || actor.hooks.Count>0 && !actor.hookCounter)return null;
            if(data.kind==DefenseSpecies.Rammer && data.pose==AttackerPose.Strike && actor.ramVictims.Contains(prey))return null;
            if(data.ocean)
            {
                if(!OceanQuarryInReach(actor,prey))return null;
            }
            else
            {
                bool assault=Defense.phase==DefensePhase.Assault &&
                    (!actor.finishedPass || actor.counter || actor.hookCounter) && !withdrawingEscorts.Contains(data.id);
                bool breach=Defense.phase==DefensePhase.Resolution && actor.breachPursuit && !actor.breachPursuitUsed;
                if(!(assault || breach) || !ExposedDiver(prey))return null;
            }
            var chest=CaptiveChest(prey);
            var from=data.kind==DefenseSpecies.Abductor?SquidMouth(data):data.position;
            return ClearDefenseLine(from,chest,prey) && TongueOutsideShield(from,chest)?prey:null;
        }

        internal bool TryGetPredatorThreat(DiverMotor viewer,int preferredId,out int sourceId,
            out Vector3 sourceWorld,out bool committed)
        {
            sourceId=0;
            sourceWorld=default;
            committed=false;
            if(!IsClientInitialized || !viewer || !viewer.IsOwner || viewer.IsDead || viewer.IsInside || viewer.RaidGripVisual!=0)
                return false;
            double now=DefenseClock;
            int bestPhase=0;
            float bestDistance=float.PositiveInfinity;
            for(int i=0;i<defenseActors.Count;i++)
            {
                var actor=defenseActors[i];
                if(actor.huntedOwnerPlusOne!=viewer.OwnerId+1 || actor.huntedObjectId!=viewer.ObjectId ||
                    now-actor.huntObservedAt>1)continue;
                int phase=actor.pose is AttackerPose.Strike or AttackerPose.Tongue?3:actor.pose==AttackerPose.Windup?2:1;
                // Within one phase, keep the same animal through small changes in distance.
                float distance=(actor.position-viewer.transform.position).sqrMagnitude;
                if(actor.id==preferredId)distance*=.75f;
                if(phase<bestPhase || phase==bestPhase && distance>=bestDistance)continue;
                bestPhase=phase;
                bestDistance=distance;
                sourceId=actor.id;
                sourceWorld=actor.position;
            }
            committed=bestPhase>=2;
            return bestPhase>0;
        }

        void HitDiver(DefenseAttacker actor,DiverMotor victim,Vector3 impulse,Vector3 from)
        {
            float before=victim.Health;
            victim.TakePredatorImpact(DiverImpactDamage(actor),impulse);
            if(victim.Health<before)SendPredatorImpact(victim,from);
        }

        void SendPredatorImpact(DiverMotor victim,Vector3 from)
        {
            if(victim.Owner.IsValid)ReceivePredatorImpact(victim.Owner,victim,from);
        }

        [TargetRpc]
        void ReceivePredatorImpact(NetworkConnection recipient,DiverMotor victim,Vector3 from)
        {
            if(!victim || !victim.IsOwner)return;
            lastImpactVictim=victim;
            lastImpactSource=from;
            localImpactSequence++;
        }

        internal bool TryGetPredatorImpact(DiverMotor viewer,out int sequence,out Vector3 sourceWorld)
        {
            sequence=localImpactSequence;
            sourceWorld=lastImpactSource;
            return IsClientInitialized && viewer && viewer.IsOwner && viewer==lastImpactVictim;
        }
    }
}
