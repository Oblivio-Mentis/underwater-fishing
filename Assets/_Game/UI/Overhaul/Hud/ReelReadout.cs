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
        float shownLoad, targetStamina, shownStamina;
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
            HarpoonTool tool = context.Harpoon;
            FishActor fish = tool != null ? tool.HookedFish : null;
            ThreatDirector.AttackerSnapshot predator = default;
            bool defense = tool && tool.TryHookedDefense(out predator);
            bool active = !context.Player.IsDead && !UiInputGate.Modal &&
                (defense || fish != null && fish.Mode >= FishMode.Hooked && fish.Mode <= FishMode.Tired);
            bool entering = active && (!Visible || lastFish != fish || lastDefense != predator.id);
            Active(this, active);
            lastFish = active ? fish : null;
            lastDefense = active ? predator.id : 0;
            lineOwner = active ? tool : null;
            if (!active) return;
            targetStamina = defense ? predator.fightRemaining : Mathf.Clamp01(fish.Stamina / Mathf.Max(.01f, fish.tuning.initialStamina * fish.power));
            if (entering)
            {
                shownLoad = Mathf.Clamp01(tool.LineTension);
                shownStamina = targetStamina;
                tensionArc.ShowLoad(shownLoad);
                staminaArc.ShowStamina(shownStamina);
            }
            Root.anchorMin = Root.anchorMax = new Vector2(.5f,.5f);
            Root.localScale = Vector3.one;
            Root.anchoredPosition = screenOffset;
        }

        public void Animate()
        {
            if (!Visible) return;
            if (!lineOwner || UiInputGate.Modal)
            {
                Active(this, false);
                return;
            }
            if (lastDefense > 0)
            {
                if (!lineOwner.TryHookedDefense(out var predator) || predator.id != lastDefense) { Active(this, false); return; }
                targetStamina = predator.fightRemaining;
            }
            else if (!lastFish || lineOwner.HookedFish != lastFish || lastFish.Mode < FishMode.Hooked || lastFish.Mode > FishMode.Tired)
            {
                Active(this, false);
                return;
            }
            if (!Visible) return;
            float targetLoad = Mathf.Clamp01(lineOwner.LineTension);
            float blend = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 24f);
            shownLoad = targetLoad >= LineTensionArc.Danger && shownLoad < LineTensionArc.Danger ? targetLoad : Mathf.Lerp(shownLoad, targetLoad, blend);
            shownStamina = Mathf.Lerp(shownStamina, targetStamina, blend);
            tensionArc.ShowLoad(shownLoad);
            staminaArc.ShowStamina(shownStamina);
        }
    }
}
