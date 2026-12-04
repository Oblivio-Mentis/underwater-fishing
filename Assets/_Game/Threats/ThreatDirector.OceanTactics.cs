using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        void WarnOceanPrey(DefenseAttacker a)
        {
            if (DefenseClock < a.nextGrowl) return;
            a.nextGrowl = DefenseClock + 10;
            a.warnedUntil = DefenseClock + .72f;
            OceanGrowlObservers(a.data.id, a.data.position, a.data.kind);
        }

        [ObserversRpc]
        void OceanGrowlObservers(int actorId, Vector3 point, DefenseSpecies species)
        {
            var diver = UI.UiRoot.Instance?.Context?.Player;
            if (!diver || diver.IsDead) return;
            visibleAttackers.TryGetValue(actorId, out var view);
            var emitter = view?.mouth;
            if (!emitter) emitter = view?.root;
            if (P) RaidWorld.Instance?.Sounds?.Shot(WorldSound.PredatorCall, point, P.reefVolume, P.farCall, emitter);
            if (diver.IsInside || (diver.transform.position-point).sqrMagnitude > 24*24) return;
            float radius = species == DefenseSpecies.Rammer ? 15 : 13;
            WaterPressureFx.Growl(point, radius);
            diver.CameraImpulse?.FieldImpact(point, .75f, false, 0);
        }

        bool OrbitPrey(DefenseAttacker a, Vector3 chest, float dt)
        {
            if (a.orbitUntil <= 0) return false;
            var radial = Vector3.ProjectOnPlane(a.data.position-chest, Vector3.up);
            var sight = Vector3.ProjectOnPlane(a.target.AimDirection, Vector3.up).normalized;
            if (radial.sqrMagnitude < .04f || Vector3.Dot(radial.normalized,sight) < -.68f)
            {
                a.orbitUntil = 0;
                return false;
            }
            if (DefenseClock >= a.orbitUntil)
            {
                a.orbitUntil = 0;
                if (oceanRandom.NextDouble() < .5) { FleeOcean(a,chest); return true; }
                return false;
            }
            var radius = a.data.kind == DefenseSpecies.Rammer ? 7f : 5f;
            var ahead = Quaternion.AngleAxis(44*a.orbitSign,Vector3.up)*radial.normalized;
            Steer(a, chest + ahead*radius + Vector3.up*.35f, a.card.speed, dt, prey:a.target);
            return true;
        }

        void FleeOcean(DefenseAttacker a, Vector3 from)
        {
            a.fleeingOcean = true;
            a.ramTurning = a.hasFleeRoute = false;
            a.target = null;
            a.fleeOrigin = from;
            a.unseenSince = -1;
            a.nextFleeSearch = a.backingUntil = 0;
            SetPose(a,AttackerPose.Retreat,0);
        }

        // Lead the turn around the diver instead of stopping for a lateral dash.
        // The pursuit always aims inside the current radius, including under sustained aim.
        bool SwimRemoraArc(DefenseAttacker a, DiverMotor prey, float dt)
        {
            Vector3 chest = CaptiveChest(prey);
            Vector3 outward = a.data.position-chest;
            float radius = outward.magnitude;
            if (radius <= 3.1f) return false;
            outward /= radius;
            Vector3 lateral = Vector3.Cross(Vector3.up,outward);
            if (lateral.sqrMagnitude < .04f) lateral = Vector3.Cross(Vector3.forward,outward);
            lateral.Normalize();
            Vector3 vertical = Vector3.Cross(outward,lateral);
            float aim = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.64f,.98f,Vector3.Dot(prey.AimDirection,outward)));
            float phase = a.life*1.65f + a.data.id*2.39f;
            float side = (a.data.id&1)==0 ? 1f : -1f;
            float lead = Mathf.Min(radius*.52f,7f);
            float width = lead*(.50f + aim*.55f);
            Vector3 goal = a.data.position-outward*lead +
                lateral*(side*width*(.72f+.28f*Mathf.Cos(phase))) +
                vertical*(width*.52f*Mathf.Sin(phase));
            if (a.labRoom!=null)
            {
                if (!MoveLabRemora(a,goal,defenseTuning.remoraChaseSpeed,dt)) return false;
            }
            else Steer(a,goal,defenseTuning.remoraChaseSpeed,dt,prey:prey);
            if (aim>.72f && DefenseClock>=a.nextDodge && a.data.velocity.sqrMagnitude>4f)
            {
                a.nextDodge=DefenseClock+1.4+(a.data.id%5)*.12;
                RemoraDodgeObservers(a.data.position,-lateral*side,a.data.scale);
            }
            return true;
        }

        [ObserversRpc]
        void RemoraDodgeObservers(Vector3 point,Vector3 discharge,float scale)
        {
            Vfx.FishingWake.PredatorImpulse(Vfx.AttackWaterMotion.Exhaust,point,discharge,Vector3.up,
                .32f*scale,1.5f*scale,.85f,.42f);
            ContactAir(point,discharge,discharge*1.6f,scale*.65f,3);
        }

        void StopRamAtWall(DefenseAttacker a)
        {
            a.data.velocity = Vector3.zero;
            MarkPredatorContact(a,a.data.position+a.data.forward*a.data.scale);
            SetPose(a,AttackerPose.Stagger,.65f);
        }

        void FinishRamPass(DefenseAttacker a)
        {
            var origin = a.target ? CaptiveChest(a.target) : a.data.position-a.data.forward*5;
            if (!a.ramRetried && OceanQuarryInReach(a,a.target) && oceanRandom.NextDouble()<.55)
            {
                var side=Vector3.Cross(Vector3.up,a.data.forward).normalized;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    // Enter sideways after a wall stop. In open water carry the charge's momentum.
                    a.turnFrom=a.data.position;
                    a.turnControl=a.turnFrom+side*(sign*5)+a.data.forward*(a.data.pose==AttackerPose.Stagger?-1:4);
                    a.turnEnd=a.turnFrom+side*(sign*7)-a.data.forward*3;
                    var previous=a.turnFrom;
                    bool clear=true;
                    for(int i=1;i<=8;i++)
                    {
                        var next=RamTurnPoint(a,i/8f);
                        if(!DefenseSwimLegClear(previous,next,a.target,a,true)){clear=false;break;}
                        previous=next;
                    }
                    if(!clear || !DefenseSwimLegClear(a.turnEnd,origin,a.target,a,true))continue;
                    a.ramTurning=a.ramRetried=true;
                    SetPose(a,AttackerPose.Retreat,1.45f);
                    return;
                }
            }
            FleeOcean(a,origin);
        }

        static Vector3 RamTurnPoint(DefenseAttacker a,float t) => Vector3.Lerp(
            Vector3.Lerp(a.turnFrom,a.turnControl,t),Vector3.Lerp(a.turnControl,a.turnEnd,t),t);

        void TickRamTurn(DefenseAttacker a,float dt)
        {
            float t=Mathf.Clamp01(1-(float)(a.until-DefenseClock-dt)/1.45f);
            var next=RamTurnPoint(a,t);
            var step=next-a.data.position;
            if(step.sqrMagnitude>.000001f)
            {
                var facing=Vector3.RotateTowards(a.data.forward,step.normalized,dt*4.5f,0);
                if(!SetAttackerPosition(a,next,facing)){FinishRamPass(a);return;}
                a.data.velocity=step/Mathf.Max(dt,.001f);
            }
            if(t<1)return;
            a.ramTurning=false;
            SetPose(a,AttackerPose.Approach,0);
        }
    }
}
