using UnityEngine;

namespace Raid
{
    // Shared by the server's moving predator, its reel loads and the open-water fight test.
    public static class PredatorLineStroke
    {
        public static Vector3 Course(Vector3 away,Vector3 side,float crossAngle,float elevation,int sideSign,float remainingLine)
        {
            float pitch=elevation*Mathf.Deg2Rad;
            var across=side*(sideSign*Mathf.Cos(pitch))+Vector3.Cross(away,side)*Mathf.Sin(pitch);
            // Near maximum range a swimmer can still sprint across the line without
            // an unavoidable range break immediately after a long shot.
            float outward=Mathf.Cos(crossAngle*Mathf.Deg2Rad)*Mathf.Clamp01(remainingLine/4f);
            return away*outward+across*Mathf.Sqrt(Mathf.Max(0,1-outward*outward));
        }

        public static float Speed(FishFightBrain fight,float burstSpeed,bool winding) =>
            Mathf.Min(11f,burstSpeed*.79f)*fight.TugStrength*(winding?.78f:1f);

        public static float HoldingLoad(FishFightBrain fight) =>
            fight.Weakened?-.11f:fight.SurgeWarning?.17f:.09f+1.38f*fight.TugStrength;
    }
}
