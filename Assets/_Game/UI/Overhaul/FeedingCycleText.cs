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
        internal static string Status(TeamProgress view) => view == null ? "" : view.gamePhase switch
        {
            GameCyclePhase.Day => $"ДЕНЬ · кормление через {Time(view.EarliestFeedingRemaining)}–{Time(view.LatestFeedingRemaining)}",
            GameCyclePhase.Feeding => view.feedingStarted ? "КОРМЛЕНИЕ · дождитесь окончания подачи" : $"КРАКЕН ГОЛОДЕН · начните кормление за {Time(view.feedingStartRemaining)}",
            _ => $"НОЧЬ · до нового дня {Time(view.nightRemaining)}"
        };
    }
}
