using UnityEngine;

namespace Raid
{
    // One bank of emitters for the current client world. A loop must be renewed by its presenter.
    public sealed class WorldSoundPool : MonoBehaviour
    {
        const int Capacity = 12;
        const int DangerReserve = 2;
        const int DangerPriority = 64;
        sealed class Slot
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public AudioEchoFilter reflection;
            public VoiceDirectionFilter direction;
            public Transform anchor;
            public WorldSoundBank.Cue cue;
            public float weight, envelope, barrierGain, cutoff, wetMix, nextProbe;
            public int renewed, started;
        }

        readonly Slot[] slots = new Slot[Capacity];
        readonly RaycastHit[] hits = new RaycastHit[32];
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal readonly int[] ShotRequests = new int[System.Enum.GetValues(typeof(WorldSound)).Length];
        internal readonly int[] Starts = new int[System.Enum.GetValues(typeof(WorldSound)).Length];
        internal int Preemptions { get; private set; }
#endif
        WorldSoundBank bank;
        int cursor;
        Transform eye;
        float listenerWet, sampleListenerAt;
        internal int ActiveCount { get; private set; }

        internal static WorldSoundPool Create(Transform owner)
        {
            var root = new GameObject("World SFX");
            root.transform.SetParent(owner, false);
            var pool = root.AddComponent<WorldSoundPool>();
            pool.bank = Resources.Load<WorldSoundBank>("WorldSoundBank");
            if (!pool.bank)
            {
                Debug.LogError("WorldSoundBank is missing.");
                return pool;
            }
            for (int i = 0; i < Capacity; i++)
            {
                var node = new GameObject("World emitter " + (i + 1));
                node.transform.SetParent(root.transform, false);
                var source = node.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.outputAudioMixerGroup = pool.bank.effects;
                source.dopplerLevel = 0;
                source.rolloffMode = AudioRolloffMode.Linear;
                var filter = node.AddComponent<AudioLowPassFilter>();
                filter.lowpassResonanceQ = .75f;
                var reflection = node.AddComponent<AudioEchoFilter>();
                reflection.delay = pool.bank.reflectionDelayMs;
                reflection.decayRatio = .15f;
                reflection.wetMix = 0;
                reflection.enabled = false;
                pool.slots[i] = new Slot { source = source, filter = filter, reflection = reflection };
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-raid-audio-showcase") >= 0)
                root.AddComponent<WorldAudioShowcase>().Bind(pool, pool.bank);
            WorldAcousticsTrial.Attach(pool);
#endif
            return pool;
        }

        internal void Shot(WorldSound id, Vector3 position, float weight = 1f, AudioClip clip = null, Transform follow = null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ShotRequests[(int)id]++;
#endif
            Request(id, follow ? follow.position : position, follow, weight, clip, false);
        }

        internal void Loop(WorldSound id, Transform anchor, float weight, AudioClip clip = null)
        {
            if (anchor && weight > .001f)
                Request(id, anchor.position, anchor, weight, clip, true);
        }

        void Request(WorldSound id, Vector3 position, Transform anchor, float weight, AudioClip clip, bool loop)
        {
            if (!eye) eye = UI.UiRoot.Instance?.Audio?.HearingPoint;
            if (!bank || UI.UiInputGate.WorldLoading || !eye || weight <= 0f) return;
            var cue = bank.Find(id);
            if (cue == null || cue.loop != loop) return;
            if (cue.clip) clip = cue.clip;
            if (!clip || (cue.spatialBlend > .99f && (eye.position-position).sqrMagnitude >= cue.far*cue.far)) return;
            bool danger = cue.priority <= DangerPriority;
            Slot free = null, victim = null, oldestSame = null;
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!danger && i >= Capacity - DangerReserve) break;
                var item = slots[i];
                if (item.cue != null && !item.source.isPlaying) Stop(item);
                if (item.cue == cue)
                {
                    if (loop && item.anchor == anchor)
                    {
                        item.weight = Mathf.Clamp01(weight);
                        item.renewed = Time.frameCount;
                        return;
                    }
                    count++;
                    if (oldestSame == null || item.started < oldestSame.started) oldestSame = item;
                }
                if (item.cue == null) free ??= item;
                else if ((item.cue.priority > cue.priority || danger) &&
                    (victim == null || item.cue.priority > victim.cue.priority ||
                    (item.cue.priority == victim.cue.priority && item.started < victim.started)))
                    victim = item;
            }
            // At its per-event cap a fresh danger transient replaces its oldest instance.
            // Other events cannot consume the two reserved voices.
            var slot = count < cue.instances ? free ?? victim : danger && !loop ? oldestSame : null;
            if (slot == null) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (slot.cue != null) Preemptions++;
            Starts[(int)id]++;
#endif
            var source = slot.source;
            source.Stop();
            slot.anchor = anchor;
            slot.cue = cue;
            slot.weight = Mathf.Clamp01(weight);
            slot.envelope = loop ? 0 : 1;
            slot.renewed = Time.frameCount;
            slot.started = Time.frameCount;
            slot.nextProbe = 0;
            slot.barrierGain = 1;
            source.transform.position = position;
            source.clip = clip;
            source.loop = loop;
            if (cue.directionalVoice && !slot.direction)
                slot.direction = source.gameObject.AddComponent<VoiceDirectionFilter>();
            if (slot.direction) slot.direction.enabled = cue.directionalVoice;
            UpdateDirection(slot);
            source.minDistance = Mathf.Max(.05f, cue.near);
            source.maxDistance = Mathf.Max(source.minDistance + .01f, cue.far);
            float variation = .5f + .5f * Mathf.Sin(Time.unscaledTime * 143.719f);
            source.pitch = Mathf.Lerp(cue.pitch.x, cue.pitch.y, variation);
            source.priority = cue.priority;
            source.volume = cue.gain * slot.weight * slot.envelope;
            slot.filter.enabled = cue.spatialBlend > 0;
            slot.wetMix = 0;
            slot.reflection.wetMix = 0;
            slot.reflection.enabled = false;
            slot.cutoff = slot.filter.cutoffFrequency = 12000f;
            source.Play();
        }

        void LateUpdate()
        {
            if (!bank) return;
            eye = UI.UiRoot.Instance?.Audio?.HearingPoint;
            var diver = UI.UiRoot.Instance?.Context.Player;
            if (!eye || !diver || UI.UiInputGate.WorldLoading)
            {
                Silence();
                return;
            }

            var listener = eye.position;
            if (Time.unscaledTime >= sampleListenerAt)
            {
                listenerWet = WorldAcoustics.Wetness(listener);
                sampleListenerAt = Time.unscaledTime + .08f;
            }
            Loop(WorldSound.WaterBed, eye, listenerWet);
            Loop(WorldSound.DryCabinBed, eye, 1f - listenerWet);
            var crew = DiverMotor.VisibleCrew;
            for (int i = 0; i < crew.Count; i++)
            {
                var member = crew[i];
                if (member && !member.IsDead && !member.IsInside)
                    Loop(member.IsOwner ? WorldSound.SuitBreath : WorldSound.DiverBreath, member.transform, 1f);
            }

            ProbeOne(listener, listenerWet);
            float blend = 1 - Mathf.Exp(-4f * Time.unscaledDeltaTime / bank.transitionSeconds);
            int active = 0;
            foreach (var slot in slots)
            {
                var cue = slot.cue;
                if (cue == null) continue;
                if (slot.anchor) slot.source.transform.position = slot.anchor.position;
                UpdateDirection(slot);
                bool sustain = !cue.loop || slot.anchor && Time.frameCount - slot.renewed <= 1;
                slot.envelope = Mathf.MoveTowards(slot.envelope, sustain ? 1f : 0f, Time.unscaledDeltaTime * 5);
                if ((!sustain && slot.envelope <= 0) || !slot.source.isPlaying)
                {
                    Stop(slot);
                    continue;
                }
                slot.source.volume = Mathf.Lerp(slot.source.volume, cue.gain * slot.weight * slot.envelope * slot.barrierGain, blend);
                if (slot.filter.enabled)
                    slot.filter.cutoffFrequency = Mathf.Lerp(slot.filter.cutoffFrequency, slot.cutoff, blend);
                if (slot.wetMix > 0 || slot.reflection.enabled)
                {
                    float wet = Mathf.Lerp(slot.reflection.wetMix, slot.wetMix, blend);
                    slot.reflection.wetMix = wet;
                    slot.reflection.enabled = wet > .001f;
                }
                active++;
            }
            ActiveCount = active;
        }

        // At most one eligible source gets an acoustic query in a rendered frame.
        void ProbeOne(Vector3 listener, float listenerWet)
        {
            float now = Time.unscaledTime;
            for (int n = 0; n < Capacity; n++)
            {
                var slot = slots[cursor];
                cursor = (cursor + 1) % Capacity;
                if (slot.cue == null || !slot.filter.enabled || now < slot.nextProbe) continue;
                slot.nextProbe = now + bank.occlusionInterval;
                var pos = slot.anchor ? slot.anchor.position : slot.source.transform.position;
                var delta = pos - listener;
                float distance = delta.magnitude;
                if (distance >= slot.cue.far) continue;
                bool blocked = slot.cue.occlusion && WorldAcoustics.Obstructed(listener, pos, hits, bank.obstructionLayers);
                float sourceWet = WorldAcoustics.Wetness(pos);
                slot.wetMix = bank.interiorReflection * (1 - listenerWet) * (1 - sourceWet);
                slot.cutoff = WorldAcoustics.Cutoff(listenerWet, sourceWet,
                    Mathf.InverseLerp(slot.cue.near, slot.cue.far, distance), blocked);
                slot.barrierGain = (blocked ? .76f : 1f) * Mathf.Lerp(1f, .84f, Mathf.Abs(sourceWet - listenerWet));
                return;
            }
        }

        void UpdateDirection(Slot slot)
        {
            GameSpatialAudio.Apply(slot.source, slot.cue.spatialBlend, slot.cue.directionalVoice);
            if (!slot.cue.directionalVoice) return;
            slot.direction.SetResponse(VoiceDirectionFilter.Response(eye, slot.source.transform.position, bank),
                AudioSettings.outputSampleRate);
            slot.direction.UpdateInterpolation(slot.source);
        }

        static void Stop(Slot slot)
        {
            slot.source.Stop();
            slot.source.clip = null;
            if (slot.direction) slot.direction.enabled = false;
            slot.anchor = null;
            slot.cue = null;
        }

        internal void Silence()
        {
            foreach (var slot in slots)
                if (slot != null && slot.cue != null) Stop(slot);
            ActiveCount = 0;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReadEmitter(WorldSound id, out float gain, out float cutoff)
        {
            foreach (var slot in slots)
            {
                if (slot?.cue?.id != id) continue;
                gain = slot.source.volume;
                cutoff = slot.filter.cutoffFrequency;
                return true;
            }
            gain = cutoff = 0;
            return false;
        }
#endif

        void OnDisable() => Silence();
    }
}
