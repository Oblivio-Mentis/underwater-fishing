using UnityEngine;

namespace Raid
{
    public struct CreatureAttackPose
    {
        public Vector3 scale;
        public Quaternion tail, tip, left, right, jaw;
        public float tipWave;

        public static CreatureAttackPose Evaluate(DefenseSpecies kind,AttackerPose pose,float poseAge,float phase,
            float turn,float compression,float tailWave,float tipWave,float finWave,bool attached,bool carrying,float bite,float gripAge)
        {
            var result=new CreatureAttackPose();
            // The same six-joint rigs have different propulsive silhouettes.
            // Flex visual joints only. Network motion and shield contact use the rigid root.
            float finSet=0;
            switch(kind)
            {
                case DefenseSpecies.Rammer:
                    finSet=pose==AttackerPose.Windup ? 22*Mathf.SmoothStep(0,1,poseAge/.45f) :
                        pose==AttackerPose.Strike ? -12*Mathf.Exp(-poseAge*2) : 0;
                    tailWave*=pose==AttackerPose.Windup ? .35f : .83f;
                    break;
                case DefenseSpecies.Remora:
                    if(attached)finSet=-9;
                    else { tailWave*=.68f; tipWave*=1.18f; }
                    break;
                case DefenseSpecies.Thief:
                    finSet=pose==AttackerPose.Snatch ? 18*Mathf.Sin(Mathf.PI*bite) : 0;
                    if(carrying){ finWave*=.48f; tipWave*=1.14f; }
                    break;
                case DefenseSpecies.Abductor:
                    if(pose is AttackerPose.Approach or AttackerPose.Retreat)
                    {
                        float jet=Mathf.Sin(phase);
                        // Fast contraction followed by a longer passive refill of the mantle.
                        compression+=.042f*(1-2*Mathf.Pow(Mathf.Max(0,jet),3));
                        finWave*=.52f;
                    }
                    break;
            }
            result.scale=new Vector3(
                1+compression*.5f,1+compression*.5f,1-compression);
            result.tail=Quaternion.Euler(4*tipWave,tailWave*31+turn*.47f,0);
            result.tip=Quaternion.Euler(0,tipWave*25-tailWave*9,0);
            result.left=Quaternion.Euler(0,turn*.22f,finSet+finWave*34);
            result.right=Quaternion.Euler(0,-turn*.22f,-finSet-finWave*34);
            float jawAngle=pose switch {
                AttackerPose.Snatch=>Mathf.SmoothStep(0,35,Mathf.InverseLerp(0,.48f,bite))*
                    (1-Mathf.SmoothStep(0,.75f,Mathf.InverseLerp(.72f,1,bite))),
                _ when carrying=>Mathf.Lerp(13,7,Mathf.Clamp01(gripAge/.27f))+tipWave*1.8f,
                AttackerPose.Windup or AttackerPose.Strike=>19+tipWave*9,
                AttackerPose.Stagger=>21*Mathf.Exp(-poseAge*3.2f),
                AttackerPose.Carry=>8,
                _=>tipWave*4
            };
            result.jaw=Quaternion.Euler(jawAngle,0,0);
            result.tipWave=tipWave;
            return result;
        }
    }
}
