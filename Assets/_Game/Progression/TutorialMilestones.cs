using System;

namespace Raid
{
    public static class TutorialMilestones
    {
        static readonly string[] Stations = { "tour.stock", "tour.process", "tour.feed", "tour.skills", "tour.depths" };
        public static bool IsTour(string id) => id != null && (id.StartsWith("tour.", StringComparison.Ordinal) ||
            id is "H01" or "H02" or "H.Stock" or "H.Kraken" or "H.Window");
        public static bool AllStations(PlayerProgress player) => player?.tutorialSteps != null &&
            Array.TrueForAll(Stations, player.tutorialSteps.Contains);

        public static bool CanRead(PlayerProgress player, string id, out string station, out string finished)
        {
            station = finished = null;
            if (player?.tutorialSteps == null || string.IsNullOrEmpty(id) || player.tutorialSteps.Contains(id)) return false;
            if (Array.IndexOf(Stations, id) >= 0) { station = id; return true; }
            bool Has(string step) => player.tutorialSteps.Contains(step);
            if (id == "H02" && Has("H01")) { finished = "tour.hud"; return true; }
            return id switch
            {
                "H01" => AllStations(player),
                "H.Stock" => Has("practice.return") || Has("practice.joinStock"),
                "tour.pipe" => Has("practice.process"),
                "H.Kraken" => Has("tour.pipe") || Has("practice.joinBrief"),
                "H.Window" => Has("H.Kraken"),
                "tour.feedpipe" => true,
                _ => false
            };
        }
    }
}
