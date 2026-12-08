#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Editor
{
    [InitializeOnLoad]
    public static class SeabedSalvageVfxFilm
    {
        const string Key = "RAID.World01.VfxFilm.";
        static SeabedSalvageVfxFilm()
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

        public static void StartReview() => StartReview("Docs/WORLD-01/vfx-frames", 424242);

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
                    if (RaidWorld.Instance?.PublishedDepth == 1 && SeabedSalvageActor.Spawned.Count > 0 &&
                        DiverMotor.ServerDivers.Any(diver => diver.IsOwner)) break;
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                }
                var diver = DiverMotor.ServerDivers.FirstOrDefault(item => item.IsOwner);
                if (!diver) throw new TimeoutException("VFX film host did not initialize.");
                UI.UiRoot.Instance?.LoadingForReview.Hide();
                UI.UiRoot.Instance?.ShowPage(UI.UiPage.None);
                var waterLives = Object.FindObjectsByType<Nereid.NereidWaterLife>(FindObjectsInactive.Include);
                foreach (var item in waterLives) item.enabled = false;
                var decorativeShoals = Object.FindObjectsByType<Nereid.NereidDecorativeShoals>(FindObjectsInactive.Include);
                foreach (var item in decorativeShoals) item.enabled = false;
                var fish = Object.FindObjectsByType<FishActor>();
                foreach (var item in fish) item.gameObject.SetActive(false);
                int frame = 0;
                foreach (var actor in SeabedSalvageActor.Spawned.GroupBy(item => item.Resource)
                    .Select(group => group.OrderBy(item => item.StableId, StringComparer.Ordinal).First()))
                {
                    await Place(diver, actor);
                    int before = SeabedSalvageActor.Spawned.Count;
                    actor.RequestCollect();
                    for (int i = 0; i < 12; i++)
                    {
                        await Shot(output, frame++);
                        if (i == 2)
                            foreach (var system in Object.FindObjectsByType<ParticleSystem>()
                                .Where(item => item.transform.root.name == "Seabed collection VFX"))
                                Debug.Log($"[WORLD-01 QA] VFX {system.name} alive={system.particleCount} playing={system.isPlaying} " +
                                    $"shader={system.GetComponent<ParticleSystemRenderer>().sharedMaterial?.shader?.name}");
                        double until = Time.unscaledTime + 1f / 12f;
                        while (Time.unscaledTime < until) await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                    }
                    if (SeabedSalvageActor.Spawned.Count != before - 1)
                        throw new InvalidOperationException("Collection was not confirmed for " + actor.StableId);
                }
                foreach (var item in decorativeShoals) if (item) item.enabled = true;
                foreach (var item in waterLives) if (item) item.enabled = true;
                foreach (var item in fish) if (item) item.gameObject.SetActive(true);
                File.WriteAllText(Path.Combine(output, "report.txt"), $"12 fps, {frame} frames, four confirmed collections.\n");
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

        static async Awaitable Place(DiverMotor diver, SeabedSalvageActor actor)
        {
            var target = actor.InteractionPoint;
            for (int i = 0; i < 8; i++)
            {
                var direction = Quaternion.Euler(0, i * 45f, 0) * Vector3.forward;
                diver.Teleport(target + direction * 1.05f + Vector3.up * .55f);
                diver.QaAimAt(target);
                for (int frame = 0; frame < 3; frame++)
                    await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                diver.QaAimAt(target);
                if (SeabedSalvageActor.TryAim(diver, diver.GetComponentInChildren<Camera>(), out var aimed)
                    && aimed == actor && actor.ServerCanCollect(diver)) return;
            }
            throw new InvalidOperationException("No VFX viewpoint for " + actor.StableId);
        }

        static async Awaitable Shot(string output, int frame)
        {
            await Awaitable.EndOfFrameAsync(Application.exitCancellationToken);
            var source = ScreenCapture.CaptureScreenshotAsTexture();
            var target = RenderTexture.GetTemporary(960, 540, 24);
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            var small = new Texture2D(960, 540, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            small.Apply();
            File.WriteAllBytes(Path.Combine(output, $"frame-{frame:D3}.jpg"), small.EncodeToJPG(88));
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(source);
            Object.DestroyImmediate(small);
        }
    }
}
#endif
