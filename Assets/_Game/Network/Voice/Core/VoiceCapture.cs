using System;

namespace Raid.Voice
{
    public enum VoiceRead { Ok, Empty, Stopped, TooLarge, Error }
    public interface IVoiceInput
    {
        void Start();
        void Stop();
        VoiceRead Read(byte[] buffer, out int bytes);
    }
    public enum VoiceDestination { None, Team, Test }
    public sealed class VoiceCapture
    {
        readonly IVoiceInput input;
        readonly byte[] buffer=new byte[64*1024];
        VoiceDestination owner;
        bool draining, tail;
        double tailUntil, retryAt;
        public bool Recording => owner!=VoiceDestination.None && (!draining || tail);
        public bool Error { get; private set; }

        public VoiceCapture(IVoiceInput input) { this.input=input; }

        // Hard stops (including a change from mic test to team) revoke delivery immediately.
        // Steam can still have compressed speech after Stop; drain until it explicitly says NotRecording.
        public void Revoke()
        {
            tail=false;
            if(owner==VoiceDestination.None || draining)return;
            draining=true;
            input.Stop();
        }
        public void Tick(VoiceDestination wanted,bool allowReleaseTail,double now,Action<VoiceDestination,byte[],int> deliver)
        {
            if(owner!=VoiceDestination.None && owner!=wanted && !draining)
            {
                Revoke();
                tail=allowReleaseTail && owner==VoiceDestination.Team && wanted==VoiceDestination.None;
                tailUntil=now+.25;
            }
            if(!allowReleaseTail || wanted==VoiceDestination.Test || now>tailUntil)tail=false;
            if(owner==VoiceDestination.None)
            {
                if(wanted==VoiceDestination.None || now<retryAt)return;
                input.Start(); owner=wanted; draining=tail=false; Error=false;
            }
            if(now<retryAt)return;
            var result=input.Read(buffer,out int bytes);
            if(result==VoiceRead.Ok)
            {
                if(bytes>0 && bytes<=VoicePacket.MaxPayload && (!draining || tail))deliver(owner,buffer,bytes);
            }
            else if(result==VoiceRead.Stopped)
            {
                if(!draining){Error=true;retryAt=now+2;}
                owner=VoiceDestination.None;draining=tail=false;
            }
            else if(result!=VoiceRead.Empty)
            {
                Revoke(); Error=true; retryAt=now+2;
            }
        }
    }
}
