using UnityEngine;

namespace Raid.UI
{
    public sealed class HudSafeArea : MonoBehaviour
    {
        Rect lastArea;
        Vector2Int lastScreen;
        public void Refresh()
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
            var root = (RectTransform)transform;
            if (screen.x <= 0 || screen.y <= 0 || area.width <= 0 || area.height <= 0 || lastArea == area && lastScreen == screen) return;
            lastArea = area;
            lastScreen = screen;
            root.anchorMin = new Vector2(area.xMin / screen.x, area.yMin / screen.y);
            root.anchorMax = new Vector2(area.xMax / screen.x, area.yMax / screen.y);
            root.offsetMin = root.offsetMax = Vector2.zero;
        }
    }
}
