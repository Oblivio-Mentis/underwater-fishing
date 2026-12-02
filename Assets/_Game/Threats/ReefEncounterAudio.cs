using UnityEngine;

namespace Raid
{
    internal sealed class ReefEncounterAudio : MonoBehaviour
    {
        PredatorProfile profile;
        ThreatDirector.HuntStage previous;
        int lastBite;
        float callAt;
        bool hasSnapshot;

        public void Bind(PredatorProfile settings) => profile = settings;

        public void Present(ThreatDirector.ThreatSnapshot state, Transform body, bool ordinaryFishing)
        {
            var sounds = RaidWorld.Instance?.Sounds;
            var diver = UI.UiRoot.Instance?.Context.Player;
            bool present = sounds && diver && !diver.IsDead && ordinaryFishing && state.PredatorHealth > 0;
            Vector3 position = body.position;
            if (present)
            {
                bool active = state.AnglerStage is ThreatDirector.HuntStage.Circle or ThreatDirector.HuntStage.Display
                    or ThreatDirector.HuntStage.Pursuit;
                float stroke = Mathf.SmoothStep(0, 1, Mathf.Clamp01((Mathf.Sin(Time.time * 1.32f) + .19f) * 1.4f));
                if (profile.bodyWash)
                    sounds.Loop(WorldSound.PredatorWash, body, profile.reefVolume * (.1f + stroke * .5f), profile.bodyWash);
                if (hasSnapshot && state.BiteSequence != lastBite && profile.jawImpact)
                    sounds.Shot(WorldSound.PredatorBite, position, profile.reefVolume, profile.jawImpact);
                else if (hasSnapshot && state.AnglerStage == ThreatDirector.HuntStage.Pursuit && previous != state.AnglerStage && profile.rushingWater)
                    sounds.Shot(WorldSound.PredatorRush, position, profile.reefVolume, profile.rushingWater);
                else if (hasSnapshot && !active && Time.time >= callAt && profile.farCall &&
                    (diver.transform.position - position).sqrMagnitude > 36)
                {
                    sounds.Shot(WorldSound.PredatorCall, position, profile.reefVolume, profile.farCall);
                    callAt = Time.time + 19 + Mathf.Repeat(position.z, 13);
                }
            }
            if (!hasSnapshot) callAt = Time.time + 4.7f;
            previous = state.AnglerStage;
            lastBite = state.BiteSequence;
            hasSnapshot = present;
        }

        void OnDisable() => hasSnapshot = false;
    }
}
