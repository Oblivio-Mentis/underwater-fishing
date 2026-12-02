using System;
using Raid.Voice;
using UnityEngine;
using UnityEngine.Audio;

namespace Raid
{
    internal sealed class VoicePlayback : IDisposable
    {
        readonly VoiceJitter jitter=new VoiceJitter();
        readonly VoicePcm pcm;
        readonly int decodeRate;
        readonly GameObject emitter;
        readonly AudioSource source;
        readonly AudioLowPassFilter filter;
        float signalUntil, barrierGain=1;
        double nextProbe;
        bool obstructed;
        readonly RaycastHit[] hits=new RaycastHit[16];
        internal int Queued => jitter.Count;
        internal long Late => jitter.Late;
        internal long Duplicates => jitter.Duplicate;
        internal int Underruns => pcm.Underruns;
        internal bool Speaking { get; private set; }
        internal VoicePlayback(Transform anchor,bool spatial,AudioMixerGroup group,float near,float far)
        {
            emitter=new GameObject("Crew voice");
            emitter.transform.SetParent(anchor,false);
            if(spatial)emitter.transform.localPosition=Vector3.up*.6f;
            source=emitter.AddComponent<AudioSource>();source.playOnAwake=false;
            var dsp=emitter.AddComponent<VoicePcmSource>();
            int outputRate=Mathf.Max(8000,AudioSettings.outputSampleRate);
            decodeRate=Mathf.Clamp(outputRate,11025,48000);
            pcm=new VoicePcm(outputRate,decodeRate);
            filter=emitter.AddComponent<AudioLowPassFilter>();filter.lowpassResonanceQ=1;
            source.outputAudioMixerGroup=group;
            source.spatialBlend=spatial ? 1 : 0;source.dopplerLevel=0;source.spread=0;
            source.minDistance=near;source.maxDistance=far;source.priority=40;
            source.rolloffMode=AudioRolloffMode.Linear;
            dsp.Bind(pcm,outputRate);
        }
        internal void Push(uint seq,byte[] buffer,int length,double now) =>
            jitter.Push(seq,buffer,VoicePacket.Header,length,now);
        internal void Tick(SteamVoiceCodec codec,DiverMotor listener,float gain,float mixGain,double now)
        {
            if(!source)return;

            for(int i=0;i<6 && jitter.Pop(now,out var data,out int length);i++)
                if(codec.Decode(data,length,decodeRate,out var samples,out int bytes))pcm.Write(samples,bytes);
            bool spatial=source.spatialBlend>0 && listener;
            var pos=spatial ? listener.transform.position+Vector3.up*.6f : Vector3.zero;
            float distance=spatial ? Vector3.Distance(pos,emitter.transform.position) : 0;
            float cutoff=20000;
            if(spatial)
            {
                if(now>=nextProbe){
                    nextProbe=now+.22;
                    obstructed=WorldAcoustics.Obstructed(pos,emitter.transform.position,hits);
                }
                float wet=WorldAcoustics.Wetness(pos), other=WorldAcoustics.Wetness(emitter.transform.position);
                float waterCutoff=Mathf.Lerp(9600,5100,Mathf.Clamp01(distance/source.maxDistance));
                cutoff=Mathf.Lerp(17000,waterCutoff,Mathf.Max(wet,other));
                cutoff=Mathf.Lerp(cutoff,3900,Mathf.Abs(wet-other));
            }
            if(obstructed)cutoff=Mathf.Min(cutoff,3300);
            barrierGain=Mathf.Lerp(barrierGain,obstructed ? .63f : 1,1-Mathf.Exp(-Time.unscaledDeltaTime*8));
            source.volume=gain*barrierGain;
            filter.cutoffFrequency=Mathf.Lerp(filter.cutoffFrequency,cutoff,1-Mathf.Exp(-Time.unscaledDeltaTime*8));
            if(pcm.TakeSignal())signalUntil=(float)now+.22f;
            Speaking=now<signalUntil && gain*mixGain>0 && distance<source.maxDistance;
        }
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        internal void WriteQaPcm(byte[] samples) => pcm.Write(samples,samples.Length);
#endif
        public void Dispose()
        {
            if(source){source.Stop();source.clip=null;}
            pcm.Clear();
            if(emitter){emitter.SetActive(false);UnityEngine.Object.Destroy(emitter);}
        }
    }
}
