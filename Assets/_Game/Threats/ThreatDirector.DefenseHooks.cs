using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        static FishFightProfile predatorFightProfile;
        const float PredatorHandReach=1.15f;

        internal bool HookDefense(HarpoonTool tool,RaycastHit hit,out HarpoonContact contact)
        {
            contact=default;
            if(!IsServerInitialized || !hit.collider || !tool || tool.HasDefenseLine || tool.Motor.IsTrapped)return false;
            foreach(var a in attackers)
            {
                if(hit.collider.transform!=a.collider.transform || a.hooks.Count>=4)continue;
                contact=HarpoonContact.FromHit(NetworkObject,a.collider.transform,false,hit,tool.Motor.AimDirection);
                contact.defenseId=a.data.id;
                float distance=Vector3.Distance(tool.FishingAnchor,hit.point);
                if(a.hooks.Count==0)
                {
                    if(!predatorFightProfile)predatorFightProfile=Resources.Load<FishFightProfile>("ExpeditionDefenseFight");
                    var profile=predatorFightProfile?predatorFightProfile:tool.tuning.FightProfile("Needlefish");
                    a.fight=new FishFightBrain(profile,unchecked((a.data.ocean?depthTier:Defense.seed)*397^a.data.id));
                    a.data.fightPhase=a.data.victim<0?FishBehaviour.HookShock:FishBehaviour.None;
                    a.data.fightAt=DefenseClock;
                    a.counterAt=DefenseClock+2.25f+a.data.id%4*.42f;
                }
                else a.fight.Shock();
                a.hooks.Add(new DefenseHook{tool=tool,contact=contact,line=new FishingLine(distance),tension=.1f});
                if(a.data.victim<0)a.target=null;
                a.data.impactOffset=Quaternion.Inverse(Quaternion.LookRotation(a.data.forward))*(hit.point-a.data.position);
                tool.AttachDefenseLine(a.data.id);
                tool.UpdateFishingLine(distance,.1f);
                if(!a.data.ocean){var s=state.Value;s.WaveHits++;state.Value=s;}
                return true;
            }
            return false;
        }

        internal void ReleaseDefenseHook(HarpoonTool tool)
        {
            foreach(var a in attackers)
            {
                int index=a.hooks.FindIndex(x=>x.tool==tool);
                if(index<0)continue;
                a.hooks.RemoveAt(index);
                tool.ClearDefenseLine();
                if(a.hooks.Count==0)OnDefenseEscape(a,tool.Motor);
                return;
            }
            tool.ClearDefenseLine();
        }

        void ClearHooks(DefenseAttacker a,bool escaped)
        {
            var victim=a.hooks.Count>0 && a.hooks[0].tool?a.hooks[0].tool.Motor:null;
            foreach(var hook in a.hooks)if(hook.tool)hook.tool.ClearDefenseLine();
            a.hooks.Clear();
            if(escaped)OnDefenseEscape(a,victim);
        }

        void OnDefenseEscape(DefenseAttacker a,DiverMotor diver)
        {
            a.progress*=.56f;
            a.data.remoraPull=Vector3.zero;
            a.data.remoraPullOwner=-1;
            a.data.remoraPeel=0;
            a.data.fightPhase=FishBehaviour.None;
            a.data.effort=0;
            a.fight=null;
            a.hookCounter=false;
            a.hookCounterTarget=null;
            if(a.data.victim>=0)
            {
                if(a.data.ocean && a.data.kind==DefenseSpecies.Remora)
                {SetPose(a,AttackerPose.Latch,0);return;}
                SetPose(a,AttackerPose.Carry,Mathf.Max(0,(float)(a.captureUntil-DefenseClock)));
                return;
            }
            if(a.data.ocean)
            {
                if(a.oceanCatch.id==0)RetreatIntoOcean(a);
                return;
            }
            if(Defense.phase!=DefensePhase.Assault){SetPose(a,AttackerPose.Carry,0);return;}
            if(a.attached && a.data.kind==DefenseSpecies.Remora)
            {
                SetPose(a,AttackerPose.Latch,0);
                return;
            }
            a.counter=EligibleVictim(diver) && raidRandom.NextDouble()<a.card.counterChance;
            a.target=a.counter?diver:null;
            SetPose(a,AttackerPose.Approach,0);
        }

        bool TickDefenseHooks(int index,DefenseAttacker a,float dt)
        {
            DiverMotor escapedFrom=null;
            bool rescuing=a.data.victim>=0;
            bool faceLatch=rescuing && a.data.ocean && a.data.kind==DefenseSpecies.Remora;
            bool planted=a.attached || faceLatch;
            if(a.attached && a.latchTick>=.32f)
            {HitField(a.card.shieldDamage*a.latchTick*a.combatScale*.68f,a.goal);a.latchTick=0;}
            if(a.attached)a.latchTick+=dt;

            float nearest=float.MaxValue, range=0;
            bool windingInput=false, obstructed=false, assisted=false;
            for(int j=a.hooks.Count-1;j>=0;j--)
            {
                var hook=a.hooks[j];
                var tool=hook.tool;
                if(!tool || !tool.IsServerInitialized || !tool.HarpoonInHands || tool.Motor.IsHelpless || tool.Motor.IsTrapped)
                {
                    if(tool){escapedFrom=tool.Motor;tool.ClearDefenseLine();}
                    a.hooks.RemoveAt(j);continue;
                }
                var position=tool.FishingAnchor;
                Vector3 attachment=a.collider.transform.TransformPoint(hook.contact.localPoint);
                hook.anchor=planted?DefenseLineAnchor(a,attachment):attachment;
                // Stretch follows the loaded line. Measuring load against the moving skin
                // lets the effect shorten its own line and switch itself off every other tick.
                hook.distance=Vector3.Distance(attachment,position);
                bool clear=ClearDefenseLine(position,hook.anchor,faceLatch?a.target:null);
                hook.obstructed=clear?0:hook.obstructed+dt;
                if(hook.distance>tool.tuning.maxRange+defenseTuning.harpoonRangeMargin || hook.obstructed>.7f)
                {
                    escapedFrom=tool.Motor;tool.ClearDefenseLine();a.hooks.RemoveAt(j);continue;
                }
                nearest=Mathf.Min(nearest,hook.distance);
                range=Mathf.Max(range,tool.tuning.maxRange);
                windingInput|=tool.Reeling && clear;
                obstructed|=!clear;
                assisted|=tool.IsAssisted;
            }
            if(a.hooks.Count==0)
            {
                OnDefenseEscape(a,escapedFrom);
                return true;
            }

            if(a.data.kind==DefenseSpecies.Rammer && TickHookedRam(a,dt))return true;

            float needed=FightWork(a);
            var brain=a.fight;
            float surge=0;
            if(!rescuing)
            {
                brain.Tick(new FishFightInput {
                    Dt=dt, Stamina01=1-Mathf.Clamp01(a.progress/needed),
                    Distance01=Mathf.Clamp01(nearest/Mathf.Max(1,range)),
                    Hooks=a.hooks.Count, Coordinated=assisted || a.hooks.Count>1,
                    Obstructed=obstructed, Reeling=windingInput, NearHand=nearest<=PredatorHandReach,
                    Exhausted=a.progress>=needed
                });
                a.data.fightPhase=brain.CurrentPhase;
                if(brain.PhaseChanged)a.data.fightAt=DefenseClock;
                surge=brain.TugStrength;
                if(brain.SurgeStarted)a.data.fightTug++;
            }
            else a.data.fightPhase=FishBehaviour.None;
            a.data.effort=surge;
            if(a.data.pose!=AttackerPose.Fight)SetPose(a,AttackerPose.Fight,0);

            DefenseHook strongest=null, stretchHook=null;
            float totalWinding=0;
            int engaged=0;
            Vector3 pull=Vector3.zero;
            var world=RaidWorld.Instance;
            for(int j=a.hooks.Count-1;j>=0;j--)
            {
                var hook=a.hooks[j];
                var tool=hook.tool;
                float cable=1+world.SkillFactor(tool.Motor,SkillLine.Cable);
                float teamwork=(a.hooks.Count>1 || tool.IsAssisted)?1.28f+world.SkillFactor(tool.Motor,SkillLine.SyncPull):1;
                float jawLoad=planted?1.27f:1;
                float reel=Mathf.Clamp(tool.ReelMultiplier,.5f,2.2f);
                float reelSpeed=tool.tuning.reelSpeed*1.58f*reel*teamwork;
                bool winding=tool.Reeling && hook.obstructed<=0 && hook.line.Loaded(hook.distance,tool.tuning.slackAllowance);
                if(!winding)
                {
                    if(tool.Reeling && hook.obstructed<=0)hook.line.TakeUpSlack(hook.distance,reelSpeed,dt);
                    else hook.line.Slip(hook.distance);
                }
                float resistance=rescuing?.065f:brain.Weakened?.055f:.13f+1.03f*surge;
                hook.tension=Mathf.Clamp01(hook.tension+(winding
                    ? resistance*jawLoad*a.combatScale*dt/(cable*teamwork)
                    : -tool.tuning.tensionRelease*dt));
                if(hook.tension>=1 && tool.TryStabilizeDeepLine())hook.tension=.58f;
                if(hook.tension>=1)
                {escapedFrom=tool.Motor;tool.ClearDefenseLine();a.hooks.RemoveAt(j);continue;}
                Vector3 lineDirection=(tool.FishingAnchor-hook.anchor).normalized;
                if(planted && hook.obstructed<=0 && (stretchHook==null ||
                    tool.Reeling && !stretchHook.tool.Reeling || tool.Reeling==stretchHook.tool.Reeling && hook.distance<stretchHook.distance))
                    stretchHook=hook;
                if(a.data.kind==DefenseSpecies.Rammer && !brain.Weakened && hook.obstructed<=0 &&
                    hook.line.Loaded(hook.distance,tool.tuning.slackAllowance+.25f))
                {
                    float damp=Mathf.Clamp(world.SkillFactor(tool.Motor,SkillLine.Damper),0,.65f);
                    float heave=Mathf.Lerp(.21f,1,Mathf.Max(surge,brain.Surging?.64f:0));
                    tool.Motor.ApplyTetherMotion(-lineDirection*dt*heave*defenseTuning.rammedLineTow*(1-damp)*(tool.IsAssisted?.44f:1));
                }
                if(!winding){tool.UpdateFishingLine(hook.line.PaidOut,hook.tension);continue;}
                hook.line.Wind(hook.distance,tool.tuning.slackAllowance,reelSpeed,dt);
                tool.UpdateFishingLine(hook.line.PaidOut,hook.tension);
                if(surge>.1f && a.data.kind==DefenseSpecies.Abductor)
                {
                    float damp=Mathf.Clamp(world.SkillFactor(tool.Motor,SkillLine.Damper),0,.65f);
                    tool.Motor.ApplyTetherMotion(-lineDirection*dt*surge*(1-damp)*(tool.IsAssisted?1.2f:2.35f));
                }
                float strength=reel*teamwork*(1+world.SkillFactor(tool.Motor,SkillLine.Tip)*.55f);
                totalWinding+=strength;
                pull+=lineDirection*strength;
                engaged++;
                if(strongest==null || hook.distance<strongest.distance)strongest=hook;
            }
            if(a.hooks.Count==0)
            {
                OnDefenseEscape(a,escapedFrom);
                return true;
            }
            if(planted)UpdateRemoraPull(a,stretchHook,faceLatch? a.rescuePull/needed : a.progress/needed,dt);
            if(strongest==null)
            {
                if(!a.attached && !rescuing && !brain.Weakened)SwimAgainstLine(a,a.hooks[0],brain,0,dt);
                return true;
            }
            float agreement=Mathf.Clamp01(pull.magnitude/Mathf.Max(.01f,totalWinding));
            float combined=(engaged<=1?totalWinding:Mathf.Min(totalWinding,2.7f))*Mathf.Lerp(.66f,1,agreement);
            if(rescuing)
            {
                a.rescuePull+=dt*combined;
                if(a.rescuePull<(faceLatch?needed:defenseTuning.rescuePullSeconds))return true;
                a.target?.PresentRaidReleasePose();
                if(faceLatch)
                {
                    TearRemora(a);
                    RemoveAttacker(index,true,false,strongest.tool);
                    return true;
                }
                ReleaseVictim(a);
                if(a.data.ocean && a.data.kind==DefenseSpecies.Thief)
                {
                    ClearHooks(a,false);
                    RetreatIntoOcean(a);
                    return true;
                }
            }
            a.progress+=dt*combined*Mathf.Lerp(1,.71f,surge);
            if(!a.attached)SwimAgainstLine(a,strongest,brain,combined,dt);
            if(a.progress<needed)return true;
            if(!a.attached)
            {
                if(brain.Surging)return true;
                // With two divers, the near flank may be at the second diver's hand.
                // The embedded barb can be on the other side of a large rammer.
                if(!CanLandPredator(a,strongest))
                {
                    strongest=null;
                    foreach(var hook in a.hooks)
                        if(CanLandPredator(a,hook)){strongest=hook;break;}
                    if(strongest==null)return true;
                }
            }
            RepelSortie(a);
            if(a.attached)TearRemora(a);
            RemoveAttacker(index,true,false,strongest.tool);
            return true;
        }

        bool CanLandPredator(DefenseAttacker a,DefenseHook hook)
        {
            if(!hook.tool.Reeling || hook.obstructed>0)return false;
            float reach=Mathf.Max(PredatorHandReach,hook.tool.tuning.captureRange);
            var hand=hook.tool.FishingAnchor;
            foreach(var shape in a.hitShapes)
            {
                var grip=shape.ClosestPoint(hand);
                if(hook.line.AtHand(Vector3.Distance(grip,hand),reach,.48f) && ClearDefenseLine(hand,grip,hook.tool.Motor))return true;
            }
            return false;
        }

        bool TickHookedRam(DefenseAttacker a,float dt)
        {
            double now=DefenseClock;
            if(!a.hookCounter)
            {
                if(now<a.counterAt || a.fight.Weakened || a.progress>=FightWork(a)*.88f)return false;
                a.counterAt=now+.75f;
                foreach(var hook in a.hooks)
                {
                    var diver=hook.tool.Motor;
                    Vector3 chest=CaptiveChest(diver);
                    if(hook.distance<3.6f || hook.distance>13 || hook.obstructed>0 || !EligibleVictim(diver) ||
                        !DefensePathClear(a.data.position,chest,diver))continue;
                    a.hookCounter=true;
                    a.hookCounterTarget=diver;
                    a.goal=chest;
                    SetPose(a,AttackerPose.Windup,1.05f);
                    return true;
                }
                return false;
            }

            if(a.data.pose==AttackerPose.Windup)
            {
                if(a.hookCounterTarget && a.until-now>.44)a.goal=CaptiveChest(a.hookCounterTarget);
                PrepareAttackStroke(a,a.goal,dt);
                if(now<a.until)return true;
                var course=(a.goal-a.data.position).normalized;
                if(course.sqrMagnitude<.01f)course=a.data.forward;
                SetAttackerPosition(a,a.data.position,course);
                a.goal+=course*11;
                SetPose(a,AttackerPose.Strike,1.65f);
            }

            if(now<a.until && AdvanceRam(a,defenseTuning.oceanRamSpeed,dt,out var previous,out float span))
            {
                for(int i=a.hooks.Count-1;i>=0;i--)
                {
                    var tool=a.hooks[i].tool;
                    var diver=tool.Motor;
                    if(!EligibleVictim(diver) || a.ramVictims.Contains(diver) || !RamTouches(a,diver,previous,span))continue;
                    LandRam(a,diver);
                    tool.ClearDefenseLine();
                    a.hooks.RemoveAt(i);
                }
                if(a.hooks.Count==0)
                {
                    OnDefenseEscape(a,a.hookCounterTarget);
                    a.goal=a.data.position+a.data.forward*11;
                    SetPose(a,AttackerPose.Retreat,2.4f);
                    return true;
                }
                return true;
            }

            a.hookCounter=false;
            a.hookCounterTarget=null;
            a.counterAt=now+4.3f+a.data.id%4*.6f;
            SetPose(a,AttackerPose.Fight,0);
            return false;
        }

        void UpdateRemoraPull(DefenseAttacker a,DefenseHook hook,float progress,float dt)
        {
            a.data.remoraPullOwner=hook!=null?hook.tool.Motor.OwnerId:-1;
            float peel=0;
            if(hook!=null && hook.tool.Reeling && hook.line.Loaded(hook.distance,hook.tool.tuning.slackAllowance))
                peel=Mathf.Clamp01(.16f+.48f*hook.tension+.53f*progress);
            a.data.remoraPeel=Mathf.MoveTowards(a.data.remoraPeel,peel,dt*(peel>a.data.remoraPeel?2.9f:2.15f));
            if(hook!=null)
            {
                var grip=hook.contact.localPoint;
                a.data.remoraGrip=grip;
                var attachment=a.collider.transform.TransformPoint(a.data.remoraGrip);
                bool taut=hook.line.Loaded(hook.distance,hook.tool.tuning.slackAllowance+.24f);
                float load=hook.tool.Reeling?(taut?.91f:.64f):.18f;
                float strain=Mathf.Clamp01(load+.24f*hook.tension+.73f*Mathf.Clamp01(progress));
                var jaw=a.collider.transform.TransformPoint(ShieldSnout(a.data.kind));
                var stretch=RemoraStretch.PullToward(jaw,attachment,hook.tool.FishingAnchor,defenseTuning.remoraStretchMetres);
                float span=stretch.magnitude;
                float desired=Mathf.Min(span,defenseTuning.remoraStretchMetres*strain);
                float current=a.data.remoraPull.magnitude;
                float extension=Mathf.Min(span,Mathf.Lerp(current,desired,1-Mathf.Exp(-dt*(desired>current?13:3.6f))));
                a.data.remoraPull=stretch.normalized*extension;
                return;
            }
            a.data.remoraPull*=Mathf.Exp(-dt*4.3f);
        }

        static Vector3 DefenseLineAnchor(DefenseAttacker a,Vector3 point)
        {
            if(a.data.remoraPull.sqrMagnitude<.00001f)return point;
            var surface=a.collider.transform;
            return RemoraStretch.Between(surface.TransformPoint(ShieldSnout(a.data.kind)),
                surface.TransformPoint(a.data.remoraGrip),a.data.remoraPull).Point(point);
        }

        void SwimAgainstLine(DefenseAttacker a,DefenseHook hook,FishFightBrain brain,float winding,float dt)
        {
            var tool=hook.tool;
            Vector3 eye=tool.FishingAnchor;
            Vector3 away=(hook.anchor-eye).normalized;
            if(away.sqrMagnitude<.01f)away=a.data.forward;
            Vector3 side=Vector3.Cross(Vector3.up,away).normalized;
            Vector3 climb=Vector3.Cross(away,side);
            float sway=brain.Lateral*brain.Profile.lateralStrength;
            Vector3 motion=(side+climb*.30f)*sway*dt;
            if(brain.Surging || winding<=0)
            {
                float escape=Mathf.Lerp(.62f,a.data.kind==DefenseSpecies.Rammer?12.2f:Mathf.Min(7.4f,a.card.burstSpeed*.70f),brain.TugStrength);
                if(winding>0)
                    escape=Mathf.Min(escape,Mathf.Max(0,hook.line.PaidOut+.36f-hook.distance)/Mathf.Max(.001f,dt));
                motion+=away*(escape*dt);
            }
            else
            {
                float excess=Mathf.Max(0,hook.distance-hook.line.PaidOut);
                float maxStep=Mathf.Min(tool.tuning.reelSpeed*winding*1.48f,7.5f)*dt;
                motion-=away*Mathf.Min(excess,maxStep);
                float length=Mathf.Max(hook.distance,hook.line.PaidOut+tool.tuning.slackAllowance);
                motion=Vector3.ClampMagnitude(hook.anchor+motion-eye,length)+eye-hook.anchor;
                float minBodyGap=.76f*a.data.scale;
                if(Vector3.Distance(a.data.position+motion,eye)<minBodyGap)
                    motion=Vector3.ProjectOnPlane(motion,(a.data.position-eye).normalized);
            }
            if(motion.sqrMagnitude<.00001f)return;
            var before=a.data.position;
            var heading=motion.normalized;
            float distance=motion.magnitude;
            if(DefenseObstacle(before,heading,distance+.033f,tool.Motor,out var surface))
                distance=Mathf.Max(0,surface.distance-.033f);
            var candidate=before+heading*distance;
            var intent=winding>0 && !brain.Surging?(away+side*(sway*.29f)).normalized:heading;
            var facing=Vector3.RotateTowards(a.data.forward,intent,(brain.Surging?6.6f:4.2f)*dt,0).normalized;
            a.data.velocity=Vector3.zero;
            if(distance>.001f && !DefenseOccupied(candidate,tool.Motor))
            {
                bool moved=OutsideAttackEntry(a.data.kind,candidate,facing,a.data.scale) && SetAttackerPosition(a,candidate,facing);
                if(!moved && winding>0 && !brain.Surging && OutsideAttackEntry(a.data.kind,candidate,a.data.forward,a.data.scale))
                    moved=SetAttackerPosition(a,candidate,a.data.forward);
                if(moved)a.data.velocity=(candidate-before)/Mathf.Max(.001f,dt);
            }
            if(!brain.Weakened && (a.data.position-before).sqrMagnitude<motion.sqrMagnitude*.1f && DefenseClock>=a.nextFightDeflection)
            {
                brain.Deflect();
                a.nextFightDeflection=DefenseClock+.45f;
            }
        }

        static float FightWork(DefenseAttacker a) =>
            a.card.fightSeconds*Mathf.Lerp(.41f,.59f,Mathf.InverseLerp(.78f,1.34f,a.combatScale));
    }
}
