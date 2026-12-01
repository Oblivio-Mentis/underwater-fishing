using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiFishTileView : MonoBehaviour
    {
        public Button button;
        public Image background, selectionFill, icon;
        public TMP_Text caption, count;
        [HideInInspector] public string species;
    }
}
