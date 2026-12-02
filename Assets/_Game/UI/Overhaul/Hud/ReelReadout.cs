using UnityEngine;

namespace Raid.UI
{
    public sealed class ReelReadout : UiView
    {
        public LineTensionArc tensionArc, staminaArc;
        public Vector2 screenOffset = new(-118, 82);
        public float minimumScale = .72f;
        FishActor lastFish;
        HarpoonTool lineOwner;
        int lastDefense;
        Camera eye;
        float shownLoad, shownStamina, opacity;
        public bool Visible => gameObject.activeSelf;

        internal static string Species(string id) => DefenseCreatureAssets.ReadKey(id, out var kind) ? DefenseCreatureAssets.Name(kind) : id switch
        {
            "Bristlefish" => "Щетинник",
            "Sailray" => "Парусный скат",
            "Lanternfish" => "Фонарная рыба",
            "Needlefish" => "Иглорыба",
            _ => "Улов"
        };

        public void Refresh(UiContext context)
        {
            var tool = context.Harpoon;
            var fish = tool ? tool.HookedFish : null;
            ThreatDirector.AttackerSnapshot predator = default;
            bool defense = tool && tool.TryHookedDefense(out predator);
            bool active = !context.Player.IsDead && !UiInputGate.Modal &&
                (defense || fish && fish.Mode >= FishMode.Hooked && fish.Mode <= FishMode.Tired);
            if (!active)
            {
                lineOwner = null;
                if (context.Player.IsDead || UiInputGate.Modal) Active(this, false);
                return;
            }

            bool entering = !Visible || !lineOwner || lastFish != fish || lastDefense != predator.id;
            lineOwner = tool;
            lastFish = fish;
            lastDefense = defense ? predator.id : 0;
            if (!entering) return;
            eye = context.Player.GetComponentInChildren<Camera>();
            shownLoad = Mathf.Clamp01(tool.LineTension);
            shownStamina = defense ? predator.fightRemaining : FishStamina();
            Active(this, true);
            opacity = 0;
            Animate();
        }

        float FishStamina() => Mathf.Clamp01(lastFish.Stamina / Mathf.Max(.01f, lastFish.tuning.initialStamina * lastFish.power));

        public void Animate()
        {
            if (!Visible) return;
            if (UiInputGate.Modal) { Active(this, false); return; }

            Vector3 point = default;
            float stamina = 0;
            bool tracking = eye && lineOwner;
            if (tracking && lastDefense > 0)
            {
                tracking = lineOwner.TryHookedDefense(out var predator) && predator.id == lastDefense;
                point = predator.position;
                stamina = predator.fightRemaining;
            }
            else if (tracking)
            {
                tracking = lastFish && lineOwner.HookedFish == lastFish && lastFish.Mode >= FishMode.Hooked && lastFish.Mode <= FishMode.Tired;
                if (tracking) { point = lastFish.transform.position; stamina = FishStamina(); }
            }

            if (tracking)
            {
                var screen = eye.WorldToScreenPoint(point);
                tracking = screen.z > eye.nearClipPlane && eye.pixelRect.Contains(screen);
                if (tracking)
                {
                    var parent = (RectTransform)Root.parent;
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var local);
                    Root.anchoredPosition = local - parent.rect.center + screenOffset;
                    float tension = Mathf.Clamp01(lineOwner.LineTension);
                    float blend = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 28);
                    shownLoad = tension >= LineTensionArc.Danger || tension <= 0 ? tension : Mathf.Lerp(shownLoad, tension, blend);
                    shownStamina = stamina <= 0 || stamina >= 1 ? stamina : Mathf.Lerp(shownStamina, stamina, blend);
                    tensionArc.ShowLoad(shownLoad);
                    staminaArc.ShowStamina(shownStamina);
                }
            }
            opacity = UiRoot.Instance.Settings.reduceInterfaceMotion ? (tracking ? 1 : 0) :
                Mathf.MoveTowards(opacity, tracking ? 1 : 0, Time.unscaledDeltaTime * 8);
            tensionArc.canvasRenderer.SetAlpha(opacity);
            staminaArc.canvasRenderer.SetAlpha(opacity);
            if (!lineOwner && opacity <= 0) Active(this, false);
        }

    }
}
