using System.Collections;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        public event System.Action<long,int,CatchDestination,int,MaterialCost,int> CatchAccepted;
        long shownCatchReceipt;
        internal bool PersistCatch() => SaveTransaction();

        internal Transform TutorialCatchSink(bool feed, Vector3 from)
        {
            if (!bowFactory) bowFactory = FindAnyObjectByType<Factory.FactoryVisuals>();
            if (!bowFactory) return null;
            if (feed) return expeditionLayout && expeditionLayout.chargeAperture ? expeditionLayout.chargeAperture :
                bowFactory.upperJaw ? bowFactory.upperJaw.parent : null;
            Transform nearest = null;
            float best = float.PositiveInfinity;
            foreach (var lane in bowFactory.processingLanes)
            {
                var landing = lane.landing;
                if (!landing || !landing.gameObject.activeInHierarchy) continue;
                float distance = (from - landing.position).sqrMagnitude;
                if (distance >= best) continue;
                nearest = landing;
                best = distance;
            }
            return nearest;
        }

        internal bool FindCatchSink(Vector3 eye, Vector3 aim, bool salvage, out int target, out Transform anchor)
        {
            if (!bowFactory) bowFactory = FindAnyObjectByType<Factory.FactoryVisuals>();
            target = -1; anchor = null;
            if (!bowFactory) return false;
            float best = float.MaxValue;
            int candidate = -1;
            Transform selected = null;
            void Consider(Transform point, Vector3 offset, int id)
            {
                if (!point) return;
                Vector3 end = point.TransformPoint(offset);
                Vector3 delta = end - eye;
                float along = Vector3.Dot(delta, aim);
                if (along <= 0 || delta.sqrMagnitude > tuning.interactionRange * tuning.interactionRange) return;
                float miss = (delta - aim * along).sqrMagnitude;
                float score = miss + .01f * delta.sqrMagnitude;
                if (miss > .75f * .75f || score >= best || !ClearGearPath(eye, end)) return;
                selected = point; candidate = id; best = score;
            }
            if (!salvage)
            {
                var aperture = expeditionLayout ? expeditionLayout.chargeAperture : null;
                if (aperture) Consider(aperture, Vector3.zero, 0);
                else if (bowFactory.upperJaw) Consider(bowFactory.upperJaw.parent, new Vector3(0,-.12f,-.84f), 0);
            }
            var lanes = bowFactory.processingLanes;
            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                if (!lane.landing || !lane.intake || !lane.landing.gameObject.activeInHierarchy) continue;
                var belt = lane.landing.parent;
                var volume = ProcessorVolume(lane, belt);
                Vector3 contact = belt.TransformPoint(volume.ClosestPoint(belt.InverseTransformPoint(eye)));
                Vector3 delta = contact - eye;
                float distance = delta.magnitude;
                if (distance > Mathf.Min(tuning.interactionRange, 2.5f) || !ClearGearPath(eye, contact, belt)) continue;
                // Prefer the lane in front of the player when two working zones overlap.
                float score = distance * .1f + 1f - Vector3.Dot(delta.normalized, aim);
                if (score >= best) continue;
                selected = lane.landing;
                candidate = i + 1;
                best = score;
            }
            target = candidate; anchor = selected;
            return target >= 0;
        }

        internal bool CanSubmitCatch(DiverMotor diver, Vector3 aim, ref int target, bool salvage)
        {
            if (target < 0 || target > 4) return false;
            if (!(transitionRemaining <= 0 && !diver.IsTrapped && !diver.IsHelpless && !diver.HandsInRaidGrip &&
                TryCampaignDiver(diver.Owner, out var participant) && participant == diver &&
                aim.sqrMagnitude is > .99f and < 1.01f && Vector3.Dot(aim, diver.AimDirection) > .65f &&
                FindCatchSink(diver.transform.position + Vector3.up * .6f, aim, salvage, out int visible, out _) &&
                (visible == target || visible > 0 && target > 0))) return false;
            target = visible;
            return true;
        }

        internal bool AcceptManualCatch(HarpoonTool tool, PlayerProgress owner, PocketCatch row, TechRig net,
            int slot, long firstId, long revision, int target, long expectedCycle, string request, out string reason, LooseCatch thrown = null)
        {
            RefreshManualCycle();
            reason = "Предмет уже перемещён";
            var fish = thrown?.fish ?? (net == null ? row?.fish : target == 0 ? net.contents.Find(ManualFeedingCycle.IsEdible) : net.contents[0]);
            if (fish == null) return false;
            var destination = target == 0 ? CatchDestination.Feed : CatchDestination.Process;
            var before = team.Treasury;
            if (!team.TryAcceptCatchBatch(owner, slot, row?.heavy == true, net, firstId, revision, destination,
                expectedCycle, request, SaveTransaction, out var earned, out int count, out reason, thrown)) return false;
            if (thrown != null) RemoveDropProjection(thrown.fish.id);
            if (destination == CatchDestination.Process)
            {
                foreach (var binding in crewProfiles)
                {
                    if (binding.Key == tool.Owner || !binding.Key.IsActive) continue;
                    var other = team.Player(binding.Value);
                    if (other != null && other.starter.incomeSeen) ReceiveStarter(binding.Key, other.starter);
                }
            }
            SendTutorialProfile(tool.Owner, owner);
            Publish();
            PresentCatchReceipt(team.catchReceipt, tool.OwnerId, target, thrown?.position ?? tool.HandAnchor, fish.species, count,
                earned, before, team.Treasury, team.manualCycle.satisfied, team.manualCycle.requiredFish, thrown != null);
            return true;
        }

        [ObserversRpc]
        void PresentCatchReceipt(long receipt, int operatorId, int target, Vector3 hand, string species, int count,
            MaterialCost earned, MaterialCost before, MaterialCost after, bool satisfied, int required, bool arrived)
        {
            if (receipt <= shownCatchReceipt) return;
            shownCatchReceipt = receipt;
            CatchAccepted?.Invoke(receipt,operatorId,target == 0 ? CatchDestination.Feed : CatchDestination.Process,
                count,earned,target == 0 ? 0 : 1 + (target - 1) / 2);
            if (target > 0) ProcessingFinished?.Invoke(earned, before, after, false);
            if (!bowFactory) bowFactory = FindAnyObjectByType<Factory.FactoryVisuals>();
            if (!bowFactory) return;
            var aperture = expeditionLayout ? expeditionLayout.chargeAperture : null;
            if (!arrived || target != 0) bowFactory.PresentHandCatch(target, hand, species, aperture, arrived);
            if (target == 0 && arrived)
            {
                FindAnyObjectByType<Nereid.NereidFeedingReaction>()?.ManualMeal(count, satisfied, required);
                return;
            }
            if (target == 0) StartCoroutine(PlaySwallowOnArrival(count, satisfied, required));
        }

        IEnumerator PlaySwallowOnArrival(int count, bool satisfied, int required)
        {
            yield return new WaitForSeconds(Factory.FactoryVisuals.HandThrowSeconds);
            if (IsClientInitialized) FindAnyObjectByType<Nereid.NereidFeedingReaction>()?.ManualMeal(count, satisfied, required);
        }

        internal string ProcessHeldSalvage(HarpoonTool tool, int target, long id)
        {
            RefreshManualCycle();
            var item = tool.CarriedSalvage;
            if (!item || target <= 0 || !item.IsCarriedBy(tool.Motor) || item.CargoId != id ||
                team.deliveredIds.Contains(id) || team.teamRevision == int.MaxValue) return "Предмет уже перемещён";
            var earned = new MaterialCost(0,0,item.scrap,item.electronics);
            var before = team.Treasury;
            if (!earned.IsValid || !before.CanAdd(earned)) return "Не удалось принять материалы";
            team.Treasury = before.Add(earned);
            team.teamRevision++;
            team.deliveredIds.Add(id);
            if (!SaveTransaction())
            {
                team.deliveredIds.Remove(id); team.teamRevision--; team.Treasury = before;
                return "Не удалось сохранить сдачу";
            }
            item.FinishManualDelivery();
            Publish();
            SendProcessingReceipt(earned,before,team.Treasury,true);
            tool.Motor.ConfirmInteraction();
            return null;
        }

        internal void ProjectLooseCatch(LooseCatch loose)
        {
            var fish = loose.fish;
            var item = new DroppedItem { id = fish.id, kind = DroppedKind.Catch, speciesKey = fish.species,
                size = fish.cargoSize, dead = fish.dead, depth = loose.depth, position = loose.position, yaw = loose.yaw,
                spoiled = loose.spoiled, handDropped = loose.handDropped,
                defenseSpecies = DefenseCreatureAssets.ReadKey(fish.species,out var kind) ? (byte)((int)kind+1) : (byte)0 };
            dropped.Add(item);
            TrackDeadFish(item);
        }
    }
}
