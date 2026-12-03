using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Raid.UI
{
    public sealed class UiReceiptRowView : MonoBehaviour
    {
        internal int startBalance, shownBalance;
        public Image icon;
        public TMP_Text caption, balance, addition;
    }
}
