using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class UiConfirmationView : UiView
    {
        public TMP_Text title, description;
        public Button cancel, accept;
        public UiSoundFeedback sound;
    }
}
