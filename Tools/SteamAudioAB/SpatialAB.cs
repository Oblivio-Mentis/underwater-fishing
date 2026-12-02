using System;
using System.IO;
using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using System.Diagnostics;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Audio;
using SteamAudioManager=SteamAudio.SteamAudioManager;

// A repeatable broadband, periodic PCM source. The same decoded signed samples drive every direction.
public sealed class SpatialAB : MonoBehaviour {
    static readonly Vector3[] Axes={Vector3.forward,Vector3.back,Vector3.up,Vector3.down,Vector3.left,Vector3.right};
    static readonly string[] Names={"front","back","up","down","left","right"};
    static readonly string[] Labels={"Спереди","Сзади","Сверху","Снизу","Слева","Справа"};
    AudioSource[] emitters=new AudioSource[3];
    Raid.Voice.VoicePcm[] rings=new Raid.Voice.VoicePcm[3];
    Raid.VoicePcmSource[] drivers=new Raid.VoicePcmSource[3];
    short[] signal;
    byte[] packet;
    int position;
    float balance;
    void Update(){
        if(signal==null || packet==null || rings[0]==null)return;
        // The offline and interactive sources produce samples at the same device rate.
        balance+=rate*(recording ? 1f/50 : Mathf.Min(.1f,Time.unscaledDeltaTime));
        int frames=Math.Min((int)balance,packet.Length/2);
        balance-=frames;
        for(int i=0;i<frames;i++){short value=signal[position];packet[2*i]=(byte)value;packet[2*i+1]=(byte)(value>>8);if(++position==signal.Length)position=0;}
        for(int j=0;j<count;j++)if(drivers[j] && drivers[j].enabled)rings[j].Write(packet,frames*2);
    }
    int mode, axis, rate, count=1;
    bool collecting, recording;
    string folder;
    async void Start() {
        try {
            var args=Environment.GetCommandLineArgs();
            int idx=Array.IndexOf(args,"-capture");
            collecting=idx>=0 && idx+1<args.Length;
            bool muted=Array.IndexOf(args,"-noaudio")>=0;
            if(muted)AudioListener.volume=0;
            rate=AudioSettings.outputSampleRate;
            if(rate<=0 || AudioSettings.GetSpatializerPluginName()!="Steam Audio Spatializer")throw new InvalidOperationException("Spatializer or DSP unavailable: "+AudioSettings.GetSpatializerPluginName());
            signal=new short[rate]; uint state=4101;
            for(int i=0;i<rate;i++){state=unchecked(state*1664525u+1013904223u);signal[i]=(short)((int)(state>>16)/6-5400);}
            var mixer=Resources.Load<AudioMixer>("GameAudio");
            var group=mixer.FindMatchingGroups("VoiceChat")[0];
            SteamAudioManager.NotifyAudioListenerChangedTo(transform);
            for(int j=0;j<emitters.Length;j++){
                var src=new GameObject("Dynamic PCM "+j).AddComponent<AudioSource>(); emitters[j]=src;
                src.playOnAwake=false;src.loop=true;src.dopplerLevel=0;src.spatialBlend=1;src.spread=0;
                src.minDistance=3;src.maxDistance=35;src.rolloffMode=AudioRolloffMode.Linear;
                src.outputAudioMixerGroup=group;
                rings[j]=new Raid.Voice.VoicePcm(rate);
                drivers[j]=src.gameObject.AddComponent<Raid.VoicePcmSource>();
                drivers[j].Bind(rings[j],rate);
                src.spatializePostEffects=true;
            }
            packet=new byte[rate/5];
            Set(0,0,1);
            if(!collecting)return;
            folder=Path.GetFullPath(args[idx+1]);Directory.CreateDirectory(folder);
            if(!muted || AudioSettings.GetConfiguration().speakerMode!=AudioSpeakerMode.Stereo || !AudioRenderer.Start())throw new InvalidOperationException("Muted stereo offline renderer required");
            recording=true;Time.captureFramerate=50;AudioListener.volume=1;
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            using(var catalog=File.CreateText(Path.Combine(folder,"audio-counters.txt"))) {
                foreach(var h in handles){
                    var d=ProfilerRecorderHandle.GetDescription(h);
                    if(d.Category.Name=="Audio" || d.Name.Contains("DSP CPU"))catalog.WriteLine(d.Name+" | "+d.UnitType);
                }
            }
            using var audioThread=ProfilerRecorder.StartNew(ProfilerCategory.Audio,"Audio.Thread",1);
            using var audioUpdate=ProfilerRecorder.StartNew(ProfilerCategory.Audio,"AudioManager.Update",1);
            using(var log=new StreamWriter(Path.Combine(folder,"timings.csv"))){
                log.WriteLine("mode,axis,voices,renderFrame,samplesPerChannel,wallUs,audioThreadNs,audioUpdateNs");
                for(int pass=0;pass<4;pass++)for(int dir=0;dir<(pass==3?1:6);dir++){
                    int voices=pass==3?3:1;
                    for(int variant=0;variant<(pass==3?2:1);variant++){
                        Set(pass==3?variant:pass==1?1:0,dir,voices);
                        await Awaitable.NextFrameAsync();
                        string stem=pass==3?"three-"+variant:pass+"-"+Names[dir];
                        var blocks=new float[rate*4];int saved=0;
                        for(int f=0;f<60;f++){
                            int samples=AudioRenderer.GetSampleCountForCaptureFrame();
                            using(var block=new NativeArray<float>(samples*2,Allocator.Temp)){
                                long t=Stopwatch.GetTimestamp();
                                if(!AudioRenderer.Render(block))throw new IOException("Render failed");
                                double us=(Stopwatch.GetTimestamp()-t)*1e6/Stopwatch.Frequency;
                                if(f>=10){
                                    log.WriteLine(FormattableString.Invariant($"{stem},{dir},{voices},{f},{samples},{us:R},{audioThread.LastValue},{audioUpdate.LastValue}"));
                                    for(int i=0;i<block.Length;i++)blocks[saved++]=block[i];
                                }
                            }
                            await Awaitable.NextFrameAsync();
                        }
                        WriteWav(stem,blocks,saved);
                    }
                }
            }
            // Disable all PCM components mid-stream; compare the exact samples after the stop.
            for(int j=0;j<drivers.Length;j++)drivers[j].enabled=false;
            float[] stopped=new float[rate*4];int at=0;
            for(int f=0;f<55;f++){
                int n=AudioRenderer.GetSampleCountForCaptureFrame()*2;
                using(var b=new NativeArray<float>(n,Allocator.Temp)){AudioRenderer.Render(b);if(f>=5)for(int j=0;j<n;j++)stopped[at++]=b[j];}
                await Awaitable.NextFrameAsync();
            }
            WriteWav("disabled",stopped,at);
            File.WriteAllText(Path.Combine(folder,"engine.txt"),Application.unityVersion+"; "+AudioSettings.GetSpatializerPluginName()+"; "+rate+" Hz; native PCM "+drivers[0].BlockFrames+" frames");
            StopCapture();Application.Quit(0);
        } catch(Exception e){UnityEngine.Debug.LogException(e);StopCapture();Application.Quit(1);}
    }
    void StopCapture(){if(recording){AudioListener.volume=0;AudioRenderer.Stop();recording=false;}}
    void OnDisable()=>StopCapture();
    void Set(int nextMode,int direction,int voices){
        mode=nextMode;axis=direction;count=voices;
        for(int i=0;i<emitters.Length;i++){
            var s=emitters[i];s.transform.position=Axes[(direction+i)%6]*3;
            s.spatialize=mode==1;
            drivers[i].enabled=i<voices;
        }
    }
    void WriteWav(string stem,float[] data,int length){
        using(var w=new BinaryWriter(File.Create(Path.Combine(folder,stem+".wav")))){
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));w.Write(36+length*2);w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)2);
            w.Write(rate);w.Write(rate*4);w.Write((short)4);w.Write((short)16);w.Write(System.Text.Encoding.ASCII.GetBytes("data"));w.Write(length*2);
            for(int i=0;i<length;i++)w.Write((short)(Mathf.Clamp(data[i],-1,1)*32767));
        }
    }
    void OnGUI(){
        if(collecting || !emitters[0])return;
        GUILayout.BeginArea(new Rect(30,30,360,600),GUI.skin.box);
        GUILayout.Label("Steam Audio · сравнение в наушниках");
        if(GUILayout.Button(mode==0?"A · Unity":"B · Steam Audio HRTF"))Set(1-mode,axis,count);
        for(int i=0;i<Names.Length;i++)if(GUILayout.Button(Labels[i]))Set(mode,i,count);
        if(GUILayout.Button("Источников PCM: "+count))Set(mode,axis,count==1?3:1);
        GUILayout.EndArea();
    }
}
