using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Raid.Nereid;
using Raid.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    // Review the actual scene in an isolated play session. No screenshots, cameras or test seeds are saved in Assets.
    [InitializeOnLoad]
    public static class ReefExpeditionReview
    {
        const string Key = "Raid.ReefReview.", Preview = "raid.world.previewSeed";
        static readonly int[] Seeds = { -1480706813, 424242, 20261202, 7919 };
        static int index, frames;
        static bool ready;
        static double started;

        static ReefExpeditionReview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key + "active", false))
                    return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    index = 0;
                    frames = 0;
                    ready = false;
                    started = EditorApplication.timeSinceStartup;
                    if (SessionState.GetBool(Key + "diver", false)) StartGardenDive();
                    else EditorApplication.update += Tick;
                }
                if (state == PlayModeStateChange.EnteredEditMode)
                    Restore();
            };
        }

        [MenuItem("RAID/World/Review first reef expedition")]
        public static void Start()
        {
            StartReview(false);
        }

        [MenuItem("RAID/World/Review reef gardens as a diver")]
        public static void StartDive() => StartReview(true);

        static void StartReview(bool diver)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                return;
            SessionState.SetBool(Key + "active", true);
            SessionState.SetBool(Key + "diver", diver);
            SessionState.SetBool(Key + "hadSeed", PlayerPrefs.HasKey(Preview));
            SessionState.SetInt(Key + "seed", PlayerPrefs.GetInt(Preview));
            SessionState.SetBool(Key + "mute", EditorUtility.audioMasterMute);
            string path = Path.GetFullPath("Library/ReefReviews/" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(path);
            SessionState.SetString(Key + "output", path);
            EditorUtility.audioMasterMute = true;
            EditorApplication.EnterPlaymode();
        }

        static void Restore()
        {
            EditorApplication.update -= Tick;
            if (SessionState.GetBool(Key + "hadSeed", false))
                PlayerPrefs.SetInt(Preview, SessionState.GetInt(Key + "seed", 0));
            else
                PlayerPrefs.DeleteKey(Preview);
            PlayerPrefs.Save();
            EditorUtility.audioMasterMute = SessionState.GetBool(Key + "mute", false);
            SessionState.EraseBool(Key + "active");
            SessionState.EraseBool(Key + "diver");
            RaidWorld.EditorReviewSavePath = null;
        }

        static async void StartGardenDive()
        {
            string dir = SessionState.GetString(Key+"output","");
            try
            {
                var session = Object.FindAnyObjectByType<RaidSession>();
                if (!session) throw new InvalidOperationException("Open the first reef gameplay scene.");
                string campaign = Path.Combine(dir,"review-campaign.json");
                int seed = SessionState.GetInt(Key+"seed",0);
                if (seed == 0) seed = Seeds[0];
                TeamSave.Save(campaign, new TeamProgress {worldSeed=seed});
                RaidWorld.EditorReviewSavePath = campaign;
                using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0)))
                    session.localTransport.SetPort((ushort)((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port);
                session.HostLocal();
                double limit = EditorApplication.timeSinceStartup + 60;
                DiverMotor diver;
                while (!(diver = DiverMotor.ServerDivers.FirstOrDefault(d => d.IsOwner)) ||
                       !RaidWorld.Instance || RaidWorld.Instance.Team == null || RaidWorld.Instance.TravelRemaining > 0)
                {
                    if (EditorApplication.timeSinceStartup > limit) throw new TimeoutException("Local dive did not start.");
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                var reef = ProceduralReef.Active;
                if (!reef || reef.BuiltSeed != seed)
                    throw new InvalidOperationException("The host did not load the review campaign's reef.");
                Physics.SyncTransforms();
                var cam = diver.GetComponentInChildren<Camera>();
                var garden = reef.Layout.CoralReefs.OrderBy(f => new Vector2(f.position.x,f.position.z).sqrMagnitude).First();
                var forest = reef.Layout.GiantKelp.OrderBy(f => new Vector2(f.position.x,f.position.z).sqrMagnitude).First();
                var sun = new Vector3(-.49f,0,-.21f).normalized;
                await Photograph("garden",garden,8,1.2f);
                await Photograph("garden-wide",garden,garden.radius+6,3.8f);
                await Photograph("canopy",forest,forest.radius+3,forest.height*.46f);
                var station=reef.Layout.Dungeons.First(d=>d.inRift && d.kind==DungeonKind.FloodedStation);
                var route=reef.Layout.CaveRoutes.First(c=>c.leadsToStation);
                var galleryEntrance=route.floor[0];
                var outward=Vector3.ProjectOnPlane(galleryEntrance-route.floor[1],Vector3.up).normalized;
                await PhotographFrom("cave-mouth",OnFloor(galleryEntrance+outward*11,2.1f),OnFloor(galleryEntrance,2.5f));
                await PhotographFrom("laboratory-approach",OnFloor(route.floor[3],1.3f),
                    station.World(0,2,station.rooms[0].size.y*.5f));
                var hall=station.rooms[0];
                float entryZ = hall.size.y*.5f;
                await PhotographFrom("main-entrance",station.World(.8f,2.1f,entryZ+11.5f),
                    station.World(0,2.2f,entryZ+3));
                await PhotographFrom("service-entrance",station.World(station.EscapeDoor.x+.7f,station.EscapeSill+2,station.EscapeOutlet-7),
                    station.World(station.EscapeDoor.x,station.EscapeSill+1.6f,station.EscapeOutlet+1));
                await PhotographFrom("laboratory",station.World(0,1.3f,hall.size.y*.5f-1.6f),
                    station.World(-hall.size.x*.16f,hall.galleryDeck*.88f,-hall.size.y*.33f));
                await PhotographFrom("laboratory-gallery",station.World(hall.size.x*.31f,hall.galleryDeck+1.4f,hall.size.y*.29f),
                    station.World(-hall.size.x*.32f,hall.height*.32f,-hall.size.y*.30f));
                var bay = station.rooms.Skip(1).OrderByDescending(r => r.size.sqrMagnitude).First();
                await PhotographFrom("laboratory-wing",station.World(bay.centre.x-bay.size.x*.29f,1.35f,bay.centre.y-bay.size.y*.33f),
                    station.World(bay.centre.x+bay.size.x*.18f,bay.height*.42f,bay.centre.y+bay.size.y*.30f));
                var roomReport = new StringBuilder();
                foreach (var volume in Object.FindAnyObjectByType<NereidShipLayout>().dryCompartments)
                    if (volume.room) roomReport.AppendLine(volume.room.name+" "+Vector3.Scale(volume.localBounds.size,volume.room.lossyScale).ToString("F1"));
                foreach (var room in station.rooms)
                    roomReport.AppendLine("lab X/Y/Z "+new Vector3(room.size.x,room.height,room.size.y).ToString("F1"));
                File.WriteAllText(Path.Combine(dir,"dimensions.txt"), roomReport.ToString());
                // The review runs in the background. Keep the normal RPC axis path active
                // while the editor's Game view does not have OS keyboard focus.
                UI.UiRoot.Instance?.ShowPage(UI.UiPage.None);
                bool inputWasActive = UI.UiInputGate.Active;
                try
                {
                    UI.UiInputGate.Active = false;
                    await ReviewSwim(dir,diver,reef,station);
                    await ReviewStationAccess(dir,diver,station);
                }
                finally { UI.UiInputGate.Active = inputWasActive; }
                File.WriteAllText(Path.Combine(dir,"complete.txt"),"Local host, submerged diver, active volumetric water.");

                Vector3 OnFloor(Vector3 p,float height) =>
                    reef.Bed.Raycast(new Ray(p+Vector3.up*160,Vector3.down),out var hit,360)
                        ? hit.point+Vector3.up*height : p+Vector3.up*height;

                async Awaitable Photograph(string name, Feature site, float distance, float aimHeight)
                {
                    var target = site.position + Vector3.up * aimHeight;
                    Vector3 feet = default;
                    float best = float.NegativeInfinity;
                    foreach (float yaw in new[] {48f,-48f,78f,-78f,15f,-15f,110f,-110f,160f})
                    {
                        var q = site.position - Quaternion.Euler(0,yaw,0)*sun*distance;
                        if (!reef.Bed.Raycast(new Ray(q+Vector3.up*150,Vector3.down),out var bed,350)) continue;
                        var eye = bed.point+Vector3.up*4.2f;
                        var sight = target-eye;
                        float free = Physics.SphereCast(eye,.4f,sight.normalized,out var hit,sight.magnitude,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? hit.distance/sight.magnitude : 1f;
                        float score = free*5 - Mathf.Abs(sight.normalized.y-.16f) - .001f*Mathf.Abs(yaw-48);
                        if (score <= best) continue;
                        best = score;
                        feet = bed.point+Vector3.up*2.7f;
                    }
                    if (float.IsNegativeInfinity(best)) throw new InvalidOperationException("No submerged viewpoint.");
                    await PhotographFrom(name,feet,target);
                }

                async Awaitable PhotographFrom(string name,Vector3 feet,Vector3 target)
                {
                    diver.Teleport(feet);
                    double settle = EditorApplication.timeSinceStartup+2.4;
                    do
                    {
                        diver.LookAtConsole(target);
                        await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                    } while (EditorApplication.timeSinceStartup<settle);
                    if (diver.IsInside || Shader.GetGlobalFloat("_NereidUnified")<.5f)
                        throw new InvalidOperationException("The diver's underwater optics are inactive.");
                    var rt = RenderTexture.GetTemporary(1280,720,24,RenderTextureFormat.ARGB32);
                    var texture = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                    var previous = RenderTexture.active;
                    try
                    {
                        UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,new UnityEngine.Rendering.RenderPipeline.StandardRequest {destination=rt});
                        RenderTexture.active=rt;
                        texture.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                        texture.Apply();
                        File.WriteAllBytes(Path.Combine(dir,name+".png"),texture.EncodeToPNG());
                        File.AppendAllText(Path.Combine(dir,"optics.txt"),name+" | "+reef.BuiltSeed+" | "+cam.transform.position+
                            " | sun radiance "+Shader.GetGlobalVector("_NereidSunRadiance")+" | garden light "+Shader.GetGlobalFloat("_NereidGardenSunlight")+Environment.NewLine);
                    }
                    finally
                    {
                        RenderTexture.active=previous;
                        RenderTexture.ReleaseTemporary(rt);
                        Object.Destroy(texture);
                    }
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(dir,"exception.txt"),e.ToString());
                Debug.LogException(e);
            }
            EditorApplication.ExitPlaymode();
        }

        static async Awaitable ReviewStationAccess(string dir, DiverMotor diver, DungeonPlan station)
        {
            var report = new StringBuilder();
            float front = station.rooms[0].size.y*.5f;
            var mainOuter = station.World(0,1.8f,front+10);
            var mainInner = station.World(0,1.8f,front-2);
            var rearOuter = station.World(station.EscapeDoor.x,station.EscapeSill+1.6f,station.EscapeOutlet-4);
            var rearInner = station.World(station.EscapeDoor.x,station.EscapeSill+1.6f,station.EscapeDoor.y+2);
            await Cross("main in",mainOuter,mainInner);
            await Cross("main out",mainInner,mainOuter);
            await Cross("service in",rearOuter,rearInner);
            await Cross("service out",rearInner,rearOuter);

            async Awaitable Cross(string label, Vector3 start, Vector3 end)
            {
                diver.Teleport(start);
                var axis = (end-start).normalized;
                float until = Time.fixedTime + Vector3.Distance(start,end)/2 + 3;
                while (Time.fixedTime < until && Vector3.Dot(end-diver.transform.position,axis) > .3f)
                {
                    diver.LookAtConsole(end+axis*4+Vector3.up*.6f);
                    diver.QaMoveOwned(Vector2.up,2);
                    await Awaitable.FixedUpdateAsync(Application.exitCancellationToken);
                }
                diver.QaMoveOwned(Vector2.zero,2);
                float miss = Vector3.Distance(diver.transform.position,end);
                report.AppendLine($"{label} | route {Vector3.Distance(start,end):F2} m | distance to target {miss:F2} m");
                File.WriteAllText(Path.Combine(dir,"station-swim.txt"),report.ToString());
                if (miss>1.3f) throw new InvalidOperationException(label+" blocked at "+diver.transform.position);
            }
        }

        static async Awaitable ReviewSwim(string dir, DiverMotor diver, ProceduralReef reef, DungeonPlan station)
        {
            var log = new StringBuilder();
            var entrance = station.rooms[0];
            var start = station.World(0, 2, entrance.size.y*.30f);
            diver.Teleport(start);
            await Stroke(Vector2.zero, 3f);
            float sheltered = Vector3.Distance(start,diver.transform.position);
            float openDrift = 0, strokeSpeed = 0, coastDistance = 0;
            // Choose an unobstructed horizontal corridor well inside the playable shelf.
            foreach (float bearing in new[] {52f, 115f, 210f, 310f})
            {
                var heading = Quaternion.Euler(0,bearing,0)*Vector3.forward;
                var xz = heading*71;
                if (!reef.Bed.Raycast(new Ray(xz+Vector3.up*160,Vector3.down),out var floor,360)) continue;
                start = new Vector3(xz.x,Mathf.Max(-10f,floor.point.y+15f),xz.z);
                if (Physics.CheckSphere(start,1.2f,~0,QueryTriggerInteraction.Ignore) ||
                    Physics.SphereCast(start,.8f,heading,out _,14,~0,QueryTriggerInteraction.Ignore)) continue;
                diver.Teleport(start);
                diver.LookAtConsole(start+heading*100+Vector3.up);
                await Stroke(Vector2.zero, 1);
                start = diver.transform.position;
                await Stroke(Vector2.zero, 6);
                openDrift = Vector3.Distance(start,diver.transform.position);
                var cc = diver.GetComponent<CharacterController>();
                log.AppendLine($"authority={diver.IsServerInitialized} collider={cc.enabled}/{cc.minMoveDistance} fixed={Time.fixedDeltaTime} inside={diver.IsInside} walking={diver.IsWalking} trapped={diver.IsTrapped} helpless={diver.IsHelpless} hp={diver.Health} noclip={diver.CheatNoclip} blocked={Raid.UI.UiInputGate.Blocked}");
                var current = reef.Layout.AmbientCurrent(start,diver.tuning.ambientCurrentSpeed);
                log.AppendLine("ambient "+current.ToString("F3")+" m/s; position "+start);
                var push = diver.transform.position;
                await Stroke(Vector2.up, .24f);
                log.AppendLine($"start 0.24 s: travel={Vector3.Dot(diver.transform.position-push-current*.24f,heading):F3} m");
                await Stroke(Vector2.up, 1.16f);
                log.AppendLine($"after stroke position={diver.transform.position:F3} controller velocity={cc.velocity:F3} aim={diver.AimDirection:F3}");
                var cruise = diver.transform.position;
                float cruiseTime = Time.fixedTime;
                await Stroke(Vector2.up,.5f);
                strokeSpeed = Vector3.Dot(diver.transform.position-cruise,heading)/(Time.fixedTime-cruiseTime);
                var release = diver.transform.position;
                float releaseTime = Time.fixedTime;
                foreach (float dt in new[]{.12f,.38f,.50f})
                {
                    await Stroke(Vector2.zero,dt);
                    float time = Time.fixedTime-releaseTime;
                    coastDistance = Vector3.Dot(diver.transform.position-release-current*time,heading);
                    log.AppendLine("release t="+time.ToString("F2")+" relative travel="+coastDistance.ToString("F3"));
                }
                break;
            }
            log.AppendLine($"station 3 s = {sheltered:F3} m; open sea 6 s = {openDrift:F3} m; cruise = {strokeSpeed:F3} m/s");
            File.WriteAllText(Path.Combine(dir,"swimming.txt"),log.ToString());
            if (sheltered > .15f || openDrift < .3f || openDrift > 1.9f || strokeSpeed < 2 || coastDistance < .30f || coastDistance > 2.4f)
                throw new InvalidOperationException("Swimming review outside expected bounds. See swimming.txt.");

            async Awaitable Stroke(Vector2 axes, float duration)
            {
                diver.QaMoveOwned(axes,8);
                float until = Time.fixedTime + duration;
                do { await Awaitable.FixedUpdateAsync(Application.exitCancellationToken); } while (Time.fixedTime+.001f < until);
            }
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;
            string path = SessionState.GetString(Key + "output", "");
            try
            {
                var reef = ProceduralReef.Active;
                if (!reef || !reef.Bed)
                {
                    if (EditorApplication.timeSinceStartup - started > 50)
                        throw new InvalidOperationException("Open the first reef gameplay scene before starting the review.");
                    return;
                }
                if (!ready)
                {
                    reef.Build(Seeds[index]);
                    frames = Time.frameCount;
                    ready = true;
                    return;
                }
                if (Time.frameCount - frames < 3)
                    return;
                Physics.SyncTransforms();
                Capture(reef, path);
                if (++index < Seeds.Length)
                {
                    ready = false;
                    return;
                }
                File.WriteAllText(Path.Combine(path, "complete.txt"), "Captured " + index + " coasts.");
                Debug.Log("[RAID World] Expedition review saved to " + path);
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(path, "exception.txt"), e.ToString());
                Debug.LogException(e);
            }
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void Capture(ProceduralReef reef, string output)
        {
            var coast = reef.Layout;
            var station = coast.Dungeons.Find(d => d.inRift) ?? coast.Dungeons.Find(d => d.kind == DungeonKind.FloodedStation);
            if (station == null)
                throw new InvalidOperationException("No station for seed " + coast.Seed);
            string dir = Directory.CreateDirectory(Path.Combine(output, coast.Seed.ToString())).FullName;
            var report = new StringBuilder().AppendLine(coast.Form + " / " + station.stationType + " / " + coast.Fingerprint().ToString("X16"));
            var source = Camera.main ?? Object.FindAnyObjectByType<Camera>();
            var temp = new GameObject("Expedition review camera");
            var cam = temp.AddComponent<Camera>();
            var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            var frame = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            var renderers = reef.Bed.transform.parent.GetComponentsInChildren<MeshRenderer>();
            var flags = renderers.Select(r => r.enabled).ToArray();
            Vector3 Bed(Vector2 p, float h)
            {
                if (reef.Bed.Raycast(new Ray(new Vector3(p.x, 500, p.y), Vector3.down), out var hit, 1000))
                    return hit.point + Vector3.up * h;
                return coast.OnBed(p, h);
            }
            void Shot(string name, Vector3 eye, Vector3 target)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    float range = r.GetComponent<Collider>() ? reef.Tuning.solidRange : reef.Tuning.detailRange;
                    r.enabled = (r.bounds.ClosestPoint(eye) - eye).sqrMagnitude < range * range;
                }
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                cam.Render();
                RenderTexture.active = rt;
                frame.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                frame.Apply();
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), frame.EncodeToPNG());
            }
            void Passage(string name, Vector3 a, Vector3 b)
            {
                Vector3 travel = b - a;
                bool blocked = Physics.SphereCast(a, .39f, travel.normalized, out var hit, travel.magnitude, Physics.DefaultRaycastLayers,
                                                  QueryTriggerInteraction.Ignore);
                report.AppendLine(name + (blocked ? " BLOCKED " + hit.collider.name + " at " + hit.point : " clear"));
            }
            void StationPassage(DungeonPlan site, string name, Vector3 a, Vector3 b)
            {
                // Standard diver capsule: radius .35 m, full height 1.8 m. Sweep both
                // ways because a one-sided triangle can pass a cast from only one side.
                Vector3 stem = Vector3.up*.55f, axis = (b-a).normalized;
                float length = Vector3.Distance(a,b);
                foreach (var direction in new[]{axis,-axis})
                {
                    var from = direction == axis ? a : b;
                    var overlaps = Physics.OverlapCapsule(from-stem,from+stem,.35f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    if (overlaps.Length != 0)
                        report.AppendLine(name+" BLOCKED at start "+from+" by "+overlaps[0].name+" local "+Local(from));
                    else if (Physics.CapsuleCast(from-stem,from+stem,.35f,direction,out var hit,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    {
                        report.AppendLine(name+" BLOCKED "+hit.collider.name+" at "+hit.point+" local "+Local(hit.point)+" normal "+hit.normal);
                        if (hit.collider is MeshCollider mesh && hit.triangleIndex >= 0)
                        {
                            var ids=mesh.sharedMesh.triangles;
                            var vertices=mesh.sharedMesh.vertices;
                            var face=Enumerable.Range(hit.triangleIndex*3,3).Select(k=>Local(mesh.transform.TransformPoint(vertices[ids[k]])));
                            report.AppendLine("  triangle "+string.Join(" ",face));
                        }
                    }
                    else report.AppendLine(name+" clear");
                }
                string Local(Vector3 p) => (Quaternion.Inverse(Quaternion.Euler(0,site.yaw,0))*(p-site.origin)).ToString("F2");
            }
            // Choose a reachable camera point along the intended view; terrain and physical props both count.
            Vector3 Approach(Vector3 target, Vector3 preferred, float distance)
            {
                var horizontal = Vector3.ProjectOnPlane(preferred, Vector3.up).normalized;
                Vector3 best = target + horizontal * distance;
                float bestScore = float.NegativeInfinity;
                foreach (float yaw in new[] { 0, 24, -24, 52, -52, 85, -85, 130, -130, 180 })
                {
                    var q = target + (Quaternion.Euler(0, yaw, 0) * horizontal) * distance;
                    var p = new Vector2(q.x, q.z);
                    for (int step = 0; step < 4; step++)
                    {
                        var eye = Bed(p, 2.2f + 1.9f * step);
                        var ray = target - eye;
                        if (Physics.CheckSphere(eye, .42f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            continue;
                        float free = Physics.Raycast(eye, ray.normalized, out var h, ray.magnitude, Physics.DefaultRaycastLayers,
                                                     QueryTriggerInteraction.Ignore)
                                         ? Mathf.Min(1, h.distance / ray.magnitude)
                                         : 1;
                        float score = free * 6f - .001f * Mathf.Abs(yaw) - step * .075f - Mathf.Abs(ray.normalized.y) * .65f;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = eye;
                        }
                    }
                }
                return best;
            }
            try
            {
                if (source)
                    cam.CopyFrom(source);
                cam.enabled = false;
                cam.targetTexture = rt;
                cam.aspect = 16f / 9f;
                cam.fieldOfView = 67;
                cam.nearClipPlane = .065f;
                var fork = coast.FirstFork;
                var lockRig = Object.FindAnyObjectByType<NereidAirlock>();
                var hatch = lockRig ? lockRig.transform.TransformPoint(new Vector3(lockRig.ChamberBounds.max.x + 3.1f, 1.7f, 0))
                                    : Bed(new Vector2(26, -28), 4);
                var relay = reef.SurveyBeacon;
                var forward = station.World(0, 0, 1) - station.origin;
                var front = station.World(0, 1.65f, station.rooms[0].size.y * .5f);
                var seaward = lockRig ? lockRig.transform.right : Vector3.right;
                var seawardLook = hatch + seaward * 39;
                Shot("01-hatch", hatch, Bed(new Vector2(seawardLook.x, seawardLook.z), 5));
                Shot("02-fork", Bed(fork, 2.1f), relay);
                var towardsSun = new Vector3(-.49f, 0, -.21f).normalized;
                if (coast.CoralReefs.Count > 0)
                {
                    var garden = coast.CoralReefs.OrderBy(f => new Vector2(f.position.x, f.position.z).sqrMagnitude).First();
                    var centre = Bed(new Vector2(garden.position.x, garden.position.z), 1.15f);
                    Shot("10-sun-garden", Approach(centre, -towardsSun, 8), centre);
                }
                if (coast.GiantKelp.Count > 0)
                {
                    var grove = coast.GiantKelp.OrderBy(f => new Vector2(f.position.x, f.position.z).sqrMagnitude).First();
                    var canopy = Bed(new Vector2(grove.position.x, grove.position.z), grove.height * .44f);
                    Shot("11-canopy", Approach(canopy, -towardsSun, grove.radius + 3), canopy);
                }
                Shot("03-pressure-lock", Approach(front, forward, 12), front);
                var exit = station.EscapeDoor;
                var outlet = station.World(exit.x, station.EscapeSill + 1.55f, station.EscapeOutlet);
                Shot("04-return", outlet - forward * 5, outlet + forward * 4);
                var rift = coast.Rifts.First(r => !r.tributary);
                var p = rift.points[3];
                var axis = (rift.points[4] - p).normalized;
                var bank = p + new Vector2(-axis.y, axis.x) * rift.widths[3] * .71f;
                var cliff = Bed(bank, 1);
                Shot("05-eroded-bank", Approach(cliff, new Vector3(-axis.x, 0, -axis.y), 13), cliff);
                var hill = coast.Chains[0].points[3];
                Shot("06-ridge", Approach(Bed(hill, 2), new Vector3(-coast.Flow.x, 0, -coast.Flow.y), 28), Bed(hill, 2));
                var hall = station.rooms[0];
                var gallery = coast.CaveRoutes.First(c=>c.leadsToStation);
                var mouth = gallery.floor[0];
                var mouthEye = Bed(new Vector2(mouth.x,mouth.z),2.6f);
                var approach = Vector3.ProjectOnPlane(mouth-gallery.floor[1],Vector3.up).normalized;
                Shot("12-fissure-portal",Approach(mouthEye,approach,11),mouthEye);
                Shot("13-fissure-laboratory",Bed(new Vector2(gallery.floor[3].x,gallery.floor[3].z),2.1f),front);
                var upper = coast.CaveRoutes.FirstOrDefault(c=>c.splitLevel);
                if(upper!=null)
                {
                    var throat=upper.floor[1];
                    var chamber=upper.floor[3];
                    Shot("14-split-gallery",Bed(new Vector2(throat.x,throat.z),1.9f),Bed(new Vector2(chamber.x,chamber.z),upper.heights[3]*.60f));
                }
                float shore=coast.Settings.radius+coast.Settings.wallStart;
                float bestContrast=float.MinValue;
                Vector2 strait=default,headland=default;
                for(int i=0;i<60;i++)
                {
                    float a=i*Mathf.PI/30;
                    var gap=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    var cape=new Vector2(Mathf.Sin(a+.32f),Mathf.Cos(a+.32f));
                    float r=shore+coast.Settings.wallRise*.65f;
                    float contrast=coast.OuterCoastRelief(cape*r)-coast.OuterCoastRelief(gap*r);
                    if(contrast<=bestContrast) continue;
                    bestContrast=contrast; strait=gap; headland=cape;
                }
                Shot("15-strait",Bed(strait*(shore-12),7),Bed(headland*(shore+15),4));
                foreach(var cave in coast.CaveRoutes)
                {
                    int id=coast.CaveRoutes.IndexOf(cave);
                    for(int i=1;i<cave.floor.Length;i++)
                    {
                        var a=cave.floor[i-1]; var b=cave.floor[i];
                        Vector3 last=Bed(new Vector2(a.x,a.z),1.45f);
                        for(int j=1;j<=3;j++)
                        {
                            var sample=Vector3.Lerp(a,b,j/3f);
                            var next=Bed(new Vector2(sample.x,sample.z),1.45f);
                            Passage("Gallery "+id+"/"+i+"."+j,last,next);
                            last=next;
                        }
                    }
                }
                Shot("07-station", station.World(0, 1.9f, hall.size.y * .5f - 1.1f),
                     station.World(-hall.size.x * .21f, hall.galleryDeck, -hall.size.y * .38f));
                var yard = coast.Dungeons.Find(d => d.lostFreight != null);
                if (yard != null)
                {
                    var box = yard.lostFreight;
                    var open = Quaternion.Euler(0, box.yaw, 0) * Vector3.forward;
                    Shot("08-freight", Approach(box.centre, open, 11f), box.centre);
                }
                // Look along an uninterrupted reach as well as across the local bank.
                Vector3 canyonEye = default, canyonTarget = default;
                float longest = 0;
                foreach (var channel in coast.Rifts)
                    for (int j = 1; j < channel.points.Length - 2; j++)
                    {
                        var a = channel.points[j - 1];
                        var b = channel.points[j + 2];
                        float nearStructure =
                            coast.Dungeons.Min(d => Vector2.Distance(channel.points[j], new Vector2(d.origin.x, d.origin.z)) - d.radius);
                        if (nearStructure < 10 || ReefLayout.HullDistance(a) < 24 || ReefLayout.HullDistance(b) < 24)
                            continue;
                        var from = Bed(a, 4.2f);
                        var to = Bed(b, 3.8f);
                        var ray = to - from;
                        if (Physics.CheckSphere(from, .5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            continue;
                        float sight = Physics.Raycast(from, ray.normalized, out var blocker, ray.magnitude, Physics.DefaultRaycastLayers,
                                                      QueryTriggerInteraction.Ignore)
                                          ? blocker.distance
                                          : ray.magnitude;
                        float score = Mathf.Min(36, sight) - .36f * Mathf.Abs(ray.y);
                        if (score <= longest)
                            continue;
                        longest = score;
                        canyonEye = from;
                        canyonTarget = to;
                    }
                if (longest > 0)
                    Shot("09-canyon", canyonEye, canyonTarget);
                foreach (var d in coast.Dungeons.Where(d => d.kind == DungeonKind.FloodedStation))
                {
                    var door = d.World(0, 1.8f, d.rooms[0].size.y * .5f);
                    var f = d.World(0, 0, 1) - d.origin;
                    report.AppendLine(d.stationType+" origin "+d.origin+" yaw "+d.yaw+" main z "+d.rooms[0].size.y*.5f+" in rift "+d.inRift);
                    StationPassage(d, d.stationType + " entrance", door + f * 10, door - f * 2);
                    var s = d.EscapeDoor;
                    StationPassage(d, d.stationType + " rear outlet", d.World(s.x, d.EscapeSill + 1.6f, s.y + 2),
                            d.World(s.x, d.EscapeSill + 1.6f, d.EscapeOutlet - 4));
                }
                var forkEye = Bed(fork, 2.1f);
                report.AppendLine("Hatch to fork " + SwimPath(reef, hatch, forkEye, 4));
                report.AppendLine("Fork to station " + SwimPath(reef, forkEye, front + forward * 4.8f, 3));
                report.AppendLine("Station interior " +
                                  SwimPath(reef, front - forward * 1.3f, station.World(exit.x, station.EscapeSill + 1.55f, exit.y + .85f), .8f));
                // Continue from the seaward end of the tested capsule transit. Starting a
                // four-metre world grid inside the collar misses an oblique exit between ribs.
                report.AppendLine("Rear apron to hatch " + SwimPath(reef, outlet - forward * 4f, hatch, 4));
                if (Physics.Linecast(Bed(fork, 2.1f), relay, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    report.AppendLine("Fork sightline first surface " + hit.collider.name + " at " + hit.point);
                else
                    report.AppendLine("Fork sightline open to relay");
                File.WriteAllText(Path.Combine(dir, "observations.txt"), report.ToString());
                SaveBathymetry(reef, dir);
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++)
                    if (renderers[i])
                        renderers[i].enabled = flags[i];
                cam.targetTexture = null;
                RenderTexture.active = previous;
                Object.DestroyImmediate(frame);
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(temp);
            }
        }

        // Sweep a diver-sized probe along each edge; a clear start and finish alone do not prove a route.
        // The small grid is used only inside a station. Offshore the search can go over a ridge or around it.
        static string SwimPath(ProceduralReef reef, Vector3 start, Vector3 goal, float step)
        {
            const float radius = .39f;
            bool Clear(Vector3 a, Vector3 b)
            {
                var line = b - a;
                return !Physics.SphereCast(a, radius, line.normalized, out _, line.magnitude, Physics.DefaultRaycastLayers,
                                           QueryTriggerInteraction.Ignore);
            }
            if (Physics.CheckSphere(start, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return "start obstructed";
            var ordering = Comparer<(float priority, int id, Vector3Int key)>.Create(
                (a, b) => a.priority != b.priority ? a.priority.CompareTo(b.priority) : a.id.CompareTo(b.id));
            var open = new SortedSet<(float priority, int id, Vector3Int key)>(ordering);
            var lengths = new Dictionary<Vector3Int, float> { [Vector3Int.zero] = 0 };
            var closed = new HashSet<Vector3Int>();
            int seq = 0;
            open.Add((0, seq, Vector3Int.zero));
            float margin = step < 1 ? 4 : 32;
            var min = Vector3.Min(start, goal) - Vector3.one * margin;
            var max = Vector3.Max(start, goal) + Vector3.one * margin;
            max.y = Mathf.Min(max.y, Mathf.Max(-1, start.y, goal.y) + .5f);
            Vector3Int[] dirs = { Vector3Int.left, Vector3Int.right, Vector3Int.forward, Vector3Int.back, Vector3Int.up, Vector3Int.down };
            while (open.Count > 0 && closed.Count < 18000)
            {
                var node = open.Min;
                open.Remove(node);
                if (!closed.Add(node.key))
                    continue;
                var pos = start + (Vector3)node.key * step;
                float travel = lengths[node.key];
                if (Clear(pos, goal))
                    return "clear, " + Mathf.RoundToInt(travel + Vector3.Distance(pos, goal)) + " m";
                foreach (var dir in dirs)
                {
                    var key = node.key + dir;
                    if (closed.Contains(key))
                        continue;
                    var next = start + (Vector3)key * step;
                    if (next.x < min.x || next.y < min.y || next.z < min.z || next.x > max.x || next.y > max.y || next.z > max.z)
                        continue;
                    if (next.x * next.x + next.z * next.z > reef.Layout.Settings.radius * reef.Layout.Settings.radius)
                        continue;
                    float length = travel + step;
                    if (lengths.TryGetValue(key, out float old) && old <= length)
                        continue;
                    if (!Clear(pos, next))
                        continue;
                    lengths[key] = length;
                    open.Add((length + 1.45f * Vector3.Distance(next, goal), ++seq, key));
                }
            }
            return "no route found at " + step + " m resolution";
        }

        static void SaveBathymetry(ProceduralReef reef, string dir)
        {
            const int size = 320;
            float radius = reef.Layout.Settings.radius, spacing = 2 * radius / (size - 1);
            var heights = new float[size * size];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    var ray = new Ray(new Vector3(i * spacing - radius, 500, j * spacing - radius), Vector3.down);
                    if (reef.Bed.Raycast(ray, out var hit, 1000))
                        heights[j * size + i] = hit.point.y;
                }
            var pixels = new Color32[heights.Length];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    int k = j * size + i;
                    float dx = heights[j * size + Mathf.Min(i + 1, size - 1)] - heights[j * size + Mathf.Max(0, i - 1)];
                    float dz = heights[Mathf.Min(j + 1, size - 1) * size + i] - heights[Mathf.Max(0, j - 1) * size + i];
                    var normal = new Vector3(-dx, 2 * spacing, -dz).normalized;
                    float shade = .68f + .43f * Vector3.Dot(normal, new Vector3(-.54f, .62f, .57f));
                    var tone = Color.Lerp(new Color(.10f, .26f, .32f), new Color(.74f, .79f, .62f), Mathf.InverseLerp(-63, 8, heights[k]));
                    pixels[k] = tone * shade;
                }
            var map = new Texture2D(size, size, TextureFormat.RGB24, false);
            try
            {
                map.SetPixels32(pixels);
                map.Apply();
                File.WriteAllBytes(Path.Combine(dir, "bathymetry.png"), map.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(map);
            }
        }
    }
}
