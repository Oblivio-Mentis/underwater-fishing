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
        readonly Dictionary<int,float> firstCatchProtection = new();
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
            return team?.shipOnboardingReleased==true && player!=null && player.optionalTutorial &&
                !player.tutorialSteps.Contains(id);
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

        internal void SendTutorialProfile(NetworkConnection target,PlayerProgress player)
        {
            ReceiveTutorial(target,player.tutorialSteps,player.optionalTutorial,player.starter);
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
                player.tutorialSteps.RemoveAll(step => step != "22" && !step.StartsWith("practice.", System.StringComparison.Ordinal) &&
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

        internal void RecordTutorialSeaExit(DiverMotor diver)
        {
            if (!IsServerInitialized || team == null || !diver || diver.IsHelpless || airlock.Value.Outer <= .95f ||
                !TryCampaignDiver(diver.Owner, out var participant) || participant != diver) return;
            outerPassage.Remove(diver);
            var player = TutorialPlayer(diver.Owner);
            if (player?.tutorialSteps.Contains("practice.exit") != true)
                firstCatchProtection.TryAdd(diver.OwnerId, Time.time + progression.manualFeeding.firstCatchProtectionSeconds);
            bool firstExit = !team.manualCycle.started;
            StartManualCycle();
            LearnTutorial(diver, "practice.exit");
            if (!firstExit && team.tutorialSecondExitReady) LearnTutorial(diver, "practice.secondExit");
        }

        internal bool OnProtectedFirstDive(DiverMotor diver)
        {
            if (!firstCatchProtection.TryGetValue(diver.OwnerId, out float until)) return false;
            if (Time.time >= until || TutorialPlayer(diver.Owner)?.tutorialSteps.Contains("practice.landing") == true)
            {
                firstCatchProtection.Remove(diver.OwnerId);
                return false;
            }
            var chamber = NereidAirlock.Active;
            float radius = progression.manualFeeding.firstCatchProtectionRadius;
            return chamber && (chamber.PassagePoint(true, true) - diver.transform.position).sqrMagnitude <= radius * radius;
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
                if (chamber.BeyondSeaDoor(pos) && outerPassage.Contains(diver))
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
