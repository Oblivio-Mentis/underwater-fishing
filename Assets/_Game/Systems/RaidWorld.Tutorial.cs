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
        internal bool TutorialProfileReceived { get; private set; }
        internal DiverMotor LocalTutorialDiver => localDiver;
        internal float DoorBlockedUntil { get; private set; }

        internal bool FirstPractice => (team ?? View)?.manualCycle.started == false;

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
            ReceiveTutorial(target,player.key,player.tutorialSteps,player.optionalTutorial,player.starter);
        }

        [TargetRpc]
        void ReceiveStarter(NetworkConnection target, StarterClaim starter)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks = null };
            LocalProgress.starter = starter;
        }

        [TargetRpc]
        void ReceiveTutorial(NetworkConnection target,string identity,List<string> steps,bool enabled,StarterClaim starter)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks=null };
            LocalProgress.starter = starter;
            LocalProgress.key=identity;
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

        [ServerRpc(RequireOwnership=false)]
        internal void RestartPersonalTutorial(NetworkConnection sender=null)
        {
            var player = TutorialPlayer(sender);
            if (player == null) return;
            var old = player.tutorialSteps;
            bool enabled = player.optionalTutorial;
            player.tutorialSteps = old.FindAll(id => id != "fish.solo" && id != "fish.crew" && !id.StartsWith("guide."));
            player.tutorialSteps.Add("guide.replay");
            player.optionalTutorial = true;
            if (!SaveTransaction()) { player.tutorialSteps = old; player.optionalTutorial = enabled; }
            SendTutorialProfile(sender, player);
        }

        bool TryCampaignDiver(NetworkConnection connection, out DiverMotor diver)
        {
            diver = connection?.IsAuthenticated == true && connection.FirstObject
                ? connection.FirstObject.GetComponent<DiverMotor>() : null;
            return diver && diver.Owner == connection && diver.gameObject.scene == gameObject.scene;
        }

        internal void RecordTutorialSeaExit(DiverMotor diver)
        {
            if (airlock.Value.Outer <= .95f || diver.IsHelpless) return;
            var player = TutorialPlayer(diver.Owner);
            if (player == null) return;
            var steps = player.tutorialSteps;
            if (!steps.Contains(TutorialMilestones.Exit)) LearnTutorial(diver, TutorialMilestones.Exit);
            else if (steps.Contains("dive.secondReturn") && !steps.Contains("dive.third"))
            {
                LearnTutorial(diver, "dive.third");
                if (steps.Contains("dive.third")) StartGosha();
            }
            else if (steps.Contains(TutorialMilestones.Return)) LearnTutorial(diver, "dive.second");
            if (!team.manualCycle.started && steps.Contains("dive.second") &&
                (team.manualCycle.FeedingAvailable || !player.optionalTutorial)) StartManualCycle();
        }

        internal void RecordFirstReturn(DiverMotor diver)
        {
            var player = TutorialPlayer(diver.Owner);
            if (player == null || !player.tutorialSteps.Contains(TutorialMilestones.Exit)) return;
            if (player.tutorialSteps.Contains(TutorialMilestones.Return))
            {
                if (player.tutorialSteps.Contains("dive.second") && !player.tutorialSteps.Contains("dive.secondReturn"))
                    LearnTutorial(diver, "dive.secondReturn");
                return;
            }
            player.tutorialSteps.Add(TutorialMilestones.Return);
            if (!SaveTransaction())
            {
                player.tutorialSteps.Remove(TutorialMilestones.Return);
                return;
            }
            SendTutorialProfile(diver.Owner, player);
        }

        internal bool CrewOnFirstDive
        {
            get
            {
                if (FirstPractice) return true;
                foreach (var diver in DiverMotor.ServerDivers)
                    if (diver && !diver.IsInside && !diver.IsDead && OnProtectedFirstDive(diver)) return true;
                return false;
            }
        }

        internal bool OnProtectedFirstDive(DiverMotor diver)
        {
            var player = TutorialPlayer(diver.Owner);
            return FirstPractice || player != null && !player.tutorialSteps.Contains(TutorialMilestones.Return);
        }

        [TargetRpc]
        void ShowObstructedDoor(NetworkConnection target) => DoorBlockedUntil=Time.unscaledTime+12f;
    }
}
