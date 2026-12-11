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
        readonly VoicePcmSource dsp;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        long decodedBytes;
        internal string OutputMetrics(Transform ear)
        {
            Vector3 offset = ear && source.spatialBlend > 0 ? ear.InverseTransformDirection(emitter.transform.position - ear.position) : Vector3.zero;
            return FormattableString.Invariant($"decodedBytes={decodedBytes} earOffset={offset:F2} blocked={obstructed} gain={source.volume:F3} cutoffHz={(filter ? filter.cutoffFrequency : 0f):F0} {dsp.OutputMetrics()}");
        }
#endif
        readonly int decodeRate;
        readonly GameObject emitter;
        readonly AudioSource source;
        readonly AudioLowPassFilter filter;
        readonly WorldSoundBank acoustics;
        float signalUntil, barrierGain=1;
        double nextProbe;
        bool obstructed;
        readonly RaycastHit[] hits=new RaycastHit[16];
        internal int Queued => jitter.Count;
        internal long Late => jitter.Late;
        internal long Duplicates => jitter.Duplicate;
        internal int Underruns => pcm.Underruns;
        internal bool Speaking { get; private set; }
        internal VoicePlayback(Transform anchor,bool spatial,AudioMixerGroup group,float near=3,float far=35)
        {
            emitter=new GameObject("Crew voice");
            emitter.transform.SetParent(anchor,false);
            if(spatial)emitter.transform.localPosition=Vector3.up*.6f;
            source=emitter.AddComponent<AudioSource>();source.playOnAwake=false;
            dsp=emitter.AddComponent<VoicePcmSource>();
            int outputRate=Mathf.Max(8000,AudioSettings.outputSampleRate);
            decodeRate=Mathf.Clamp(outputRate,11025,48000);
            pcm=new VoicePcm(outputRate,decodeRate);
            if (spatial)
            {
                filter=emitter.AddComponent<AudioLowPassFilter>();
                filter.lowpassResonanceQ=1;
                acoustics=Resources.Load<WorldSoundBank>("WorldSoundBank");
            }
            source.outputAudioMixerGroup=group;
            GameSpatialAudio.Apply(source, spatial ? 1f : 0f);
            source.dopplerLevel=0;source.spread=0;
            source.minDistance=near;source.maxDistance=far;source.priority=40;
            source.rolloffMode=AudioRolloffMode.Linear;
            dsp.Bind(pcm,outputRate, spatial ? acoustics : null);
        }
        internal void Push(uint seq,byte[] buffer,int length,double now) =>
            jitter.Push(seq,buffer,VoicePacket.Header,length,now);
        internal void Tick(SteamVoiceCodec codec,DiverMotor listener,float gain,float mixGain,double now)
        {
            if(!source)return;

            for(int i=0;i<6 && jitter.Pop(now,out var data,out int length);i++)
                if(codec.Decode(data,length,decodeRate,out var samples,out int bytes)) {
                    pcm.Write(samples,bytes);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    decodedBytes += bytes;
#endif
                }
            if(pcm.TakeSignal())signalUntil=(float)now+.22f;
            Speaking=now<signalUntil && gain*mixGain>0;
            if (!filter)
            {
                source.volume=gain;
                return;
            }
            GameSpatialAudio.Apply(source, source.spatialBlend);
            var hearingPoint = listener ? UI.UiRoot.Instance?.Audio?.HearingPoint : null;
            bool spatial = source.spatialBlend > 0 && hearingPoint;
            var pos = spatial ? hearingPoint.position : Vector3.zero;
            float distance=spatial ? Vector3.Distance(pos,emitter.transform.position) : 0;
            float cutoff=20000;
            if(spatial)
            {
                if(now>=nextProbe){
                    nextProbe=now+.22;
                    obstructed=WorldAcoustics.Obstructed(pos,emitter.transform.position,hits,acoustics.obstructionLayers);
                }
                float wet=WorldAcoustics.Wetness(pos), other=WorldAcoustics.Wetness(emitter.transform.position);
                float waterCutoff=Mathf.Lerp(9600,5100,Mathf.Clamp01(distance/source.maxDistance));
                cutoff=Mathf.Lerp(17000,waterCutoff,Mathf.Max(wet,other));
                cutoff=Mathf.Lerp(cutoff,3900,Mathf.Abs(wet-other));
            }
            float wallGain = 1f;
            if (spatial && obstructed) {
                acoustics.VoiceBarrier(distance, source.maxDistance, out wallGain, out float wallCutoff);
                cutoff = Mathf.Min(cutoff, wallCutoff);
            }
            // Reach 95% of the target in the configured time.
            float blend = 1f - Mathf.Exp(-3f * Time.unscaledDeltaTime / acoustics.voiceTransitionSeconds);
            barrierGain = Mathf.Lerp(barrierGain, wallGain, blend);
            source.volume=gain*barrierGain;
            filter.cutoffFrequency=Mathf.Lerp(filter.cutoffFrequency,cutoff,blend);
            Speaking &= distance<source.maxDistance;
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
