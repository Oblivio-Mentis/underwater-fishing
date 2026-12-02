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
        RectTransform surface;
        Image veil;
        GameObject emblem;
        Vector2 surfaceSize, veilSize, titleAt, descriptionAt, cancelAt, acceptAt;
        bool compact;

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            surface=(RectTransform)title.transform.parent;
            veil=transform.Find("Veil").GetComponent<Image>();
            emblem=surface.Find("Shield").gameObject;
            surfaceSize=surface.sizeDelta;veilSize=veil.rectTransform.sizeDelta;
            titleAt=title.rectTransform.anchoredPosition;descriptionAt=description.rectTransform.anchoredPosition;
            cancelAt=((RectTransform)cancel.transform).anchoredPosition;acceptAt=((RectTransform)accept.transform).anchoredPosition;
        }

        public void SetSettingsLayout(bool value)
        {
            if(compact==value)return;
            compact=value;
            // The game confirmation artwork uses a framed veil. Settings use one compact surface.
            veil.rectTransform.sizeDelta=value ? Vector2.zero : veilSize;
            emblem.SetActive(!value);
            surface.sizeDelta=value ? new Vector2(surfaceSize.x,224) : surfaceSize;
            title.rectTransform.anchoredPosition=value ? new Vector2(0,55) : titleAt;
            description.rectTransform.anchoredPosition=value ? new Vector2(0,-54) : descriptionAt;
            ((RectTransform)cancel.transform).anchoredPosition=value ? new Vector2(cancelAt.x,-62) : cancelAt;
            ((RectTransform)accept.transform).anchoredPosition=value ? new Vector2(acceptAt.x,-62) : acceptAt;
        }
    }
}
