using System;

namespace Raid.Voice
{
    // The consumer gets complete compressed Steam frames on the game thread.
    public sealed class VoiceJitter
    {
        sealed class Slot
        {
            public readonly byte[] Data = new byte[VoicePacket.MaxPayload];
            public uint Sequence;
            public int Length;
            public double Received;
        }
        readonly Slot[] slots = new Slot[12];
        uint next;
        bool started, played;
        double due;
        public int Count { get; private set; }
        public long Late, Duplicate, Lost;
        public VoiceJitter() { for (int i=0; i<slots.Length; i++) slots[i]=new Slot(); }
        public void Clear()
        {
            foreach (var slot in slots) slot.Length = 0;
            Count=0; started=played=false;
        }
        public bool Push(uint seq, byte[] packet, int offset, int length, double now)
        {
            if (packet == null || length < 1 || length > VoicePacket.MaxPayload || offset < 0 || offset > packet.Length - length) return false;
            if (!started) { next=seq; started=true; due=now+.045; }
            int delta=unchecked((int)(seq-next));
            if (delta<0 && (played || delta <= -slots.Length)) { Late++; return false; }
            if (delta<0) next=seq;
            Slot free=null, oldest=null;
            foreach (var slot in slots)
            {
                if (slot.Length==0) { free=slot; continue; }
                if (slot.Sequence==seq) { Duplicate++;return false; }
                if (oldest==null || unchecked((int)(slot.Sequence-oldest.Sequence))<0) oldest=slot;
            }
            if (free==null)
            {
                if(unchecked((int)(seq-oldest.Sequence))<0){Late++;return false;}
                free=oldest;
            }
            else Count++;
            free.Sequence=seq;free.Received=now;free.Length=length;
            Buffer.BlockCopy(packet,offset,free.Data,0,length);
            return true;
        }
        public bool Pop(double now,out byte[] data,out int length)
        {
            data=null;length=0;
            if (Count==0 || now<due) return false;
            Slot first=null;
            foreach (var slot in slots)
            {
                if(slot.Length==0)continue;
                if(now-slot.Received>.22){slot.Length=0;Count--;Late++;continue;}
                if(first==null || unchecked((int)(slot.Sequence-first.Sequence))<0)first=slot;
            }
            if(first==null)return false;
            if(first.Sequence!=next && now-first.Received<.035)return false;
            Lost+=unchecked(first.Sequence-next); next=unchecked(first.Sequence+1); played=true;
            data=first.Data;length=first.Length;first.Length=0;Count--;
            return true;
        }
    }
}
