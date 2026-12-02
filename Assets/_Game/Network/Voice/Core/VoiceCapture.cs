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
        const double RetrySeconds = 1;
        const double TailSeconds = .25;
        readonly IVoiceInput input;
        readonly byte[] buffer = new byte[64 * 1024];
        VoiceDestination owner;
        bool draining, tail, quarantine;
        double tailUntil, retryAt, drainSince = double.NaN;

        public bool Recording => !Error && !quarantine && owner != VoiceDestination.None && (!draining || tail);
        public bool Error { get; private set; }

        public VoiceCapture(IVoiceInput input) { this.input = input; }

        public void Revoke()
        {
            tail = false;
            if (owner == VoiceDestination.None || draining) return;
            draining = true;
            drainSince = double.NaN;
            try { input.Stop(); }
            catch (Exception) { Error = true; }
        }

        public void Tick(VoiceDestination wanted, bool allowReleaseTail, double now, Action<VoiceDestination, byte[], int> deliver)
        {
            if (owner != VoiceDestination.None && owner != wanted && !draining)
            {
                Revoke();
                tail = !Error && !quarantine && allowReleaseTail && owner == VoiceDestination.Team && wanted == VoiceDestination.None;
                tailUntil = now + TailSeconds;
            }
            if (!allowReleaseTail || wanted != VoiceDestination.None || now > tailUntil) tail = false;
            if (draining && double.IsNaN(drainSince)) drainSince = now;
            if (now < retryAt) return;
            if (owner == VoiceDestination.None)
            {
                if (wanted == VoiceDestination.None) return;
                owner = wanted;
                try { input.Start(); }
                catch (Exception) { Fail(now); return; }
            }

            // A device can disappear before Steam acknowledges Stop. After a restart discard all pending
            // data until the API actually reports an empty input queue. A deadline alone never admits speech.
            for (int attempt = 0; attempt < (quarantine && !draining ? 8 : 1); attempt++)
            {
                int bytes;
                VoiceRead result;
                try { result = input.Read(buffer, out bytes); }
                catch (Exception) { result = VoiceRead.Error; bytes = 0; }

                if (result == VoiceRead.Stopped)
                {
                    if (!draining) { Error = true; retryAt = now + RetrySeconds; }
                    owner = VoiceDestination.None;
                    draining = tail = quarantine = false;
                    return;
                }
                if (result != VoiceRead.Ok && result != VoiceRead.Empty)
                {
                    if (!draining) Fail(now);
                    else { Error = true; tail = false; retryAt = now + RetrySeconds; }
                }
                else if (!draining)
                {
                    if (quarantine)
                    {
                        if (result == VoiceRead.Ok && bytes > 0) continue;
                        quarantine = false;
                    }
                    Error = false;
                    if (bytes > 0 && result == VoiceRead.Ok && bytes <= VoicePacket.MaxPayload)
                        deliver(owner, buffer, bytes);
                    return;
                }
                else if (tail && result == VoiceRead.Ok && bytes > 0 && bytes <= VoicePacket.MaxPayload)
                    deliver(owner, buffer, bytes);

                if (draining && now - drainSince >= RetrySeconds && wanted != VoiceDestination.None)
                {
                    owner = VoiceDestination.None;
                    draining = tail = false;
                    quarantine = true;
                }
                return;
            }
        }

        void Fail(double now)
        {
            Error = true;
            Revoke();
            drainSince = now;
            retryAt = now + RetrySeconds;
        }
    }
}