#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        float tourSendAt;

        // The recorder is another owner input source. SubmitInput still resolves gait,
        // obstacles, gravity, swimming, replicated position and door occupancy on the host.
        internal void TourDrive(Vector3 worldVelocity,Vector3 focus)
        {
            if(!IsClientInitialized || !IsOwner || IsDead || !_camera)return;
            var eye=transform.position+Vector3.up*.60f;
            var sight=focus-eye;
            if(sight.sqrMagnitude>.01f)
            {
                var desired=Quaternion.LookRotation(sight).eulerAngles;
                float turn=170f*Mathf.Min(.12f,Time.unscaledDeltaTime);
                _yaw=Mathf.MoveTowardsAngle(_yaw,desired.y,turn);
                _pitch=Mathf.MoveTowardsAngle(_pitch,Mathf.Clamp(Mathf.DeltaAngle(0,desired.x),-78,78),turn);
            }
            // Silence the regular empty keyboard sample until the next tour tick.
            _nextSend=Time.unscaledTime+.13f;
            if(Time.unscaledTime<tourSendAt)return;
            tourSendAt=Time.unscaledTime+Mathf.Clamp(tuning.sendInterval,.02f,.075f);
            var yaw=Quaternion.Euler(0,_yaw,0);
            var local=Quaternion.Inverse(yaw)*worldVelocity;
            if(!IsWalking)
            {
                float pitch=_pitch*Mathf.Deg2Rad;
                local.z/=Mathf.Max(.20f,Mathf.Cos(pitch));
                local.y+=Mathf.Sin(pitch)*local.z;
            }
            else local.y=0;
            SubmitInput(Vector3.ClampMagnitude(local,1),_yaw,_pitch,false);
        }
    }
}
#endif
