#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Raid.Nereid;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal sealed partial class TutorialAcceptance
    {
        static readonly float[] bearings = { 0, 45, -45, 90, -90, 135, -135, 180 };
        MeshCollider reviewBed;

        public FishActor AccessibleCandidate(bool small = false, float viewDistance = 9f, HashSet<int> tried = null)
        {
            var tool = ui.Context.Harpoon;
            if (!tool || !world.IsClientInitialized) return null;
            var coast = ProceduralReef.Active;
            reviewBed = coast && coast.ShowingCoast ? coast.Bed : FindAnyObjectByType<NereidReef>()?.BedFor(world.CurrentDepth);
            float best = float.PositiveInfinity;
            FishActor result = null;
            var school = world.ClientManager.Objects.Spawned.Values.Select(obj => obj.GetComponent<FishActor>());
            foreach (var fish in school)
            {
                if (!fish || (small && fish.cargoSize != 1) || fish.depthTier != world.CurrentDepth || !fish.AvailableForSoloCatch || !tool.CanStowCatch(fish)) continue;
                float distance = (diver.transform.position - fish.transform.position).sqrMagnitude;
                if (distance >= best || (tried != null && tried.Contains(fish.ObjectId)) ||
                    !AboveReviewFloor(fish.transform.position, world.IsServerInitialized ? .85f : .08f) ||
                    !TryCatchView(fish, viewDistance, out _)) continue;
                best = distance;
                result = fish;
            }
            return result;
        }

        bool AboveReviewFloor(Vector3 point, float clearance)
        {
            if (!reviewBed || !reviewBed.enabled) return true;
            float ceiling = Mathf.Max(point.y + 2, reviewBed.bounds.max.y + 1);
            var ray = new Ray(new Vector3(point.x, ceiling, point.z), Vector3.down);
            return !reviewBed.Raycast(ray, out var hit, ceiling - reviewBed.bounds.min.y + 2) ||
                point.y - hit.point.y >= clearance;
        }

        public bool TryCatchView(FishActor fish, float distance, out Vector3 eye)
        {
            eye = default;
            if (!fish) return false;
            var target = fish.transform.position;
            var tool = ui.Context.Harpoon;
            // Shooting along the school mate's travel direction keeps its moving flank in the
            // owner's sight while replicated poses travel between the client and the host.
            var bearing = !world.IsServerInitialized && fish.ReviewTravel.sqrMagnitude > .09f
                ? Vector3.ProjectOnPlane(-fish.ReviewTravel, Vector3.up).normalized
                : Vector3.ProjectOnPlane(diver.transform.position - target, Vector3.up).normalized;
            if (bearing.sqrMagnitude < .1f) bearing = Vector3.back;
            foreach (float slope in new[] { .18f, .50f, -.10f, .85f })
                foreach (float yaw in bearings)
                {
                    var direction = (Quaternion.AngleAxis(yaw, Vector3.up) * bearing + Vector3.up * slope).normalized;
                    var at = target + direction * distance;
                    if (!GoodCatchEye(at, target) || !HarpoonTool.AimCast(tool.tuning, at, -direction, out var hit, distance + 1f) ||
                        hit.collider.GetComponentInParent<FishActor>() != fish) continue;
                    eye = at;
                    return true;
                }
            return false;
        }

        bool GoodCatchEye(Vector3 eye, Vector3 contact) => AboveReviewFloor(eye, 1.1f) &&
            FishActor.ReleasedFishPathClear(eye - Vector3.up * .74f, eye, .34f) &&
            FishActor.ReleasedFishPathClear(eye, contact, .08f);

        async Awaitable CatchProof(FishActor fish, HarpoonTool tool)
        {
            long id = fish.CargoId;
            float start = Time.realtimeSinceStartup;
            float nextLog = 0, nextPlacement = 0;
            bool pulling = true, readoutSeen = false;
            var tuning = tool.tuning;
            try
            {
                while (fish && tool.HookedFish == fish && tool.FindCatchSlot(id) < 0 && Time.realtimeSinceStartup - start < 48)
                {
                    float now = Time.realtimeSinceStartup;
                    if (ui.Page == UiPage.Pause) ui.ShowPage(UiPage.None);
                    if (!tool.AttachedContact.Resolve(out _, out var contact, out _, out _))
                    {
                        await Delay(.08f);
                        continue;
                    }
                    diver.LookAtConsole(fish.transform.position);
                    var offset = tool.FishingAnchor - contact;
                    float distance = offset.magnitude;
                    if (tool.LineTension >= .58f) pulling = false;
                    else if (tool.LineTension <= .24f) pulling = true;
                    readoutSeen |= ui.Tutorial.VisibleId == "06";
                    bool hold = pulling && (readoutSeen || now - start > 8f);
                    bool accepted = tool.QaHoldOwned(false, hold ? 1f : 0f, true);
                    // Closing a slack line by swimming forward leaves the spool unwound.
                    // Stage the angler on the loaded radius, then let the ordinary reel shorten it.
                    float radius = Mathf.Clamp(tool.LineLength - tuning.slackAllowance * .3f,
                        tuning.captureRange * .55f, tool.FishingRange * .94f);
                    bool slack = distance + tuning.slackAllowance < tool.LineLength;
                    bool atHand = tool.LineLength <= tuning.captureRange && distance > tuning.captureRange;
                    bool obstructed = !GoodCatchEye(tool.FishingAnchor, contact);
                    if (now >= nextPlacement && (obstructed || hold && (slack || atHand || distance - radius > .55f)))
                    {
                        var axis = distance > .01f ? offset / distance : Vector3.up;
                        var next = contact + axis * radius;
                        if (!GoodCatchEye(next, contact)) next = contact + Vector3.up * radius;
                        if (GoodCatchEye(next, contact)) diver.Teleport(next - Vector3.up * .6f);
                        nextPlacement = now + .18f;
                    }
                    if (now >= nextLog)
                    {
                        Log($"catch id={id} mode={fish.Mode}/{fish.Behaviour} line={tool.LineLength:F2} contact={distance:F2} " +
                            $"stamina={fish.Stamina:F2} tension={tool.LineTension:F2} hold={hold}/{accepted}/{tool.Reeling} " +
                            $"slack={slack} blocked={UiInputGate.Blocked}/{UiInputGate.PointerReserved} oxygen={diver.Oxygen:F1}");
                        nextLog = now + 2;
                    }
                    await Delay(.06f);
                }
            }
            finally { tool.QaHoldOwned(false, 0, true); diver.QaSwimToward(default, 0); }
            Check(tool.FindCatchSlot(id) >= 0, $"confirmed fish {id} landed in slot {tool.FindCatchSlot(id)}, " +
                $"last={tool.LastLandedCatch} hooked={tool.HookedFish} mode={fish?.Mode} line={tool.LineLength:F2} oxygen={diver.Oxygen:F1}");
        }
    }
}
#endif
