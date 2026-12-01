using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class UiMaterialView : MonoBehaviour
    {
        public Image icon;
        public TMP_Text caption, value, forecast;
        decimal balance;
        bool initialized;
        public void SetBalance(decimal amount, bool percent=false)
        {
            if(initialized && balance==amount)return;
            balance=amount;
            value.text=percent ? UiNumber.Percent(amount) : UiNumber.Grams(amount);
            if(initialized && isActiveAndEnabled)
            {
                value.canvasRenderer.SetAlpha(.76f);
                value.CrossFadeAlpha(1,.16f,true);
            }
            initialized=true;
        }
    }
}
