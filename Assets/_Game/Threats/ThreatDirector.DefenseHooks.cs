using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        static FishFightProfile predatorFightProfile, plantedFightProfile;
        const float PredatorHandReach=1.15f;

        internal bool HookDefense(HarpoonTool tool,RaycastHit hit,out HarpoonContact contact,out bool deflected)
        {
            contact=default;
            deflected=false;
            if(!IsServerInitialized || !hit.collider || !tool || tool.HasDefenseLine || tool.Motor.IsTrapped)return false;
            foreach(var a in attackers)
            {
                if(hit.collider.transform!=a.collider.transform)continue;
                if(a.data.kind==DefenseSpecies.Rammer && a.collider.transform.InverseTransformPoint(hit.point).z>.48f &&
                    Vector3.Dot(-tool.Motor.AimDirection,a.data.forward)>.55f && Vector3.Dot(hit.normal,a.data.forward)>.25f)
                {
                    deflected=true;
                    return true;
                }
                if(a.hooks.Count>=4)continue;
                a.fleeingOcean=a.ramTurning=false;
                a.orbitUntil=0;
                contact=HarpoonContact.FromHit(NetworkObject,a.collider.transform,false,hit,tool.Motor.AimDirection);
                contact.defenseId=a.data.id;
                float distance=Vector3.Distance(tool.FishingAnchor,hit.point);
                if(a.hooks.Count==0)
                {
                    bool planted=a.attached || a.data.victim>=0;
                    if(!plantedFightProfile)plantedFightProfile=Resources.Load<FishFightProfile>("ExpeditionDefenseFight");
                    if(!planted && !predatorFightProfile)predatorFightProfile=Resources.Load<FishFightProfile>("ExpeditionPredatorFight");
                    var profile=planted || !predatorFightProfile?plantedFightProfile:predatorFightProfile;
                    if(!profile)profile=tool.tuning.FightProfile("Needlefish");
                    a.lineRunHeading=Vector3.zero;
                    a.fight=new FishFightBrain(profile,unchecked((a.data.ocean?depthTier:Defense.seed)*397^a.data.id));
                    a.data.fightPhase=a.data.victim<0?FishBehaviour.HookShock:FishBehaviour.None;
                    a.data.fightAt=DefenseClock;
                    a.counterAt=DefenseClock+2.25f+a.data.id%4*.42f;
                }
                else if(!a.fight.SurgeWarning && !a.fight.Surging) a.fight.Shock();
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
            int workingLines=0;
            bool obstructed=false, assisted=false;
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
                if(tool.Reeling && clear && hook.line.Loaded(hook.distance,tool.tuning.slackAllowance))workingLines++;
                obstructed|=!clear;
                assisted|=tool.IsAssisted;
            }
            if(a.hooks.Count==0)
            {
                OnDefenseEscape(a,escapedFrom);
                return true;
            }

            float needed=FightWork(a);
            if(a.data.ocean && a.data.kind==DefenseSpecies.Rammer && a.data.pose==AttackerPose.Stagger && DefenseClock<a.until)return true;
            var brain=a.fight;
            float surge=0;
            if(!rescuing)
            {
                brain.Tick(new FishFightInput {
                    Dt=dt, Stamina01=1-Mathf.Clamp01(a.progress/needed),
                    Distance01=Mathf.Clamp01(nearest/Mathf.Max(1,range)),
                    Hooks=a.hooks.Count, Coordinated=assisted || (planted?a.hooks.Count:workingLines)>1,
                    Obstructed=obstructed, Reeling=workingLines>0, NearHand=nearest<=PredatorHandReach,
                    Exhausted=a.progress>=needed
                });
                a.data.fightPhase=brain.CurrentPhase;
                if(brain.PhaseChanged)a.data.fightAt=DefenseClock;
                surge=brain.TugStrength;
                if(brain.SurgeStarted)a.data.fightTug++;
            }
            else a.data.fightPhase=FishBehaviour.None;
            a.data.effort=surge;
            if(!a.hookCounter && a.data.pose!=AttackerPose.Fight)SetPose(a,AttackerPose.Fight,0);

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
                float teamwork=((planted?a.hooks.Count:workingLines)>1 || tool.IsAssisted)?1.28f+world.SkillFactor(tool.Motor,SkillLine.SyncPull):1;
                float jawLoad=planted?1.27f:1;
                float reel=Mathf.Clamp(tool.ReelMultiplier,.5f,2.2f);
                float reelSpeed=tool.tuning.reelSpeed*1.58f*reel*teamwork;
                bool winding=tool.Reeling && hook.obstructed<=0 && hook.line.Loaded(hook.distance,tool.tuning.slackAllowance);
                if(!winding)
                {
                    if(tool.Reeling && hook.obstructed<=0)hook.line.TakeUpSlack(hook.distance,reelSpeed,dt);
                    else hook.line.Slip(hook.distance);
                }
                float resistance=rescuing?.065f:planted?(brain.Weakened?.055f:.13f+1.03f*surge):
                    PredatorLineStroke.HoldingLoad(brain);
                hook.tension=Mathf.Clamp01(hook.tension+(winding
                    ? resistance*jawLoad*a.combatScale*dt/(cable*teamwork)
                    : -tool.tuning.tensionRelease*dt));
                if(hook.tension>=1 && tool.TryStabilizeDeepLine(out float reset))hook.tension=reset;
                if(hook.tension>=1)
                {escapedFrom=tool.Motor;tool.ClearDefenseLine();a.hooks.RemoveAt(j);continue;}
                Vector3 lineDirection=(tool.FishingAnchor-hook.anchor).normalized;
                if(planted && hook.obstructed<=0 && (stretchHook==null ||
                    tool.Reeling && !stretchHook.tool.Reeling || tool.Reeling==stretchHook.tool.Reeling && hook.distance<stretchHook.distance))
                    stretchHook=hook;
                if(!planted && !rescuing && !brain.Weakened && hook.obstructed<=0 && surge>.04f &&
                    hook.line.Loaded(hook.distance,tool.tuning.slackAllowance+.16f) && hook.distance>PredatorHandReach)
                {
                    float damp=Mathf.Clamp(world.SkillFactor(tool.Motor,SkillLine.Damper),0,.65f);
                    float tow=a.data.kind==DefenseSpecies.Rammer?defenseTuning.rammedLineTow*.54f:tool.tuning.tugSpeed;
                    float grip=tool.IsAssisted?tool.tuning.gripTugMultiplier:1;
                    tool.Motor.ApplyTetherMotion(-lineDirection*(dt*tow*surge*grip*(1-damp)*(winding?1f:.60f)));
                }
                if(!winding){tool.UpdateFishingLine(hook.line.PaidOut,hook.tension);continue;}
                // Under a running fish the drag clutch yields. The movement step below
                // pays out the actual displacement of each embedded barb.
                if(planted || rescuing || !brain.Surging)
                    hook.line.Wind(hook.distance,tool.tuning.slackAllowance,reelSpeed,dt);
                tool.UpdateFishingLine(hook.line.PaidOut,hook.tension);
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
            if(!planted && !rescuing && a.data.kind==DefenseSpecies.Rammer && TickHookedRam(a,dt))return true;
            if(!planted && !rescuing && brain.Surging && a.progress<needed*.75f)
                a.progress=Mathf.Min(needed*.75f,a.progress+dt*brain.TugStrength*brain.Profile.surgeFatigue*.32f);
            if(planted)UpdateRemoraPull(a,stretchHook,faceLatch? a.rescuePull/needed : a.progress/needed,dt);
            if(strongest==null)
            {
                if(!a.attached && !rescuing)
                {
                    if(brain.Weakened)a.data.velocity=Vector3.zero;
                    else SwimAgainstLine(a,a.hooks[0],brain,Vector3.zero,0,dt);
                }
                return true;
            }
            float agreement=Mathf.Clamp01(pull.magnitude/Mathf.Max(.01f,totalWinding));
            float combined=(engaged<=1?totalWinding:Mathf.Min(totalWinding,2.7f))*Mathf.Lerp(.66f,1,agreement);
            if(rescuing)
            {
                a.rescuePull+=dt*combined;
                if(a.rescuePull<(faceLatch?needed:defenseTuning.rescuePullSeconds))return true;
                if(faceLatch || a.data.ocean && a.data.kind==DefenseSpecies.Thief)
                    foreach(var hook in a.hooks)hook.tool?.ConfirmPredatorRescue();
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
            a.progress+=dt*combined*Mathf.Lerp(1,planted?.71f:.18f,surge);
            if(!a.attached)SwimAgainstLine(a,strongest,brain,pull.normalized,combined,dt);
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
            var brain=a.fight;
            if(!a.hookCounter)
            {
                if(now<a.counterAt || a.progress>=FightWork(a)*.78f || !a.data.ocean && !brain.SurgeWarning)return false;
                foreach(var hook in a.hooks)
                {
                    var diver=hook.tool.Motor;
                    Vector3 chest=CaptiveChest(diver);
                    if(!hook.tool.Reeling || hook.tension<(a.data.ocean?.14f:.48f) ||
                        hook.distance<(a.data.ocean?3f:4.2f) || hook.distance>(a.data.ocean?15f:13f) ||
                        hook.obstructed>0 || !EligibleVictim(diver,a.data.ocean) || !DefensePathClear(a.data.position,chest,diver))continue;
                    if(a.data.ocean)
                    {
                        a.counterAt=now+3;
                        if(oceanRandom.NextDouble()>=a.card.counterChance)return false;
                        WarnOceanPrey(a);
                    }
                    a.hookCounter=true;
                    a.hookCounterTarget=diver;
                    a.goal=chest;
                    SetPose(a,AttackerPose.Windup,a.data.ocean?Mathf.Max(.75f,a.card.windup):brain.Profile.windup.max);
                    break;
                }
                if(!a.hookCounter)return false;
            }

            if(a.data.pose==AttackerPose.Windup)
            {
                // The diver can give line during the telegraph or dodge across the locked course.
                bool braced=false;
                foreach(var hook in a.hooks)
                    if(hook.tool.Motor==a.hookCounterTarget && hook.tool.Reeling && hook.obstructed<=0)braced=true;
                if(!braced || !EligibleVictim(a.hookCounterTarget,a.data.ocean) || !a.data.ocean && !brain.Surging && !brain.SurgeWarning)
                    return EndHookedRam(a,now);
                if(a.data.ocean && a.until-now>.36)a.goal=CaptiveChest(a.hookCounterTarget);
                if(a.data.ocean?now<a.until:brain.SurgeWarning){PrepareAttackStroke(a,a.goal,dt);return true;}
                var course=(a.goal-a.data.position).normalized;
                if(course.sqrMagnitude<.01f)return EndHookedRam(a,now);
                if(!OutsideAttackEntry(a.data.kind,a.data.position,course,a.data.scale) ||
                    !SetAttackerPosition(a,a.data.position,course))return EndHookedRam(a,now);
                a.goal+=course*(a.data.ocean?defenseTuning.oceanRamRunout:3.5f);
                SetPose(a,AttackerPose.Strike,a.data.ocean?Vector3.Distance(a.data.position,a.goal)/defenseTuning.oceanRamSpeed+1:brain.Profile.surge.max);
            }

            if((a.data.ocean || brain.Surging) && now<a.until && (a.goal-a.data.position).sqrMagnitude>.16f)
            {
                if(!AdvanceRam(a,defenseTuning.oceanRamSpeed,dt,out var previous,out float span))
                {
                    EndHookedRam(a,now);
                    if(a.data.ocean){StopRamAtWall(a);return true;}
                    return false;
                }
                for(int i=a.hooks.Count-1;i>=0;i--)
                {
                    var tool=a.hooks[i].tool;
                    var diver=tool.Motor;
                    if(!EligibleVictim(diver,a.data.ocean) || a.ramVictims.Contains(diver) || !RamTouches(a,diver,previous,span))continue;
                    LandRam(a,diver);
                    tool.ClearDefenseLine();
                    a.hooks.RemoveAt(i);
                }
                if(a.hooks.Count==0)
                {
                    if(a.data.ocean)
                    {
                        a.target=a.hookCounterTarget;
                        a.hookCounterTarget=null;
                        a.hookCounter=false;
                        a.fight=null;
                        a.data.fightPhase=FishBehaviour.None;
                        a.data.effort=0;
                        return true; // Keep this strike's runout, hit set and deadline.
                    }
                    OnDefenseEscape(a,a.hookCounterTarget);
                    a.goal=a.data.position+a.data.forward*11;
                    SetPose(a,AttackerPose.Retreat,2.4f);
                    return true;
                }
                return true;
            }

            return EndHookedRam(a,now);
        }

        bool EndHookedRam(DefenseAttacker a,double now)
        {
            a.hookCounter=false;
            a.hookCounterTarget=null;
            a.counterAt=now+5f+a.data.id%4*.5f;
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

        void SwimAgainstLine(DefenseAttacker a,DefenseHook hook,FishFightBrain brain,Vector3 pull,float winding,float dt)
        {
            var tool=hook.tool;
            Vector3 eye=tool.FishingAnchor;
            Vector3 away=(hook.anchor-eye).normalized;
            if(away.sqrMagnitude<.01f)away=a.data.forward;
            Vector3 side=Vector3.Cross(Vector3.up,away);
            if(side.sqrMagnitude<.01f)side=Vector3.Cross(Vector3.forward,away);
            side.Normalize();
            var run=PredatorLineStroke.Course(away,side,a.card.runAngle,a.card.runElevation,
                brain.LateralSign,tool.tuning.maxRange-hook.distance);
            if(brain.SurgeWarning || brain.Surging)
            {
                // Follow through on the course the diver saw during the windup.
                // The embedded barb can rotate around the hand at very short range.
                a.lineRunHeading=a.lineRunHeading.sqrMagnitude<.01f?run:
                    Vector3.RotateTowards(a.lineRunHeading,run,dt*(brain.SurgeWarning?2.1f:.92f),0);
                run=a.lineRunHeading;
            }
            else a.lineRunHeading=Vector3.zero;
            var above=Vector3.Cross(away,side);
            float sway=brain.Lateral*brain.Profile.lateralStrength;
            Vector3 motion=(side+above*.16f)*sway*dt;
            Vector3 intent=brain.SurgeWarning || brain.Surging?run:(away+side*(sway*.8f)).normalized;
            if(brain.Surging)
            {
                var drive=Vector3.RotateTowards(a.data.forward,run,brain.Profile.turnRate*1.9f*dt,0);
                motion=drive*(PredatorLineStroke.Speed(brain,a.card.burstSpeed,winding>0)*dt);
            }
            else if(winding<=0)motion+=away*((brain.SurgeWarning?.10f:.48f)*dt);
            else
            {
                float excess=Mathf.Max(0,hook.distance-hook.line.PaidOut);
                float maxStep=Mathf.Min(tool.tuning.reelSpeed*winding*1.52f,7.5f)*dt;
                motion+=pull*Mathf.Min(excess,maxStep);
                if(brain.Weakened)
                {
                    // Guide a spent fish to the nearest winding diver. Two anglers
                    // on opposite sides can otherwise cancel the final handoff.
                    motion=-away*Mathf.Min(excess,maxStep);
                    intent=a.data.forward;
                }
            }
            var before=a.data.position;
            // Stop the near flank short of the diver while the reel winds the far barb in.
            if(winding>0 && !brain.Surging && (eye-before).sqrMagnitude<9*a.data.scale*a.data.scale)
            {
                var toward=(eye-before).normalized;
                float inward=Vector3.Dot(motion,toward);
                if(inward>0)
                {
                    float gap=float.MaxValue;
                    foreach(var shape in a.hitShapes)gap=Mathf.Min(gap,Vector3.Distance(eye,shape.ClosestPoint(eye)));
                    motion-=toward*Mathf.Max(0,inward-Mathf.Max(0,gap-.28f));
                }
            }
            float distance=motion.magnitude;
            var heading=distance>.0001f?motion/distance:a.data.forward;
            if(distance>.001f && DefenseObstacle(before,heading,distance+.033f,tool.Motor,out var surface))
                distance=Mathf.Max(0,surface.distance-.033f);
            var candidate=before+heading*distance;
            float turnRate=brain.Profile.turnRate*(brain.SurgeWarning?1.65f:brain.Surging?1.90f:1f);
            var facing=Vector3.RotateTowards(a.data.forward,intent,turnRate*dt,0).normalized;
            a.data.velocity=Vector3.zero;
            if(distance>.001f && !DefenseOccupied(candidate,tool.Motor))
            {
                bool moved=OutsideAttackEntry(a.data.kind,candidate,facing,a.data.scale) && SetAttackerPosition(a,candidate,facing);
                if(!moved && winding>0 && !brain.Surging && OutsideAttackEntry(a.data.kind,candidate,a.data.forward,a.data.scale))
                    moved=SetAttackerPosition(a,candidate,a.data.forward);
                if(moved)
                {
                    a.data.velocity=(candidate-before)/Mathf.Max(.001f,dt);
                    if(brain.Surging)
                        foreach(var line in a.hooks)
                        {
                            float length=Vector3.Distance(a.collider.transform.TransformPoint(line.contact.localPoint),line.tool.FishingAnchor);
                            line.line.Slip(length);
                            line.tool.UpdateFishingLine(line.line.PaidOut,line.tension);
                        }
                }
            }
            else if(brain.SurgeWarning && OutsideAttackEntry(a.data.kind,before,facing,a.data.scale))
                SetAttackerPosition(a,before,facing);
            if(!brain.Weakened && (a.data.position-before).sqrMagnitude<motion.sqrMagnitude*.1f && DefenseClock>=a.nextFightDeflection)
            {
                brain.Deflect();
                a.lineRunHeading=Vector3.zero;
                a.nextFightDeflection=DefenseClock+.45f;
            }
        }

        static float FightWork(DefenseAttacker a) =>
            a.card.fightSeconds*(a.attached || a.data.victim>=0
                ?Mathf.Lerp(.41f,.59f,Mathf.InverseLerp(.78f,1.34f,a.combatScale))
                :Mathf.Lerp(.86f,1.22f,Mathf.InverseLerp(.72f,1.40f,a.combatScale)));
    }
}
