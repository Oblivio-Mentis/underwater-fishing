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
        readonly HashSet<DiverMotor> outerPassage = new();
        readonly HashSet<DiverMotor> returningPassage = new();
        internal bool TutorialProfileReceived { get; private set; }
        internal DiverMotor LocalTutorialDiver => localDiver;
        internal float DoorBlockedUntil { get; private set; }

        internal float FirstProcessingSentAt { get; private set; } = float.NegativeInfinity;
        [TargetRpc]
        void ShowFirstProcessing(NetworkConnection target) => FirstProcessingSentAt = Time.unscaledTime;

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
            return team?.shipOnboardingReleased==true && player!=null && player.optionalTutorial &&
                (team.migratedOnboarding || player.ShipIntroCompleted) && !player.tutorialSteps.Contains(id);
        }

        internal void LearnTutorial(DiverMotor diver,string id)
        {
            var player=diver ? TutorialPlayer(diver.Owner) : null;
            if (player==null || player.tutorialSteps.Contains(id)) return;
            player.tutorialSteps.Add(id);
            if (id == "practice.process") ShowFirstProcessing(diver.Owner);
            SendTutorialProfile(diver.Owner,player);
            Save();
        }

        void SendTutorialProfile(NetworkConnection target,PlayerProgress player) =>
            ReceiveTutorial(target,player.tutorialSteps,player.optionalTutorial);

        [TargetRpc]
        void ReceiveTutorial(NetworkConnection target,List<string> steps,bool enabled)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks=null };
            LocalProgress.tutorialSteps=new List<string>(steps);
            LocalProgress.optionalTutorial=enabled;
            TutorialProfileReceived=true;
        }

        [ServerRpc(RequireOwnership=false)]
        internal void ReadTutorialStep(string id, NetworkConnection sender=null)
        {
            var player=TutorialPlayer(sender);
            if (sender?.FirstObject==null || id==null || id.Length>32 ||
                !TutorialMilestones.CanRead(player,id,out var station,out var completed)) return;
            var diver=sender.FirstObject.GetComponent<DiverMotor>();
            if (!diver || diver.IsHelpless || transitionRemaining > 0) return;
            if (id == "H03")
            {
                if (!team.firstFeedingClockStarted) return;
            }
            else if (!diver.IsInside ||
                (id is "H01" or "H02") && !NearTutorialAirlock(diver) ||
                id == "tour.floor" && !NereidReservoirGlass.CanInspect(diver) ||
                station != null && !ShipConsole.CanUseKind(diver,StationKind(station))) return;
            if (completed!=null && !player.tutorialSteps.Contains(completed)) player.tutorialSteps.Add(completed);
            LearnTutorial(diver,id);
        }

        internal static bool NearTutorialAirlock(DiverMotor diver)
        {
            var chamber = NereidAirlock.Active;
            return diver && diver.IsInside && chamber &&
                (chamber.PassagePoint(false, false) - diver.transform.position).sqrMagnitude <= 25f;
        }

        static ShipConsoleKind StationKind(string group) => group switch
        {
            "tour.process"=>ShipConsoleKind.Process, "tour.feed"=>ShipConsoleKind.Feed,
            "tour.stock"=>ShipConsoleKind.Reservoir, "tour.skills"=>ShipConsoleKind.SkillTree,
            _=>ShipConsoleKind.Depths
        };

        [ServerRpc(RequireOwnership=false)]
        internal void SetTutorialOption(bool enabled,bool reset,NetworkConnection sender=null)
        {
            var player=TutorialPlayer(sender);
            if (player==null || (player.optionalTutorial==enabled && !reset)) return;
            player.optionalTutorial=enabled;
            if (reset) player.tutorialSteps.Clear();
            SendTutorialProfile(sender,player);
            Save();
        }

        void TickCrewOnboarding(NereidAirlock chamber)
        {
            if (!team.shipOnboardingReleased)
            {
                if (ServerManager.Clients.Count==0) return;
                foreach(var connection in ServerManager.Clients.Values)
                    if(TutorialPlayer(connection)?.ShipIntroCompleted!=true) return;
                team.shipOnboardingReleased=true;
                airlock.Value=AirlockSnapshot.Dry;
                if(chamber) chamber.ApplyDoors(airlock.Value);
                Publish();
                Save();
            }
            if (!team.firstFeedingClockStarted && ServerManager.Clients.Count > 0)
            {
                bool ready = true;
                foreach (var connection in ServerManager.Clients.Values)
                {
                    if (TutorialPlayer(connection)?.FirstFishingCycleComplete == true) continue;
                    ready = false;
                    break;
                }
                if (ready)
                {
                    team.firstFeedingClockStarted = true;
                    Publish();
                    Save();
                }
            }
            if (!chamber) return;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if (!diver || diver.IsHelpless || diver.gameObject.scene!=gameObject.scene)
                {
                    outerPassage.Remove(diver);
                    returningPassage.Remove(diver);
                    continue;
                }
                var pos=diver.transform.position;
                if (chamber.Contains(pos))
                {
                    if (airlock.Value.Outer>.95f) outerPassage.Add(diver);
                    if (chamber.SeaHalf(pos) && airlock.Value.Outer>.95f) returningPassage.Add(diver);
                    continue;
                }
                if (outerPassage.Remove(diver) && airlock.Value.Outer>.95f && chamber.BeyondSeaDoor(pos))
                {
                    LearnTutorial(diver,"practice.exit");
                }
                if (returningPassage.Remove(diver) && diver.IsInside && airlock.Value.Inner>.95f &&
                    TutorialPlayer(diver.Owner)?.tutorialSteps.Contains("practice.exit")==true)
                    LearnTutorial(diver,"practice.return");
            }
        }

        [TargetRpc]
        void ShowObstructedDoor(NetworkConnection target) => DoorBlockedUntil=Time.unscaledTime+6f;
    }
}
