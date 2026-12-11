using UnityEngine;

namespace Raid.UI
{
    [CreateAssetMenu(menuName = "RAID/UI Sound Set")]
    public sealed class UiSoundSet : ScriptableObject
    {
        public AudioClip hover, click, press, release, dragStart, dragEnd, change, open, close, confirm, error, notification;
        public AudioClip pocket, crewProgress;
    }
}
