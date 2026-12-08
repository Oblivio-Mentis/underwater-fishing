#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using Raid.World;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    [InitializeOnLoad]
    public static class SeabedSalvageGallery
    {
        const string Key = "RAID.World01.Gallery.";
        static SeabedSalvageGallery()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key + "active", false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode) Run();
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    RaidWorld.EditorReviewSavePath = null;
                    SessionState.EraseBool(Key + "active");
                    EditorApplication.Exit(SessionState.GetInt(Key + "exit", 0));
                }
            };
        }

        public static void StartReview() => StartReview("Docs/WORLD-01/gallery", 424242);

        public static void StartReview(string output, int seed)
        {
            Directory.CreateDirectory(output);
            SessionState.SetString(Key + "output", Path.GetFullPath(output));
            SessionState.SetInt(Key + "seed", seed);
            SessionState.SetInt(Key + "exit", 0);
            SessionState.SetBool(Key + "active", true);
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Game/Scenes/InterfaceVerticalSlice.unity");
            EditorApplication.EnterPlaymode();
        }

        static async void Run()
        {
            string output = SessionState.GetString(Key + "output", "");
            try
            {
                int seed = SessionState.GetInt(Key + "seed", 424242);
                string campaign = Path.Combine(output, "campaign.json");
                TeamSave.Save(campaign, new TeamProgress { worldSeed = seed });
                RaidWorld.EditorReviewSavePath = campaign;
                var session = Object.FindAnyObjectByType<RaidSession>();
                if (!session) throw new InvalidOperationException("InterfaceVerticalSlice is required.");
                using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                    session.localTransport.SetPort((ushort)((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port);
                foreach (var item in Object.FindObjectsByType<Nereid.NereidDecorativeShoals>(FindObjectsInactive.Include))
                    item.enabled = false;
                session.HostLocal();
                double deadline = EditorApplication.timeSinceStartup + 120;
                while (EditorApplication.timeSinceStartup < deadline)
                {
                    if (SeabedSalvageActor.Spawned.Count > 0 && DiverMotor.ServerDivers.Any(diver => diver.IsOwner)) break;
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                var diver = DiverMotor.ServerDivers.FirstOrDefault(item => item.IsOwner);
                if (!diver) throw new TimeoutException("Gallery host did not initialize.");
                UI.UiRoot.Instance?.LoadingForReview.Hide();
                UI.UiRoot.Instance?.ShowPage(UI.UiPage.None);
                var report = new StringBuilder();
                report.AppendLine("seed=" + seed).AppendLine("spawned=" + SeabedSalvageActor.Spawned.Count);
                report.AppendLine("singles=" + SeabedSalvageActor.Spawned.Count(item => item.StableId.Contains(":s:")));
                report.AppendLine("groups=" + SeabedSalvageActor.Spawned.Count(item => item.StableId.Contains(":g:")));
                report.AppendLine("thematic=" + SeabedSalvageActor.Spawned.Count(item => item.StableId.Contains(":t:")));
                var waterLives = Object.FindObjectsByType<Nereid.NereidWaterLife>(FindObjectsInactive.Include);
                foreach (var item in waterLives) item.enabled = false;
                var decorativeShoals = Object.FindObjectsByType<Nereid.NereidDecorativeShoals>(FindObjectsInactive.Include);
                foreach (var item in decorativeShoals) item.enabled = false;
                var fish = Object.FindObjectsByType<FishActor>();
                foreach (var item in fish) item.gameObject.SetActive(false);
                foreach (SeabedSalvageResource resource in Enum.GetValues(typeof(SeabedSalvageResource)))
                for (int variant = 0; variant < 4; variant++)
                {
                    var actor = SeabedSalvageActor.Spawned.Where(item => item.Resource == resource && item.Variant == variant)
                        .OrderByDescending(item => Clearance(item, fish)).First();
                    string name = resource.ToString().ToLowerInvariant() + "-" + (variant + 1);
                    foreach (int distance in new[] { 2, 5, 10 })
                    {
                        await Place(diver, actor, distance);
                        await Shot(output, name + "-" + distance + "m.png");
                        report.AppendLine(name + " " + distance + "m " + actor.StableId);
                    }
                }
                foreach (var item in decorativeShoals) if (item) item.enabled = true;
                foreach (var item in waterLives) if (item) item.enabled = true;
                foreach (var item in fish) if (item) item.gameObject.SetActive(true);
                File.WriteAllText(Path.Combine(output, "report.txt"), report.ToString());
                SessionState.SetInt(Key + "exit", 0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                File.WriteAllText(Path.Combine(output, "error.txt"), error.ToString());
                SessionState.SetInt(Key + "exit", 1);
            }
            finally { EditorApplication.isPlaying = false; }
        }

        static float Clearance(SeabedSalvageActor actor, FishActor[] fish)
        {
            float nearestFish = fish.Length == 0 ? 30 : fish.Min(item => Vector3.Distance(item.transform.position, actor.transform.position));
            float nearestPile = SeabedSalvageActor.Spawned.Where(item => item != actor)
                .Select(item => Vector3.Distance(item.transform.position, actor.transform.position)).DefaultIfEmpty(10).Min();
            return Mathf.Min(nearestFish, 30) + Mathf.Min(nearestPile, 10);
        }

        static async Awaitable Place(DiverMotor diver, SeabedSalvageActor actor, int distance)
        {
            var target = actor.InteractionPoint;
            for (int i = 0; i < 8; i++)
            {
                var direction = Quaternion.Euler(0, i * 45f, 0) * Vector3.forward;
                float lift = distance == 2 ? .72f : distance == 5 ? 1.5f : 2.2f;
                diver.Teleport(target + direction * distance + Vector3.up * lift);
                diver.QaAimAt(target);
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                var camera = diver.GetComponentInChildren<Camera>();
                var eye = camera.transform.position;
                if (!Physics.Linecast(eye, target, out var obstruction, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                    obstruction.collider.GetComponentInParent<SeabedSalvageActor>() == actor) return;
            }
            throw new InvalidOperationException("No gallery viewpoint for " + actor.StableId);
        }

        static async Awaitable Shot(string output, string name)
        {
            await Awaitable.EndOfFrameAsync(Application.exitCancellationToken);
            var source = ScreenCapture.CaptureScreenshotAsTexture();
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            var small = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            small.Apply();
            File.WriteAllBytes(Path.Combine(output, name), small.EncodeToJPG(88));
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(source);
            Object.DestroyImmediate(small);
            await Awaitable.NextFrameAsync(Application.exitCancellationToken);
        }
    }
}
#endif
