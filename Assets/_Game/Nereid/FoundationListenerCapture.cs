#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
namespace Raid.Nereid
{
    // Passive tap on the owned AudioListener, including distance/panning and game fades.
    internal sealed class FoundationListenerCapture : MonoBehaviour
    {
        short[] stereo;
        int rate, written;
        volatile bool recording;
        public void Begin(int seconds)
        {
            rate=AudioSettings.outputSampleRate;
            if(rate<=0)throw new InvalidOperationException("Unity reports no audio output device.");
            stereo=new short[checked(rate*2*seconds)];
            recording=true;
        }
        void OnAudioFilterRead(float[] data,int channels)
        {
            if(!recording || channels<1)return;
            int cursor=written;
            int frames=Math.Min(data.Length/channels,(stereo.Length-cursor)/2);
            for(int i=0;i<frames;i++)
            {
                int j=i*channels;
                stereo[cursor++]=Quantize(data[j]);
                stereo[cursor++]=Quantize(data[j+Math.Min(1,channels-1)]);
            }
            Volatile.Write(ref written,cursor);
        }
        static short Quantize(float value)=>(short)(Math.Max(-1f,Math.Min(1f,value))*32767f);
        public void Save(string path)
        {
            recording=false;
            int count=Volatile.Read(ref written);
            if(count==0){Debug.LogWarning("[Foundation] Audio device produced no listener samples.");return;}
            using var file=new BinaryWriter(File.Create(path));
            file.Write(Encoding.ASCII.GetBytes("RIFF"));file.Write(36+count*2);file.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16);file.Write((short)1);file.Write((short)2);file.Write(rate);file.Write(rate*4);
            file.Write((short)4);file.Write((short)16);file.Write(Encoding.ASCII.GetBytes("data"));file.Write(count*2);
            byte[] block=new byte[32768];
            for(int at=0;at<count*2;at+=block.Length)
            {
                int length=Math.Min(block.Length,count*2-at);
                Buffer.BlockCopy(stereo,at,block,0,length);file.Write(block,0,length);
            }
        }
    }
}
#endif
