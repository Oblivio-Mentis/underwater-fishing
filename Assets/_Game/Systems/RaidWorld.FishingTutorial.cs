using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        void SendFirstHaul(NetworkConnection target, PlayerProgress player)
        {
            if (team.r2Tutorial) ReceiveFirstHaul(target, player.firstDiveCatchIds, player.firstDiveDeliveredIds);
        }

        [TargetRpc]
        void ReceiveFirstHaul(NetworkConnection target, List<long> catches, List<long> deliveries)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks = null };
            LocalProgress.firstDiveCatchIds = catches == null ? new List<long>() : new List<long>(catches);
            LocalProgress.firstDiveDeliveredIds = deliveries == null ? new List<long>() : new List<long>(deliveries);
        }

        void LearnCargoAction(DiverMotor diver, string action)
        {
            if (!team.r2Tutorial || TutorialPlayer(diver.Owner)?.tutorialSteps.Contains("practice.catch2") == true)
                LearnTutorial(diver, action);
        }

        internal void CreditTutorialLanding(DiverMotor owner, long id)
        {
            if (!IsServerInitialized || !team.r2Tutorial || !team.shipOnboardingReleased || team.tutorialFirstAttemptResolved || !owner || id <= 0) return;
            var player = TutorialPlayer(owner.Owner);
            if (player == null) return;
            if (team.firstFeedingClockStarted)
            {
                if (!player.tutorialSteps.Contains("practice.secondExit")) return;
                team.secondDiveCatchIds ??= new List<long>();
                if (!team.secondDiveCatchIds.Contains(id))
                {
                    team.secondDiveCatchIds.Add(id);
                    Save();
                }
                return;
            }
            if (!player.tutorialSteps.Contains("practice.exit") || !player.RecordFirstDiveCatch(id)) return;
            SendTutorialProfile(owner.Owner, player);
            Save();
        }

        void CreditTutorialHoist(int from)
        {
            if (!team.r2Tutorial || team.tutorialFed) return;
            var changed = new HashSet<PlayerProgress>();
            for (int i = from; i < team.deliveredIds.Count; i++)
            {
                long id = team.deliveredIds[i];
                if (team.secondDiveCatchIds?.Remove(id) == true)
                {
                    team.secondDiveDeliveredIds ??= new List<long>();
                    team.secondDiveDeliveredIds.Add(id);
                }
                foreach (var player in team.players)
                    if (player.RecordFirstDiveDelivery(id)) changed.Add(player);
                foreach (var player in tutorialGuests.Values)
                    if (player.RecordFirstDiveDelivery(id)) changed.Add(player);
            }
            if (changed.Count == 0) return;
            foreach (var connection in ServerManager.Clients.Values)
            {
                var player = TutorialPlayer(connection);
                if (player != null && changed.Contains(player)) SendTutorialProfile(connection, player);
            }
        }
    }
}
