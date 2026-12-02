namespace Raid.Voice
{
    // Revocation and rebinds require observing a release before PTT is armed again.
    public sealed class VoiceActivation
    {
        bool armed;
        public void Revoke() => armed = false;
        public VoiceDestination Select(bool permitted, bool sessionReady, int mode, bool testing, bool down,
            out bool allowTail)
        {
            allowTail = false;
            if (!permitted || mode == 2) { armed = false; return VoiceDestination.None; }
            if (testing) { armed = false; return VoiceDestination.Test; }
            if (!sessionReady) { armed = false; return VoiceDestination.None; }
            if (!down) armed = true;
            if (mode == 1) return VoiceDestination.Team;
            allowTail = armed && !down;
            return armed && down ? VoiceDestination.Team : VoiceDestination.None;
        }
    }
}
