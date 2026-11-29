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
            if(!threats || !threats.enabled || !threats.Reef.Active)throw new InvalidOperationException("Wild reef director is inactive.");
            Vector3 shoal=NereidDecorativeShoals.ShallowShoal;
            var sector=new Vector3(19,-6,-27);
            // Set starting positions before recording. After the first frame only normal diver controls and AI advance.
            subject=FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.Mode==FishMode.Roam && !f.RequiresPartner)
                .OrderBy(f=>(f.transform.position-sector).sqrMagnitude).FirstOrDefault();
            if(!subject)throw new InvalidOperationException("No ordinary first-horizon catch within the fishing grounds");
            Vector3 sight=Vector3.ProjectOnPlane(subject.transform.position-sector,Vector3.up).normalized;
            if(sight.sqrMagnitude<.2f)sight=Vector3.forward;
            Vector3 fisher=subject.transform.position-sight*4f;
            peer.Teleport(fisher-Vector3.up*EyeHeight);
            yield return PeerLook(subject.transform.position);
            Vector3 observer=fisher-sight*6f+Vector3.Cross(Vector3.up,sight)*3f;
            yield return AtMark(observer-Vector3.up*EyeHeight,shoal);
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
            int bites=threats.BiteSequence;
            bool started=false,departed=false;
            float began=Time.unscaledTime, nextPeerAim=began+3, departureAt=0;
            if((threats.AnglerStage.ToString()=="Watching" || threats.AnglerStage.ToString()=="Recovery") &&
                Vector3.Distance(eye.transform.position,threats.AnglerPosition)>12)Shot("H01");
            double lastLog=-1;
            using(var log=new StreamWriter(Path.Combine(folder,"encounter.tsv")))
            {
                log.WriteLine("elapsed_s\tstage\trange_m\tin_view\tclear_rays\tpeer_hook\tbite_sequence");
                while(Time.unscaledTime-began<105)
                {
                    if(host.IsDead)break;
                    float elapsed=Time.unscaledTime-began;
                    string stage=threats.AnglerStage.ToString();
                    Vector3 pos=threats.AnglerPosition;
                    float distance=Vector3.Distance(eye.transform.position,pos);
                    int clear=ClearRays(pos);
                    bool visible=OnScreen(pos);
                    var peerTool=peer.GetComponent<HarpoonTool>();
                    if(elapsed>2 && elapsed<5 && OnScreen(shoal) && Vector3.Distance(eye.transform.position,shoal)<21f)Shot("H02");
                    if(elapsed>4 && !started)
                    {
                        var broad=Vector3.Lerp(shoal,pos,.62f);
                        host.LookAtConsole(broad);
                        if(elapsed>10 && distance>15f)host.QaSwimToward(broad,.24f);
                    }
                    if(elapsed>=4 && Time.unscaledTime>=nextPeerAim && !peerTool.HookedFish && subject.Mode==FishMode.Roam)
                    {
                        nextPeerAim=Time.unscaledTime+2f;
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
                        host.LookAtConsole(Vector3.Lerp(pos,peer.transform.position,.16f));
                        if(distance>18 && stage!="Pursuit")host.QaSwimToward(pos,.18f);
                    }
                    if(visible && clear>0)
                    {
                        if(distance>=12)Shot("H03");
                        if(clear<5 && distance>=5)Shot("H04");
                        if(distance>=19)Shot("H05");
                        if(stage=="Survey" || stage=="Circle")Shot("H06");
                        if(peerTool.HookedFish && OnScreen(peer.transform.position) &&
                            (stage=="Investigate" || stage=="Circle" || stage=="Display" || stage=="Pursuit"))Shot("H07");
                        if(stage=="Pursuit" && distance<12 || threats.BiteSequence>bites && distance<10)Shot("H08");
                        if(started && OnScreen(peer.transform.position) && Vector3.Distance(host.transform.position,peer.transform.position)>2f)Shot("H10");
                    }
                    if(started && (stage=="Recovery" || stage=="Watching") && !departed)
                    {departed=true; departureAt=elapsed;}
                    if(departed && elapsed-departureAt>4 && (stage=="Recovery" || stage=="Watching"))Shot("H09");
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
                    fov=eye.fieldOfView,specimen=threats.AnglerStage.ToString(),lines=peer.GetComponent<HarpoonTool>().HookedFish?1:0});
            }
        }
        bool OnScreen(Vector3 point)
        {
            var vp=eye.WorldToViewportPoint(point);
            return vp.z>0 && vp.x>.04f && vp.x<.96f && vp.y>.04f && vp.y<.96f;
        }
        int ClearRays(Vector3 position)
        {
            int clear=0;
            var origin=eye.transform.position;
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
