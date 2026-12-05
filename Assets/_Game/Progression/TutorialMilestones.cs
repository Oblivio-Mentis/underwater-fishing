using System;

namespace Raid
{
    public static class TutorialMilestones
    {
        internal static readonly string[] Stock = { "tour.R01", "tour.R02", "tour.R03", "tour.R04", "tour.R05", "tour.R06", "tour.R07", "tour.R08", "tour.R09", "tour.R10", "tour.R11" };
        internal static readonly string[] Skills = { "tour.U01", "tour.U02", "tour.U03", "tour.U04.back", "tour.U04", "tour.U05", "tour.U06", "tour.U07" };
        internal static readonly string[] Depths = { "tour.N01", "tour.N02", "tour.N03", "tour.N04" };
        internal static readonly string[] Hud = { "H01", "H02" };
        static readonly string[] Stations = { "tour.stock", "tour.floor", "tour.process", "tour.feed", "tour.skills", "tour.depths" };
        public static bool IsTour(string id) => id != null && (id.StartsWith("tour.", StringComparison.Ordinal) || Array.IndexOf(Hud,id) >= 0 || id == "H03");
        public static bool AllStations(PlayerProgress player) => Array.TrueForAll(Stations, player.tutorialSteps.Contains);

        // A client reports reading one page. Only the server derives completion of a station or the ship.
        public static bool CanRead(PlayerProgress player, string id, out string station, out string finished)
        {
            station = null;
            finished = null;
            if (player == null || string.IsNullOrEmpty(id) || player.tutorialSteps.Contains(id)) return false;
            if (id == "H03") return player.ShipIntroCompleted;
            if (id == "tour.floor") return player.tutorialSteps.Contains("tour.stock");
            if (id == "tour.process" || id == "tour.feed")
            {
                station = id == "tour.process" ? "tour.process" : "tour.feed";
                return true;
            }
            string[] sequence;
            string group;
            if (Array.IndexOf(Stock,id) >= 0) { sequence=Stock; station="tour.stock"; group="tour.stock"; }
            else if (Array.IndexOf(Skills,id) >= 0) { sequence=Skills; station="tour.skills"; group="tour.skills"; }
            else if (Array.IndexOf(Depths,id) >= 0) { sequence=Depths; station="tour.depths"; group="tour.depths"; }
            else if (Array.IndexOf(Hud,id) >= 0 && AllStations(player)) { sequence=Hud; group="tour.hud"; }
            else return false;
            int index=Array.IndexOf(sequence,id);
            if (index>0 && !player.tutorialSteps.Contains(sequence[index-1])) return false;
            if (index==sequence.Length-1) finished=group;
            return true;
        }
    }
}
