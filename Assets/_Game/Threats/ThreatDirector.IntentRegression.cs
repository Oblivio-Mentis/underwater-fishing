#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void StartIntentRegression()
        {
            string[] args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-raid-intent-regression");
            bool host=at>=0;
            if(!host)at=Array.IndexOf(args,"-raid-intent-observe");
            if(at<0 || at+1>=args.Length)return;
            Application.runInBackground=true;
            string folder=Path.GetFullPath(args[at+1]);
            Directory.CreateDirectory(folder);
            var log=new List<string>();
            string report=host?"intent-host.txt":"intent-peer-startup.txt";
            bool passed=false;
            try
            {
                if(host)
                {
                    int save=Array.IndexOf(args,"-raid-save");
                    if(save<0 || save+1>=args.Length || !string.Equals(Path.GetFullPath(args[save+1]),
                        Path.Combine(folder,"campaign.json"),StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(folder,report)))
                        throw new InvalidOperationException("Use a fresh trial directory with its own campaign.json.");
                }
                // FishNet's IsClientInitialized reads its cached NetworkObject. The scene
                // director already exists during the menu, before FishNet assigns that cache.
                await IntentWait(()=>UI.UiRoot.Instance && UI.UiRoot.Instance.Context?.Player &&
                    UI.UiRoot.Instance.Context.Player.NetworkObject && UI.UiRoot.Instance.Context.Player.LocalViewReady &&
                    !UI.UiInputGate.WorldLoading && Instance && Instance.NetworkObject && Instance.IsClientInitialized,
                    "owned camera and spawned director",180);
                var viewer=UI.UiRoot.Instance.Context.Player;
                if(host)
                {
                    int size=Array.IndexOf(args,"-raid-intent-crew");
                    int count=size<0?1:int.Parse(args[size+1]);
                    await IntentWait(()=>Instance.IsServerInitialized && RaidWorld.Instance?.Team!=null &&
                        DiverMotor.ServerDivers.Count==count,"crew",90);
                    await Instance.HostIntentRegression(folder,viewer,log);
                }
                else
                {
                    report=$"intent-peer-{viewer.OwnerId}.txt";
                    await Instance.ObserveIntentDamage(folder,viewer,log);
                    await IntentWait(()=>File.Exists(Path.Combine(folder,"intent-host.txt")),"host completed",210);
                }
                passed=true;
            }
            catch(Exception error){log.Add(error.ToString());}
            log.Insert(0,passed?"PASS":"FAIL");
            File.WriteAllLines(Path.Combine(folder,report),log);
            Debug.Log("[Predator Intent QA] "+string.Join("\n",log));
            if(!Application.isEditor)Application.Quit(passed?0:1);
        }

        static async Awaitable IntentWait(Func<bool> ready,string stage,float seconds=8)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+seconds;
            while(!ready())
            {
                if(Time.realtimeSinceStartupAsDouble>=deadline)throw new TimeoutException(stage);
                await Awaitable.NextFrameAsync();
            }
        }

        static void IntentCheck(bool result,string description)
        {
            if(!result)throw new InvalidOperationException(description);
        }

        Vector3 IntentTrialSite()
        {
            for(int i=0;i<180;i++)
            {
                var radial=Quaternion.AngleAxis(i*137.5f,Vector3.up)*Vector3.forward;
                var spot=DefenseCenter+radial*Mathf.Min(55+i%25,MarineSpawn.ExpeditionRadius-22);
                if(!MarineSpawn.Floor(depthTier,spot,out var floor))continue;
                spot.y=floor.point.y+7;
                var front=spot+Vector3.forward*6;
                var rear=spot-Vector3.forward*9;
                if(MarineSpawn.InOpenWater(depthTier,spot,1.3f) && MarineSpawn.InOpenWater(depthTier,front,1.6f) &&
                    MarineSpawn.InOpenWater(depthTier,rear,1.6f) && SquidScenery.ClearTube(rear,front,1.65f))return spot;
            }
            throw new InvalidOperationException("No clear 15 m swim lane.");
        }

        void ClearIntentTrialActors()
        {
            for(int i=attackers.Count-1;i>=0;i--)
                if(attackers[i].data.ocean)RemoveOceanPredator(i,false,false);
            for(int i=0;i<oceanArrival.Length;i++)oceanArrival[i]=double.PositiveInfinity;
            nextLabSurvey=nextBasePulse=nextPressureSurvey=double.PositiveInfinity;
            PublishAttackers();
        }

        async Awaitable HostIntentRegression(string folder,DiverMotor viewer,List<string> log)
        {
            var world=RaidWorld.Instance;
            IntentCheck(world.StageDefenseFilmDepth(1),"reef stage");
            await IntentWait(()=>Reef.Active && oceanRandom!=null && Nereid.ProceduralReef.Active &&
                Nereid.ProceduralReef.Active.CompletedSeed==world.WorldSeed && !UI.UiInputGate.WorldLoading,"reef",150);
            var crew=DiverMotor.ServerDivers.OrderBy(p=>p.OwnerId).ToArray();
            var site=IntentTrialSite();
            foreach(var p in crew)p.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(p.OwnerId,DefenseCenter));
            var cabin=viewer.transform.position;
            var errors=new List<string>();
            async Awaitable CheckGroup(string name,Func<Awaitable> run)
            {
                try{ClearIntentTrialActors();await run();log.Add("PASS "+name);}
                catch(Exception e){errors.Add(name);log.Add("FAIL "+name+" "+e);}
                finally{ClearIntentTrialActors();}
            }
            UI.UiRoot.Instance.ShowPage(UI.UiPage.None);
            await CheckGroup("P05 two selected predators, re-priority, wall, target loss and cabin",Priority);
            await CheckGroup("P05 low oxygen gauge alongside directed predator warning",Oxygen);
            await CheckGroup("P05/P10 neutral damage and directed hit",Damage);
            await CheckGroup("P09 selected Gosha ball survives squid rescue",PocketRelease);
            await CheckGroup("P09/P12 existing line and release during entry",()=>Capture(false));
            await CheckGroup("P10/P12 ordinary death and respawn during entry",()=>Capture(true));
            if(crew.Length>1)await CheckGroup("P10 teammate F rescue of a squid captive",Rescue);
            else log.Add("NOT TESTED teammate rescue and switching spectated diver (solo).");
            await CheckGroup("P12 pause, resume, depth change and return with one warning HUD",Lifecycle);
            if(errors.Count!=0)throw new InvalidOperationException(string.Join(", ",errors));

            async Awaitable Priority()
            {
                viewer.Teleport(site);
                Physics.SyncTransforms();
                var near=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Stalker),CaptiveChest(viewer)+Vector3.forward*6);
                var far=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Remora),CaptiveChest(viewer)-Vector3.forward*9);
                near.target=ChooseDefenseVictim(near,14);
                far.target=ChooseDefenseVictim(far,25);
                IntentCheck(near.target==viewer && far.target==viewer,"Both independent server target searches must select this diver.");
                void Expect(int preferred,int expected,bool attack)
                {
                    PublishAttackers();
                    bool found=TryGetPredatorThreat(viewer,preferred,out var id,out _,out bool committed);
                    IntentCheck(found==(expected!=0) && id==expected && committed==attack,
                        $"Expected actor {expected}, committed={attack}, got {id}, committed={committed}.");
                }
                Expect(0,near.data.id,false);
                SetPose(far,AttackerPose.Windup,far.card.DiverWindup);
                Expect(near.data.id,far.data.id,true);
                var wall=new GameObject("QA opaque cover");
                try
                {
                    wall.transform.position=Vector3.Lerp(far.data.position,CaptiveChest(viewer),.5f);
                    var box=wall.AddComponent<BoxCollider>();
                    box.size=new Vector3(3,3,.6f);
                    Physics.SyncTransforms();
                    IntentCheck(!ClearDefenseLine(far.data.position,CaptiveChest(viewer),viewer),"Wall must block the farther animal.");
                    Expect(far.data.id,near.data.id,false);
                    box.enabled=false;
                    Physics.SyncTransforms();
                    Expect(near.data.id,far.data.id,true);
                    far.target=null;
                    Expect(far.data.id,near.data.id,false);
                    viewer.Teleport(cabin);
                    IntentCheck(viewer.IsInside,"Crew spawn must be sealed.");
                    Expect(near.data.id,0,false);
                    IntentCheck(TryDefenseFight(near.data.id,out var a) && a.huntedOwnerPlusOne==0,"Cabin must clear the server sample.");
                }
                finally{Destroy(wall);}
                await Awaitable.NextFrameAsync();
            }

            async Awaitable Oxygen()
            {
                var hud=FindObjectsByType<UI.HudWarnings>(FindObjectsInactive.Include).Single();
                const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
                var instruments=FindObjectsByType<UI.DiveInstruments>(FindObjectsInactive.Include).Single();
                var danger=typeof(UI.HudWarningEdges).GetField("danger",fields);
                var bearing=typeof(UI.HudWarningEdges).GetField("bearing",fields);
                IntentCheck(instruments.oxygenBar && instruments.oxygenValue && danger!=null && bearing!=null,"Missing warning presentation fields.");
                float health=viewer.Health;
                viewer.Teleport(site);
                try
                {
                    var hunter=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Stalker),CaptiveChest(viewer)+Vector3.forward*6);
                    hunter.target=ChooseDefenseVictim(hunter,14);
                    IntentCheck(hunter.target==viewer,"Stalker failed to select the oxygen trial owner.");
                    hunter.goal=CaptiveChest(viewer);
                    SetPose(hunter,AttackerPose.Windup,30);
                    PublishAttackers();
                    viewer.DamageOxygen(viewer.Oxygen-viewer.AirCapacity*.16f);
                    await IntentWait(()=>viewer.Oxygen>0 && viewer.Oxygen<=viewer.AirCapacity*.2f &&
                        TryGetPredatorThreat(viewer,0,out int id,out _,out _) && id==hunter.data.id &&
                        instruments.oxygenBar.isActiveAndEnabled && instruments.oxygenValue.isActiveAndEnabled &&
                        Mathf.Abs(instruments.oxygenBar.fillAmount-viewer.Oxygen/viewer.AirCapacity)<.035f && !hud.card.gameObject.activeInHierarchy &&
                        hud.edges.isActiveAndEnabled && (float)danger.GetValue(hud.edges)>.10f &&
                        ((Vector2)bearing.GetValue(hud.edges)).sqrMagnitude>.8f,"live oxygen gauge and directional edge in the same frame");
                    log.Add($"O2 {viewer.Oxygen:F1}/{viewer.AirCapacity:F1}, gauge '{instruments.oxygenValue.text}', actor {hunter.data.id}, bearing {bearing.GetValue(hud.edges)}.");
                }
                finally{viewer.Teleport(cabin);}
                await IntentWait(()=>viewer.IsInside && viewer.Oxygen>=viewer.AirCapacity-.05f && !viewer.IsDead &&
                    !hud.card.gameObject.activeInHierarchy && !hud.edges.isActiveAndEnabled,"full onboard oxygen recovery and HUD clearance",20);
                IntentCheck(viewer.Health>=health,"Oxygen trial harmed its owner before recovery.");
                log.Add($"Cabin restored O2 to {viewer.Oxygen:F1}/{viewer.AirCapacity:F1}, HP {viewer.Health:F1}.");
            }

            async Awaitable Damage()
            {
                var victim=crew.FirstOrDefault(p=>p!=viewer)??viewer;
                victim.Teleport(site);
                foreach(var p in crew.Where(p=>p!=viewer))
                    await IntentWait(()=>File.Exists(Path.Combine(folder,$"armed-{p.OwnerId}")),"observer baseline",120);
                TryGetPredatorImpact(viewer,out int baseline,out _);
                float neutral=victim.Health;
                victim.TakeRigImpact(2);
                victim.DamageOxygen(2);
                IntentCheck(victim.Health<neutral,"Neutral damage must really change health.");
                File.WriteAllText(Path.Combine(folder,"neutral"),victim.OwnerId.ToString());
                foreach(var p in crew.Where(p=>p!=viewer))
                    await IntentWait(()=>File.Exists(Path.Combine(folder,$"neutral-{p.OwnerId}")),"observer neutral damage");
                TryGetPredatorImpact(viewer,out int afterNeutral,out _);
                IntentCheck(afterNeutral==baseline,"Neutral damage produced a directional hit on host.");
                var actor=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Stalker),site+Vector3.forward*6);
                var from=actor.data.position;
                float before=victim.Health;
                HitDiver(actor,victim,Vector3.zero,from);
                IntentCheck(victim.Health<before,"Staged production contact did not lower health.");
                RemoveOceanPredator(attackers.IndexOf(actor),false,false);
                File.WriteAllText(Path.Combine(folder,"impact"),JsonUtility.ToJson(from));
                if(victim==viewer)
                {
                    await IntentWait(()=>TryGetPredatorImpact(viewer,out int n,out var src) && n==baseline+1 &&
                        Vector3.Distance(src,from)<.01f,"host hit position");
                    log.Add("NOT TESTED remote recipient isolation (solo)");
                }
                else
                {
                    foreach(var p in crew.Where(p=>p!=viewer))
                        await IntentWait(()=>File.Exists(Path.Combine(folder,$"hit-{p.OwnerId}")),"observer hit check");
                    TryGetPredatorImpact(viewer,out int now,out _);
                    IntentCheck(now==baseline,"Host saw damage dealt to a different owner.");
                }
                victim.Teleport(Nereid.NereidDeckNavigation.CrewSpawn(victim.OwnerId,DefenseCenter));
                log.Add($"Actual victim {victim.OwnerId}, neutral HP {neutral:F2}->{neutral-2:F2}, predator HP {before:F2}->{victim.Health:F2}, source {from:F2}.");
            }

            async Awaitable PocketRelease()
            {
                viewer.Teleport(site);
                Physics.SyncTransforms();
                var gun=viewer.GetComponent<HarpoonTool>();
                var body=FindObjectsByType<Nereid.GoshaBallBody>().Single();
                int BallCount()=>Enumerable.Range(TechSlot.FirstPocket,gun.PocketCapacity).Count(gun.HasBallInSlot);
                world.StageBallTrial(viewer.transform.position+Vector3.up*.25f+Vector3.forward*.85f);
                try
                {
                    world.RequestGosha(GoshaAction.PickUp);
                    await IntentWait(()=>world.GoshaBallInHands(viewer) && BallCount()==1,"single ball in selected owner pocket");
                    int slot=gun.ActiveSlot;
                    void CheckBall(string when)
                    {
                        IntentCheck(gun.ActiveSlot==slot && gun.HasBallInSlot(slot) && BallCount()==1 &&
                            world.HasGoshaBall(viewer) && FindObjectsByType<Nereid.GoshaBallBody>().Single()==body,
                            $"Lost or duplicated ball {when}. Expected owner {viewer.OwnerId}, pocket {slot}, count 1.");
                    }
                    CheckBall("before grip");
                    await IntentWait(()=>viewer.CanBeRaidCaptive,"ordinary post-release immunity",14);
                    var squid=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Abductor),CaptiveChest(viewer)+Vector3.forward*3.4f);
                    IntentCheck(SetAttackerPosition(squid,squid.data.position,Vector3.back) &&
                        TonguePathClear(SquidMouth(squid.data),CaptiveChest(viewer),viewer) && TryCapture(squid,viewer),"Squid grip refused.");
                    PublishAttackers();
                    await IntentWait(()=>viewer.RaidGripVisual==squid.data.id && viewer.RaidHandBlend>.05f,"occupied pocket during visible grip");
                    CheckBall("during grip");
                    viewer.Rescue();
                    await IntentWait(()=>squid.data.pose==AttackerPose.Retreat && viewer.RaidCaptive==0 &&
                        viewer.CanDrawAfterRaidGrip,"ordinary squid release and hands restored");
                    CheckBall("after release");
                    IntentCheck(world.GoshaBallInHands(viewer),"Selected ball did not return to hands.");
                    log.Add($"Gosha ball {body.GetEntityId()}, owner {viewer.OwnerId}, selected pocket {slot}, count 1 before, during and after rescue.");
                }
                finally{world.StageBallTrial(cabin+Vector3.up*.25f+Vector3.forward*.85f);}
            }

            async Awaitable Capture(bool death)
            {
                viewer.Teleport(site);
                var gun=viewer.GetComponent<HarpoonTool>();
                await IntentWait(()=>viewer.CanBeRaidCaptive,"ordinary post-release immunity",14);
                var progress=typeof(RemoraMouthView).GetField("progress",BindingFlags.Instance|BindingFlags.NonPublic);
                IntentCheck(progress!=null,"Missing continuous mouth entry state in candidate.");
                float ReadMask()
                {
                    var mask=viewer.GetComponentInChildren<RemoraMouthView>(true);
                    return mask && mask.gameObject.activeSelf?(float)progress.GetValue(mask):0;
                }
                async Awaitable<DefenseAttacker> PartialGrip()
                {
                    var a=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Remora),CaptiveChest(viewer)-Vector3.forward*1.6f);
                    IntentCheck(TryCapture(a,viewer),"Production carry refused staged contact.");
                    SetPose(a,AttackerPose.Latch,0);
                    SetFaceLatch(a,viewer);
                    PublishAttackers();
                    await IntentWait(()=>ReadMask()>.05f,"mask began entering");
                    IntentCheck(ReadMask()<.95f,"Interrupt must occur during entry.");
                    return a;
                }
                if(death)
                {
                    gun.DefenseFixtureSelect(1);
                    await IntentWait(()=>gun.ActiveSlot==1,"alternate pocket selected");
                    await PartialGrip();
                    float deathEntry=ReadMask();
                    viewer.TakeRigImpact(viewer.Health+10);
                    await IntentWait(()=>viewer.IsDead && ReadMask()==0 && viewer.RaidGripVisual==0,"death clears mouth and grip");
                    if(crew.Length>1)
                    {
                        viewer.CycleSpectator();
                        IntentCheck(viewer.Spectating && viewer.Spectating!=viewer && ReadMask()==0 &&
                            !TryGetPredatorThreat(viewer,0,out _,out _,out _),"dead spectator inherited a predator warning");
                        log.Add($"P12 switched from owner {viewer.OwnerId} to spectated diver {viewer.Spectating.OwnerId}.");
                    }
                    await IntentWait(()=>viewer.CanRespawn,"ordinary respawn available");
                    viewer.RequestRespawn();
                    await IntentWait(()=>!viewer.IsDead && viewer.IsInside && !viewer.Spectating,"owner respawn in cabin");
                    IntentCheck(viewer.RaidGripVisual==0 && ReadMask()==0 && !gun.HasDefenseLine && gun.OwnsHarpoon &&
                        !TryGetPredatorThreat(viewer,0,out _,out _,out _) &&
                        viewer.GetComponentsInChildren<RemoraMouthView>(true).Length==1,"respawn retained capture state or duplicate overlay");
                    log.Add($"P10/P12 ordinary death at mouth fraction {deathEntry:F3}; respawn HP {viewer.Health:F1}, slot {gun.ActiveSlot}, masks 1.");
                    return;
                }
                gun.DefenseFixtureSelect(0);
                await IntentWait(()=>gun.HarpoonInHands,"equipped harpoon");
                await Awaitable.NextFrameAsync();
                var fish=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Thief),CaptiveChest(viewer)+Vector3.forward*5);
                fish.target=viewer;
                fish.goal=CaptiveChest(viewer);
                SetPose(fish,AttackerPose.Windup,20);
                Physics.SyncTransforms();
                await IntentWait(()=>
                {
                    viewer.LookAtConsole(fish.data.position);
                    return HarpoonTool.AimCast(gun.tuning,viewer.transform.position+Vector3.up*.6f,viewer.AimDirection,out var hit)
                        && hit.transform==fish.collider.transform;
                },"server harpoon ray on thief");
                int shots=gun.ShotSequence;
                int catches=gun.CatchCount;
                gun.DefenseFixtureFire();
                await IntentWait(()=>gun.ShotSequence==shots+1 && gun.HasDefenseLine && fish.hooks.Count==1,"accepted shot created one line");
                double oldStamp=viewer.LastRaidCaptureAt;
                var remora=await PartialGrip();
                float enter=ReadMask();
                gun.DefenseFixtureFire();
                await IntentWait(()=>!gun.HasDefenseLine && fish.hooks.Count==0,"server and tool detached old line",1);
                IntentCheck(ReadMask()<1 && gun.ShotSequence==shots+1 && gun.OwnsHarpoon && gun.CatchCount==catches,
                    "Release must interrupt entry with the same equipment and shot serial.");
                BlastDefense(remora.data.position,2,1);
                await IntentWait(()=>viewer.RaidGripVisual==0 && ReadMask()==0,"partial mask withdrew");
                IntentCheck(gun.HarpoonInHands && gun.ActiveSlot==0,"equipped weapon restored");
                log.Add($"P09 pre-existing line {fish.data.id} released, preserved shot {gun.ShotSequence} and inventory. Release at mouth fraction {enter:F3}.");
                int beforeLate=gun.ShotSequence;
                double freshStamp=viewer.LastRaidCaptureAt;
                IntentCheck(freshStamp!=oldStamp,"Capture did not advance the authoritative shot stamp.");
                await IntentWait(()=>gun.IntentShotReady,"normal server shot gates and cooldown clear");
                gun.IntentFireWithStamp(oldStamp);
                // Both owner RPCs use FishNet's default reliable ordered channel. The slot
                // change acknowledges that the server has already processed the delayed request.
                gun.DefenseFixtureSelect(1);
                await IntentWait(()=>gun.ActiveSlot==1,"server processed the following slot change");
                IntentCheck(gun.ShotSequence==beforeLate,"Server accepted the delayed pre-capture shot.");
                gun.DefenseFixtureSelect(0);
                await IntentWait(()=>gun.IntentShotReady,"harpoon reselected after RPC acknowledgement");
                gun.DefenseFixtureFire();
                await IntentWait(()=>gun.ShotSequence==beforeLate+1,"one fresh post-release shot accepted");
                log.Add($"P09 delayed stamp {oldStamp:F3} left shot {beforeLate} unchanged; fresh stamp {freshStamp:F3} produced shot {gun.ShotSequence}.");
                bool attached=gun.IntentHasLine;
                if(attached)gun.IntentReleaseLine();
                await IntentWait(()=>!gun.IntentHasLine,"fresh shot cleared before the next capture");
                log.Add($"P09 fresh shot attached={attached}, remaining line={gun.IntentHasLine}.");
            }

            async Awaitable Rescue()
            {
                var captive=crew.First(p=>p!=viewer);
                var helper=viewer.GetComponent<RescueTool>();
                var helperGun=viewer.GetComponent<HarpoonTool>();
                var captiveGun=captive.GetComponent<HarpoonTool>();
                IntentCheck(!helperGun.IntentHasLine && !captiveGun.IntentHasLine,"Crew entered rescue with an active harpoon line.");
                // Use the entire clear lane. Keep the helper to one side of the tongue,
                // within the server's 2.5 m interaction radius as the squid reels the victim.
                Vector3 alongside=Vector3.right*1.35f;
                captive.Teleport(site-Vector3.forward*7.5f);
                viewer.Teleport(captive.transform.position+alongside);
                Physics.SyncTransforms();
                var squid=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Abductor),CaptiveChest(captive)+Vector3.forward*11);
                IntentCheck(SetAttackerPosition(squid,squid.data.position,Vector3.back) &&
                    TonguePathClear(SquidMouth(squid.data),CaptiveChest(captive),captive) &&
                    TryCapture(squid,captive),"Could not stage a clear squid grip for the rescuer.");
                float startRange=squid.captureDistance;
                IntentCheck(startRange>6 && startRange<defenseTuning.squidTongueRange,$"Invalid rescue distance to beak {startRange:F2} m.");
                UI.UiRoot.Instance.ShowPage(UI.UiPage.None);
                // Arm the existing QA hold timer on the owning client, also in a windowed
                // background LAN player. RescueTool sends the usual F RPC and selects the target.
                var timer=typeof(RescueTool).GetField("qaKeyUntil",BindingFlags.Instance|BindingFlags.NonPublic);
                IntentCheck(timer!=null && world.Sounds,"Missing F input timer or rescue feedback counter.");
                int RescueReceipts()=>world.Sounds.ShotRequests[(int)WorldSound.DiverRescue];
                int baseline=RescueReceipts();
                double started=Time.realtimeSinceStartupAsDouble;
                float duration=viewer.tuning.rescueSeconds;
                float maxDistance=0,peakProgress=0,maxObstruction=0;
                bool retreated=false;
                string Status()=>
                    $"t={Time.realtimeSinceStartupAsDouble-started:F2}s, helper={viewer.OwnerId}, victim={captive.OwnerId}, "+
                    $"target={helper.DisplayTargetOwnerId}, progress={helper.DisplayProgress:F2}, peak={peakProgress:F2}, "+
                    $"crew distance={Vector3.Distance(viewer.transform.position,captive.transform.position):F2} m (max {maxDistance:F2}), "+
                    $"beak={startRange:F2}->{Vector3.Distance(SquidMouth(squid.data),CaptiveChest(captive)):F2} m, obstruction={maxObstruction:F2}s, "+
                    $"grip={captive.RaidCaptive}, squid={squid.data.id}/{squid.data.pose}, HP={captive.Health:F1}, dead={captive.IsDead}, "+
                    $"lines={helperGun.IntentHasLine}/{captiveGun.IntentHasLine}, rescue receipts={RescueReceipts()-baseline}";
                timer.SetValue(helper,Time.unscaledTime+duration+3);
                try
                {
                    while(Time.realtimeSinceStartupAsDouble-started<duration+3)
                    {
                        maxDistance=Mathf.Max(maxDistance,Vector3.Distance(viewer.transform.position,captive.transform.position));
                        maxObstruction=Mathf.Max(maxObstruction,squid.gripObstruction);
                        if(helper.DisplayTargetOwnerId==captive.OwnerId)peakProgress=Mathf.Max(peakProgress,helper.DisplayProgress);
                        if(captive.RaidCaptive==squid.data.id)
                        {
                            Vector3 move=captive.transform.position+alongside-viewer.transform.position;
                            viewer.ApplyExternalMotion(Vector3.ClampMagnitude(move,viewer.tuning.swimSpeed*Time.deltaTime));
                        }
                        else if(squid.data.pose==AttackerPose.Retreat)retreated=true;
                        // Only RescueTool.RescueShown issues this feedback. The dev counter
                        // records the observer RPC even under -noaudio.
                        if(retreated && peakProgress>.05f && RescueReceipts()==baseline+1 && captive.RaidCaptive==0 && !captive.IsDead)
                        {
                            log.Add("P10 F hold completed: "+Status());
                            return;
                        }
                        await Awaitable.NextFrameAsync();
                    }
                    throw new TimeoutException("F rescue did not complete: "+Status());
                }
                finally{timer.SetValue(helper,0f);}
            }

            async Awaitable Lifecycle()
            {
                viewer.Teleport(site);
                var ui=UI.UiRoot.Instance;
                ui.ShowPage(UI.UiPage.None);
                var hud=FindObjectsByType<UI.HudWarnings>(FindObjectsInactive.Include).Single();
                var alpha=typeof(UI.HudWarnings).GetField("threatAlpha",BindingFlags.Instance|BindingFlags.NonPublic);
                IntentCheck(alpha!=null && hud.edges,"Missing warning HUD state.");
                float Warning()=>(float)alpha.GetValue(hud);
                var hunter=SpawnOceanPredator(defenseTuning.For(DefenseSpecies.Stalker),CaptiveChest(viewer)+Vector3.forward*6);
                hunter.target=viewer;
                hunter.goal=CaptiveChest(viewer);
                SetPose(hunter,AttackerPose.Windup,30);
                PublishAttackers();
                await IntentWait(()=>Warning()>.1f && hud.edges.isActiveAndEnabled,"pre-pause directional HUD");
                ui.ShowPage(UI.UiPage.Pause);
                await IntentWait(()=>ui.Page==UI.UiPage.Pause && (!hud.edges.isActiveAndEnabled || Warning()==0),"pause hides warning");
                ui.ShowPage(UI.UiPage.None);
                await IntentWait(()=>ui.Page==UI.UiPage.None && Warning()>.1f && hud.edges.isActiveAndEnabled,"resume restores live warning");
                for(int step=0;step<2;step++)
                {
                    int depth=step==0?2:1;
                    IntentCheck(world.StageDefenseFilmDepth(depth),"travel request");
                    await IntentWait(()=>world.CurrentDepth==depth && viewer.IsInside && !UI.UiInputGate.WorldLoading &&
                        !TryDefenseFight(hunter.data.id,out _) && !TryGetPredatorThreat(viewer,0,out _,out _,out _) &&
                        Warning()<.002f,"old predator and HUD cleared at depth "+depth,45);
                    var warnings=FindObjectsByType<UI.HudWarnings>(FindObjectsInactive.Include);
                    var edges=FindObjectsByType<UI.HudWarningEdges>(FindObjectsInactive.Include);
                    IntentCheck(warnings.Length==1 && edges.Length==1 && warnings[0].edges==edges[0] &&
                        viewer.RaidGripVisual==0,"Duplicate warnings or capture state after travel.");
                    log.Add($"P12 depth {depth}, warning {Warning():F3}, retired actor {hunter.data.id}, one warning HUD.");
                }
            }
        }

        async Awaitable ObserveIntentDamage(string folder,DiverMotor player,List<string> log)
        {
            TryGetPredatorImpact(player,out int baseline,out _);
            float initialHealth=player.Health;
            File.WriteAllText(Path.Combine(folder,$"armed-{player.OwnerId}"),baseline.ToString());
            string neutral=Path.Combine(folder,"neutral");
            await IntentWait(()=>File.Exists(neutral) && new FileInfo(neutral).Length>0,"neutral damage",180);
            int owner=int.Parse(File.ReadAllText(neutral));
            if(owner==player.OwnerId)await IntentWait(()=>player.Health<initialHealth,"replicated neutral damage");
            await Awaitable.WaitForSecondsAsync(.45f);
            float beforeImpact=player.Health;
            TryGetPredatorImpact(player,out int after,out _);
            IntentCheck(after==baseline,"Neutral damage produced a predator impact.");
            File.WriteAllText(Path.Combine(folder,$"neutral-{player.OwnerId}"),after.ToString());
            string hit=Path.Combine(folder,"impact");
            await IntentWait(()=>File.Exists(hit) && new FileInfo(hit).Length>0,"actual hit");
            var source=JsonUtility.FromJson<Vector3>(File.ReadAllText(hit));
            if(owner==player.OwnerId)
                await IntentWait(()=>player.Health<beforeImpact && TryGetPredatorImpact(player,out int n,out var point) &&
                    n==baseline+1 && Vector3.Distance(point,source)<.01f,"one addressed hit from the expected world point");
            else
            {
                await Awaitable.WaitForSecondsAsync(.65f);
                TryGetPredatorImpact(player,out int n,out _);
                IntentCheck(n==baseline,"Other owner received the hit.");
            }
            log.Add($"P05 owner {player.OwnerId}, recipient {owner}, neutral sequence {baseline}, source {source:F2}.");
            File.WriteAllText(Path.Combine(folder,$"hit-{player.OwnerId}"),"PASS");
        }
    }

    public sealed partial class HarpoonTool
    {
        internal bool IntentShotReady=>CanStartHarpoonShot && tuning && Time.unscaledTime>=_nextFire;
        internal void IntentFireWithStamp(double stamp)=>FireServer(stamp);
        internal bool IntentHasLine=>TetherActive || HasDefenseLine || HasBallLine || HookedFish || AssistTarget;
        internal void IntentReleaseLine()=>ReleaseServer();
    }
}
#endif
