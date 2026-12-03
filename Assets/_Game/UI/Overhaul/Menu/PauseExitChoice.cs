using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    internal sealed class PauseExitChoice : Button, IPointerMoveHandler
    {
        internal PauseExitDialog dialog;

        public override void OnPointerEnter(PointerEventData e)
        {
            base.OnPointerEnter(e);
            if (dialog.CanHover(e.position)) Select();
        }

        public override void OnPointerClick(PointerEventData e)
        {
            if (e.clickCount < 2) base.OnPointerClick(e);
        }

        public void OnPointerMove(PointerEventData e)
        {
            if (e.delta.sqrMagnitude > 0 && dialog.CanHover(e.position)) Select();
        }
    }
}
