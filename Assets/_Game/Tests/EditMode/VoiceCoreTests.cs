using System;
using NUnit.Framework;
using Raid.Voice;

namespace Raid.Tests
{
    public sealed class VoiceCoreTests
    {
        [Test]
        public void EnvelopeRequiresExactLengthRoomAndBothMemberships()
        {
            var data=new byte[VoicePacket.Header+152];
            VoicePacket.Write(data,12,34,56,uint.MaxValue,152);
            Assert.IsTrue(VoicePacket.Read(data,data.Length,12,34,56,out uint seq));
            Assert.AreEqual(uint.MaxValue,seq);
            Assert.IsFalse(VoicePacket.Read(data,data.Length,13,34,56,out _));
            Assert.IsFalse(VoicePacket.Read(data,data.Length,12,33,56,out _));
            Assert.IsFalse(VoicePacket.Read(data,data.Length,12,34,55,out _));
            Assert.IsFalse(VoicePacket.Read(data,data.Length-1,12,34,56,out _));
            Assert.IsFalse(VoicePacket.Read(data,data.Length+1,12,34,56,out _));
            data[0]++;
            Assert.IsFalse(VoicePacket.Read(data,data.Length,12,34,56,out _));
        }

        [Test]
        public void BudgetLimitsPacketsAndBytesAndRecovers()
        {
            var budget=new VoiceBudget();
            Assert.IsTrue(budget.Admit(4096,0));
            Assert.IsTrue(budget.Admit(4096,0));
            Assert.IsFalse(budget.Admit(1,0));
            for(int i=0;i<12;i++)Assert.IsTrue(budget.Admit(1,1));
            Assert.IsFalse(budget.Admit(1,1));
        }

        [Test]
        public void WrapReorderAndDuplicatesProduceEachPayloadOnce()
        {
            var queue=new VoiceJitter();var bytes=new byte[]{1,2,3};
            queue.Push(0,bytes,1,1,0);
            queue.Push(uint.MaxValue,bytes,0,1,.005);
            Assert.IsFalse(queue.Push(0,bytes,1,1,.01));
            Assert.IsFalse(queue.Pop(.02,out _,out _));
            Assert.IsTrue(queue.Pop(.05,out var a,out _));Assert.AreEqual(1,a[0]);
            Assert.IsTrue(queue.Pop(.05,out var b,out _));Assert.AreEqual(2,b[0]);
            Assert.IsFalse(queue.Push(uint.MaxValue,bytes,0,1,.06));
            queue.Push(2,bytes,2,1,.07);
            Assert.IsFalse(queue.Pop(.08,out _,out _));
            Assert.IsTrue(queue.Pop(.12,out _,out _));Assert.AreEqual(1,queue.Lost);
        }

        [Test]
        public void FloodAndLongHitchCannotBuildSpeechBacklog()
        {
            var q=new VoiceJitter();var b=new byte[1];
            for(uint i=0;i<1000;i++)q.Push(i,b,0,1,0);
            Assert.AreEqual(12,q.Count);
            Assert.IsFalse(q.Pop(.3,out _,out _));Assert.AreEqual(0,q.Count);
            q.Clear();
            Assert.IsTrue(q.Push(0,b,0,1,1));
        }

        [Test]
        public void SignedMonoPcmZeroFillsAndRebuffersAfterUnderflow()
        {
            Assert.AreEqual(-1f,VoicePcm.Sample(0,128));Assert.AreEqual(32767/32768f,VoicePcm.Sample(255,127));
            var pcm=new VoicePcm();
            byte[] wave=new byte[2048];
            for(int i=1;i<wave.Length;i+=2)wave[i]=64;
            var block=new float[1024];
            pcm.Write(wave,wave.Length);pcm.Read(block);Assert.AreEqual(.5f,block[1023]);
            Assert.IsTrue(pcm.TakeSignal());pcm.Read(block);Assert.AreEqual(0f,block[0]);
            Assert.AreEqual(1,pcm.Underruns);
            pcm.Write(wave,24);pcm.Read(block);Assert.AreEqual(0f,block[0]);
            pcm.Write(wave,wave.Length);pcm.Read(block);Assert.AreEqual(.5f,block[0]);
            pcm.Clear();pcm.Read(block);Assert.AreEqual(0f,block[0]);
        }

        [Test]
        public void HeldPttNeedsFreshPressAfterLosingFocusOrSession()
        {
            var gate=new VoiceActivation();
            VoiceDestination Step(bool focus,bool ready,bool down) =>
                gate.Select(focus,ready,0,false,down,out _);
            Step(true,true,false);
            Assert.AreEqual(VoiceDestination.Team,Step(true,true,true));
            Assert.AreEqual(VoiceDestination.None,Step(false,true,true));
            Assert.AreEqual(VoiceDestination.None,Step(true,true,true));
            Step(true,true,false);
            Assert.AreEqual(VoiceDestination.Team,Step(true,true,true));
            Assert.AreEqual(VoiceDestination.None,Step(true,false,true));
            Assert.AreEqual(VoiceDestination.None,Step(true,true,true));
        }

        [Test]
        public void LocalTestOverridesOpenMicAndPrivacyOverridesBoth()
        {
            var gate=new VoiceActivation();
            Assert.AreEqual(VoiceDestination.Test,gate.Select(true,true,1,true,true,out var tail));
            Assert.IsFalse(tail);
            Assert.AreEqual(VoiceDestination.None,gate.Select(false,true,1,true,true,out _));
            Assert.AreEqual(VoiceDestination.None,gate.Select(true,true,2,true,true,out _));
            Assert.AreEqual(VoiceDestination.None,gate.Select(true,false,1,false,true,out _));
            Assert.AreEqual(VoiceDestination.Team,gate.Select(true,true,1,false,false,out _));
        }

        [Test]
        public void NativeClipsContainOnlyDecodedFramesAndZeroPadding()
        {
            var queue=new VoicePcm(48000);
            var pcm=new byte[3200];
            for(int i=1;i<pcm.Length;i+=2)pcm[i]=64;
            queue.Write(pcm,pcm.Length);
            var block=new float[2048];
            Assert.AreEqual(1600,queue.TakeFrames(block));
            Assert.AreEqual(.5f,block[1599]);
            Assert.AreEqual(0,block[1600]);
            Assert.AreEqual(0,queue.TakeFrames(block));
            Assert.IsTrue(Array.TrueForAll(block,value=>value==0));
        }

        [Test]
        public void HighRateDspConsumesTwoFramesPerCodecSampleAt96k()
        {
            var queue=new VoicePcm(96000,48000);
            var pcm=new byte[3200];
            for(int i=1;i<pcm.Length;i+=2)pcm[i]=64;
            queue.Write(pcm,pcm.Length);
            var block=new float[4096];queue.Read(block);
            Assert.AreEqual(.25f,block[0]);Assert.AreEqual(.5f,block[3199]);
            Assert.AreEqual(0,block[3200]);
        }

        sealed class Input : IVoiceInput
        {
            public VoiceRead Result=VoiceRead.Ok;
            public int Starts,Stops;
            public void Start()=>Starts++;
            public void Stop()=>Stops++;
            public VoiceRead Read(byte[] data,out int n){n=20;return Result;}
        }

        [Test]
        public void NoTestOrRevokedTailCanReachTeam()
        {
            var mic=new Input();var capture=new VoiceCapture(mic);
            int team=0,test=0;
            void Deliver(VoiceDestination d,byte[] b,int n){if(d==VoiceDestination.Team)team++;else test++;}
            capture.Tick(VoiceDestination.Test,false,0,Deliver);
            capture.Revoke();capture.Tick(VoiceDestination.Team,false,.01,Deliver);
            capture.Tick(VoiceDestination.Team,false,1,Deliver);
            Assert.AreEqual(0,team);Assert.AreEqual(1,test);Assert.AreEqual(1,mic.Stops);
            mic.Result=VoiceRead.Stopped;capture.Tick(VoiceDestination.Team,false,2,Deliver);
            mic.Result=VoiceRead.Ok;capture.Tick(VoiceDestination.Team,false,2.1,Deliver);
            Assert.AreEqual(1,team);Assert.AreEqual(2,mic.Starts);
            capture.Revoke();capture.Tick(VoiceDestination.None,true,2.2,Deliver);
            Assert.AreEqual(1,team);
        }

        sealed class RecoveringMic : IVoiceInput
        {
            internal VoiceRead Next;
            internal bool ThrowOnStart, ThrowOnStop, ThrowOnRead;
            internal int Starts, Reads;
            public void Start() { Starts++; if (ThrowOnStart) throw new InvalidOperationException(); }
            public void Stop() { if (ThrowOnStop) throw new InvalidOperationException(); }
            public VoiceRead Read(byte[] data,out int bytes)
            {
                Reads++; bytes=Next==VoiceRead.Ok ? 20 : 0;
                if (ThrowOnRead) throw new InvalidOperationException();
                return Next;
            }
        }

        [TestCase(VoiceRead.Error)]
        [TestCase(VoiceRead.TooLarge)]
        public void FailedDeviceCanRestartWithoutForwardingItsOldSamples(VoiceRead failure)
        {
            var mic=new RecoveringMic { Next=failure };
            var c=new VoiceCapture(mic);
            int team=0;
            void Output(VoiceDestination d,byte[] b,int n) { Assert.AreEqual(VoiceDestination.Team,d); team++; }
            c.Tick(VoiceDestination.Test,false,0,Output);
            Assert.IsTrue(c.Error);
            c.Tick(VoiceDestination.Team,false,1,Output);
            mic.Next=VoiceRead.Ok;
            c.Tick(VoiceDestination.Team,false,2,Output);
            Assert.AreEqual(0,team);
            Assert.AreEqual(2,mic.Starts);
            Assert.IsFalse(c.Recording);
            mic.Next=VoiceRead.Empty;
            c.Tick(VoiceDestination.Team,false,2.1,Output);
            mic.Next=VoiceRead.Ok;
            c.Tick(VoiceDestination.Team,false,2.2,Output);
            Assert.AreEqual(1,team);
            Assert.IsFalse(c.Error);
        }

        [Test]
        public void ExceptionsDuringDeviceLossBackOffAndCannotReopenDisabledMic()
        {
            var mic=new RecoveringMic { ThrowOnStart=true, ThrowOnStop=true, ThrowOnRead=true };
            var c=new VoiceCapture(mic);
            int delivered=0;
            void Output(VoiceDestination d,byte[] b,int n) => delivered++;
            c.Tick(VoiceDestination.Team,false,0,Output);
            c.Tick(VoiceDestination.Team,false,.5,Output);
            Assert.AreEqual(1,mic.Starts);
            Assert.IsTrue(c.Error);
            for (int i=1;i<=5;i++)c.Tick(VoiceDestination.None,false,i,Output);
            Assert.AreEqual(1,mic.Starts);
            mic.ThrowOnRead=mic.ThrowOnStart=mic.ThrowOnStop=false;
            mic.Next=VoiceRead.Stopped;
            c.Tick(VoiceDestination.None,false,6,Output);
            mic.Next=VoiceRead.Ok;
            c.Tick(VoiceDestination.Test,false,7,Output);
            Assert.AreEqual(2,mic.Starts);
            Assert.AreEqual(1,delivered);
            Assert.IsFalse(c.Error);
        }

        [Test]
        public void NormalReleaseHasLimitedTailWhichPrivacyCanCancel()
        {
            var input=new Input();var capture=new VoiceCapture(input);int count=0;
            void Deliver(VoiceDestination d,byte[] b,int n)=>count++;
            capture.Tick(VoiceDestination.Team,false,0,Deliver);
            capture.Tick(VoiceDestination.None,true,.1,Deliver);
            capture.Tick(VoiceDestination.None,true,.2,Deliver);
            Assert.AreEqual(3,count);Assert.AreEqual(1,input.Stops);
            capture.Tick(VoiceDestination.None,true,.4,Deliver);
            Assert.AreEqual(3,count);
            capture.Revoke();capture.Tick(VoiceDestination.None,false,.41,Deliver);
            Assert.AreEqual(3,count);
        }
    }
}
