using System;
using Raid.Voice;
using Steamworks;

namespace Raid
{
    internal sealed class SteamVoiceCodec : IVoiceInput
    {
        public void Start() => SteamUser.StartVoiceRecording();
        public void Stop() => SteamUser.StopVoiceRecording();
        readonly byte[] decoded=new byte[64*1024];
        public VoiceRead Read(byte[] buffer,out int bytes)
        {
            bytes=0;
            var result=SteamUser.GetAvailableVoice(out uint available);
            if(result==EVoiceResult.k_EVoiceResultOK && available>0)
            {
                result=SteamUser.GetVoice(true,buffer,(uint)buffer.Length,out uint actual);
                if(actual<=buffer.Length)bytes=(int)actual;
            }
            return result switch {
                EVoiceResult.k_EVoiceResultOK => bytes>0 ? VoiceRead.Ok : VoiceRead.Empty,
                EVoiceResult.k_EVoiceResultNoData => VoiceRead.Empty,
                EVoiceResult.k_EVoiceResultNotRecording => VoiceRead.Stopped,
                EVoiceResult.k_EVoiceResultBufferTooSmall => VoiceRead.TooLarge,
                _ => VoiceRead.Error
            };
        }
        public bool Decode(byte[] packet,int length,int rate,out byte[] pcm,out int bytes)
        {
            pcm=decoded;
            var result=SteamUser.DecompressVoice(packet,(uint)length,pcm,(uint)pcm.Length,out uint written,(uint)rate);
            bytes=result==EVoiceResult.k_EVoiceResultOK && written<=pcm.Length && (written&1)==0 ? (int)written : 0;
            return bytes>0;
        }
    }
}
