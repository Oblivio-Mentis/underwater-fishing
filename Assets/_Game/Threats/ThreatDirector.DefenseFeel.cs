using Raid.Nereid;
using UnityEngine;
using Raid.Vfx;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        int pressureSeed, observedImpact, observedGrip;
        bool observedBreach;

        void PresentRaidPressure(DefenseSnapshot snapshot,DefenseFieldView field)
        {
            var player=UI.UiRoot.Instance?.Context?.Player;
            int grip=player?player.RaidGripVisual:0;
            if(grip!=observedGrip && grip>0 && player.RemoraOnFace && player.CameraImpulse)
            {
                for(int i=0;i<defenseActors.Count;i++)
                {
                    var actor=defenseActors[i];
                    if(actor.id!=grip || DefenseClock-actor.tongueGripAt>.48)continue;
                    Vector3 toward=actor.position-player.transform.position;
                    float side=Vector3.Dot(player.CameraImpulse.transform.right,toward.normalized);
                    player.CameraImpulse.Hit(.033f,2.25f,side);
                    break;
                }
            }
            observedGrip=grip;

            if(pressureSeed!=snapshot.seed || snapshot.impact<observedImpact)
            {
                pressureSeed=snapshot.seed;
                observedImpact=snapshot.impact;
                observedBreach=snapshot.breached;
                return;
            }

            bool breach=snapshot.breached && !observedBreach;
            bool impact=snapshot.impact>observedImpact && snapshot.impactStrength>.36f;
            observedImpact=snapshot.impact;
            observedBreach=snapshot.breached;
            if(!breach && !impact)return;
            float age=Mathf.Max(0,(float)(DefenseClock-snapshot.impactAt));
            if(age>.66f)return;
            RaidWorld.Instance?.Sounds?.Shot(WorldSound.FieldImpact, snapshot.impactPoint,
                breach ? 1f : Mathf.Clamp01(snapshot.impactStrength));
            if(player && player.CameraImpulse)
                player.CameraImpulse.FieldImpact(snapshot.impactPoint,breach?1:snapshot.impactStrength,breach,age);
            if(field)
            {
                Vector3 point=field.ContactFrame(snapshot.impactPoint,out var normal);
                var tangent=Vector3.ProjectOnPlane(field.transform.forward,normal);
                if(tangent.sqrMagnitude<.05f)tangent=Vector3.ProjectOnPlane(field.transform.right,normal);
                ScatterContactWater(point+normal*.06f,normal,tangent.normalized,
                    breach?1.65f:Mathf.Lerp(.48f,1.32f,Mathf.Clamp01(snapshot.impactStrength)),breach?1.28f:.96f);
                if(breach)WaterFx.Ground(point,normal,.65f,1.7f);
            }
        }

        void ClearRaidPressure()
        {
            observedImpact=observedGrip=pressureSeed=0;
            observedBreach=false;
        }
    }
}
