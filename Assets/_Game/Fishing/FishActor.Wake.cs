using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        bool lastVisualActive, wakeSampled;
        Vector3 wakePosition, waterVelocity;
        float braking;

        void PresentWake(FishSnapshot snapshot,bool visible,bool snap)
        {
            Vector3 step=transform.position-wakePosition;
            wakePosition=transform.position;
            if(!visible || !wakeSampled || snap || step.sqrMagnitude>9f || Time.deltaTime<=0)
            {
                wakeSampled=visible;
                waterVelocity=Vector3.zero;
                braking=0;
                return;
            }
            float dt=Time.deltaTime;
            float before=waterVelocity.magnitude;
            waterVelocity=Vector3.Lerp(waterVelocity,step/dt,1-Mathf.Exp(-dt*10));
            braking=Mathf.Lerp(braking,Mathf.Max(0,(before-waterVelocity.magnitude)/dt),1-Mathf.Exp(-dt*8));
        }
    }
}
