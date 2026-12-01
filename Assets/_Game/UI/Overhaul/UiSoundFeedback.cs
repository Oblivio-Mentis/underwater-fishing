using UnityEngine;
using UnityEngine.EventSystems;

namespace Raid.UI
{
    public sealed class UiSoundFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerClickHandler, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IEndDragHandler,
        ISelectHandler
    {
        public UiSoundSet overrides;
        public AudioClip hover, click, press, release, dragStart, dragEnd, change, open, close, confirm, error, notification;
        UiSoundSet Set => overrides != null ? overrides : UiRoot.Instance != null && UiRoot.Instance.Audio != null ? UiRoot.Instance.Audio.defaults : null;
        AudioClip Choose(AudioClip local, AudioClip shared) => local != null ? local : shared;

        public void Play(AudioClip clip) => UiRoot.Instance?.Audio?.Play(clip);
        public void PlayChange() => UiRoot.Instance?.Audio?.PlayChange(Choose(change, Set != null ? Set.change : null));
        public void PlayOpen() => Play(Choose(open, Set != null ? Set.open : null));
        public void PlayClose() => Play(Choose(close, Set != null ? Set.close : null));
        public void PlayConfirm() => Play(Choose(confirm, Set != null ? Set.confirm : null));
        public void PlayError() => Play(Choose(error, Set != null ? Set.error : null));
        public void PlayNotification() => Play(Choose(notification, Set != null ? Set.notification : null));
        public void OnPointerEnter(PointerEventData data) => Play(Choose(hover, Set != null ? Set.hover : null));
        public void OnPointerExit(PointerEventData data) { }
        public void OnPointerClick(PointerEventData data) => Play(Choose(click, Set != null ? Set.click : null));
        public void OnPointerDown(PointerEventData data) => Play(Choose(press, Set != null ? Set.press : null));
        public void OnPointerUp(PointerEventData data) => Play(Choose(release, Set != null ? Set.release : null));
        public void OnBeginDrag(PointerEventData data) => Play(Choose(dragStart, Set != null ? Set.dragStart : null));
        public void OnEndDrag(PointerEventData data) => Play(Choose(dragEnd, Set != null ? Set.dragEnd : null));
        public void OnSelect(BaseEventData data) => Play(Choose(hover, Set != null ? Set.hover : null));
    }
}
