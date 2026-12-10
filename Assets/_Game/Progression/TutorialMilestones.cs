using System;

namespace Raid
{
    public static class TutorialMilestones
    {
        public const string Exit = "practice.exit";
        public const string Return = "practice.firstReturn";
        public const string Landing = "practice.landing";
        public const string Processed = "practice.processed";
        public const string Fed = "practice.feed";
        public const string PersonalUpgrade = "22";

        static readonly string[] Stations = { "tour.stock", "tour.skills" };
        static readonly string[] Skills = { "tour.U01", "tour.U02", "tour.U03", "tour.U04.back", "tour.U04", "tour.U05", "tour.U06", "tour.U07" };
        static readonly string[] Depths = { "tour.N01", "tour.N02", "tour.N03", "tour.N04" };
        public static bool IsTour(string id) => id != null && (id.StartsWith("tour.", StringComparison.Ordinal) ||
            id is "H01" or "H02" or "H.Stock" or "H.Kraken" or "H.Window");
        public static bool AllStations(PlayerProgress player) => player?.tutorialSteps != null &&
            Array.TrueForAll(Stations, player.tutorialSteps.Contains);

        public static bool CanRead(PlayerProgress player, string id, out string station, out string finished)
        {
            station = finished = null;
            if (player?.tutorialSteps == null || string.IsNullOrEmpty(id) || player.tutorialSteps.Contains(id)) return false;
            if (id == "tour.stock") { station = id; return true; }
            int skill = Array.IndexOf(Skills, id);
            if (skill >= 0) return ReadStationStep(player, Skills, skill, "tour.skills", out station, out finished);
            int depth = Array.IndexOf(Depths, id);
            if (depth >= 0) return ReadStationStep(player, Depths, depth, "tour.depths", out station, out finished);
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

        static bool ReadStationStep(PlayerProgress player, string[] sequence, int index, string group,
            out string station, out string finished)
        {
            station = group;
            finished = index == sequence.Length - 1 ? group : null;
            return !player.tutorialSteps.Contains(group) &&
                (index == 0 || player.tutorialSteps.Contains(sequence[index - 1]));
        }
    }
}
