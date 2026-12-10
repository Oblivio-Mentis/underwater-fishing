using UnityEngine;

namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        internal bool ConcealInstruments => false;
        internal bool ShowTourVitals => true;
        internal bool ShowTourStock => true;
        internal bool ShowTourFeeding => !HintsEnabled || World && World.LocalProgress?.starter.HasBoughtUpgrade == true;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ReviewKey(string name) => display != null && display.ReviewKey(name);
#endif
        internal void FilterControlHints(ref HudHint hint) => display?.FilterControlHints(ref hint);

    }
}
