#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Raid.Nereid;
using Raid.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Raid
{
    public sealed partial class FishingTrial
    {
        readonly HashSet<string> vfxStills = new();
        FishingFrameTrial vfxTiming;
        Camera vfxEye;
        string vfxFolder,vfxScenario,vfxPrefix="";
        FishActor vfxSubject;
        bool vfxFilm, vfxClean;
        readonly string[] ordinaryKinds={"Needlefish","Lanternfish","Bristlefish","Sailray"};
        static string VfxArg(string key)
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,key);
            return at>=0 && at+1<args.Length?args[at+1]:null;
        }

        IEnumerator VfxReview(string scenario)
        {
            vfxFolder=Path.GetDirectoryName(reportPath);
            vfxScenario=scenario;
            vfxEye=host.Motor.GetComponentInChildren<Camera>();
            vfxFilm=VfxArg("-raid-vfx-mode")=="capture";
            vfxClean=VfxArg("-raid-vfx-effects")=="off";
            if(int.TryParse(VfxArg("-raid-vfx-fps"),out int targetFps))
            { QualitySettings.vSyncCount=0;Application.targetFrameRate=targetFps; }
            if(!vfxFilm){vfxTiming=gameObject.AddComponent<FishingFrameTrial>();vfxTiming.Open(vfxFolder);}
            if(vfxFilm)UiRoot.Instance.Settings.fov=FishingReviewRecorder.Enabled?60:65;
            if(vfxFilm && VfxArg("-raid-vfx-film")=="on")
                FishingRecorder.Begin(Path.Combine(vfxFolder,"movie"),220,30,true);
            Check($"Owned camera {Screen.width}x{Screen.height}; API {SystemInfo.graphicsDeviceType}; " +
                $"quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}; timeScale {Time.timeScale}; " +
                $"target rate {Application.targetFrameRate}; capture {vfxFilm}; renderer mute {vfxClean}.");
            switch(scenario)
            {
                case "Return": yield return ReviewReturns(); break;
                case "Dorsal": case "Grazing": case "Caudal": yield return VfxFight(scenario); break;
                case "Cruise": yield return VfxCruise(); break;
                case "Fauna": yield return VfxFauna(); break;
                case "School": yield return VfxSchool(false); break;
                case "Blast": yield return VfxSchool(true); break;
                case "Reservoir": yield return VfxReservoir(); break;
                case "Defense": yield return VfxDefense(); break;
                case "Soak": yield return VfxSoak(); break;
                case "Budget": yield return VfxBudget(); break;
                case "LateJoin": yield return VfxFight(scenario);break;
                case "Recovery":case "LastEscape":case "Coop":case "Rescue":case "Break":case "Bottom":case "Needlefish":case "Lanternfish":case "Bristlefish":case "Sailray":
                    yield return VfxFight(scenario);break;
                default:throw new ArgumentException(scenario);
            }
            if(vfxTiming)vfxTiming.EndSegment();
            if(FishingRecorder.Active){FishingRecorder.Stop();yield return Wait(()=>FishingRecorder.Active.Drained,15,"Movie did not drain.");}
        }

        void Segment(string label)
        {
            Phase(vfxPrefix+label);
            if(vfxTiming)vfxTiming.BeginSegment(vfxPrefix+label);
        }

        void Plate(string id)
        {
            if(!vfxFilm || !vfxStills.Add(id))return;
            if(!FishingReviewRecorder.Enabled)UiQaProbe.CapturePeerCamera(Path.Combine(vfxFolder,id+".png"),1920,true);
            var subject=vfxSubject;
            string state=subject?subject.Mode+"/"+subject.Behaviour:"";
            File.AppendAllText(Path.Combine(vfxFolder,"stills.tsv"),FormattableString.Invariant(
                $"{id}\t{Time.realtimeSinceStartupAsDouble:F4}\t{vfxEye.transform.position:F3}\t{vfxEye.transform.forward:F3}\t{subject?.SpeciesId}\t{state}\t{subject?.HookCount}\t{subject?.CargoId}\n"));
        }

        IEnumerator Watch(float seconds, bool aim=true)
        {
            float end=Time.unscaledTime+seconds;
            do {
                if(aim && vfxSubject)host.Motor.LookAtConsole(vfxSubject.transform.position);
                yield return null;
            }while(Time.unscaledTime<end);
        }

        static readonly Vector3 GalleryWater=new(38,-8.8f,-42);

        IEnumerator VfxFauna()
        {
            // Photograph the editable production prefabs through the player's underwater
            // camera. Keep the reef, fog, exposure and lights from the playable location.
            var point=GalleryWater+Vector3.up*.6f;
            var species=new[]{"Needlefish","Lanternfish","Bristlefish","Sailray","Rammer","Remora",
                "Thief","Abductor","Stalker","NetEel","SilverShoal","RiftShoal","DeepShoal"};
            foreach(var name in species)
            {
                var prefab=TripoSwimRig.Prefab(name);
                Require(prefab!=null,"Missing Tripo prefab "+name);
                var specimen=Instantiate(prefab);
                try
                {
                    var rig=specimen.GetComponent<TripoSwimRig>();
                    float scale=Enum.TryParse(name,out DefenseSpecies _)?DefenseAtmosphereView.Stock.bodyScale:
                        name=="NetEel"?world.threats.tuning.eelScale:name.EndsWith("Shoal",StringComparison.Ordinal)?.34f:1f;
                    specimen.transform.localScale=Vector3.one*scale;
                    var bounds=rig.skin.sharedMesh.bounds;
                    var eye=ClearCamera(point,Mathf.Max(1.25f,bounds.size.magnitude*scale*1.04f));
                    var heading=Vector3.Cross((point-eye).normalized,Vector3.up);
                    specimen.transform.rotation=Quaternion.LookRotation(heading+((eye-point).normalized*.24f));
                    specimen.transform.position=point-specimen.transform.TransformVector(bounds.center);
                    host.Motor.Teleport(eye-Vector3.up*.6f);
                    host.Motor.LookAtConsole(point);
                    yield return NaturalLight();
                    yield return Watch(.45f,false);
                    Segment("Fauna-"+name);
                    Plate(name);
                }
                finally { Destroy(specimen); }
                yield return null;
            }
        }

        IEnumerator NaturalLight()
        {
            var lamp=vfxEye.transform.Find("Diver helmet inspection light")?.GetComponent<Light>();
            if(!lamp || host.Motor.IsInside)yield break;
            yield return Pause(.38f);
            if(!lamp.enabled)yield break;
            var device=Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
            InputSystem.QueueStateEvent(device,new KeyboardState(Key.L));yield return null;
            InputSystem.QueueStateEvent(device,new KeyboardState());yield return null;
        }

        Vector3 ClearCamera(Vector3 target,float radius)
        {
            foreach(float pitch in new[]{.11f,.29f,-.10f})
            foreach(float bearing in new[]{-90f,45f,90f,0f,135f,-45f,180f,-135f})
            {
                Vector3 side=(Quaternion.Euler(0,bearing,0)*Vector3.forward+Vector3.up*pitch).normalized;
                Vector3 eye=target+side*radius;
                if(Physics.CheckSphere(eye,.42f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                if(!Physics.Raycast(eye,-side,radius-.65f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    return eye;
            }
            throw new InvalidOperationException("No unobstructed observation point at "+target);
        }

        IEnumerator VfxCruise()
        {
            for(int i=0;i<ordinaryKinds.Length;i++)
            {
                var fish=vfxSubject=Fish(ordinaryKinds[i]);
                var point=GalleryWater+Vector3.up*.5f;
                var facing=Quaternion.LookRotation(new Vector3(.17f,.03f,.98f));
                fish.StageFishingReplay(810100+i,point);fish.SetArtMark(point,facing);
                host.Motor.Teleport(ClearCamera(point,6.4f)-Vector3.up*.6f);
                host.Motor.LookAtConsole(point);
                yield return Watch(.85f);yield return NaturalLight();
                Segment("Cruise-"+ordinaryKinds[i]);
                float until=Time.unscaledTime+5;
                while(fish.Behaviour is not (FishBehaviour.Cruise or FishBehaviour.Hover or FishBehaviour.Forage)
                    && Time.unscaledTime<until)yield return Watch(.15f);
                if(fish.Behaviour is FishBehaviour.Cruise or FishBehaviour.Hover or FishBehaviour.Forage)
                {
                    // Record the same fish at ordinary settings, side-on, while the server still reports peaceful swimming.
                    if(vfxFilm)
                    {
                        Vector3 flank=fish.transform.right;
                        Vector3 near=fish.transform.position+flank*2.65f+Vector3.up*.14f;
                        if(!Physics.CheckSphere(near,.4f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        {
                            host.Motor.Teleport(near-Vector3.up*.6f);
                            host.Motor.LookAtConsole(fish.transform.position);
                            yield return null;
                        }
                    }
                    if(fish.Behaviour is FishBehaviour.Cruise or FishBehaviour.Hover or FishBehaviour.Forage)Plate("F0"+(i+1));
                }
                yield return Watch(2.3f);
                // A separate closer look lets an artist inspect the real body. The settled distance remains unmodified above.
                if(vfxFilm)
                {
                    var eye=ClearCamera(fish.transform.position,2.05f);
                    host.Motor.Teleport(eye-Vector3.up*.6f);yield return Watch(.16f);
                    Plate("F0"+(i+1)+"-detail");yield return Watch(1.3f);
                }
            }
        }

        IEnumerator VfxSchool(bool blast)
        {
            Vector3 center=GalleryWater;
            int idx=0;
            foreach(var species in ordinaryKinds)
            {
                var fish=Fish(species);
                var p=center+new Vector3((idx-1.5f)*1.3f,.23f*Mathf.Sin(idx),idx*.31f);
                fish.StageFishingReplay(810200+idx,p);
                fish.SetArtMark(p,Quaternion.LookRotation(new Vector3(1,.05f,(idx%2==0?1:-1)*.3f)));
                idx++;
            }
            host.Motor.Teleport(ClearCamera(center,blast?10.5f:6.5f)-Vector3.up*.6f);host.Motor.LookAtConsole(center);
            yield return NaturalLight();
            yield return Watch(.9f,false);Segment(blast?"Blast":"School");
            if(!blast){yield return Watch(7,false);Plate("School");yield break;}
            int before=world.DroppedCount;
            var charge=new TechRig{kind="charge",mode="fuse",serial=811202,depth=world.CurrentDepth,position=center,timer=1.1f};
            world.Team.rigs.Add(charge);
            yield return Wait(()=>charge.mode=="spent",8,"Live charge failed to detonate.");
            yield return Pause(.11f);Plate("F20");
            yield return Pause(.36f);Plate("F20-dispersal");
            yield return Wait(()=>world.DroppedCount>before,4,"Blast did not disperse any catch.");
            Check($"Authoritative detonation produced {world.DroppedCount-before} loose catch objects.");
            yield return Watch(3,false);
        }

        IEnumerator ReviewHook(string scenario, FishActor fish)
        {
            var fx = vfxEye.GetComponentInChildren<HarpoonShotFx>();
            Require(fx && host.AttachedContact.Resolve(out _, out _, out _, out _), "Missing owned hook.");
            if (scenario == "Caudal") Require(host.AttachedContact.tail, "Server did not confirm the caudal surface.");
            var line = fx.GetComponentInChildren<LineRenderer>();
            Renderer skin = fish.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!skin) skin = fish.ImpactSurface(false).GetComponent<Renderer>();
            Require(skin, "No rendered fish surface.");
            Check($"Inspecting {skin.GetType().Name} for {fish.SpeciesId}.");
            var block = new MaterialPropertyBlock();
            var edges = UiRoot.Instance.hud.pullEdges;
            byte EdgeAlpha()
            {
                var mesh = edges.canvasRenderer.GetMesh();
                return mesh && mesh.vertexCount > 0 ? mesh.colors32.Max(c => c.a) : (byte)0;
            }
            using var trace = new StreamWriter(Path.Combine(vfxFolder, "hook.csv"));
            trace.WriteLine("time,lineLength,slack,tension,bow,knotError,maxEdgeAlpha,skinTint");
            float hookAt = Time.unscaledTime;
            bool checkedMenu = false;
            while (Time.unscaledTime - hookAt < 7f && host.HookedFish == fish)
            {
                host.Motor.LookAtConsole(fish.transform.position + Vector3.up * .4f + Vector3.forward * .9f);
                if (host.AttachedContact.Resolve(out _, out var contact, out _, out _))
                {
                    Vector3 from = line.GetPosition(0), chord = fx.LineKnot - from;
                    float bow = 0;
                    for (int i = 1; i < line.positionCount - 1; i++)
                        bow = Mathf.Max(bow, Vector3.ProjectOnPlane(line.GetPosition(i) - from, chord).magnitude);
                    float slack = Mathf.Max(0, host.LineLength - Vector3.Distance(host.FishingAnchor, contact));
                    byte alpha = EdgeAlpha();
                    skin.GetPropertyBlock(block);
                    float tint = block.GetColor("_StripeTint").a;
                    trace.WriteLine(FormattableString.Invariant($"{Time.unscaledTime:F4},{host.LineLength:F4},{slack:F4},{host.LineTension:F4},{bow:F4},{Vector3.Distance(fx.CableEnd, fx.LineKnot):F6},{alpha},{tint:F4}"));
                    Require(tint == 0, "Fish has a lifecycle tint in its renderer property block.");
                    if (alpha >= 16 && Time.unscaledTime - hookAt > 1f)
                    {
                        if (scenario != "Grazing" || checkedMenu) break;
                        UiRoot.Instance.ShowPage(UiPage.Pause);
                        yield return Pause(.1f);
                        Require(EdgeAlpha() == 0, "Fishing light survived opening the pause menu.");
                        UiRoot.Instance.ShowPage(UiPage.None);
                        yield return Pause(.25f);
                        checkedMenu = true;
                    }
                }
                yield return null;
            }
            Check($"Verified {fx.VerifiedFrames} frames, depth {fx.MinSkinDepth:F4}, exposure {fx.MinExposedShaft:F4}, tip error {fx.MaxTipError:F6}, knot error {fx.MaxKnotError:F6} m.");
            Require(fx.VerifiedFrames >= 6 && fx.MinSkinDepth > .012f && fx.MinExposedShaft > .01f
                && fx.MaxKnotError < .001f && fx.MaxTipError < .001f, "Barb lost its moving surface.");
            if (scenario == "Grazing") Require(checkedMenu, "No visible pull reached the pause test.");
            int releaseAlpha = EdgeAlpha();
            Require(host.QaReleaseOwned(), "Owner could not release line.");
            yield return Wait(() => !host.HookedFish, 2, "Line did not release.");
            float released = Time.unscaledTime;
            int fadeFrames = 0;
            while (Time.unscaledTime - released < 1.2f)
            {
                int alpha = EdgeAlpha();
                if (alpha > 0 && alpha < releaseAlpha) fadeFrames++;
                skin.GetPropertyBlock(block);
                trace.WriteLine(FormattableString.Invariant($"{Time.unscaledTime:F4},{host.LineLength:F4},,{host.LineTension:F4},,,{alpha},{block.GetColor("_StripeTint").a:F4}"));
                yield return null;
            }
            Require(EdgeAlpha() == 0 && (releaseAlpha < 4 || fadeFrames > 1), "Release skipped the fade or left a visible edge.");
            Check($"Release alpha {releaseAlpha}/255, {fadeFrames} intermediate frames, final alpha {EdgeAlpha()}/255; pause checked {checkedMenu}.");
        }

        IEnumerator ReviewReturns()
        {
            host.Motor.Teleport(GalleryWater);
            var fx = vfxEye.GetComponentInChildren<HarpoonShotFx>();
            Require(fx, "Owned shot presentation missing.");
            foreach (bool turn in new[] { false, true })
            {
                Vector3 aim = new Vector3(-.25f, .18f, 1f).normalized;
                host.Motor.LookAtConsole(host.FishingAnchor + aim * 10);
                yield return Pause(host.tuning.fireCooldown + .3f);
                int shots = fx.AcceptedShotCount;
                Require(host.QaFireOwned(), "Ordinary miss was refused.");
                yield return Wait(() => fx.Phase == HarpoonShotFx.CablePhase.Retracting, 2, "No return after miss.");
                float started = Time.unscaledTime;
                Vector3 startPosition = host.Motor.transform.position;
                if (turn) host.Motor.QaMoveOwned(Vector2.right, .43f);
                float minAngle = 180, maxAngle = 0;
                int frames = 0;
                while (fx.Phase == HarpoonShotFx.CablePhase.Retracting)
                {
                    Vector3 home = fx.GetComponentInChildren<LineRenderer>().GetPosition(0) - fx.LineKnot;
                    if (home.magnitude > .8f)
                    {
                        float angle = Vector3.Angle(fx.BoltPoint - fx.LineKnot, home);
                        minAngle = Mathf.Min(angle, minAngle);
                        maxAngle = Mathf.Max(angle, maxAngle);
                        frames++;
                    }
                    if (turn)
                        host.Motor.LookAtConsole(host.FishingAnchor + Quaternion.Euler(0, (Time.unscaledTime - started) * 55, 0) * aim * 10);
                    yield return null;
                }
                Require(frames > 1 && fx.AcceptedShotCount == shots + 1 && !host.HookedFish, "Expected one empty return.");
                float travel = Vector3.Distance(startPosition, host.Motor.transform.position);
                if (turn) Require(travel > .08f, "Diver did not move during the turning return.");
                Require(minAngle > 90, "Returning spear led with its point.");
                Check($"Turn {turn}, outward tip vs cable to muzzle {minAngle:F1}..{maxAngle:F1} degrees over {frames} frames, return {Time.unscaledTime-started:F3} s, diver travel {travel:F3} m.");
                yield return Pause(.5f);
            }
        }

        IEnumerator VfxFight(string scenario)
        {
            string kind=ordinaryKinds.Contains(scenario)?scenario:(scenario=="Bottom" || scenario=="LastEscape")?"Needlefish":"Bristlefish";
            var fish=vfxSubject=Fish(kind);
            var opticalStudy=VfxArg("-raid-study-wake");
            if(!string.IsNullOrEmpty(opticalStudy))FishingWakeStudy.Observe(fish,vfxFolder,opticalStudy);
            // Clear lane used by the two-owner fishing regression. For the bottom case the production terrain ray sets height.
            var pos=GalleryWater+Vector3.up*.5f;
            if(scenario=="Bottom")
            {
                pos=GalleryWater;
                Require(Physics.Raycast(pos+Vector3.up,Vector3.down,out var ground,45,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),"No ground under fish.");
                pos=ground.point+Vector3.up*.85f;
            }
            helper.Motor.Teleport(pos+new Vector3(4,-.55f,-1.8f));
            fish.StageFishingReplay(2401027,pos);
            float distance=scenario=="Bottom"?2.9f:2.85f;
            if(float.TryParse(VfxArg("-raid-review-distance"),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out float framing))distance=Mathf.Clamp(framing,1.25f,6f);
            Vector3 station=scenario switch
            {
                "Dorsal" => pos + new Vector3(.35f, 2.65f, -.65f),
                "Grazing" => pos + new Vector3(.83f, .22f, -2.7f),
                _ => ClearCamera(pos,distance)
            };
            host.Motor.Teleport(station-Vector3.up*.6f);
            host.Motor.LookAtConsole(pos);
            yield return Pause(.05f);yield return NaturalLight();
            float deadline=Time.unscaledTime+7f,nextShot=FishingReviewRecorder.Enabled?Time.unscaledTime+.85f:0,nextPose=0;
            bool caudal = scenario == "Caudal";
            var shotSurface = fish.ImpactSurface(caudal)?.GetComponent<MeshCollider>();
            Require(shotSurface && shotSurface.sharedMesh, "Missing requested fishing contact mesh.");
            var faces = caudal ? shotSurface.sharedMesh.triangles : null;
            var vertices = caudal ? shotSurface.sharedMesh.vertices : null;
            while(host.HookedFish!=fish && Time.unscaledTime<deadline)
            {
                if(Time.unscaledTime>=nextPose)
                {
                    fish.SetArtMark(pos,Quaternion.Euler(0,FishingReviewRecorder.Enabled?9:61,0));nextPose=Time.unscaledTime+.22f;
                    Physics.SyncTransforms();
                }
                var surface=shotSurface;
                if(surface && surface.enabled)
                {
                    var origin=vfxEye.transform.position;var bounds=surface.bounds;
                    if (caudal)
                    {
                        // Imported contact meshes share vertices with the body. Aim at an
                        // actual fin triangle, since the mesh bounds may enclose the entire fish.
                        int stride = Mathf.Max(1, faces.Length / (3 * 48)) * 3;
                        for (int i = 0; i < faces.Length; i += stride)
                        {
                            var centroid = (vertices[faces[i]] + vertices[faces[i+1]] + vertices[faces[i+2]]) / 3;
                            Vector3 point = surface.transform.TransformPoint(centroid);
                            if (Physics.Raycast(origin, point - origin, out var fin, host.tuning.maxRange, host.tuning.hitMask,
                                QueryTriggerInteraction.Ignore) && fin.collider == surface)
                            {
                                host.Motor.LookAtConsole(fin.point);
                                break;
                            }
                        }
                    }
                    else foreach(float u in new[]{0f,.32f,-.32f,.68f,-.68f})
                    {
                        var contact=bounds.center+Vector3.Scale(bounds.extents,new Vector3(u,.10f,u));
                        if(!Physics.Raycast(origin,contact-origin,out var hit,host.tuning.maxRange,host.tuning.hitMask,QueryTriggerInteraction.Ignore)
                            ||hit.collider.GetComponentInParent<FishActor>()!=fish)continue;
                        host.Motor.LookAtConsole(hit.point);break;
                    }
                    Vector3 muzzle=host.FishingAnchor;
                    if(Time.unscaledTime>=nextShot && Physics.Raycast(muzzle,host.Motor.AimDirection,out var aim,
                        host.tuning.maxRange,host.tuning.hitMask,QueryTriggerInteraction.Ignore)
                        && aim.collider.GetComponentInParent<FishActor>()==fish && (!caudal || aim.collider == surface)
                        && Vector3.Angle(vfxEye.transform.forward,host.Motor.AimDirection)<3.5f)
                    {
                        Plate("Aim-"+kind);
                        if(host.QaFireOwned()){nextShot=Time.unscaledTime+host.tuning.fireCooldown+.15f;Plate("F05");}
                    }
                }
                yield return null;
            }
            Require(host.HookedFish==fish,"No confirmed first-hit shot on "+kind+" at "+pos);
            Plate("F06");
            Segment(scenario=="Coop"?"Heavy-opening":scenario=="Bottom"?"Bottom":fish.RequiresPartner?"Heavy":"Ordinary");
            yield return Watch(.31f);
            VfxFightPlate(fish);
            if(scenario is "Dorsal" or "Grazing" or "Caudal")
            {
                yield return ReviewHook(scenario, fish);
                yield break;
            }
            if(scenario=="LateJoin"){yield return VfxLateJoin(fish);yield break;}
            if(scenario=="Break"){if(FishingReviewRecorder.Enabled)host.Motor.QaMoveOwned(Vector2.down,12);yield return VerifyViewAfterLineBreak(fish);Plate("F13");yield break;}
            if(scenario=="Rescue")
            {
                yield return VerifyGripAndFriendTether(fish);
                yield break;
            }
            if (scenario == "Recovery")
            {
                yield return HookPeer(fish);
                yield return Wait(() => fish.HookCount == 2 && ReadClient()?.activeBoltOwners?.Distinct().Count() == 2,
                    6, "Second camera did not see both active harpoons.");
                yield return VerifyCrewRecovery(fish, world.ProgressKey(helper.Motor), world.Team.Treasury,
                    world.Team.tank.Select(item => item.id).OrderBy(id => id).ToArray(), world.Team.deliveredIds.ToArray());
                yield break;
            }
            if(scenario=="Coop")
            {
                // Alternate station puts the actual second shooter to the left of the catch.
                float angle = VfxArg("-raid-crew-view") == "crossing" ? 100f : -24f;
                yield return HookPeer(fish, angle);
                yield return Wait(()=>fish.HookCount==2 && helper.HookedFish==fish,4,"Second owner missed.");
                Segment("Cooperative");
                yield return Watch(.45f);
                Plate("F14");if(!FishingReviewRecorder.Enabled)Send("capture",0,"F14-peer.png");
                yield return Watch(4);
                if(vfxTiming){vfxTiming.EndSegment();yield break;}
                if(FishingReviewRecorder.Enabled)
                {
                    Require(fish.TugSequence>0 && fish.HookCount==2,"Two independent hooks did not survive the first surge.");
                    Check($"Two anglers stayed attached through tug {fish.TugSequence}.");
                    yield break;
                }
                StageCooperativePull(fish);remoteReeling=true;
                yield return Reel(fish,true);remoteReeling=false;Send("fish_reel",0);
                if(fish.Mode==FishMode.Captured)Plate("F12");yield break;
            }
            if(scenario=="LastEscape")
            {
                var until=Time.unscaledTime+32;
                while(host.HookedFish==fish && Time.unscaledTime<until && fish.Behaviour!=FishBehaviour.LastEscape)
                {
                    host.Motor.LookAtConsole(fish.transform.position);
                    var away=(host.FishingAnchor-fish.transform.position).normalized;
                    var target=fish.transform.position+away*(host.tuning.captureRange*1.35f)-Vector3.up*.6f;
                    var delta=target-host.Motor.transform.position;
                    host.Motor.QaSwimToward(host.Motor.transform.position+delta.normalized*4.5f,delta.magnitude>.14f?.3f:0);
                    yield return null;
                }
                host.Motor.QaSwimToward(default,0);
                Require(fish.Behaviour==FishBehaviour.LastEscape,"Near-hand swim did not trigger an authoritative last escape.");
                Plate("LastEscape");yield return Watch(1.1f);yield break;
            }
            if(FishingReviewRecorder.Enabled && !fish.RequiresPartner)yield return Watch(3.1f);
            if(fish.RequiresPartner && scenario!="Sailray"){yield return Watch(7);yield break;}
            if(fish.RequiresPartner)
            {
                yield return HookPeer(fish);StageCooperativePull(fish);remoteReeling=true;
            }
            yield return Reel(fish);if(remoteReeling){remoteReeling=false;Send("fish_reel",0);}
            if(vfxTiming){vfxTiming.EndSegment();yield break;}
            Plate("F12");
            if(!fish.RequiresPartner)
            {
                long landed=host.CatchIdInSlot(TechSlot.FirstPocket);
                Require(landed>0 && landed==fish.CargoId && host.SelectSlot(TechSlot.FirstPocket),"Landed fish is missing from its real inventory slot.");
                yield return Wait(()=>vfxEye.GetComponentsInChildren<CatchFishModel>().Any(model=>model.CargoId==landed),3,"Held catch identity is missing.");
                host.Motor.Teleport(ClearCamera(GalleryWater,3.5f)-Vector3.up*.6f);
                host.Motor.LookAtConsole(GalleryWater+Vector3.up*1.3f);
                yield return Pause(.65f);
                Plate("F12-in-hands");yield return Pause(.6f);
                var control=world.container.GetComponentInChildren<CargoDispatch>();
                foreach(var offset in new[]{new Vector3(2.14f,-.18f,-.4f),new Vector3(2.14f,-.18f,-.92f),new Vector3(1.12f,-.30f,-.35f)})
                {
                    host.Motor.Teleport(control.Frame.TransformPoint(offset));host.Motor.LookAtConsole(control.Frame.position);
                    yield return Pause(.40f);if(CargoDispatch.CanLoad(world,host.Motor))break;
                }
                Require(CargoDispatch.CanLoad(world,host.Motor),"Cage opening occluded.");
                long id=host.CatchIdInSlot(TechSlot.FirstPocket);
                var count=world.Team.cargo.Count;
                host.SelectSlot(TechSlot.FirstPocket);yield return Pause(.14f);
                Require(host.QaPrimaryOwned(),"Catch pocket rejected LMB at cage.");
                yield return Wait(()=>world.Team.cargo.Any(c=>c.id==id) && world.Team.cargo.Count>count,4,"Pocket catch failed to enter cage.");
                // Stay on the water side of the mesh after the real LMB deposit and frame the remaining swimmer.
                var cargo=world.container.GetComponentInChildren<WetCargoShoal>(true);
                yield return Wait(()=>cargo && cargo.ModelFor(id),4,"Deposited fish has no visible cage model.");
                var animal=cargo.ModelFor(id);
                var outside=world.container.position+new Vector3(3.45f,.07f,.13f);
                host.Motor.Teleport(outside);host.Motor.LookAtConsole(animal.position);
                yield return Pause(.32f);yield return NaturalLight();
                float settle=Time.unscaledTime+.5f;
                while(Time.unscaledTime<settle){host.Motor.LookAtConsole(animal.position);yield return null;}
                Plate("F18");yield return Pause(2);
            }
        }

        IEnumerator VfxLateJoin(FishActor fish)
        {
            Segment("LateJoinHolding");
            DiverMotor visitor=null;
            yield return Wait(()=>
            {
                visitor=DiverMotor.ServerDivers.FirstOrDefault(d=>d && d!=host.Motor && d!=helper.Motor && d.IsServerInitialized);
                return visitor!=null;
            },40,"Third independent owner did not enter.");
            Require(host.HookedFish==fish && fish.HookCount==1,"First hook expired before live join.");
            int first=fish.HookSequence;
            var observe=ClearCamera(fish.transform.position,3.1f);
            visitor.Teleport(observe-Vector3.up*.6f);
            Vector3 aim=Quaternion.LookRotation(fish.transform.position-observe).eulerAngles;
            var joinFolder=VfxArg("-raid-vfx-late-dir");
            var id=Guid.NewGuid().ToString("N");
            File.WriteAllText(Path.Combine(joinFolder,"request.json"),JsonUtility.ToJson(new UiQaProbe.Request{
                id=id,action="view",number=aim.y,number2=Mathf.DeltaAngle(0,aim.x)}));
            yield return Wait(()=>
            {
                try {return JsonUtility.FromJson<UiQaProbe.Snapshot>(File.ReadAllText(Path.Combine(joinFolder,"state.json")))?.request==id;}
                catch(IOException){return false;}catch(ArgumentException){return false;}
            },8,"Late observer view was not acknowledged.");
            yield return Pause(1.15f);
            Require(fish.HookSequence==first && fish.HookCount==1,"Unexpected hook before the second shot.");
            Check($"Joined owner {visitor.OwnerId} observed object {fish.ObjectId}, cargo {fish.CargoId}, preexisting hook sequence {first}.");
            Segment("LateJoinSecondHook");
            yield return HookPeer(fish);
            yield return Wait(()=>fish.HookCount==2 && fish.HookSequence==first+1,6,"New helper hook did not increment exactly once.");
            yield return Pause(1.35f);
            Check($"The same observer witnessed a new real secondary hook, sequence {fish.HookSequence}; both owners remain attached.");
        }

        IEnumerator VfxSoak()
        {
            for(int round=1;round<=3;round++)
            {
                vfxPrefix="Cycle"+round+"-";
                yield return VfxFight("Bristlefish");
                var fish=vfxSubject;
                Require(host.HookedFish==fish && host.QaReleaseOwned(),"Owned cycle release refused.");
                yield return Wait(()=>host.HookedFish==null && fish.HookCount==0,5,"Cycle left a hook attached.");
                // The normal escape/recovery path makes the same actor available again.
                yield return Wait(()=>fish.Mode==FishMode.Roam,24,"Ordinary escaped fish did not recover.");
                Segment("Settled");yield return Watch(3.5f,false);
                Check($"Cycle {round} ended with zero hooks, actor {fish.ObjectId} returned to Roam.");
            }
            vfxPrefix="";
        }

        IEnumerator VfxReservoir()
        {
            for(int i=0;i<8;i++)
                Require(world.Team.Deposit(new CatchItem(811010+i,2,0,1,1,1,species:ordinaryKinds[i%4])),"Tank fixture rejected catch.");
            yield return Wait(()=>world.View.tank.Count>=8,5,"Replicated catch stock did not reach tank.");
            var vessel=NereidVessel.Active.transform;
            var field=vessel.GetComponentInChildren<DefenseFieldView>(true);
            var shoal=world.container.GetComponentInChildren<WetCargoShoal>(true);
            yield return Wait(()=>shoal && shoal.TankCount>=4 && shoal.ModelFor(811010),8,
                "Rendered tank roster unavailable. Network items: "+world.View.tank.Count);
            Vector3 center=Vector3.zero;int visible=0;
            for(int i=0;i<8;i++)
            {
                var body=shoal.ModelFor(811010+i);
                if(body && body.gameObject.activeInHierarchy){center+=body.position;visible++;}
            }
            Require(visible>=4,"Fewer than four live reservoir models.");
            center/=visible;
            Vector3 eye=field?field.ContactWorld(center+vessel.right*100,3.0f):center+vessel.right*7;
            host.Motor.Teleport(eye-Vector3.up*.6f);
            host.Motor.LookAtConsole(center);
            yield return Pause(.20f);yield return NaturalLight();
            Segment("Reservoir");yield return Watch(3,false);
            if(vfxFilm)
            {
                Plate("F19-context");
                // Follow two identified stock models from the water under the contact field.
                var first=shoal.ModelFor(811010);var other=shoal.ModelFor(811011);
                var pair=(first.position+other.position)*.5f;
                host.Motor.Teleport(ClearCamera(pair,2.8f)-Vector3.up*.6f);
                yield return NaturalLight();
                float settle=Time.unscaledTime+.75f;
                while(Time.unscaledTime<settle){host.Motor.LookAtConsole((first.position+other.position)*.5f);yield return null;}
            }
            Plate("F19");
            if(vfxFilm)
            {
                var subject=shoal.ModelFor(811011);var mesh=subject.GetComponentInChildren<Renderer>();
                Require(mesh,"Selected lanternfish has no visible tank mesh.");
                var focus=mesh.bounds.center;
                float radius=Mathf.Clamp(mesh.bounds.extents.magnitude*2.3f,1,2.1f);
                host.Motor.Teleport(ClearCamera(focus,radius)-Vector3.up*.6f);
                float settle=Time.unscaledTime+.33f;
                while(Time.unscaledTime<settle){host.Motor.LookAtConsole(mesh.bounds.center);yield return null;}
                Plate("F19-stock-811011");
                Check("Close reservoir frame follows the live renderer of stocked Lanternfish cargo 811011.");
            }
            yield return Watch(4,false);
        }

        IEnumerator VfxDefense()
        {
            RestoreThreats();
            Require(world.threats && world.threats.DefenseFixtureBegin(.85f,15),"Defense event refused.");
            var ship=NereidVessel.Active.transform;
            host.Motor.Teleport(ship.TransformPoint(new Vector3(12,0,-.8f)));
            host.Motor.LookAtConsole(ship.TransformPoint(new Vector3(0,1,0)));
            yield return Pause(.6f);world.threats.DefenseFixtureForceAssault();
            for(int i=0;i<3;i++)world.threats.DefenseFixtureSpawn(i%2==0?DefenseSpecies.Rammer:DefenseSpecies.Remora,false,i,12+i);
            Segment("Defense");yield return Watch(4,false);Plate("Defense");yield return Watch(4,false);
        }

        void VfxFightPlate(FishActor fish)
        {
            if(!vfxFilm || fish!=vfxSubject)return;
            if(host.HookedFish==fish && vfxScenario is not ("Break" or "Rescue" or "Dorsal" or "Grazing" or "Caudal"))
                host.Motor.LookAtConsole(fish.transform.position);
            bool struggling=fish.Mode==FishMode.Struggling &&
                fish.Behaviour is FishBehaviour.Lateral or FishBehaviour.Surge or FishBehaviour.Flee or FishBehaviour.LastEscape;
            if(struggling)
            {
                Plate(fish.RequiresPartner?"F08":"F07");
                Plate(vfxScenario=="Bottom"?"F16":"F17");
            }
            if(fish.Behaviour==FishBehaviour.SurgeWindup)Plate("F09");
            if(fish.Behaviour==FishBehaviour.Surge)Plate("F10");
            if(fish.Behaviour==FishBehaviour.Weakened || fish.Mode==FishMode.Tired)Plate("F11");
        }
    }
}
#endif
