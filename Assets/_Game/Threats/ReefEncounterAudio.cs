using UnityEngine;

namespace Raid
{
    // The director supplies replicated motion and confirmed bites. The mix belongs to this listener.
    internal sealed class ReefEncounterAudio : MonoBehaviour
    {
        PredatorProfile profile;
        AudioSource bed, regulator, wash, animal;
        AudioLowPassFilter animalFilter;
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
            emitter = new GameObject("Reef stalker sound position").transform;
            emitter.SetParent(transform, false);
            wash = Source(emitter, settings.bodyWash, true, true);
            animal = Source(emitter, null, false, true);
            animalFilter = emitter.gameObject.AddComponent<AudioLowPassFilter>();
            animalFilter.lowpassResonanceQ = .74f;
            animal.spread = 122;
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
            // A flank only pushes audible water for part of a stroke; silence between strokes
            // leaves the diver listening to their regulator. A remote patrol has no locator loop.
            float stroke = Mathf.SmoothStep(0,1,Mathf.Clamp01((Mathf.Sin(Time.time*1.32f)+.19f)*1.4f));
            float washLevel = audible && distance < 16 ? mix * near * (.10f + stroke * .50f) : 0;
            RunLoop(wash, Mathf.MoveTowards(wash.volume,washLevel,Time.deltaTime*.82f));
            animalFilter.cutoffFrequency = Mathf.Lerp(510,2600,near * near);
            animal.volume = mix;

            if (hasSnapshot && audible)
            {
                if (state.BiteSequence != lastBite && profile.jawImpact)
                    animal.PlayOneShot(profile.jawImpact, .87f);
                else if (state.AnglerStage == ThreatDirector.HuntStage.Pursuit && previous != state.AnglerStage && profile.rushingWater)
                    animal.PlayOneShot(profile.rushingWater);
                else if (Time.time >= callAt && distance > 6 && !active && profile.farCall)
                {
                    // An occasional low call also occurs on undisturbed patrol and retreat.
                    // It carries through water as a broad source, never as an alert.
                    animal.PlayOneShot(profile.farCall, .63f);
                    callAt = Time.time + 19 + Mathf.Repeat(startedAt + displayedPosition.z, 13);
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
