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
        IEnumerator WildFilm(string scenario, Transform hunter)
        {
            bool fishing = scenario is "fish" or "crew" or "quiet";
            bool crew = scenario == "crew";
            var director = world.threats;
            var gun = host.GetComponent<HarpoonTool>();
            var peerGun = peer.GetComponent<HarpoonTool>();
            // Preset the two divers at fishing grounds before starting the take. The landmarks
            // are authored locations. No actor, sightline, outcome or reef state is staged.
            Vector3 landmark = new(37,-8,-44);
            Vector3 station = scenario switch {
                "open" => new(30,-3.7f,-21), "kelp" => new(33.6f,-12.8f,-36.8f),
                "attack" => new(34,-7.3f,-36), "quiet" => new(16,-7,-17),
                _ => new(33,-8,-35)
            };
            if (scenario == "kelp") landmark = new(33,-9.7f,-47);
            if (fishing)
            {
                if (scenario == "quiet") landmark = station + new Vector3(2,-1,-10);
                yield return PrepareWildCast(station,landmark,crew);
                station = eye.transform.position;
            }
            else
            {
                yield return AtMark(station-Vector3.up*EyeHeight,landmark);
                if (scenario == "attack")
                {
                    var mark = landmark + Vector3.up*.45f;
                    if (StationClear(mark)) peer.Teleport(mark-Vector3.up*EyeHeight);
                }
            }
            report.phase = "Wild encounter / " + scenario;
            Write();
            var listener=eye.GetComponentInChildren<AudioListener>();
            if (!listener || !listener.enabled)throw new InvalidOperationException("No active diver listener.");
            var mix=listener.gameObject.AddComponent<FoundationListenerCapture>();
            mix.Begin(105);
            // Render the owner's real HUD in the same camera stack for the take. Overlay
            // canvases ordinarily render after the offscreen camera recorder has finished.
            using var filmedHud=new FilmedHud(eye);
            var recorder=FishingRecorder.Begin(Path.Combine(folder,"frames"),105,15,true);
            var ids=new HashSet<string>();
            int startBite=director.BiteSequence, lastBite=startBite, shots=0;
            float began=Time.unscaledTime, nextSample=0, nextShot=0, lastContact=-100, nextPull=0;
            bool hooked=gun.HookedFish && gun.HookedFish.HookCount>0, retreated=false, helped=false, sidestepped=false, movedOn=false;
            float duration=scenario=="attack"?48:scenario=="cover"?38:fishing?32:30;
            using (var log=new StreamWriter(Path.Combine(folder,"wild.tsv")){AutoFlush=true})
            {
                log.WriteLine("seconds	stage	passage	range	viewport_x	viewport_y	visible_rays	owner_line	peer_line	peer_grip	fish	fish_mode	tension	stamina	catches	shots	bite_seq	victim	host_health	peer_health	host_oxygen	peer_oxygen	host_x	host_y	host_z	pred_x	pred_y	pred_z	yaw	pitch	peer_in_view	fish_in_view");
                while (!host.IsDead && Time.unscaledTime-began<duration)
                {
                    float t=Time.unscaledTime-began;
                    Vector3 pos=hunter.position;
                    var vp=eye.WorldToViewportPoint(pos);
                    float distance=Vector3.Distance(eye.transform.position,pos);
                    bool inView=OnScreen(pos) && hunter.gameObject.activeInHierarchy;
                    int rays=inView ? ClearRays(pos) : 0;
                    bool hasLine=gun.HookedFish && gun.HookedFish.HookCount>0;
                    bool peerSeen=OnScreen(peer.transform.position+Vector3.up*.4f) && ClearRays(peer.transform.position)>0;
                    bool fishSeen=subject && OnScreen(subject.transform.position) && ClearRays(subject.transform.position)>0;
                    bool closeSight=inView && rays>=3 && distance<8f;
                    if (hasLine) hooked=true;
                    var stage=director.AnglerStage;
                    if (fishing && !hooked && !hasLine && subject && subject.Mode==FishMode.Roam &&
                        t>=nextShot && HarpoonTool.AimCast(gun.tuning,host.transform.position+Vector3.up*EyeHeight,
                            host.AimDirection,out var hit) && hit.collider.GetComponentInParent<FishActor>()==subject)
                    {
                        if (gun.QaFireOwned())shots++;
                        nextShot=t+gun.tuning.fireCooldown+.02f;
                    }
                    if (hasLine && t>=nextPull)
                    {
                        bool pull=t>2.2f && t%2.4f<1.8f && !gun.HookedFish.Surging && !gun.HookedFish.SurgeWarning && gun.HookedFish.Tension<.77f;
                        gun.QaHoldOwned(false,pull?.62f:0);
                        nextPull=t+.42f;
                    }
                    if(fishing && !crew && !sidestepped && t>4)
                    {
                        sidestepped=true;
                        host.QaMoveOwned(new Vector2(-.48f,.32f),1.65f);
                    }
                    if(fishing && !movedOn && hooked && !hasLine && t>9)
                    {
                        movedOn=true;
                        host.QaMoveOwned(new Vector2(.1f,.66f),2.5f);
                    }
                    if(crew && hasLine && !helped)
                    {
                        helped=true;
                        yield return Remote(new UiQaProbe.Request{action="fish_grip",number=12});
                    }
                    if (scenario=="retreat" && !retreated && t>3 && stage!=ThreatDirector.HuntStage.Watching)
                    {
                        retreated=true;
                        host.QaMoveOwned(new Vector2(.22f,-1),6);
                    }
                    if(inView && rays>=4 && distance>15 && stage is ThreatDirector.HuntStage.Survey or ThreatDirector.HuntStage.Watching)
                        Plate("Far");
                    if(inView && rays>0 && rays<5)Plate("Obscured");
                    if(inView && rays==0 && director.ReefPassage==ThreatDirector.ReefPass.InCover)Plate("RockCover");
                    if(closeSight)Plate("Near");
                    if(hasLine && fishSeen)Plate("Fishing");
                    if(hasLine && peerSeen && inView && rays>0)Plate("FishingEncounter");
                    if(inView && rays>0 && stage==ThreatDirector.HuntStage.Display)Plate("Warning");
                    if(inView && rays>0 && stage==ThreatDirector.HuntStage.Pursuit)Plate("Approach");
                    if(director.BiteSequence>lastBite)
                    {
                        lastContact=t;lastBite=director.BiteSequence;
                        Plate("Bite");
                    }
                    if(t-lastContact>.18f && t-lastContact<1.2f)Plate("ContactAftermath");
                    if(t>=nextSample)
                    {
                        nextSample=t+.09f;
                        var hp=host.transform.position;var cam=eye.transform.eulerAngles;
                        log.WriteLine(FormattableString.Invariant($"{t:F3}	{stage}	{director.ReefPassage}	{distance:F2}	{vp.x:F3}	{vp.y:F3}	{rays}	{hasLine}	{peerGun.HookedFish!=null}	{peerGun.AssistTarget==host}	{(subject?subject.SpeciesId:"")}	{(subject?subject.Mode.ToString():"")}	{(subject?subject.Tension:0):F3}	{(subject?subject.Stamina:0):F3}	{gun.CatchCount}	{shots}	{lastBite}	{director.BiteVictim}	{host.Health:F1}	{peer.Health:F1}	{host.Oxygen:F1}	{peer.Oxygen:F1}	{hp.x:F2}	{hp.y:F2}	{hp.z:F2}	{pos.x:F2}	{pos.y:F2}	{pos.z:F2}	{cam.y:F2}	{cam.x:F2}	{peerSeen}	{fishSeen}"));
                    }
                    yield return null;
                    void Plate(string id)
                    {
                        if(t<.24f || !ids.Add(id))return;
                        UiQaProbe.CapturePeerCamera(Path.Combine(folder,id+".png"),1920,true);
                        report.views.Add(new View{id=id,owner=host.OwnerId,peer=peer.OwnerId,eye=eye.transform.position,forward=eye.transform.forward,
                            fov=eye.fieldOfView,specimen="Stalker",encounterStage=stage.ToString(),quarry=subject?subject.SpeciesId:"",
                            predatorViewport=vp,quarryViewport=subject?eye.WorldToViewportPoint(subject.transform.position):default,
                            peerViewport=eye.WorldToViewportPoint(peer.transform.position),lines=hasLine?gun.HookedFish.HookCount:0});
                    }
                }
            }
            FishingRecorder.Stop();
            mix.Save(Path.Combine(folder,"listener.wav"));
            Destroy(mix);
            yield return Until(()=>recorder.Drained,8,"Capture readback did not complete.");
            if(fishing && !hooked)throw new InvalidOperationException("The owner did not hook a wild fish in this take.");
            if(scenario=="attack" && director.BiteSequence<=startBite)
                throw new InvalidOperationException("This take did not prove a damaging contact.");
        }

        sealed class FilmedHud : IDisposable
        {
            readonly (Canvas canvas,Camera camera,float distance,Vector3 position,Quaternion rotation,Vector3 scale)[] overlays;

            public FilmedHud(Camera owner)
            {
                overlays=UnityEngine.Object.FindObjectsByType<Canvas>()
                    .Where(c=>c.isActiveAndEnabled && c.isRootCanvas && c.renderMode==RenderMode.ScreenSpaceOverlay)
                    .Select(c=>(c,c.worldCamera,c.planeDistance,c.transform.localPosition,c.transform.localRotation,c.transform.localScale))
                    .ToArray();
                foreach(var saved in overlays)
                {
                    saved.canvas.renderMode=RenderMode.ScreenSpaceCamera;
                    saved.canvas.worldCamera=owner;
                    saved.canvas.planeDistance=owner.nearClipPlane+.02f;
                }
                Canvas.ForceUpdateCanvases();
            }

            public void Dispose()
            {
                foreach(var saved in overlays)
                {
                    if(!saved.canvas)continue;
                    saved.canvas.planeDistance=saved.distance;
                    saved.canvas.worldCamera=saved.camera;
                    saved.canvas.renderMode=RenderMode.ScreenSpaceOverlay;
                    saved.canvas.transform.SetLocalPositionAndRotation(saved.position,saved.rotation);
                    saved.canvas.transform.localScale=saved.scale;
                }
                Canvas.ForceUpdateCanvases();
            }
        }

        IEnumerator PrepareWildCast(Vector3 grounds, Vector3 landmark, bool crew)
        {
            var gun=host.GetComponent<HarpoonTool>();
            float timeout=Time.unscaledTime+32, nextShot=0;
            while(Time.unscaledTime<timeout)
            {
                var fishes=FindObjectsByType<FishActor>().Where(f=>f.depthTier==1 && f.InHabitat && f.Mode==FishMode.Roam &&
                    (crew || !f.RequiresPartner)).OrderBy(f=> Vector3.Distance(f.transform.position,grounds) +
                       (crew && !f.RequiresPartner ? 17 : 0)).Take(12);
                foreach(var target in fishes)
                {
                    var fish=target.transform.position;
                    // The reef rather than the predator determines which way the fishing player faces.
                    var heading=Vector3.ProjectOnPlane(landmark-fish,Vector3.up).normalized;
                    if(heading.sqrMagnitude<.5f)heading=Vector3.back;
                    foreach(float yaw in new[]{0f,-35f,35f,70f,-70f,135f})
                    {
                        var axis=Quaternion.AngleAxis(yaw,Vector3.up)*heading;
                        var spot=fish-axis*(crew?3.2f:2.65f)+Vector3.up*.16f;
                        if(!StationClear(spot) || !ClearFish(spot,target))continue;
                        subject=target;
                        host.Teleport(spot-Vector3.up*EyeHeight);
                        if(crew)
                        {
                            var mark=spot+Vector3.Cross(Vector3.up,axis)*.66f-axis*.71f;
                            if(StationClear(mark))peer.Teleport(mark-Vector3.up*EyeHeight);
                            yield return PeerLook(spot+axis*1.6f);
                        }
                        yield return null;
                        float alignUntil=Time.unscaledTime+1.55f;
                        while(Time.unscaledTime<alignUntil)
                        {
                            // Record the actual struggle from its first confirmed hook. In an unfocused
                            // standalone player a submitted shot can still miss a freely moving fish
                            // on the next network tick. Only the authoritative line starts the take.
                            if(gun.HookedFish && gun.HookedFish.HookCount>0)
                            {
                                subject=gun.HookedFish;
                                yield break;
                            }
                            if(target.Mode==FishMode.Roam && Time.unscaledTime>=nextShot && AimAtFish(target))
                            {
                                Physics.SyncTransforms();
                                if(HarpoonTool.AimCast(gun.tuning,host.transform.position+Vector3.up*EyeHeight,host.AimDirection,out var ray)
                                    && ray.collider.GetComponentInParent<FishActor>()==target && gun.QaFireOwned())
                                    nextShot=Time.unscaledTime+gun.tuning.fireCooldown+.02f;
                            }
                            yield return null;
                        }
                    }
                }
                yield return null;
            }
            throw new InvalidOperationException("No confirmed owner harpoon line from an unobstructed natural fishing station.");
        }
    }
}
#endif
