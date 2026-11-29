using UnityEngine;

namespace Raid
{
    // The director supplies replicated motion and confirmed bites. The mix belongs to this listener.
    internal sealed class ReefEncounterAudio : MonoBehaviour
    {
        PredatorProfile profile;
        AudioSource bed, regulator, wash, animal;
        Transform emitter;
        ThreatDirector.HuntStage previous;
        int lastBite;
        float water, presence, callAt, startedAt;
        bool hasSnapshot;

        public void Bind(PredatorProfile settings)
        {
            profile = settings;
            bed = Source(transform, settings.waterBed, true, false);
            regulator = Source(transform, settings.regulator, true, false);
            emitter = new GameObject("Reef angler sound position").transform;
            emitter.SetParent(transform, false);
            wash = Source(emitter, settings.bodyWash, true, true);
            animal = Source(emitter, null, false, true);
        }

        static AudioSource Source(Transform parent, AudioClip clip, bool loop, bool spatial)
        {
            var source = parent.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.volume = 0;
            source.spatialBlend = spatial ? 1 : 0;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.spread = spatial ? 72 : 0;
            source.minDistance = 2;
            source.maxDistance = 29;
            return source;
        }

        public void Present(ThreatDirector.ThreatSnapshot state, Vector3 displayedPosition, bool ordinaryFishing)
        {
            var diver = UI.UiRoot.Instance?.Context.Player;
            bool wet = ordinaryFishing && diver && !diver.IsInside && !diver.IsDead;
            water = Mathf.MoveTowards(water, wet ? 1 : 0, Time.deltaTime * (wet ? .55f : 1.5f));
            float distance = diver ? Vector3.Distance(diver.transform.position, displayedPosition) : float.MaxValue;
            bool audible = wet && state.PredatorHealth > 0 && distance < animal.maxDistance;
            float near = audible ? Mathf.InverseLerp(26, 4, distance) : 0;
            bool active = state.AnglerStage is ThreatDirector.HuntStage.Circle or ThreatDirector.HuntStage.Display or ThreatDirector.HuntStage.Pursuit;
            presence = Mathf.MoveTowards(presence, near * (active ? 1 : .32f), Time.deltaTime * (active ? .6f : .17f));
            float mix = water * profile.reefVolume;
            emitter.position = displayedPosition;
            RunLoop(bed, mix * Mathf.Lerp(.8f, .48f, presence));
            RunLoop(regulator, mix * Mathf.Lerp(.66f, .94f, presence));
            regulator.pitch = 1 + .12f * presence;
            RunLoop(wash, audible ? mix * Mathf.Lerp(.22f, 1.3f, presence) : 0);
            animal.volume = mix;

            if (hasSnapshot && audible)
            {
                if (state.BiteSequence != lastBite && profile.jawImpact)
                    animal.PlayOneShot(profile.jawImpact);
                else if (state.AnglerStage == ThreatDirector.HuntStage.Pursuit && previous != state.AnglerStage && profile.rushingWater)
                    animal.PlayOneShot(profile.rushingWater);
                else if (Time.time >= callAt && distance > 6 && !active && profile.farCall)
                {
                    // An occasional low call also occurs on undisturbed patrol and retreat.
                    // It carries through water as a broad source, never as an alert.
                    animal.PlayOneShot(profile.farCall, .7f);
                    callAt = Time.time + 14 + Mathf.Repeat(startedAt + displayedPosition.x, 8);
                }
            }
            if (!hasSnapshot)
            {
                startedAt = Time.time;
                callAt = startedAt + 4.7f;
            }
            hasSnapshot = true;
            lastBite = state.BiteSequence;
            previous = state.AnglerStage;
        }

        static void RunLoop(AudioSource source, float level)
        {
            source.volume = Mathf.Clamp01(level);
            if (level > .001f && source.clip)
            {
                if (!source.isPlaying) source.Play();
            }
            else if (source.isPlaying) source.Stop();
        }

        void OnDisable()
        {
            hasSnapshot = false;
            water = presence = 0;
            if (!bed) return;
            bed.Stop();
            regulator.Stop();
            wash.Stop();
            animal.Stop();
        }
    }
}
