using UnityEngine;

namespace Raid.UI
{
    public sealed class ReelReadout : UiView
    {
        const float RevealSeconds = .15f;
        const float DangerAccentSeconds = .16f;
        const float DangerAccentCooldown = .40f;
        const float Response = 20f; // 50 ms ordinary-value response; thresholds and sharp changes bypass it.

        public LineTensionArc tensionArc, staminaArc;
        // The accepted HUD refinement authors this as zero: the NW arcs surround the actual target.
        public Vector2 screenOffset = Vector2.zero;
        public float minimumScale = .72f;
        [Min(0)] public float arcGap = 10f;
        [Min(0)] public float screenPadding = 20f;
        FishActor lastFish;
        HarpoonTool lineOwner;
        DiverMotor observedPlayer;
        int lastDefense;
        Camera eye;
        float shownLoad, shownStamina, opacity;
        float reveal = 1f, dangerAccent, nextDangerAccent, appliedOpacity = -1f;
        bool dangerous, layoutReady;
        public bool Visible => gameObject.activeInHierarchy;

        internal static string Species(string id) => DefenseCreatureAssets.ReadKey(id, out var kind) ? DefenseCreatureAssets.Name(kind) : id switch
        {
            "Bristlefish" => "Щетинник",
            "Sailray" => "Парусный скат",
            "Lanternfish" => "Фонарная рыба",
            "Needlefish" => "Иглорыба",
            _ => "Улов"
        };

        public override void Bind(UiRoot app)
        {
            base.Bind(app);
            ConfigureLayout();
        }

        void ConfigureLayout()
        {
            if (!tensionArc || !staminaArc) return;
            // Existing prefabs retain their 88/65 serialized radii. Derive the inner radius once,
            // yielding the intended clear gap without rewriting or migrating the prefab asset.
            float radius = tensionArc.radius - (tensionArc.thickness + staminaArc.thickness) * .5f - arcGap;
            staminaArc.radius = Mathf.Max(1f, radius);
            staminaArc.SetVerticesDirty();
            layoutReady = true;
        }

        public void Refresh(UiContext context)
        {
            if (!layoutReady) ConfigureLayout();
            if (!tensionArc || !staminaArc)
            {
                HideImmediately();
                return;
            }

            var tool = context.Harpoon;
            var fish = tool ? tool.HookedFish : null;
            ThreatDirector.AttackerSnapshot predator = default;
            bool defense = tool && tool.TryHookedDefense(out predator);
            bool active = !context.Player.IsDead && !UiInputGate.Modal &&
                (defense || fish && fish.Mode >= FishMode.Hooked && fish.Mode <= FishMode.Tired);
            if (!active)
            {
                lineOwner = null;
                if (context.Player.IsDead || UiInputGate.Modal) HideImmediately();
                return;
            }

            int targetDefense = defense ? predator.id : 0;
            bool sameTarget = lineOwner == tool && observedPlayer == context.Player &&
                lastFish == fish && lastDefense == targetDefense;
            if (!gameObject.activeSelf && sameTarget)
            {
                // A faded offscreen target is suspended, not a new hook. Refresh only probes its
                // projection; no activation, entrance restart, value write or geometry dirtying occurs.
                ResumeWhenVisible();
                return;
            }

            bool entering = !lineOwner || !sameTarget;
            lineOwner = tool;
            lastFish = fish;
            lastDefense = targetDefense;
            observedPlayer = context.Player;
            if (!entering) return;

            eye = context.Player.GetComponentInChildren<Camera>();
            tensionArc.SetCrewResistance(ShowCrewResistance);
            shownLoad = ShowCrewResistance ? fish.CrewResistance : Mathf.Clamp01(tool.LineTension);
            shownStamina = Mathf.Clamp01(defense ? predator.fightRemaining : FishStamina());
            dangerous = tool.LineTension >= LineTensionArc.Danger;
            reveal = ReduceMotion ? 1f : 0f;
            dangerAccent = 0f;
            nextDangerAccent = Time.unscaledTime + DangerAccentCooldown;
            appliedOpacity = -1f;
            opacity = 0f;
            Active(this, true);
            Animate();
        }

        void ResumeWhenVisible()
        {
            if (!eye) eye = observedPlayer ? observedPlayer.GetComponentInChildren<Camera>() : null;
            if (!eye || !lineOwner) return;

            Vector3 point;
            if (lastDefense > 0)
            {
                if (!lineOwner.TryHookedDefense(out var predator) || predator.id != lastDefense) return;
                point = predator.position;
            }
            else
            {
                if (!lastFish || lineOwner.HookedFish != lastFish ||
                    lastFish.Mode < FishMode.Hooked || lastFish.Mode > FishMode.Tired) return;
                point = lastFish.PresentedPose(out var presented, out _) ? presented : lastFish.transform.position;
            }

            var screen = eye.WorldToScreenPoint(point);
            if (!KeepReadoutOnScreen && (screen.z <= eye.nearClipPlane || !eye.pixelRect.Contains(screen))) return;

            // Reuse the suspended mesh and finish with current data. Do not replay the entrance or
            // emit a danger accent for a threshold that may have been crossed while offscreen.
            reveal = 1f;
            dangerAccent = 0f;
            dangerous = lineOwner.LineTension >= LineTensionArc.Danger;
            Active(this, true);
            Animate();
        }

        internal bool ShowsStamina(FishActor fish) => Visible && lastFish == fish && opacity >= .99f &&
            staminaArc && staminaArc.isActiveAndEnabled;

        float FishStamina() => Mathf.Clamp01(lastFish.Stamina / Mathf.Max(.01f, lastFish.tuning.initialStamina * lastFish.power));
        bool SharedCatch => lastFish && lastFish.RequiresPartner;
        bool KeepReadoutOnScreen => SharedCatch || lastFish && lastFish.LessonStage != FishLessonStage.None;
        bool ShowCrewResistance => SharedCatch && lastFish.LessonStage == FishLessonStage.None;

        static bool ReduceMotion => UiRoot.Instance && UiRoot.Instance.Settings.reduceInterfaceMotion;

        public void Animate()
        {
            if (!Visible) return;
            if (UiInputGate.Modal || !tensionArc || !staminaArc)
            {
                HideImmediately();
                return;
            }

            Vector3 point = default;
            float stamina = shownStamina;
            float tension = shownLoad;
            bool tracking = eye && lineOwner;
            if (tracking && lastDefense > 0)
            {
                tracking = lineOwner.TryHookedDefense(out var predator) && predator.id == lastDefense;
                if (tracking)
                {
                    point = predator.position;
                    stamina = predator.fightRemaining;
                    tension = lineOwner.LineTension;
                }
            }
            else if (tracking)
            {
                tracking = lastFish && lineOwner.HookedFish == lastFish &&
                    lastFish.Mode >= FishMode.Hooked && lastFish.Mode <= FishMode.Tired;
                if (tracking)
                {
                    point = lastFish.PresentedPose(out var presented, out _) ? presented : lastFish.transform.position;
                    stamina = FishStamina();
                    tension = lineOwner.LineTension;
                }
            }

            float dt = Time.unscaledDeltaTime;
            bool reduce = ReduceMotion;
            if (tracking)
            {
                var screen = eye.WorldToScreenPoint(point);
                tracking = screen.z > eye.nearClipPlane && eye.pixelRect.Contains(screen);
                if (!tracking && KeepReadoutOnScreen)
                {
                    // A fish against the suit can cross the camera's near plane mid-lesson.
                    screen = eye.ViewportToScreenPoint(new Vector3(.56f,.44f,1));
                    tracking = true;
                }
                if (tracking)
                {
                    PlaceAt(screen);
                    tension = Mathf.Clamp01(tension);
                    stamina = Mathf.Clamp01(stamina);
                    tensionArc.SetCrewResistance(ShowCrewResistance);
                    float outerValue = ShowCrewResistance ? lastFish.CrewResistance : tension;
                    shownLoad = ResolveValue(shownLoad, outerValue, dt, reduce, !ShowCrewResistance);
                    shownStamina = ResolveValue(shownStamina, stamina, dt, reduce, false);
                    tensionArc.ShowLoad(shownLoad, tension >= LineTensionArc.Danger);
                    staminaArc.ShowStamina(shownStamina);
                }
            }

            bool nowDangerous = tracking && tension >= LineTensionArc.Danger;
            if (nowDangerous && !dangerous)
            {
                if (!reduce && Time.unscaledTime >= nextDangerAccent) dangerAccent = 1f;
                nextDangerAccent = Time.unscaledTime + DangerAccentCooldown;
            }
            dangerous = nowDangerous;
            reveal = reduce ? 1f : Mathf.MoveTowards(reveal, 1f, dt / RevealSeconds);
            dangerAccent = reduce ? 0f : Mathf.MoveTowards(dangerAccent, 0f, dt / DangerAccentSeconds);
            var phase = tracking && lastFish ? lastFish.LessonStage : FishLessonStage.None;
            bool held = tracking && lineOwner.WindingLine;
            float redDuration = phase == FishLessonStage.RedFailure ? lastFish.tuning.lesson.redWarning : 0f;
            tensionArc.ShowLesson(phase, held, dt, reduce, redDuration);
            bool explaining = tracking && lastFish && lastFish.Stamina > 0 &&
                (phase is FishLessonStage.None or FishLessonStage.StaminaFocus) &&
                TutorialDirector.Instance && TutorialDirector.Instance.VisibleId == "manual.stamina";
            staminaArc.ShowLesson(explaining ? FishLessonStage.StaminaFocus : FishLessonStage.None,
                explaining, dt, reduce, redDuration);
            tensionArc.ShowMotion(reveal, dangerAccent);
            staminaArc.ShowMotion(reveal, 0f);

            opacity = reduce ? (tracking ? 1f : 0f) : Mathf.MoveTowards(opacity, tracking ? 1f : 0f, dt * 8f);
            if (appliedOpacity != opacity)
            {
                tensionArc.canvasRenderer.SetAlpha(opacity);
                staminaArc.canvasRenderer.SetAlpha(opacity);
                appliedOpacity = opacity;
            }
            // Ownership is retained while suspended; Refresh probes for a real camera re-entry.
            if (!tracking && opacity <= 0f) Active(this, false);
        }

        static float ResolveValue(float shown, float actual, float dt, bool reduce, bool tension)
        {
            if (reduce || actual <= 0f || actual >= 1f) return actual;
            bool sharpChange = Mathf.Abs(actual - shown) >= .08f;
            bool zoneChange = tension && RiskZone(shown) != RiskZone(actual);
            if (sharpChange || zoneChange) return actual;
            return Mathf.Lerp(shown, actual, 1f - Mathf.Exp(-dt * Response));
        }

        static int RiskZone(float load) => load >= LineTensionArc.Danger ? 2 : load >= LineTensionArc.Caution ? 1 : 0;

        void PlaceAt(Vector3 screen)
        {
            var parent = (RectTransform)Root.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var local);
            float scale = Mathf.Lerp(1f, Mathf.Clamp(minimumScale, .4f, 1f), Mathf.InverseLerp(6f, 18f, screen.z));
            Root.localScale = Vector3.one * scale;
            Vector2 desired = local + screenOffset * scale;

            // Only the NW quadrant needs a full-radius margin; the other sides retain the fish anchor.
            float extent = (tensionArc.radius + tensionArc.thickness * .5f + 14f) * scale;
            float padding = screenPadding * scale;
            desired.x = ClampAxis(desired.x, parent.rect.xMin + extent + padding, parent.rect.xMax - padding);
            desired.y = ClampAxis(desired.y, parent.rect.yMin + padding, parent.rect.yMax - extent - padding);
            Root.anchoredPosition = desired - parent.rect.center;
        }

        static float ClampAxis(float value, float minimum, float maximum) =>
            minimum <= maximum ? Mathf.Clamp(value, minimum, maximum) : (minimum + maximum) * .5f;

        void HideImmediately()
        {
            lineOwner = null;
            opacity = 0f;
            reveal = 1f;
            dangerAccent = 0f;
            dangerous = false;
            appliedOpacity = -1f;
            Active(this, false);
        }
    }
}
