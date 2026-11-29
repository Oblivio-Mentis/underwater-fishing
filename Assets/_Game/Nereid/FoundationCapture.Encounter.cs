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
                FindObjectsByType<FishActor>().Any(f=>f.InHabitat && f.depthTier==1 && !f.RequiresPartner),30,"Live Angler and fishing population did not arrive");
            Vector3 shoal=NereidDecorativeShoals.ShallowShoal;
            var sector=new Vector3(19,-6,-27);
            // Set starting positions before recording. After the first frame only normal diver controls and AI advance.
            Vector3 fisher=default, observer=default;
            yield return Until(()=>{
                foreach(var fish in FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.InHabitat &&
                    f.Mode==FishMode.Roam && !f.RequiresPartner).OrderBy(f=>Mathf.Abs(Vector3.Distance(
                        threats.AnglerPosition,f.transform.position)-22f)+.05f*Vector3.Distance(f.transform.position,sector)))
                {
                    if(!Stations(fish,threats.AnglerPosition,out fisher,out observer))continue;
                    subject=fish;return true;
                }
                return false;
            },50,"No calm, unobstructed fishing lane found for both divers");
            peer.Teleport(fisher-Vector3.up*EyeHeight);
            yield return AtMark(observer-Vector3.up*EyeHeight,subject.transform.position);
            // Obtain the line through the peer's ordinary RPC; never set a fish pose or alter its movement.
            var pairTool=peer.GetComponent<HarpoonTool>();
            float castUntil=Time.unscaledTime+10;
            while(!pairTool.HookedFish && Time.unscaledTime<castUntil && subject.Mode==FishMode.Roam)
            {
                yield return PeerLook(subject.transform.position);
                if(Vector3.Distance(peer.transform.position,subject.transform.position)>5)
                    yield return Remote(new UiQaProbe.Request{action="fish_reel",value="follow",point=subject.transform.position});
                if(ClearFish(peer.transform.position+Vector3.up*EyeHeight,subject))
                    yield return Guard(Remote(new UiQaProbe.Request{action="fire"}),e=>Debug.Log("[Foundation] "+e.Message));
                yield return new WaitForSecondsRealtime(.3f);
            }
            if(pairTool.HookedFish!=subject)throw new InvalidOperationException("Opening fisher did not attach a real line in time");
            if(!body.gameObject.activeInHierarchy || (threats.AnglerStage.ToString()!="Watching" && threats.AnglerStage.ToString()!="Investigate"))
                throw new InvalidOperationException("Fishing lane was already in close contact at the start");
            host.LookAtConsole(subject.transform.position);
            yield return null;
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
            int previousBite=threats.BiteSequence;
            bool started=false,departed=false;
            float began=Time.unscaledTime, nextPeerAim=began+3, departureAt=0, departureRange=0, firstGlimpse=-10, lastCoverSearch=0;
            Vector3? cover=null;
            if((threats.AnglerStage.ToString()=="Watching" || threats.AnglerStage.ToString()=="Investigate") &&
                Vector3.Distance(eye.transform.position,threats.AnglerPosition)>12)Shot("H01");
            double lastLog=-1;
            using(var log=new StreamWriter(Path.Combine(folder,"encounter.tsv")))
            {
                log.WriteLine("elapsed_s\tstage\trange_m\tin_view\tclear_rays\tpeer_hook\tbite_sequence");
                while(Time.unscaledTime-began<85)
                {
                    if(host.IsDead)break;
                    float elapsed=Time.unscaledTime-began;
                    string stage=threats.AnglerStage.ToString();
                    Vector3 pos=threats.AnglerPosition;
                    float distance=Vector3.Distance(eye.transform.position,pos);
                    int clear=ClearRays(pos);
                    bool visible=OnScreen(pos);
                    var peerTool=peer.GetComponent<HarpoonTool>();
                    if(elapsed>1 && OnScreen(shoal) && Vector3.Distance(eye.transform.position,shoal)<22f && ClearRays(shoal)>0)Shot("H02");
                    if(elapsed>4 && !started)
                    {
                        var broad=elapsed<8 ? subject.transform.position : Vector3.Lerp(peer.transform.position,pos,.75f);
                        Pan(broad);
                        if(elapsed>10 && distance>16f)host.QaSwimToward(pos,.24f);
                    }
                    if(elapsed>=4 && Time.unscaledTime>=nextPeerAim && !peerTool.HookedFish && subject.Mode==FishMode.Roam)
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
                    if(started && !departed)
                    {
                        Pan(Vector3.Lerp(pos,peer.transform.position,distance>13?.28f:.12f));
                        if(!ids.Contains("H04") && elapsed>lastCoverSearch && distance>7 && distance<22)
                        {
                            lastCoverSearch=elapsed+1.25f;
                            cover=FindCover(pos);
                        }
                        if(cover.HasValue && !ids.Contains("H04"))host.QaSwimToward(cover.Value,.22f);
                        else if(distance>16 && stage!="Pursuit")host.QaSwimToward(pos,.18f);
                    }
                    bool peerVisible=OnScreen(peer.transform.position) && ClearRays(peer.transform.position)>0;
                    if(body.gameObject.activeInHierarchy && visible && clear>0)
                    {
                        if(elapsed>4 && distance>=12 && distance<=22 && !ids.Contains("H03")){Shot("H03");firstGlimpse=elapsed;}
                        if(elapsed>6 && clear<5 && distance>=5)Shot("H04");
                        if(elapsed>5 && distance>=19 && stage!="Watching")Shot("H05");
                        if((stage=="Survey" || stage=="Circle") && elapsed-firstGlimpse>1.8f)Shot("H06");
                        if(peerTool.HookedFish && peerVisible &&
                            (stage=="Investigate" || stage=="Circle" || stage=="Display" || stage=="Pursuit"))Shot("H07");
                        if(stage=="Pursuit" && distance<12 || threats.BiteSequence>previousBite && distance<10)Shot("H08");
                        if(started && peerVisible && peerTool.HookedFish && elapsed-firstGlimpse>3 && Vector3.Distance(host.transform.position,peer.transform.position)>2f)Shot("H10");
                    }
                    previousBite=threats.BiteSequence;
                    if(started && (stage=="Recovery" || stage=="Watching") && !departed)
                    {departed=true; departureAt=elapsed;departureRange=distance;}
                    if(departed && elapsed-departureAt>1 && distance>departureRange+.8f && (stage=="Recovery" || stage=="Watching"))Shot("H09");
                    if(elapsed-lastLog>.25)
                    {
                        log.WriteLine(FormattableString.Invariant($"{elapsed:F3}\t{stage}\t{distance:F2}\t{visible}\t{clear}\t{peerTool.HookedFish!=null}\t{threats.BiteSequence}"));
                        lastLog=elapsed;
                    }
                    if(departed && elapsed-departureAt>8)break;
                    yield return null;
                }
            }
            FishingRecorder.Stop();
            mix.Save(Path.Combine(folder,"listener.wav"));
            Destroy(mix);
            yield return Until(()=>recorder.Drained,6,"Final video frame did not finish GPU readback");
            File.WriteAllLines(Path.Combine(folder,"stages.txt"),stages);
            foreach(var id in Enumerable.Range(1,10).Select(i=>"H"+i.ToString("D2")))
                if(!ids.Contains(id))report.views.Add(new View{id=id,error="Scenario was not visible from the owned camera on this run."});
            if(!started || !departed)throw new InvalidOperationException("Recorded sequence did not resolve an encounter. Retain it as an incomplete attempt.");
            void Shot(string id)
            {
                if(!ids.Add(id))return;
                UiQaProbe.CapturePeerCamera(Path.Combine(folder,id+".png"),1920,true);
                report.views.Add(new View{id=id,owner=host.OwnerId,peer=peer.OwnerId,eye=eye.transform.position,forward=eye.transform.forward,
                    fov=eye.fieldOfView,specimen="Angler",encounterStage=threats.AnglerStage.ToString(),quarry=subject.SpeciesId,
                    predatorViewport=eye.WorldToViewportPoint(body.position),quarryViewport=eye.WorldToViewportPoint(subject.transform.position),
                    peerViewport=eye.WorldToViewportPoint(peer.transform.position+Vector3.up*EyeHeight),lines=peer.GetComponent<HarpoonTool>().HookedFish?1:0});
            }
        }
        bool Stations(FishActor fish,Vector3 predator,out Vector3 fisher,out Vector3 observer)
        {
            fisher=observer=default;
            Vector3 away=Vector3.ProjectOnPlane(fish.transform.position-predator,Vector3.up).normalized;
            if(away.sqrMagnitude<.1f || Vector3.Distance(fish.transform.position,predator)>42)return false;
            foreach(float yaw in new[]{0f,35f,-35f,70f,-70f})
            {
                Vector3 axis=Quaternion.AngleAxis(yaw,Vector3.up)*away;
                fisher=fish.transform.position+axis*3.3f+Vector3.up*.15f;
                if(Vector3.Distance(fisher,predator)<24 || !StationClear(fisher) || !ClearFish(fisher,fish))continue;
                foreach(float side in new[]{3f,-3f})
                {
                    observer=fisher+axis*3.5f+Vector3.Cross(Vector3.up,axis)*side+Vector3.up*.45f;
                    if(Vector3.Distance(observer,predator)<26 || !StationClear(observer) || !ClearFish(observer,fish))continue;
                    if(!Physics.Linecast(observer,fisher,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return true;
                }
            }
            return false;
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
        Vector3? FindCover(Vector3 predator)
        {
            Vector3 eyePos=eye.transform.position;
            Vector3 lateral=Vector3.Cross(Vector3.up,predator-eyePos).normalized;
            foreach(float step in new[]{1.5f,-1.5f,3f,-3f,5f,-5f})
            foreach(float drop in new[]{0f,-.7f,-1.5f})
            {
                var candidate=eyePos+lateral*step+Vector3.up*drop;
                if(!MarineSpawn.InOpenWater(1,candidate,.4f) || !MarineSpawn.ClearLeg(eyePos,candidate,.3f,7))continue;
                int rays=ClearRaysFrom(candidate,predator);
                if(rays>0 && rays<5)return candidate-Vector3.up*EyeHeight;
            }
            return null;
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
