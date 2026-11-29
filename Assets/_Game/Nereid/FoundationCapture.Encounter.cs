#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Raid.UI;
using UnityEngine;

namespace Raid.Nereid
{
    internal sealed partial class FoundationCapture
    {
        IEnumerator Film()
        {
            var threats=world.threats;
            if(!threats || !threats.enabled)throw new InvalidOperationException("Wild reef director is inactive.");
            var body=threats.transform.Find("Predator");
            yield return Until(()=>body && body.gameObject.activeInHierarchy && threats.Reef.Active &&
                FindObjectsByType<FishActor>().Any(f=>f.InHabitat && f.depthTier==1 && !f.RequiresPartner),30,"Live reef predator and fishing population did not arrive");
            string behaviour = Argument("-raid-foundation-behaviour");
            if (behaviour != null && behaviour.StartsWith("wild-", StringComparison.Ordinal))
            {
                yield return WildFilm(behaviour.Substring(5), body);
                yield break;
            }
            if(behaviour=="portraits")
            {
                yield return EncounterPortraits(body);
                yield break;
            }
            bool fishing=Argument("-raid-foundation-behaviour")=="fish";
            Vector3 observer=new(33,-8,-35);
            Vector3 landmark=new(36,-8.8f,-49);
            Vector3 lane=Vector3.ProjectOnPlane(landmark-observer,Vector3.up).normalized;
            Vector3 shoulder=Vector3.Cross(Vector3.up,lane);
            Vector3 fisher=observer-lane*4.2f+shoulder*1.2f;
            subject=FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.InHabitat &&
                f.Mode==FishMode.Roam && !f.RequiresPartner).OrderBy(f=>(f.transform.position-landmark).sqrMagnitude).First();
            if(fishing)
            {
                // Find a wild catch with a clear short cast. The two players and their
                // viewing direction are staged once. The fish and the predator are never moved.
                yield return Until(()=>{
                    foreach(var fish in FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.InHabitat &&
                        f.Mode==FishMode.Roam && !f.RequiresPartner)
                        .OrderBy(f=>(f.transform.position-(observer+lane*5)).sqrMagnitude))
                    {
                        if(Vector3.Distance(fish.transform.position,observer)>25)continue;
                        var facing=Vector3.ProjectOnPlane(fish.transform.position-observer,Vector3.up).normalized;
                        foreach(float yaw in new[]{0f,45f,-45f,90f,-90f,180f})
                        {
                            var station=fish.transform.position-Quaternion.AngleAxis(yaw,Vector3.up)*facing*2.8f;
                            if(!StationClear(station) || !ClearFish(station,fish))continue;
                            subject=fish;fisher=station;return true;
                        }
                    }
                    return false;
                },30,"No wild fish within a short and unobstructed cast at the reef");
            }
            yield return AtMark(observer-Vector3.up*EyeHeight,landmark);
            peer.Teleport(fisher-Vector3.up*EyeHeight);
            // Only a diver's normal swim/turn and an actual owned harpoon RPC
            // occur after recording starts. Neither player's camera follows the predator.
            float hiddenSince=-1;
            report.phase="Continuous wild fishing encounter";Write();
            var frames=Path.Combine(folder,"frames");
            var listener=eye.GetComponentInChildren<AudioListener>();
            if(!listener || !listener.enabled)throw new InvalidOperationException("No active output listener on the observer");
            var mix=listener.gameObject.AddComponent<FoundationListenerCapture>();
            mix.Begin(115);
            var recorder=FishingRecorder.Begin(frames,130,15,true);
            var stages=new List<string>();
            var ids=new HashSet<string>();
            string prior="";
            bool started=false,departed=false;
            float began=Time.unscaledTime, nextPeerAim=began, departureAt=0;


            double lastLog=-1;
            using(var log=new StreamWriter(Path.Combine(folder,"encounter.tsv")))
            {
                log.WriteLine("elapsed_s\tstage\trange_m\tin_view\tclear_rays\tpeer_hook\tbite_sequence\tpassage\tx\ty\tz");
                while(Time.unscaledTime-began<70)
                {
                    if(host.IsDead)break;
                    float elapsed=Time.unscaledTime-began;
                    string stage=threats.AnglerStage.ToString();
                    Vector3 pos=threats.AnglerPosition;
                    float distance=Vector3.Distance(eye.transform.position,pos);
                    int clear=ClearRays(pos);
                    bool visible=OnScreen(pos);
                    var peerTool=peer.GetComponent<HarpoonTool>();

                    float sweep=elapsed<5 ? -.08f : .55f*Mathf.Sin((elapsed-5)*.17f);
                    // A diver can choose to stay by the catch or leave the approach.
                    // Swimming towards the arch makes the threatening route a close one.
                    if(fishing && elapsed>16 && elapsed<21)
                        host.QaSwimToward(new Vector3(37,-8,-44),.12f);
                    Pan(landmark+shoulder*(sweep*12f)+Vector3.up*(.65f+2.0f*Mathf.Sin(elapsed*.11f)));
                    if(fishing && Time.unscaledTime>=nextPeerAim && !peerTool.HookedFish && subject.Mode==FishMode.Roam)
                    {
                        nextPeerAim=Time.unscaledTime+1f;
                        yield return PeerLook(subject.transform.position);
                        // The peer swims into range if its fish moved on. Only fire an ordinary owned shot.
                        var line=subject.transform.position-peer.transform.position;
                        if(line.magnitude>7f)yield return Remote(new UiQaProbe.Request{action="fish_reel",value="follow",point=subject.transform.position});
                        if(line.magnitude<11f)
                        {
                            string fireError=null;
                            yield return Guard(Remote(new UiQaProbe.Request{action="fire"}),e=>fireError=e.Message);
                            if(fireError!=null)Debug.Log("[Foundation] peer shot: "+fireError);
                        }
                    }
                    if(stage!=prior)
                    {
                        stages.Add(elapsed.ToString("F2",CultureInfo.InvariantCulture)+" "+stage);
                        prior=stage;
                    }
                    if(stage=="Survey" || stage=="Investigate" || stage=="Circle" || stage=="Display" || stage=="Pursuit")started=true;
                    bool peerVisible=OnScreen(peer.transform.position) && ClearRays(peer.transform.position)>0;
                    if(body.gameObject.activeInHierarchy && visible)
                    {
                        if(clear>0 && distance>=10 && distance<=38){Shot("R13");}
                        if(clear>0 && clear<5 && ids.Contains("R13"))Shot("R14");
                        if(clear==0 && ids.Contains("R13"))
                        {
                            if(hiddenSince<0)hiddenSince=elapsed;
                            if(elapsed-hiddenSince>=2.5f)Shot("R15");
                        }
                        if(clear>0)
                        {
                            if(clear==5 && ids.Contains("R15"))Shot("R16");
                            if(peerTool.HookedFish && peerVisible && Vector3.Distance(peer.transform.position,pos)<14f)Shot("R17");
                            if(distance<7f)Shot("R18");
                            hiddenSince=-1;
                        }
                    }
                    else hiddenSince=-1;
                    if(started && (stage=="Recovery" || stage=="Watching") && !departed)
                    {departed=true; departureAt=elapsed;}

                    if(elapsed-lastLog>.18)
                    {
                        log.WriteLine(FormattableString.Invariant($"{elapsed:F3}\t{stage}\t{distance:F2}\t{visible}\t{clear}\t{peerTool.HookedFish!=null}\t{threats.BiteSequence}\t{threats.ReefPassage}\t{pos.x:F2}\t{pos.y:F2}\t{pos.z:F2}"));
                        lastLog=elapsed;
                    }
                    if(departed && elapsed-departureAt>7 && elapsed>17)break;
                    yield return null;
                }
            }
            FishingRecorder.Stop();
            mix.Save(Path.Combine(folder,"listener.wav"));
            Destroy(mix);
            yield return Until(()=>recorder.Drained,6,"Final video frame did not finish GPU readback");
            File.WriteAllLines(Path.Combine(folder,"stages.txt"),stages);
            foreach(var id in Enumerable.Range(13,6).Select(i=>"R"+i.ToString("D2")))
                if(!ids.Contains(id))report.views.Add(new View{id=id,error="Scenario was not visible from the owned camera on this run."});
            if(!started || !departed)throw new InvalidOperationException("Recorded sequence did not resolve an encounter. Retain it as an incomplete attempt.");
            void Shot(string id)
            {
                if(!ids.Add(id))return;
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,id+".png"),1920,true);
                report.views.Add(new View{id=id,owner=host.OwnerId,peer=peer.OwnerId,eye=eye.transform.position,forward=eye.transform.forward,
                    fov=eye.fieldOfView,specimen="Stalker",encounterStage=threats.AnglerStage.ToString(),quarry=subject.SpeciesId,
                    predatorViewport=eye.WorldToViewportPoint(body.position),quarryViewport=eye.WorldToViewportPoint(subject.transform.position),
                    peerViewport=eye.WorldToViewportPoint(peer.transform.position+Vector3.up*EyeHeight),lines=peer.GetComponent<HarpoonTool>().HookedFish?1:0});
            }
        }
        // Separate art plates made after the continuous films. Only divers and the fishing subject
        // are staged. The Stalker remains under its normal host AI and the other diver fires a real line.
        IEnumerator EncounterPortraits(Transform hunter)
        {
            var director=world.threats;
            report.phase="Portrait of the production reef hunter";
            Write();
            for(int attempt=0;attempt<20 && !File.Exists(Path.Combine(folder,"R18.png"));attempt++)
            {
                var forward=hunter.forward;
                var side=hunter.right*(attempt%2==0?1:-1);
                Vector3 focus=hunter.position-forward*.16f;
                Vector3 station=focus+(side*2.42f+forward*1.68f+Vector3.up*.21f);
                if(!StationClear(station) || ClearRaysFrom(station,focus)<4)
                { yield return new WaitForSecondsRealtime(.18f); continue; }
                host.Teleport(station-Vector3.up*EyeHeight);
                yield return null;
                host.LookAtConsole(hunter.position-hunter.forward*.12f);
                yield return null;
                if((eye.transform.position-hunter.position).sqrMagnitude>12 || !OnScreen(hunter.position) ||
                    ClearRays(hunter.position)<4)continue;
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,"R18.png"),1920,true);
                report.views.Add(new View{id="R18",owner=host.OwnerId,peer=peer.OwnerId,eye=eye.transform.position,
                    forward=eye.transform.forward,fov=eye.fieldOfView,specimen="Stalker",
                    predatorViewport=eye.WorldToViewportPoint(hunter.position),encounterStage=director.AnglerStage.ToString()});
                Write();
            }

            report.phase="A fishing diver beside the reef hunter";
            Write();
            var gun=host.GetComponent<HarpoonTool>();
            for(int attempt=0;attempt<15 && !File.Exists(Path.Combine(folder,"R17.png"));attempt++)
            {
                if(gun.HookedFish){gun.QaReleaseOwned();yield return new WaitForSecondsRealtime(.18f);}
                if(host.IsDead || peer.IsDead)break;
                subject=FindObjectsByType<FishActor>().Where(f=>f.InHabitat && !f.RequiresPartner && f.Mode==FishMode.Roam &&
                    f.depthTier==1).OrderBy(f=>f.SpeciesId=="Sailray" ? 0 : 1).FirstOrDefault();
                if(!subject)break;
                var heading=Vector3.ProjectOnPlane(hunter.forward,Vector3.up).normalized;
                var shoulder=Vector3.Cross(Vector3.up,heading)*(attempt%2==0?1:-1);
                Vector3 fishingEye=hunter.position+shoulder*3.2f-heading*2.3f;
                Vector3 fish=fishingEye+heading*3.05f+shoulder*.35f;
                if(!StationClear(fishingEye) || !StationClear(fish) ||
                    !MarineSpawn.ClearLeg(fishingEye,fish,.18f,4)) {yield return null;continue;}
                host.Teleport(fishingEye-Vector3.up*EyeHeight);
                // The owner sends yaw to the server on its input tick. Test the ray used by FireServer
                // before dispatch, rather than firing on the earlier frame that moved the local camera.
                float deadline=Time.unscaledTime+3.5f;
                float nextShot=0, nextMark=0;
                int shots=0, hits=0;
                while(!gun.HookedFish && Time.unscaledTime<deadline && subject.Mode==FishMode.Roam)
                {
                    if(Time.unscaledTime>=nextMark)
                    {
                        subject.SetArtMark(fish,Quaternion.LookRotation(shoulder,Vector3.up));
                        Physics.SyncTransforms();
                        nextMark=Time.unscaledTime+.26f;
                    }
                    AimAtFish(subject);
                    Vector3 muzzle=host.transform.position+Vector3.up*EyeHeight;
                    if(HarpoonTool.AimCast(gun.tuning,muzzle,host.AimDirection,out var ray) &&
                        ray.collider.GetComponentInParent<FishActor>()==subject)
                    {
                        hits++;
                        if(Time.unscaledTime>=nextShot && gun.QaFireOwned())
                        { shots++; nextShot=Time.unscaledTime+gun.tuning.fireCooldown+.02f; }
                    }
                    yield return null;
                }
                if(gun.HookedFish!=subject)
                {
                    Debug.Log($"[Portrait] {attempt}: server ray hit {hits} times, dispatched {shots} shots on {subject.SpeciesId}");
                    continue;
                }

                // Frame the fisherman and Stalker on opposite sides of the helper's view.
                Vector3 crew=host.transform.position+Vector3.up*.28f;
                Vector3 midpoint=(crew+hunter.position+subject.transform.position)/3f;
                Vector3 span=(crew-hunter.position).normalized;
                var normal=Vector3.Cross(span,Vector3.up).normalized;
                bool exposed=false;
                foreach(float sign in new[]{1f,-1f})
                {
                    Vector3 mark=midpoint+normal*sign*Mathf.Clamp(Vector3.Distance(crew,hunter.position)*.78f,4.7f,8f)+Vector3.up*.72f;
                    if(!StationClear(mark) || ClearRaysFrom(mark,hunter.position)<4 || ClearRaysFrom(mark,crew)<4 ||
                        ClearRaysFrom(mark,subject.transform.position)<3)continue;
                    peer.Teleport(mark-Vector3.up*EyeHeight);
                    yield return new WaitForSecondsRealtime(.18f);
                    yield return PeerLook(midpoint);
                    yield return new WaitForSecondsRealtime(.15f);
                    if(gun.HookedFish!=subject || subject.HookCount<1)break;
                    Vector3 origin=peer.transform.position+Vector3.up*EyeHeight;
                    Vector3 focus=peer.AimDirection;
                    float fov=ReadPeer().actualFov;
                    Vector3 fishVp=PeerViewport(origin,focus,fov,subject.transform.position);
                    Vector3 stalkerVp=PeerViewport(origin,focus,fov,hunter.position);
                    Vector3 fisherVp=PeerViewport(origin,focus,fov,crew);
                    if(!Inside(fishVp) || !Inside(stalkerVp) || !Inside(fisherVp) ||
                        Mathf.Abs(fisherVp.x-stalkerVp.x)<.13f)continue;
                    yield return Remote(new UiQaProbe.Request{action="capture",value="R17.png"});
                    string source=Path.Combine(peerDir,"R17.png");
                    yield return Until(()=>File.Exists(source),4,"Peer camera did not write the portrait");
                    File.Copy(source,Path.Combine(folder,"R17.png"),true);
                    report.views.Add(new View{id="R17",owner=peer.OwnerId,peer=host.OwnerId,eye=origin,
                        forward=focus,fov=fov,specimen="Stalker",quarry=subject.SpeciesId,lines=subject.HookCount,
                        predatorViewport=stalkerVp,quarryViewport=fishVp,peerViewport=fisherVp,
                        encounterStage=director.AnglerStage.ToString()});
                    Write();exposed=true;break;
                }
                if(exposed)break;
            }
            if(gun.HookedFish)gun.QaReleaseOwned();
            foreach(var id in new[]{"R17","R18"})
                if(!File.Exists(Path.Combine(folder,id+".png")))report.views.Add(new View{id=id,error="No clear portrait on this run."});

            static bool Inside(Vector3 p) => p.z>0 && p.x>.07f && p.x<.93f && p.y>.12f && p.y<.9f;
            static Vector3 PeerViewport(Vector3 origin, Vector3 direction, float fov, Vector3 worldPoint)
            {
                var local=Quaternion.Inverse(Quaternion.LookRotation(direction))*(worldPoint-origin);
                float height=2*Mathf.Tan(fov*Mathf.Deg2Rad*.5f)*Mathf.Max(.001f,local.z);
                return new Vector3(.5f+local.x/(height*16/9),.5f+local.y/height,local.z);
            }
        }

        static bool StationClear(Vector3 eyePos)=>MarineSpawn.InOpenWater(1,eyePos,.45f) &&
            MarineSpawn.InOpenWater(1,eyePos-Vector3.up*.5f,.34f);
        bool ClearFish(Vector3 origin,FishActor fish)
        {
            Vector3 offset=fish.transform.position-origin;
            return Physics.Raycast(origin,offset,out var hit,offset.magnitude+1f,host.GetComponent<HarpoonTool>().tuning.hitMask,
                QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<FishActor>()==fish;
        }
        void Pan(Vector3 target)
        {
            var origin=eye.transform.position;
            var aim=Vector3.RotateTowards(eye.transform.forward,(target-origin).normalized,Time.unscaledDeltaTime*.94f,0);
            host.LookAtConsole(origin+aim*12);
        }
        bool OnScreen(Vector3 point)
        {
            var vp=eye.WorldToViewportPoint(point);
            return vp.z>0 && vp.x>.04f && vp.x<.96f && vp.y>.04f && vp.y<.96f;
        }
        int ClearRays(Vector3 position)=>ClearRaysFrom(eye.transform.position,position);
        int ClearRaysFrom(Vector3 origin,Vector3 position)
        {
            int clear=0;
            foreach(var delta in new[]{Vector3.zero,eye.transform.right*.7f,-eye.transform.right*.7f,Vector3.up*.4f,Vector3.down*.4f})
            {
                var end=position+delta;
                if(!Physics.Raycast(origin,end-origin,out var hit,Mathf.Max(0,Vector3.Distance(origin,end)-1.6f),
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<DiverMotor>())clear++;
            }
            return clear;
        }
    }
}
#endif
