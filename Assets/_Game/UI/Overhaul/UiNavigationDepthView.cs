using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    // One authored chart station. A zero destination has no expedition backend yet.
    public sealed class UiNavigationDepthView : MonoBehaviour, ICanvasRaycastFilter
    {
        public int depth;
        [Range(0,8)] public int atlasCell;
        public RawImage artwork;
        public TMP_Text title;
        public Button button;
        public GameObject[] outgoing;
        int previousState = -1;

        public void Present(bool discovered, bool selected)
        {
            int state = selected ? 2 : discovered ? 1 : 0;
            if (previousState == state) return;
            previousState = state;
            artwork.uvRect = new Rect(atlasCell % 3 + 3 * state + .0001f, atlasCell / 3 + .0001f, .9998f, .9998f);
            title.enabled = discovered;
            button.interactable = discovered;
            foreach (var route in outgoing) route.SetActive(discovered);
        }

        public bool IsRaycastLocationValid(Vector2 screen, Camera camera)
        {
            var rect = artwork.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, camera, out var point)) return false;
            point -= rect.rect.center;
            return Mathf.Abs(point.x - .43f * point.y) <= (rect.rect.width - .43f * rect.rect.height) * .5f - 2
                && Mathf.Abs(point.y) <= rect.rect.height * .5f - 2;
        }
    }
}
