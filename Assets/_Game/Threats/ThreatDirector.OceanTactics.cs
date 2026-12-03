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
            OceanGrowlObservers(a.data.position, a.data.kind);
        }

        [ObserversRpc]
        void OceanGrowlObservers(Vector3 point, DefenseSpecies species)
        {
            var diver = UI.UiRoot.Instance?.Context?.Player;
            if (!diver || diver.IsDead || diver.IsInside || (diver.transform.position-point).sqrMagnitude > 24*24) return;
            if (P && P.farCall) AudioSource.PlayClipAtPoint(P.farCall, point, P.reefVolume);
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

        bool DodgeReticle(DefenseAttacker a, DiverMotor prey, float dt)
        {
            double now = DefenseClock;
            if (now >= a.dodgeUntil)
            {
                if (now < a.nextDodge) return false;
                a.nextDodge = now + .23;
                var chest = CaptiveChest(prey);
                var delta = a.data.position-chest;
                if (delta.sqrMagnitude < 5 || Vector3.Dot(prey.AimDirection,delta.normalized) < .91f) return false;
                var right = Vector3.Cross(Vector3.up,prey.AimDirection).normalized;
                var up = Vector3.Cross(prey.AimDirection,right);
                float angle = (float)oceanRandom.NextDouble()*Mathf.PI*2;
                var side = right*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                bool dart = oceanRandom.Next(2)==0;
                a.dodgeFrom = a.data.position;
                a.dodgeTravel = -delta.normalized * Mathf.Min(delta.magnitude*.42f,dart?.85f:2.4f);
                a.dodgeSide = side*(dart?1.55f:2.25f);
                a.dodgeDuration = dart?.30f:.78f;
                a.dodgeUntil = now+a.dodgeDuration;
                a.nextDodge = a.dodgeUntil + 1.2 + oceanRandom.NextDouble();
                RemoraDodgeObservers(a.data.position,-side,a.data.scale);
            }
            float t = Mathf.Clamp01(1-(float)(a.dodgeUntil-now-dt)/a.dodgeDuration);
            var next = a.dodgeFrom + a.dodgeTravel*t + a.dodgeSide*Mathf.Sin(t*Mathf.PI*.65f);
            var step = next-a.data.position;
            if (step.sqrMagnitude < .000001f) return true;
            var facing = Vector3.RotateTowards(a.data.forward,step.normalized,dt*7,0);
            if (!DefensePathClear(a.data.position,next,prey) || !SetAttackerPosition(a,next,facing))
            { a.dodgeUntil=0; return false; }
            a.data.velocity=step/Mathf.Max(.001f,dt);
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
