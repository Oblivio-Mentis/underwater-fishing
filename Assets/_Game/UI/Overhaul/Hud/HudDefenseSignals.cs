using UnityEngine;

namespace Raid.UI
{
    public sealed class HudDefenseSignals : UiView
    {
        public UiDefenseMarkerView[] markers;

        internal void Present(UiContext context)
        {
            var director = context.Threats;
            var player = context.Player;
            var eye = UnderwaterLook.Instance ? UnderwaterLook.Instance.DiverCamera : null;
            int used = 0;
            if (director && director.DefenseActive && player && !player.IsDead && eye && !UiInputGate.Modal)
            {
                for (int priority = (int)DefenseUrgency.Rescue; priority >= (int)DefenseUrgency.Shield && used < markers.Length; priority--)
                {
                    int shown = 0;
                    int maximum = priority == (int)DefenseUrgency.Shield ? 1 : 2;
                    for (int i = 0; i < director.DefenseActorCount && used < markers.Length && shown < maximum; i++)
                    {
                        var actor = director.DefenseActorAt(i);
                        if ((int)actor.urgency != priority) continue;
                        var point = actor.position + Vector3.up * (actor.scale * .64f);
                        if (actor.urgency == DefenseUrgency.Rescue)
                        {
                            if (actor.victim == player.OwnerId) continue;
                            foreach (var diver in context.Players)
                                if (diver && diver.OwnerId == actor.victim) { point = diver.transform.position + Vector3.up * .95f; break; }
                        }
                        float distance = Vector3.Distance(eye.transform.position, point);
                        if (distance > 155 || distance < 1.2f && actor.urgency != DefenseUrgency.Rescue) continue;
                        Vector3 view = eye.WorldToViewportPoint(point);
                        Vector2 centre = new(.5f, .5f);
                        Vector2 direction = (Vector2)view - centre;
                        if (view.z < 0) direction = -direction;
                        if (view.z < 0 && direction.sqrMagnitude < .01f) direction = Vector2.down;
                        bool edge = view.z < .1f || Mathf.Abs(direction.x) > .39f || direction.y < -.30f || direction.y > .32f;
                        var at = edge ? centre + direction.normalized * .49f : centre + direction;
                        at = new Vector2(Mathf.Clamp(at.x, .11f, .89f), Mathf.Clamp(at.y, .20f, .81f));
                        if (shown > 0 && (at - markers[used - 1].RootPosition()).sqrMagnitude < .004f) continue;
                        Show(markers[used++], actor.urgency, at, edge ? direction.normalized : Vector2.down, distance, edge);
                        shown++;
                    }
                }
            }
            for (int i = used; i < markers.Length; i++) Active(markers[i], false);
        }

        void Show(UiDefenseMarkerView marker, DefenseUrgency urgency, Vector2 at, Vector2 direction, float distance, bool edge)
        {
            Active(marker, true);
            var root = (RectTransform)marker.transform;
            root.anchorMin = root.anchorMax = at;
            root.anchoredPosition = edge ? Vector2.zero : new Vector2(0, 13);
            marker.stem.rectTransform.anchoredPosition = Vector2.Scale(direction, new Vector2(57, 15));
            marker.stem.rectTransform.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.down, direction));
            marker.icon.sprite = DiveInstruments.Art(urgency == DefenseUrgency.Rescue ? DiveInstruments.Mark.Helmet : urgency == DefenseUrgency.Stock ? DiveInstruments.Mark.Lantern : DiveInstruments.Mark.Shield);
            Set(marker.caption, (urgency == DefenseUrgency.Rescue ? "SOS  " : "") + Mathf.RoundToInt(distance) + " м");
        }
    }

    internal static class UiDefenseMarkerExtensions
    {
        internal static Vector2 RootPosition(this UiDefenseMarkerView marker) => ((RectTransform)marker.transform).anchorMin;
    }
}
