using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // These are detail illustrations. Tiles and inventory retain their small identification marks.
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
        DiveInstruments.Mark shown;
        bool assigned, revealing;
        float started;

        void Awake() => restingPosition = portrait.rectTransform.anchoredPosition;
        void OnEnable() => assigned = false;

        public void Present(DiveInstruments.Mark species)
        {
            if (assigned && species == shown) return;
            shown = species;
            assigned = true;
            Sprite illustration = null;
            foreach (var plate in plates)
                if (plate.species == species) { illustration = plate.illustration; break; }
            portrait.sprite = illustration ? illustration : DiveInstruments.Art(species);
            started = Time.unscaledTime;
            revealing = true;
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!revealing) return;
            float t = UiRoot.Instance?.Settings?.reduceInterfaceMotion == true ? 1 :
                Mathf.Clamp01((Time.unscaledTime - started) / .21f);
            float settle = (1 - t) * (1 - t) * (1 - t);
            portrait.fillAmount = 1 - settle;
            portrait.rectTransform.anchoredPosition = restingPosition - Vector2.right * (4 * settle);
            portrait.canvasRenderer.SetAlpha(1 - settle * .45f);
            revealing = t < 1;
        }
    }
}
