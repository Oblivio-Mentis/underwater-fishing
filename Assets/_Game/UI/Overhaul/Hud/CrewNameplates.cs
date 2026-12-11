using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Raid.UI
{
    [DefaultExecutionOrder(320)]
    internal sealed class CrewNameplates : MonoBehaviour
    {
        sealed class Plate
        {
            internal TMP_Text Text;
            internal DiverMotor Player;
            internal float NextSight;
            internal float ParentWidth;
            internal bool Clear;
        }
        readonly List<Plate> pool = new();
        readonly RaycastHit[] hits = new RaycastHit[32];
        Camera eye;
        DiverMotor viewer;
        void LateUpdate()
        {
            var ui = UiRoot.Instance;
            int used = 0;
            if (ui && ui.Context.Connected && ui.Page == UiPage.None && !ui.CheatsOpen && !UiInputGate.Modal && !UiInputGate.WorldLoading)
            {
                var local = ui.Context.Player;
                if (viewer != local || !eye || !eye.isActiveAndEnabled)
                {
                    viewer = local;
                    eye = local.GetComponentInChildren<Camera>();
                    if (!eye || !eye.isActiveAndEnabled) eye = Camera.main;
                }
                if (eye) foreach (var other in ui.Context.Players)
                {
                    if (!other || other == local || other == local.Spectating || other.IsDead) continue;
                    var suit = other.ObserverSuit;
                    if (!suit || !suit.RegulatorHead) continue;
                    Vector3 head = suit.RegulatorHead.position;
                    Vector3 delta = head - eye.transform.position;
                    float distance = delta.magnitude;
                    Vector3 screen = eye.WorldToScreenPoint(head);
                    if (distance > 22 || screen.z <= 0 || !Screen.safeArea.Contains(screen)) continue;
                    if (used == pool.Count) pool.Add(Create(ui.hudCanvas));
                    var plate = pool[used++];
                    if (plate.Player != other || Time.unscaledTime >= plate.NextSight)
                    {
                        plate.Player = other;
                        plate.NextSight = Time.unscaledTime + .12f;
                        plate.Clear = Visible(local, other, delta, distance);
                    }
                    var label = plate.Text;
                    label.gameObject.SetActive(plate.Clear);
                    if (!plate.Clear) continue;
                    screen = eye.WorldToScreenPoint(head + Vector3.up * .19f);
                    RectTransform parent = (RectTransform)label.transform.parent;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var pos);
                    var rect = label.rectTransform;
                    string displayName = UiText.HudPlayerName(other);
                    if (label.text != displayName || plate.ParentWidth != parent.rect.width)
                    {
                        plate.ParentWidth = parent.rect.width;
                        UiKit.Set(label, displayName);
                        float width = Mathf.Min(plate.ParentWidth * .98f, label.GetPreferredValues(displayName).x + 8f);
                        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                    }
                    float halfWidth = rect.rect.width * .5f;
                    pos.x = Mathf.Clamp(pos.x, parent.rect.xMin + halfWidth, parent.rect.xMax - halfWidth);
                    rect.localPosition = pos;
                    label.alpha = Mathf.Clamp01((22 - distance) / 4);
                }
            }
            for (int i = used; i < pool.Count; i++)
            {
                pool[i].Text.gameObject.SetActive(false);
                pool[i].Player = null;
            }
        }

        bool Visible(DiverMotor local, DiverMotor other, Vector3 delta, float distance)
        {
            int count = Physics.RaycastNonAlloc(eye.transform.position, delta.normalized, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].collider.transform;
                if (!hit.IsChildOf(local.transform) && !hit.IsChildOf(other.transform)) return false;
            }
            return true;
        }

        static Plate Create(Canvas canvas)
        {
            var label = UiKit.Label(canvas.transform, "Crew name", "", 22, new Color(.925f,.957f,.957f));
            UiKit.Place(label.rectTransform, Vector2.one * .5f, new Vector2(.5f,0), Vector2.zero, new Vector2(240,30));
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10;
            label.fontSizeMax = 22;
            label.raycastTarget = label.richText = label.parseCtrlCharacters = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.02f,.04f,.05f,.85f);
            shadow.effectDistance = new Vector2(1,-1);
            return new Plate { Text = label };
        }
    }
}
