using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed class ReservoirCardArt : MonoBehaviour
    {
        [System.Serializable]
        public struct Plate
        {
            public DiveInstruments.Mark species;
            public Sprite illustration;
        }

        public static readonly string[] ResourceNames = { "Биомасса", "Хитин", "Металлолом", "Электроника", "Насыщение Кракена" };

        public Image portrait;
        public Plate[] plates;
        Vector2 restingPosition;
        Vector3 fromWorld;
        float fromWorldWidth;
        bool transfer;
        public void BeginTransfer(Image source)
        {
            var rect = source.rectTransform;
            fromWorld = rect.TransformPoint(rect.rect.center);
            var sprite = source.sprite;
            float width = sprite ? Mathf.Min(rect.rect.width, rect.rect.height * sprite.rect.width / sprite.rect.height) : rect.rect.width;
            fromWorldWidth = rect.TransformVector(Vector3.right * width).magnitude;
            transfer = true;
        }

        public Sprite Illustration(DiveInstruments.Mark species)
        {
            foreach (var plate in plates)
                if (plate.species == species && plate.illustration) return plate.illustration;
            return DiveInstruments.Art(species);
        }
        DiveInstruments.Mark shown;
        bool assigned, revealing;
        float started;

        void Awake() => restingPosition = portrait.rectTransform.anchoredPosition;
        void OnEnable() => assigned = false;
        void OnDisable()
        {
            revealing = transfer = false;
            portrait.rectTransform.anchoredPosition = restingPosition;
            portrait.rectTransform.localScale = Vector3.one;
        }

        public void Present(DiveInstruments.Mark species)
        {
            if (assigned && species == shown) return;
            shown = species;
            assigned = true;
            portrait.sprite = Illustration(species);
            started = Time.unscaledTime;
            revealing = true;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!revealing) return;
            float t = UiRoot.Instance?.Settings?.reduceInterfaceMotion == true ? 1 :
                Mathf.Clamp01((Time.unscaledTime - started) / .25f);
            float settle = (1 - t) * (1 - t) * (1 - t);
            portrait.fillAmount = transfer ? 1 : 1 - settle;
            portrait.rectTransform.anchoredPosition = restingPosition - Vector2.right * (4 * settle);
            if (transfer)
            {
                var rect = portrait.rectTransform;
                var sprite = portrait.sprite;
                float width = Mathf.Min(rect.rect.width, rect.rect.height * sprite.rect.width / sprite.rect.height);
                float naturalWidth = rect.parent.TransformVector(Vector3.right * width).magnitude;
                rect.localScale = Vector3.one * Mathf.Lerp(1, fromWorldWidth / Mathf.Max(.0001f, naturalWidth), settle);
                rect.position = Vector3.Lerp(rect.position, fromWorld, settle);
                if (t >= 1) transfer = false;
            }
            portrait.canvasRenderer.SetAlpha(1 - settle * .45f);
            revealing = t < 1;
        }
    }
}
