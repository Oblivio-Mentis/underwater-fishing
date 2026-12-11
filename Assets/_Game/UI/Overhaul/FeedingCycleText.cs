using UnityEngine;
namespace Raid.UI
{
    static class FeedingCycleText
    {
        internal static string Time(float seconds)
        {
            int value = Mathf.CeilToInt(Mathf.Max(0, seconds));
            return $"{value / 60:00}:{value % 60:00}";
        }
        internal static string Goal(ManualFeedingCycle cycle) => cycle.satisfied
            ? "Кракен сыт" : "Покормите Кракена";

        internal static string Status(TeamProgress view)
        {
            if (view == null || !view.manualCycle.FeedingAvailable) return "";
            var cycle = view.manualCycle;
            return $"{Goal(cycle)} · {cycle.fedFish}/{cycle.requiredFish} · {Time((float)cycle.remainingSeconds)}";
        }
    }
}
