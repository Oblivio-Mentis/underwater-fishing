using System;
using System.Threading;

namespace Raid.Voice
{
    public sealed class VoicePcm
    {
        public const int Rate=24000;
        readonly float[] ring=new float[Rate/5];
        readonly object sync=new object();
        int read, count;
        bool primed;
        public int Underruns { get; private set; }
        int audibleBlocks;
        public bool TakeSignal() => Interlocked.Exchange(ref audibleBlocks,0)!=0;
        public static float Sample(byte low,byte high) => (short)(low|(high<<8))/32768f;
        public void Clear() { lock(sync){count=read=0;primed=false;Interlocked.Exchange(ref audibleBlocks,0);} }
        public void Write(byte[] pcm,int bytes)
        {
            int samples=bytes/2;
            if(samples==0)return;
            lock(sync)
            {
                if(count+samples>ring.Length){count=read=0;primed=false;}
                int first=Math.Max(0,samples-ring.Length);
                int tail=(read+count)%ring.Length;
                for(int i=first;i<samples;i++){ring[tail]=Sample(pcm[i*2],pcm[i*2+1]);tail=(tail+1)%ring.Length;}
                count+=samples-first;
            }
        }

        // Unity audio thread: no allocation, Unity API calls or waiting for the producer.
        public void Read(float[] output)
        {
            Array.Clear(output,0,output.Length);
            if(!Monitor.TryEnter(sync))return;
            try
            {
                if(!primed && count<Math.Min(ring.Length,Math.Max(Rate/32,output.Length)))return;
                primed=true;
                int n=Math.Min(count,output.Length);
                int first=Math.Min(n,ring.Length-read);
                Array.Copy(ring,read,output,0,first);
                Array.Copy(ring,0,output,first,n-first);
                read=(read+n)%ring.Length; count-=n;
                if(n<output.Length){primed=false;Underruns++;}
                float energy=0;
                for(int i=0;i<n;i++)energy+=output[i]*output[i];
                if(energy>.000016f*n)Interlocked.Exchange(ref audibleBlocks,1);
            }
            finally { Monitor.Exit(sync); }
        }
    }
}
