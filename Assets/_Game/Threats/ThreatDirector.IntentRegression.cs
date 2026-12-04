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
                await IntentWait(()=>Instance && Instance.IsClientInitialized && UI.UiRoot.Instance?.Context?.Player &&
                    UI.UiRoot.Instance.Context.Player.LocalViewReady && !UI.UiInputGate.WorldLoading,"local camera",180);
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
                    await IntentWait(()=>File.Exists(Path.Combine(folder,"intent-host.txt")),"host completed",90);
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
            await CheckGroup("P05 two selected predators, re-priority, wall, target loss and cabin",Priority);
            await CheckGroup("P05/P10 neutral damage and directed hit",Damage);
            await CheckGroup("P09/P12 existing line and release during entry",()=>Capture(false));
            await CheckGroup("P10/P12 ordinary death and respawn during entry",()=>Capture(true));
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
                    await IntentWait(()=>viewer.CanRespawn,"ordinary respawn available");
                    viewer.RequestRespawn();
                    await IntentWait(()=>!viewer.IsDead && viewer.IsInside,"owner respawn in cabin");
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
}
#endif
