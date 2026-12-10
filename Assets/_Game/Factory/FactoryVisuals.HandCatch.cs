using UnityEngine;

namespace Raid.Factory
{
    public sealed partial class FactoryVisuals
    {
        internal const float HandThrowSeconds = .45f;
        sealed class HandTransfer
        {
            public Transform model, landing, intake, cutter;
            public string species;
            public Vector3 origin;
            public float start;
            public int lane;
        }
        readonly HandTransfer[] handTransfers = new HandTransfer[12];
        int nextHandTransfer;
        readonly float[] manualLaneUntil = new float[LaneCount];

        internal void PresentHandCatch(int target, Vector3 origin, string species, Transform aperture, bool arrived = false)
        {
            Transform landing, intake = null, cutter = null;
            if (target == 0) landing = aperture ? aperture : feedThroat;
            else
            {
                int index = target - 1;
                if (index >= processingLanes.Length) return;
                manualLaneUntil[index] = Time.time + 1.55f;
                var lane = processingLanes[index];
                landing = lane.landing; intake = lane.intake; cutter = lane.cutter;
            }
            if (!landing) return;
            var motion = handTransfers[nextHandTransfer] ??= new HandTransfer();
            nextHandTransfer = (nextHandTransfer + 1) % handTransfers.Length;
            if (!motion.model || motion.species != species)
            {
                if (motion.model) Destroy(motion.model.gameObject);
                var carcass = DefenseCreatureAssets.ReadKey(species, out var kind) ? DefenseCreatureAssets.Model(kind,transform) : null;
                motion.model = carcass ? carcass.transform : CatchFishModel.Create(transform, species).transform;
                motion.species = species;
            }
            motion.lane = target - 1;
            motion.start = Time.time - (arrived ? .22f * 1.55f : 0f); motion.origin = origin; motion.landing = landing;
            motion.intake = intake; motion.cutter = cutter;
            motion.model.gameObject.SetActive(true);
            AnimateHandTransfers();
        }

        void AnimateHandTransfers()
        {
            foreach (var m in handTransfers)
            {
                if (m == null || !m.model || !m.model.gameObject.activeSelf || !m.landing) continue;
                float t = (Time.time - m.start) / (m.cutter ? 1.55f : HandThrowSeconds);
                if (t >= 1)
                {
                    if (m.cutter) PresentCutterStrike(m.lane,false);
                    m.model.gameObject.SetActive(false);
                    continue;
                }
                Vector3 a = m.origin, b = m.landing.position;
                float part = t;
                if (m.cutter && m.intake)
                {
                    if (t < .22f) part = t / .22f;
                    else if (t < .65f) { a = b; b = m.intake.position; part = (t-.22f)/.43f; }
                    else { a = m.intake.position; b = m.cutter.position; part = (t-.65f)/.35f; }
                }
                m.model.position = Vector3.Lerp(a,b,part) + Vector3.up * (.09f * Mathf.Sin(Mathf.PI * part));
                if ((b-a).sqrMagnitude > .001f) m.model.rotation = Quaternion.LookRotation(b-a);
                m.model.localScale = Vector3.one * (.45f * Mathf.Clamp01((1-t)*8));
            }
        }
    }
}
