using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        // Guests sharing one LAN identity still participate independently for this connection.
        readonly Dictionary<NetworkConnection,PlayerProgress> tutorialGuests = new();
        readonly Dictionary<int,float> firstCatchProtection = new();
        internal bool TutorialProfileReceived { get; private set; }
        internal DiverMotor LocalTutorialDiver => localDiver;
        internal float DoorBlockedUntil { get; private set; }

        internal bool FirstPractice => (IsServerInitialized ? team : View)?.manualCycle.started == false;

        PlayerProgress TutorialPlayer(NetworkConnection sender)
        {
            if (sender==null || !crewProfiles.TryGetValue(sender,out var key)) return null;
            if (key!=null) return team?.Player(key);
            tutorialGuests.TryGetValue(sender,out var guest);
            return guest;
        }

        internal bool TutorialLearner(DiverMotor diver,string id)
        {
            var player=diver ? TutorialPlayer(diver.Owner) : null;
            return player != null && player.optionalTutorial && !player.tutorialSteps.Contains(id);
        }

        internal void LearnTutorial(DiverMotor diver,string id)
        {
            var player=diver ? TutorialPlayer(diver.Owner) : null;
            if (player==null || player.tutorialSteps.Contains(id)) return;
            player.tutorialSteps.Add(id);
            if (!SaveTransaction()) { player.tutorialSteps.Remove(id); return; }
            SendTutorialProfile(diver.Owner,player);
        }

        internal void SendTutorialProfile(NetworkConnection target,PlayerProgress player)
        {
            ReceiveTutorial(target,player.tutorialSteps,player.optionalTutorial,player.starter);
        }

        [TargetRpc]
        void ReceiveStarter(NetworkConnection target, StarterClaim starter)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks = null };
            LocalProgress.starter = starter;
        }

        [TargetRpc]
        void ReceiveTutorial(NetworkConnection target,List<string> steps,bool enabled,StarterClaim starter)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks=null };
            LocalProgress.starter = starter;
            LocalProgress.tutorialSteps=new List<string>(steps);
            LocalProgress.optionalTutorial=enabled;
            TutorialProfileReceived=true;
        }

        // Archived review scripts still call this entry point. Reading never authorizes gameplay.
        internal void ReadTutorialStep(string id) { }

        [ServerRpc(RequireOwnership=false)]
        internal void SetTutorialOption(bool enabled,NetworkConnection sender=null)
        {
            var player=TutorialPlayer(sender);
            if (player==null || player.optionalTutorial==enabled) return;
            player.optionalTutorial=enabled;
            SendTutorialProfile(sender,player);
            Save();
        }

        bool TryCampaignDiver(NetworkConnection connection, out DiverMotor diver)
        {
            diver = connection?.IsAuthenticated == true && connection.FirstObject
                ? connection.FirstObject.GetComponent<DiverMotor>() : null;
            return diver && diver.Owner == connection && diver.gameObject.scene == gameObject.scene;
        }

        internal void RecordTutorialSeaExit(DiverMotor diver)
        {
            if (!IsServerInitialized || team == null || !diver || diver.IsHelpless || airlock.Value.Outer <= .95f ||
                !TryCampaignDiver(diver.Owner, out var participant) || participant != diver) return;
            var player = TutorialPlayer(diver.Owner);
            bool firstPersonalExit = player != null && !player.tutorialSteps.Contains(TutorialMilestones.Exit);
            if (firstPersonalExit) player.tutorialSteps.Add(TutorialMilestones.Exit);
            bool start = !team.manualCycle.started;
            if (!firstPersonalExit && !start) return;
            if (!(start ? StartManualCycle() : SaveTransaction()))
            {
                if (firstPersonalExit) player.tutorialSteps.Remove(TutorialMilestones.Exit);
                return;
            }
            if (firstPersonalExit)
            {
                firstCatchProtection.TryAdd(diver.OwnerId, Time.time + progression.manualFeeding.firstCatchProtectionSeconds);
                SendTutorialProfile(diver.Owner, player);
            }
        }

        internal bool OnProtectedFirstDive(DiverMotor diver)
        {
            if (!firstCatchProtection.TryGetValue(diver.OwnerId, out float until)) return false;
            if (Time.time >= until || TutorialPlayer(diver.Owner)?.tutorialSteps.Contains(TutorialMilestones.Landing) == true)
            {
                firstCatchProtection.Remove(diver.OwnerId);
                return false;
            }
            var chamber = NereidAirlock.Active;
            float radius = progression.manualFeeding.firstCatchProtectionRadius;
            return chamber && (chamber.PassagePoint(true, true) - diver.transform.position).sqrMagnitude <= radius * radius;
        }

        [TargetRpc]
        void ShowObstructedDoor(NetworkConnection target) => DoorBlockedUntil=Time.unscaledTime+12f;
    }
}
