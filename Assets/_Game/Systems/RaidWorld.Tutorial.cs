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
        internal bool FirstPractice => (IsServerInitialized ? team : View) is { r2Tutorial: true, firstFeedingClockStarted: false };
        internal float FirstFeedingSentAt { get; private set; } = float.NegativeInfinity;
        [TargetRpc]
        void ShowFirstFeeding(NetworkConnection target) => FirstFeedingSentAt = Time.unscaledTime;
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
            return team?.shipOnboardingReleased==true && player!=null && (FirstPractice || player.optionalTutorial) &&
                (team.migratedOnboarding || player.ShipIntroCompleted) && !player.tutorialSteps.Contains(id);
        }

        internal void LearnTutorial(DiverMotor diver,string id)
        {
            var player=diver ? TutorialPlayer(diver.Owner) : null;
            if (player==null || player.tutorialSteps.Contains(id)) return;
            player.tutorialSteps.Add(id);
            if (id == "practice.process") ShowFirstProcessing(diver.Owner);
            if (id == "practice.feed") ShowFirstFeeding(diver.Owner);
            SendTutorialProfile(diver.Owner,player);
            Save();
        }

        void SendTutorialProfile(NetworkConnection target,PlayerProgress player)
        {
            ReceiveTutorial(target,player.tutorialSteps,player.optionalTutorial);
            SendFirstHaul(target,player);
        }

        void JoinCurrentTutorial(PlayerProgress player)
        {
            if (team?.r2Tutorial != true) return;
            void Credit(string step) { if (!player.tutorialSteps.Contains(step)) player.tutorialSteps.Add(step); }
            if (team.tutorialStockReady && !player.tutorialSteps.Contains("practice.return"))
            {
                // Slots for this practice were earned by the crew present at delivery.
                Credit("practice.joinStock");
                Credit("practice.joinBrief");
            }
            if (team.tutorialProcessingReleased && !player.tutorialSteps.Contains("practice.process"))
                Credit("practice.joinBrief");
        }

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
            if (!team.r2Tutorial || !diver.IsInside ||
                (id is "H01" or "H02") && (!team.shipOnboardingReleased || !NearTutorialAirlock(diver)) ||
                (id is "H.Kraken" or "H.Window") && !team.tutorialProcessingReleased ||
                id == "tour.feedpipe" && !team.tutorialFed ||
                station != null && !CanReadAtStation(diver,station)) return;
            if (completed!=null && !player.tutorialSteps.Contains(completed)) player.tutorialSteps.Add(completed);
            LearnTutorial(diver,id);
        }

        internal static bool NearTutorialAirlock(DiverMotor diver)
        {
            var chamber = NereidAirlock.Active;
            return diver && diver.IsInside && chamber &&
                (chamber.PassagePoint(false, false) - diver.transform.position).sqrMagnitude <= 25f;
        }

        static bool CanReadAtStation(DiverMotor diver, string group)
        {
            var kind = StationKind(group);
            if (ShipConsole.CanUseKind(diver, kind)) return true;
            if (kind != ShipConsoleKind.Reservoir) return false;

            // The read-only introduction can finish while the networked aim is catching up.
            foreach (var station in ShipConsole.Stations)
                if (station && station.kind == kind && station.screenAnchor &&
                    station.gameObject.scene == diver.gameObject.scene && station.InRange(diver) &&
                    ShipConsole.CanPressAt(diver, kind, station.screenAnchor.position)) return true;
            return false;
        }

        static ShipConsoleKind StationKind(string group) => group switch
        {
            "tour.stock"=>ShipConsoleKind.Reservoir, "tour.skills"=>ShipConsoleKind.SkillTree,
            _=>ShipConsoleKind.Depths
        };

        [ServerRpc(RequireOwnership=false)]
        internal void SetTutorialOption(bool enabled,bool reset,NetworkConnection sender=null)
        {
            var player=TutorialPlayer(sender);
            if (player==null || (player.optionalTutorial==enabled && !reset)) return;
            player.optionalTutorial=enabled;
            if (reset)
            {
                // Repeat instruction before departure; never revoke a physical delivery or permit a second dispatch.
                player.tutorialSteps.RemoveAll(step => !step.StartsWith("practice.", System.StringComparison.Ordinal) &&
                    (!team.shipOnboardingReleased || !TutorialMilestones.IsTour(step)));
            }
            SendTutorialProfile(sender,player);
            Save();
        }

        bool ActiveCrewReady(string step)
        {
            bool hasCrew = false;
            foreach (var connection in ServerManager.Clients.Values)
            {
                if (!TryCampaignDiver(connection, out _)) continue;
                hasCrew = true;
                var member = TutorialPlayer(connection);
                if (member == null) return false;
                var steps = member.tutorialSteps;
                bool ready = step switch
                {
                    "stations" => TutorialMilestones.AllStations(member),
                    "stock" => steps.Contains("practice.return") && steps.Contains("practice.delivery2"),
                    "processing" => steps.Contains("practice.joinBrief") || steps.Contains("tour.pipe") && steps.Contains("practice.process"),
                    _ => steps.Contains(step)
                };
                if (!ready) return false;
            }
            return hasCrew;
        }

        bool TryCampaignDiver(NetworkConnection connection, out DiverMotor diver)
        {
            diver = connection?.IsAuthenticated == true && connection.FirstObject
                ? connection.FirstObject.GetComponent<DiverMotor>() : null;
            return diver && diver.Owner == connection && diver.gameObject.scene == gameObject.scene;
        }

        bool TutorialDiverAboard(DiverMotor diver, NereidAirlock chamber) =>
            diver && !diver.IsDead && !diver.IsHelpless && diver.gameObject.scene == gameObject.scene &&
            DiverMotor.IsSealedInterior(diver.transform.position) && (!chamber || !chamber.Contains(diver.transform.position));

        internal bool CanLeaveTutorial(DiverMotor diver)
        {
            if (!FirstPractice) return true;
            var player = TutorialPlayer(diver.Owner);
            if (!team.shipOnboardingReleased || player == null) return false;
            if (team.tutorialSecondExitReady) return player.tutorialSteps.Contains("H.Window") || player.tutorialSteps.Contains("practice.joinBrief");
            return !team.tutorialStockReady && player.ShipIntroCompleted && !player.tutorialSteps.Contains("practice.return");
        }

        internal void RecordTutorialSeaExit(DiverMotor diver)
        {
            if (!IsServerInitialized || !team.r2Tutorial || team.tutorialFirstAttemptResolved || airlock.Value.Outer <= .95f ||
                !CanLeaveTutorial(diver)) return;
            outerPassage.Remove(diver);
            LearnTutorial(diver, "practice.exit");
            if (!team.tutorialSecondExitReady) return;
            bool startClock = !team.firstFeedingClockStarted;
            if (startClock) team.firstFeedingClockStarted = true;
            LearnTutorial(diver, "practice.secondExit");
            if (startClock) Publish();
        }

        void TickCrewOnboarding(NereidAirlock chamber)
        {
            if (!team.r2Tutorial) return;
            bool changed = false;
            if (!team.shipOnboardingReleased && ActiveCrewReady("stations"))
            {
                team.shipOnboardingReleased = true;
                airlock.Value = AirlockSnapshot.Dry;
                if (chamber) chamber.ApplyDoors(airlock.Value);
                changed = true;
            }
            if (!team.tutorialStockReady && ActiveCrewReady("stock"))
                changed = team.tutorialStockReady = true;
            if (team.tutorialStockReady && !team.tutorialProcessingReleased && ActiveCrewReady("processing"))
                changed = team.tutorialProcessingReleased = true;
            if (team.tutorialProcessingReleased && !team.tutorialSecondExitReady && ActiveCrewReady("H.Window"))
                changed = team.tutorialSecondExitReady = true;
            if (changed) { Publish(); Save(); }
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
                var player = TutorialPlayer(diver.Owner);
                if (player == null) continue;
                bool unrecordedExit = !diver.IsInside && (team.tutorialSecondExitReady
                    ? !player.tutorialSteps.Contains("practice.secondExit")
                    : !player.tutorialSteps.Contains("practice.exit"));
                if (chamber.BeyondSeaDoor(pos) && (outerPassage.Contains(diver) || unrecordedExit))
                    RecordTutorialSeaExit(diver);
                if (!TutorialDiverAboard(diver, chamber)) continue;
                if (returningPassage.Remove(diver) && player.tutorialSteps.Contains("practice.exit"))
                    LearnTutorial(diver, "practice.homeVisit");
                if (!team.tutorialStockReady && (!player.tutorialSteps.Contains("practice.return") ||
                    !player.tutorialSteps.Contains("practice.delivery2")) && player.ShipIntroCompleted &&
                    team.HasFirstDiveDelivery(player))
                {
                    LearnTutorial(diver, "practice.exit");
                    LearnTutorial(diver, "practice.delivery1");
                    LearnTutorial(diver, "practice.delivery2");
                    LearnTutorial(diver, "practice.homeVisit");
                    LearnTutorial(diver, "practice.return");
                }
                if (team.firstFeedingClockStarted && !team.tutorialFed && player.tutorialSteps.Contains("practice.secondExit") &&
                    !player.tutorialSteps.Contains("practice.secondReturn") && team.SecondDiveFoodReady(progression))
                    LearnTutorial(diver,"practice.secondReturn");
            }
        }

        [TargetRpc]
        void ShowObstructedDoor(NetworkConnection target) => DoorBlockedUntil=Time.unscaledTime+12f;
    }
}
