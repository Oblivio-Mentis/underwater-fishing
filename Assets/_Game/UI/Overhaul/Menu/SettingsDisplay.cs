using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Raid.UI
{
    internal static class SettingsDisplay
    {
        public static FullScreenMode Mode(int index) => index switch {
            0 => FullScreenMode.ExclusiveFullScreen, 2 => FullScreenMode.Windowed, _ => FullScreenMode.FullScreenWindow
        };
        public static int ModeIndex => Screen.fullScreenMode switch {
            FullScreenMode.ExclusiveFullScreen => 0, FullScreenMode.Windowed => 2, _ => 1
        };
        public static Vector2Int Desktop {
            get {
                var info = Screen.mainWindowDisplayInfo;
                return info.width > 0 && info.height > 0 ? new Vector2Int(info.width,info.height) :
                    new Vector2Int(Screen.currentResolution.width,Screen.currentResolution.height);
            }
        }
        public static List<Vector2Int> Sizes() => Screen.resolutions
            .Select(r => new Vector2Int(r.width,r.height)).Append(Desktop)
            .Where(s => s.x>0 && s.y>0).Distinct().OrderBy(s=>s.x).ThenBy(s=>s.y).ToList();

        public static void Validate(UiSettings value, List<Vector2Int> sizes)
        {
            value.displayMode = Mathf.Clamp(value.displayMode,0,2);
            var pair = new Vector2Int(value.resolutionWidth,value.resolutionHeight);
            if(value.displayMode==1 || !sizes.Contains(pair)) pair=Desktop;
            value.resolutionWidth=pair.x; value.resolutionHeight=pair.y;
        }
        public static bool Matches(UiSettings value) => Screen.fullScreenMode==Mode(value.displayMode) &&
            Screen.width==value.resolutionWidth && Screen.height==value.resolutionHeight;
        public static void Apply(UiSettings value)
        {
#if !UNITY_EDITOR
            if(Matches(value))return;
            var mode=Mode(value.displayMode);
            if(mode==FullScreenMode.ExclusiveFullScreen){
                double current=Screen.currentResolution.refreshRateRatio.value;
                var rate=Screen.resolutions.Where(r=>r.width==value.resolutionWidth&&r.height==value.resolutionHeight)
                    .OrderBy(r=>System.Math.Abs(r.refreshRateRatio.value-current)).FirstOrDefault().refreshRateRatio;
                Screen.SetResolution(value.resolutionWidth,value.resolutionHeight,mode,rate);
            }else Screen.SetResolution(value.resolutionWidth,value.resolutionHeight,mode);
#endif
        }
        public static void Quality(UiSettings value)
        {
            string target=value.quality switch { 0=>"PC Low", 1=>"PC Medium", _=>"PC" };
            int index=System.Array.IndexOf(QualitySettings.names,target);
            if(index>=0 && index!=QualitySettings.GetQualityLevel()) QualitySettings.SetQualityLevel(index,true);
            QualitySettings.vSyncCount=value.vsync ? 1 : 0;
        }
    }
}
