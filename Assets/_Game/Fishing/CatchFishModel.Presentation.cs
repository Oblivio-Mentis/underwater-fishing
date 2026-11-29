using UnityEngine;

namespace Raid
{
    public sealed partial class CatchFishModel
    {
        CreaturePresentationProfile presentation;
        FishBehaviour currentPhase;
        float phaseAt, beat, gesture, finSpread, curl, headPitch, bodyRoll, mortalityAt;
        bool dead, hasBeat;
        public bool IsDead => dead;

        // For handheld fish the parent already supplies the carrying orientation.
        public FishBehaviour CargoPhase { get; set; } = FishBehaviour.Carried;

        public void SetDead()
        {
            if (dead) return;
            dead=true;
            mortalityAt=Time.time;
            enabled=true;
        }

        public void PreviewPose(FishBehaviour behaviour,float seconds,bool passive=false)
        {
            float frequency=Cadence(behaviour)*(presentation?presentation.strokeFrequency:1);
            Articulate(behaviour,seconds,seconds*frequency,0,.45f,0,1,passive);
            transform.localRotation=Quaternion.Euler(headPitch,0,bodyRoll);
        }

        static float Cadence(FishBehaviour state) => state switch
        {
            FishBehaviour.Hover => 2.55f, FishBehaviour.Forage => 4.7f, FishBehaviour.Alert => 3.0f,
            FishBehaviour.Flee => 14.3f, FishBehaviour.Recover => 5.5f, FishBehaviour.HookShock => 8.5f,
            FishBehaviour.Lateral => 8.3f, FishBehaviour.SurgeWindup => 4.1f, FishBehaviour.Surge => 12.5f,
            FishBehaviour.Weakened => 3.3f, FishBehaviour.LastEscape => 13.7f, FishBehaviour.Carried => 7.7f,
            _ => 6.1f
        };

        void AnimatePresentation(FishBehaviour state,float clock,float offset,float dt,float tension,float steering)
        {
            if (state!=currentPhase || !hasBeat) { phaseAt=clock; currentPhase=state; }
            float frequency=Cadence(state)*(presentation?presentation.strokeFrequency:1);
            if (!hasBeat) { beat=clock*frequency+offset; hasBeat=true; }
            else beat=Mathf.Repeat(beat+dt*frequency*(1+.16f*speedWeight),Mathf.PI*2*260);
            float blend=1-Mathf.Exp(-dt*3/(presentation?presentation.transitionSeconds:.18f));
            Articulate(state,dead?Time.time-mortalityAt:Mathf.Max(0,clock-phaseAt),beat,offset,tension,steering,blend,dead);
        }

        void Articulate(FishBehaviour state,float age,float beatPhase,float seed,float tension,float steering,float blend,bool passive)
        {
            // Envelopes separate preparatory flexion, power stroke and recovery. Tension braces the shoulder.
            float sign=Mathf.Sin(seed+1.1f)<0?-1:1;
            float stroke=Mathf.Sin(beatPhase), envelope=1, lateral=0, spread=.5f, pitch=0, roll=0;
            float agePulse=Mathf.Repeat(age,1.72f), breath=Mathf.Sin(age*2.4f+seed);
            switch (state)
            {
                case FishBehaviour.Cruise: envelope=.52f+.13f*Mathf.Cos(beatPhase*.23f); roll=stroke*1.8f; break;
                case FishBehaviour.Hover: envelope=.11f; spread=1.35f; pitch=breath*1.1f; break;
                case FishBehaviour.Forage: envelope=.32f; spread=.94f; pitch=7f+breath*5f; lateral=.038f*Mathf.Sin(age*2.1f); break;
                case FishBehaviour.Alert: envelope=.075f; spread=1.28f; lateral=sign*.10f*Mathf.Exp(-age*2.8f); pitch=-3; break;
                case FishBehaviour.Flee: envelope=1.35f; spread=.21f; lateral=sign*.22f*Mathf.Exp(-age*3.9f); roll=stroke*4; break;
                case FishBehaviour.Recover: envelope=.50f+.5f*Mathf.Exp(-age*1.7f); spread=.78f; break;
                case FishBehaviour.HookShock:
                    float shock=Mathf.Exp(-age*4.4f);
                    envelope=.31f+shock; lateral=sign*.39f*shock; pitch=-shock*9; roll=sign*shock*13;
                    spread=1.39f; break;
                case FishBehaviour.Lateral:
                    float pull=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.28f,.69f,Mathf.Sin(beatPhase*.41f)));
                    envelope=.31f+pull*1.14f; lateral=.21f*pull*Mathf.Sin(beatPhase*.53f); spread=.67f+pull*.53f;
                    roll=stroke*pull*10; break;
                case FishBehaviour.SurgeWindup:
                    float load=.32f+.68f*(1-Mathf.Exp(-age*3.7f)); envelope=.16f;
                    lateral=sign*.43f*load; spread=1.35f; roll=sign*8*load; pitch=-3; break;
                case FishBehaviour.Surge:
                    envelope=1.65f; lateral=sign*.35f*Mathf.Exp(-age*8f)*Mathf.Cos(age*11);
                    spread=.12f; pitch=-4f*Mathf.Exp(-age*3); roll=stroke*5; break;
                case FishBehaviour.Weakened:
                    envelope=.09f+.49f*Mathf.Pow(Mathf.Max(0,Mathf.Cos(beatPhase*.53f)),5);
                    spread=1.15f; roll=sign*7+breath*2; pitch=2; break;
                case FishBehaviour.LastEscape:
                    float kick=Mathf.Clamp01(1-agePulse/.99f);
                    envelope=.34f+1.32f*kick; lateral=sign*.27f*kick*Mathf.Cos(beatPhase*.5f); roll=stroke*kick*12; break;
                case FishBehaviour.Carried:
                    float flop=Mathf.Pow(Mathf.Max(0,Mathf.Cos(age*2.65f+seed)),3);
                    envelope=.08f+1.14f*flop; lateral=sign*.27f*flop; spread=.86f; roll=flop*stroke*8; break;
            }
            if (passive)
            {
                float decay=Mathf.Exp(-Mathf.Max(0,age)*2.7f);
                envelope=.20f*decay; lateral=.079f*sign+.062f*decay*Mathf.Cos(age*3);
                spread=.075f; pitch=1.4f*decay; roll=2.6f*decay*sign;
                beatPhase=seed+age*1.7f;
            }
            float brace=state>=FishBehaviour.HookShock && state<=FishBehaviour.LastEscape?Mathf.Clamp01(tension):0;
            wavePhase=beatPhase;
            float range=(ray?.135f:.151f)*(presentation?presentation.spineAmplitude:1);
            waveAmplitude=Mathf.Lerp(waveAmplitude,range*envelope*(1-.22f*brace),blend);
            curl=Mathf.Lerp(curl,lateral*(ray?.56f:1)*(1-.28f*brace),blend);
            bendCurve=Mathf.Lerp(bendCurve,steering,blend);
            finSpread=Mathf.Lerp(finSpread,spread*(presentation?presentation.finAction:1),blend);
            headPitch=Mathf.Lerp(headPitch,pitch,blend);
            bodyRoll=Mathf.Lerp(bodyRoll,roll*(presentation?presentation.banking:1),blend);
            gesture=passive?0:Mathf.Lerp(gesture,(.32f+.68f*spread)*(1-.52f*brace),blend);
            ScoreStroke(state,age,seed,tension,blend,passive);
            DeformSpine();
            float lag=presentation?presentation.tailLag:.9f;
            float flick=Mathf.Sin(beatPhase-lag)*envelope*(presentation?presentation.tailAmplitude:1);
            tail.localRotation=tailFrame*Quaternion.Euler(ray?flick*12:0,flick*(ray?8:21)+caudalFlick*strokeBlend,0);
            if(importedRig)importedRig.PoseCatch(this,tail);
        }

        // Both visual anchors and mesh vertices pass through this same mapping.
        public Vector3 SkinDirection(Vector3 local,Vector3 direction) =>
            (Displace(local+direction*.007f)-Displace(local))/.007f;
    }
}