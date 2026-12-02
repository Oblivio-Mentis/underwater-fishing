#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Threading;
using Raid.UI;
using Raid.Voice;
using Unity.Collections;
using UnityEngine;

namespace Raid
{
    // Records only an isolated local showcase. AudioRenderer routes the live mix into memory
    // and silences the device; restore the process mute before leaving that mode on every path.
    internal sealed class WorldAudioFilm : MonoBehaviour
    {
        const int Fps = 20;
        const int Frames = Fps * 16;
        string folder;
        BinaryWriter wav;
        bool rendering;
        int previousRate, frames, sampleRate;
        WorldAudioShowcase showcase;
        readonly VoicePcm probe = new();
        readonly byte[] pulse = new byte[VoicePcm.Rate * 2 / Fps];
        AudioClip probeClip;
        AudioSource probeSource;
        int largestRequest, firstSignalFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int film = Array.IndexOf(args, "-raid-audio-film"), save = Array.IndexOf(args, "-raid-save");
            int profile = Array.IndexOf(args, "-raid-profile");
            if (film < 0 || film + 1 >= args.Length || save < 0 || save + 1 >= args.Length ||
                profile < 0 || profile + 1 >= args.Length || !Guid.TryParse(args[profile+1], out _) ||
                !SilentPlayerLaunch.Requested || Array.IndexOf(args, "-raid-host") < 0 ||
                Array.IndexOf(args, "-raid-audio-showcase") < 0 || Array.IndexOf(args, "+connect_lobby") >= 0) return;
            string output = Path.GetFullPath(args[film+1]);
            if (!string.Equals(output, Path.GetDirectoryName(Path.GetFullPath(args[save+1])), StringComparison.OrdinalIgnoreCase)) return;
            var driver = new GameObject("Offline audio film").AddComponent<WorldAudioFilm>();
            driver.folder = output;
            driver.Record();
        }

        static bool LocalOnly(UiRoot ui)
        {
            var s = ui ? ui.Context.Session : null;
            return s && s.Connected && !s.SteamMode && !s.lobby.IsInitialized && s.manager.IsServerStarted &&
                   s.manager.ServerManager.Clients.Count == 1 && ui.Context.Player && !UiInputGate.WorldLoading;
        }

        async void Record()
        {
            try
            {
                Directory.CreateDirectory(folder);
                float until = Time.realtimeSinceStartup + 90;
                while (!LocalOnly(UiRoot.Instance) || !(showcase = FindAnyObjectByType<WorldAudioShowcase>())) {
                    if (Time.realtimeSinceStartup > until) throw new InvalidOperationException("Local-only world not ready");
                    await Awaitable.NextFrameAsync();
                }
                var ui = UiRoot.Instance;
                ui.ShowPage(UiPage.None);
                var player = ui.Context.Player;
                Vector3 boat = ui.Context.World.container.position;
                player.Teleport(boat + new Vector3(8,3,7));
                player.LookAtConsole(boat + Vector3.up*2);
                if (AudioSettings.GetConfiguration().speakerMode != AudioSpeakerMode.Stereo)
                    throw new InvalidOperationException("Offline film requires stereo");
                sampleRate = AudioSettings.outputSampleRate;
                if (sampleRate <= 0) throw new InvalidOperationException("Missing DSP sample rate");
                previousRate = Time.captureFramerate;
                if (!AudioRenderer.Start()) throw new InvalidOperationException("Offline renderer unavailable");
                rendering = true;
                Time.captureFramerate = Fps;
                OpenWav();
                StartProbe();
                // Master and mixer settings retain their original values. This gain applies only to the offline mix.
                AudioListener.volume = 1;
                for (frames = 0; frames < Frames; frames++) {
                    if (!rendering || !LocalOnly(ui)) throw new InvalidOperationException("Lost offline recording scope");
                    if (frames == 0) showcase.SetFilmPose(false, false, 0, 0, 2);
                    if (frames < Fps*2) probe.Write(pulse, pulse.Length);
                    if (frames == Fps*2) { probeSource.Stop(); showcase.SetFilmPose(true,false,0,0,2); }
                    if (frames == Fps*4) showcase.SetFilmPose(true,true,-80,0,3);
                    if (frames == Fps*6) showcase.SetFilmPose(true,true,80,0,3);
                    if (frames == Fps*8) showcase.SetFilmPose(true,true,80,35,16,true,true);
                    if (frames == Fps*10) showcase.SetFilmPose(false,true,0,0,3);
                    if (frames == Fps*11) Debug.Log("AUDIO01_FILM harpoon input accepted="+ui.Context.Harpoon.QaFireOwned());
                    if (frames == Fps*13) ui.ShowPage(UiPage.Pause);
                    if (frames == Fps*14) ui.ShowPage(UiPage.Settings);
                    await Awaitable.EndOfFrameAsync();
                    if (!rendering || !LocalOnly(ui)) throw new InvalidOperationException("Local-only frame ended");
                    RenderFrame();
                    await Awaitable.NextFrameAsync();
                }
                Debug.Log($"AUDIO01_FILM completed frames={frames} rendererRate={sampleRate} PCM callback max={largestRequest}, first signal frame={firstSignalFrame}");
            }
            catch (Exception e) { Debug.LogException(e); }
            finally { End(); Application.Quit(frames == Frames ? 0 : 1); }
        }

        void StartProbe()
        {
            for(int i=0;i<pulse.Length/2;i++) {
                short value=(short)(5200 * Math.Sin(2*Math.PI*440*i/VoicePcm.Rate));
                pulse[2*i]=(byte)value; pulse[2*i+1]=(byte)(value>>8);
            }
            probeSource = gameObject.AddComponent<AudioSource>();
            probeSource.playOnAwake=false; probeSource.spatialBlend=0; probeSource.loop=true;
            probeClip = AudioClip.Create("Synthetic PCM callback probe",VoicePcm.Rate,1,VoicePcm.Rate,true,data=>{
                int previous;
                do { previous=Volatile.Read(ref largestRequest); }
                while(data.Length>previous && Interlocked.CompareExchange(ref largestRequest,data.Length,previous)!=previous);
                probe.Read(data);
                if (probe.TakeSignal()) Interlocked.CompareExchange(ref firstSignalFrame,Volatile.Read(ref frames),-1);
            });
            probeSource.clip=probeClip; probeSource.Play();
        }

        void OpenWav()
        {
            wav = new BinaryWriter(new FileStream(Path.Combine(folder,"engine.wav"),FileMode.CreateNew));
            wav.Write(Encoding.ASCII.GetBytes("RIFF")); wav.Write(0); wav.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            wav.Write(16); wav.Write((short)1); wav.Write((short)2); wav.Write(sampleRate); wav.Write(sampleRate*4);
            wav.Write((short)4); wav.Write((short)16); wav.Write(Encoding.ASCII.GetBytes("data")); wav.Write(0);
        }

        void RenderFrame()
        {
            int samples = checked(AudioRenderer.GetSampleCountForCaptureFrame()*2);
            using var block = new NativeArray<float>(samples, Allocator.Temp);
            if (!AudioRenderer.Render(block)) throw new IOException("Offline DSP render failed");
            for (int i=0;i<block.Length;i++) wav.Write((short)(Mathf.Clamp(block[i],-1,1)*32767));
            var texture = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder,$"frame-{frames:D4}.jpg"),texture.EncodeToJPG(90)); }
            finally { Destroy(texture); }
        }

        void End()
        {
            if (rendering) {
                AudioListener.volume = 0;
                AudioRenderer.Stop();
                rendering=false; Time.captureFramerate=previousRate;
            }
            if (probeSource) probeSource.Stop();
            if (probeClip) { Destroy(probeClip); probeClip=null; }
            if (wav==null)return;
            try {
                int size=checked((int)wav.BaseStream.Length);
                wav.Seek(4,SeekOrigin.Begin); wav.Write(size-8);
                wav.Seek(40,SeekOrigin.Begin); wav.Write(size-44);
            } finally { wav.Dispose(); wav=null; }
        }
        void OnDisable() => End();
    }
}
#endif
