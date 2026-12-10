using UnityEngine;

namespace Raid.Factory
{
    public sealed partial class FactoryVisuals
    {
        const int LaneCount = TeamProgress.ProcessorCount;
        readonly ProcessorLaneState[] laneStates = new ProcessorLaneState[LaneCount];
        readonly float[] sampleTime = new float[LaneCount];
        readonly float[] laneSeconds = new float[LaneCount];
        readonly LaneHardware[] machines = new LaneHardware[LaneCount];
        readonly Transform[] fallbackFish = new Transform[LaneCount];
        int busyLanes, occupiedLanes, transportLanes, workingLanes = -1;
        float processingSeconds = 60;

        internal bool ProcessTransportActive => transportLanes > 0;
        internal float LaneSeconds(int lane) => laneSeconds[lane];
        internal bool LaneRepaired(int lane) => workingLanes < 0 || lane < workingLanes;

        internal int LaneForFish(long id)
        {
            for (int i = 0; i < LaneCount; i++)
                if (id != 0 && laneStates[i].fishId == id && laneStates[i].stage != ProcessorStage.Idle)
                    return i;
            return -1;
        }

        bool LaneBusy(int i) => manualLaneUntil[i] > Time.time || laneStates[i].stage == ProcessorStage.Processing ||
            laneStates[i].stage == ProcessorStage.Transport;
        bool BankBusy(int bank) => LaneBusy(bank * 2) || LaneBusy(bank * 2 + 1);

        float StageProgress(int lane)
        {
            var state = laneStates[lane];
            float seconds = state.stage == ProcessorStage.Transport ? FishSeconds : processingSeconds;
            return Mathf.Clamp01(state.progress + Mathf.Min(.2f, Time.time - sampleTime[lane]) / seconds);
        }

        // Arrival is the drop onto the tread. Travel along that tread and the final bite
        // now span the actual server processing cycle, including speed purchases.
        internal float ProcessorVisualAge(int lane)
        {
            const float landed = 7.32f;
            float progress = StageProgress(lane);
            if (laneStates[lane].stage != ProcessorStage.Transport)
                return Mathf.Lerp(landed, FishSeconds, laneStates[lane].stage == ProcessorStage.Ready ? 1 : progress);
            float age = progress * FishSeconds;
            return age < FishFlow.ProcessOutlet ? age : Mathf.Lerp(FishFlow.ProcessOutlet, landed,
                Mathf.InverseLerp(FishFlow.ProcessOutlet, FishSeconds, age));
        }

        void ReadProcessorLanes()
        {
            var world = RaidWorld.Instance;
            var team = world && world.NetworkObject && world.IsClientInitialized ? world.View : null;
            int repaired = LaneCount;
            processingSeconds = team == null ? 60 : team.ProcessingSeconds;
            busyLanes = occupiedLanes = transportLanes = 0;
            for (int i = 0; i < LaneCount; i++)
            {
                var state = team == null ? default : world.ProcessorLane(i);
                if (state.fishId != laneStates[i].fishId || state.stage != laneStates[i].stage ||
                    state.progress != laneStates[i].progress)
                    sampleTime[i] = Time.time;
                laneStates[i] = state;
                if (state.stage != ProcessorStage.Idle) occupiedLanes++;
                if (state.stage == ProcessorStage.Transport) transportLanes++;
                if (LaneBusy(i))
                {
                    busyLanes++;
                    laneSeconds[i] += Time.deltaTime;
                }
                if (machines[i] == null && processingLanes != null && i < processingLanes.Length && processingLanes[i].landing)
                    machines[i] = new LaneHardware(this, i);
                machines[i]?.Present(i < repaired, LaneBusy(i));
                if (!individualStock) ShowFallbackFish(i);
            }
            workingLanes = repaired;
        }

        void ShowFallbackFish(int lane)
        {
            bool visible = laneStates[lane].stage != ProcessorStage.Idle;
            if (visible && !fallbackFish[lane])
                fallbackFish[lane] = Instantiate(fishTemplate, transform);
            var model = fallbackFish[lane];
            if (!model) return;
            model.gameObject.SetActive(visible);
            if (!visible) return;
            var origin = tankCenter ? transform.InverseTransformPoint(tankCenter.position) : Vector3.zero;
            var pose = SampleTransfer(unchecked((int)laneStates[lane].fishId), ProcessorVisualAge(lane), origin, false, lane);
            model.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
            model.localScale = pose.BodyAspect * (.72f * pose.Scale);
        }

        void AnimateLaneHardware()
        {
            AnimateHandTransfers();
            for (int i = 0; i < LaneCount; i++)
            {
                if (!LaneBusy(i)) continue;
                float age = laneSeconds[i];
                if (belts != null && i < belts.Length && belts[i])
                {
                    treadBlock.SetVector(MapId, new Vector4(1, 6, 0, -age * .6f));
                    belts[i].SetPropertyBlock(treadBlock);
                }
                if (rollers == null) continue;
                int first = i * rollers.Length / LaneCount, end = (i + 1) * rollers.Length / LaneCount;
                for (int n = first; n < end; n++)
                    if (rollers[n]) rollers[n].localRotation = Quaternion.Euler(age * 140, 0, 0) * Quaternion.Euler(0, 0, 90);
            }
        }

        // The shipping scene and the authoring pass share the same ordered lane anchors.
        // Leave the load-bearing cassette, the exposed rollers and collision in place.
        sealed class LaneHardware
        {
            readonly Renderer tread, lens;
            readonly Transform cover, rubber;
            readonly Transform[] flights;
            readonly Quaternion coverRotation, beltRotation;
            readonly Vector3 coverPosition, beltPosition, beltScale;
            readonly bool treadEnabled;
            readonly MaterialPropertyBlock lamp = new();
            int previous = -1;

            internal LaneHardware(FactoryVisuals factory, int index)
            {
                var lane = factory.processingLanes[index];
                tread = factory.belts != null && index < factory.belts.Length ? factory.belts[index] : null;
                treadEnabled = tread && tread.enabled;
                Transform cassette = null;
                if (factory.workingDrive && index < factory.workingDrive.tracks.Length)
                {
                    var track = factory.workingDrive.tracks[index];
                    cassette = track.cassette;
                    flights = track.cleats;
                }
                if (!cassette) cassette = lane.landing.Find("Catch conveyor cassette");
                if (!cassette) return;
                rubber = cassette.Find("Bed/Lower return belt");
                if (rubber)
                {
                    beltPosition = rubber.localPosition;
                    beltRotation = rubber.localRotation;
                    beltScale = rubber.localScale;
                }
                cover = cassette.Find("Service/Starboard removable take-up cover");
                if (cover)
                {
                    coverPosition = cover.localPosition;
                    coverRotation = cover.localRotation;
                }
                var bankLamp = index < 2 ? factory.processorLamp : factory.secondProcessorLamp;
                if (!bankLamp || !bankLamp.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
                // Reuse the press indicator's glass and housing finish on the cassette lip.
                var go = new GameObject("Cassette ready lens", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(cassette, false);
                go.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                lens = go.GetComponent<MeshRenderer>();
                lens.sharedMaterials = bankLamp.sharedMaterials;
                var bounds = filter.sharedMesh.bounds;
                var scale = Vector3.one * (.26f / Mathf.Max(.001f, bounds.size.magnitude));
                go.transform.localScale = scale;
                go.transform.localPosition = new Vector3(.28f, .01f, -.34f) - Vector3.Scale(bounds.center, scale);
            }

            internal void Present(bool repaired, bool running)
            {
                int next = repaired ? (running ? 2 : 1) : 0;
                if (next == previous) return;
                if ((previous > 0) != repaired || previous < 0)
                {
                    if (tread) tread.enabled = repaired && treadEnabled;
                    if (flights != null)
                        foreach (var flight in flights)
                            if (flight) flight.gameObject.SetActive(repaired);
                    if (rubber)
                    {
                        // A short, slack tongue hangs off the take-up drum; the roller
                        // bed is exposed behind it where the upper run should be.
                        rubber.localScale = repaired ? beltScale : Vector3.Scale(beltScale,new Vector3(1,1,.28f));
                        rubber.localRotation = repaired ? beltRotation : Quaternion.Euler(-22,5,-9) * beltRotation;
                        rubber.localPosition = repaired ? beltPosition : new Vector3(beltPosition.x,-.14f,-.21f);
                    }
                    if (cover)
                    {
                        cover.localRotation = repaired ? coverRotation : coverRotation * Quaternion.Euler(9,-5,-34);
                        cover.localPosition = repaired ? coverPosition : coverPosition + new Vector3(.075f,.12f,.09f);
                    }
                }
                if (lens)
                {
                    lens.enabled = repaired;
                    if (repaired)
                    {
                        lamp.SetColor(ColorId,new Color(.72f,.81f,.86f));
                        lamp.SetColor(EmissionId,new Color(.78f,.87f,.95f) * (running ? 1.6f : .45f));
                        lens.SetPropertyBlock(lamp);
                    }
                }
                previous = next;
            }
        }
    }
}
