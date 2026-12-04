using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        static float PredatorPump(AttackerSnapshot actor,double clock)
        {
            float frequency=actor.kind==DefenseSpecies.Abductor?.98f:1.53f;
            float cycle=Mathf.Repeat((float)(clock%2000)*frequency+actor.id*.371f,1);
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.27f,cycle))*
                (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.27f,.65f,cycle)));
        }

        void PresentPredatorStroke(AttackerSnapshot actor,VisibleAttacker view,float pace,float age,float compression,bool pinned)
        {
            view.previousJet=view.jet;
            view.jet=PredatorPump(actor,DefenseClock);
            float wave=CatchFishModel.SwimWave(view.phase,.85f,view.stroke);
            float tip=CatchFishModel.SwimWave(view.phase,1,view.stroke);
            float fin=Mathf.Sin(view.phase*1.08f-.8f)*view.stroke;
            float lateral=actor.kind switch {DefenseSpecies.Rammer=>.73f,DefenseSpecies.Thief=>1.16f,
                DefenseSpecies.Stalker=>1.12f,_=>.58f};
            float taper=1+compression*.58f, length=1-compression;
            float crawl=Mathf.Lerp(.34f,1,pace);
            float loaded=actor.pose switch {
                AttackerPose.Windup=>Mathf.SmoothStep(0,1,age/.55f),
                AttackerPose.Strike or AttackerPose.Tongue=>Mathf.Exp(-age*13),
                _=>0
            };
            float side=(actor.id&1)==0?1:-1;
            float brace=0;
            if(actor.kind==DefenseSpecies.Abductor)
            {
                float power=Mathf.Lerp(.30f,1,pace);
                taper=1+Mathf.Lerp(.29f,-.19f,view.jet)*power;
                length=1+Mathf.Lerp(-.115f,.25f,view.jet)*power;
                taper=Mathf.Lerp(taper,1.18f,loaded);
                length=Mathf.Lerp(length,.84f,loaded);
                wave*=.28f;tip*=.24f;
                fin=Mathf.Lerp(.85f,-.58f,view.jet)*power;
            }
            else if(actor.kind==DefenseSpecies.Remora)
            {
                float squeeze=.74f*view.jet+.26f*Mathf.SmoothStep(0,1,view.jet);
                if(actor.pose==AttackerPose.Windup)squeeze=.15f;
                if(actor.pose==AttackerPose.Strike)squeeze=Mathf.Lerp(.95f,.48f,Mathf.Clamp01(age/.55f));
                length=1+Mathf.Lerp(-.24f,.34f,squeeze)*crawl;
                taper=1+Mathf.Lerp(.24f,-.17f,squeeze)*crawl;
                length=Mathf.Lerp(length,.75f,loaded);
                taper=Mathf.Lerp(taper,1.22f,loaded);
                wave=Mathf.Lerp(wave,.82f*side,loaded);
                tip=Mathf.Lerp(tip,-.63f*side,loaded);
                if(pinned)
                {
                    length=taper=1;
                    wave*=.15f;tip*=.13f;fin*=.18f;
                }
            }
            else
            {
                // Rammer braces its pectorals square. The flank hunters gather the
                // tail to one side and release it as they drive their open jaw forward.
                bool ram=actor.kind==DefenseSpecies.Rammer;
                float bend=ram?.21f:actor.kind==DefenseSpecies.Thief?.91f:.67f;
                wave=Mathf.Lerp(wave,side*bend,loaded);
                tip=Mathf.Lerp(tip,-side*bend*.66f,loaded);
                fin*=1-loaded;
                brace=loaded*(ram?29:14);
            }
            float turn=pinned?0:view.turn;
            if(view.body)
            {
                view.body.localScale=Vector3.Scale(view.bodyRest,new Vector3(taper,taper,length));
                view.body.localRotation=view.bodyRotation*Quaternion.Euler(2*fin,tip*6*lateral,pinned?0:fin*5);
                float mantleOffset=actor.kind==DefenseSpecies.Abductor?-.40f:actor.kind==DefenseSpecies.Remora?-.50f:0;
                view.body.localPosition=view.bodyOrigin+Vector3.forward*((length-1)*mantleOffset);
            }
            if(view.tail)
            {
                view.tail.localPosition=view.tailOrigin+new Vector3(wave*.19f*lateral,0,view.tailOrigin.z*(length-1));
                view.tail.localRotation=view.tailRest*Quaternion.Euler(8*tip,wave*53*lateral+turn*.37f,7*fin);
            }
            if(view.tip)
            {
                view.tip.localPosition=view.tipOrigin*length;
                view.tip.localRotation=view.tipRest*Quaternion.Euler(7*fin,tip*46*lateral-wave*11,0);
            }
            float flap=actor.kind==DefenseSpecies.Abductor?24:45;
            if(view.left)view.left.localRotation=view.leftRest*Quaternion.Euler(11*fin,turn*.23f,-fin*flap-brace);
            if(view.right)view.right.localRotation=view.rightRest*Quaternion.Euler(11*fin,-turn*.23f,fin*flap+brace);
        }

        static void PresentPredatorJaw(AttackerSnapshot actor,VisibleAttacker view,float age,float bite,bool carrying)
        {
            if(!view.jaw || actor.kind==DefenseSpecies.Abductor)return;
            float closed=actor.kind switch {
                DefenseSpecies.Stalker=>-38,DefenseSpecies.Thief=>-24,DefenseSpecies.Rammer=>-15,_=>-8
            };
            float open=actor.pose switch {
                AttackerPose.Windup=>Mathf.SmoothStep(.12f,.92f,Mathf.InverseLerp(.02f,.55f,age)),
                AttackerPose.Strike=>Mathf.Lerp(1,.71f,Mathf.Clamp01(age/.65f)),
                AttackerPose.Snatch=>Mathf.Sin(Mathf.PI*Mathf.Clamp01(bite)),
                AttackerPose.Retreat=>.71f*Mathf.Exp(-age*11),
                AttackerPose.Fight when actor.kind==DefenseSpecies.Stalker=>.24f+.26f*(.5f+.5f*Mathf.Sin(view.phase)),
                AttackerPose.Latch=>.18f,
                _=>.035f+.055f*(.5f+.5f*Mathf.Sin(view.phase*.8f))
            };
            if(carrying)open=Mathf.Max(open,.41f);
            if(actor.kind==DefenseSpecies.Thief && actor.victim>=0)open=Mathf.Max(open,.64f);
            if(actor.kind==DefenseSpecies.Remora && (actor.shieldAttached || actor.victim>=0))open=.18f;
            float gape=actor.kind==DefenseSpecies.Stalker?34:24;
            view.jawAngle=Mathf.Lerp(view.jawAngle,Mathf.Lerp(closed,gape,open),1-Mathf.Exp(-Time.deltaTime*24));
            view.jaw.localRotation=view.jawRest*Quaternion.Euler(view.jawAngle,0,0);
        }
    }
}
