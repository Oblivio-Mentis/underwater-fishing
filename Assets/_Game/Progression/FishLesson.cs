using System;
using UnityEngine;

namespace Raid
{
    public enum FishLessonStage : byte
    {
        None, GreenIntro, EnterYellow, YellowWarning, ReturnGreen, GreenResume, StaminaFocus, Reeling, RedFailure
    }

    [Serializable]
    public sealed class FishLessonTiming
    {
        [Min(.05f)] public float firstHold = 2.5f, reaction = 3f, secondHold = 1.5f, exhaust = 3f;
        [Min(.05f)] public float finalReel = 2f;
        [Min(.05f)] public float redWarning = .5f, failureNotice = 6f, transition = .35f;
    }

    // One instance per server-confirmed fight. Hold progress, the reaction deadline and line load
    // are separate: paused progress never pays for a subsequent stage or a release action.
    public sealed class FishLesson
    {
        public const float Caution = .60f, Danger = .82f;
        readonly FishLessonTiming timing;
        readonly float initialStamina;
        float elapsed;

        public FishLessonStage Stage { get; private set; } = FishLessonStage.GreenIntro;
        public float Load { get; private set; }
        public float Stamina { get; private set; }
        public bool Failed { get; private set; }
        public bool ReadyToLand { get; private set; }

        public FishLesson(FishLessonTiming timing, float stamina)
        {
            this.timing = timing;
            initialStamina = Stamina = Mathf.Max(.01f, stamina);
        }

        void Enter(FishLessonStage next)
        {
            Stage = next;
            elapsed = 0;
        }

        bool Advance(float dt, float limit)
        {
            elapsed += dt;
            return elapsed + .00001f >= Mathf.Max(.01f, limit);
        }

        public void Tick(float dt, bool held, bool released)
        {
            if (dt <= 0 || Failed) return;
            float green = Caution * .73f;
            float transition = Mathf.Max(.05f, timing.transition);
            switch (Stage)
            {
                case FishLessonStage.GreenIntro:
                case FishLessonStage.GreenResume:
                    bool intro = Stage == FishLessonStage.GreenIntro;
                    float hold = intro ? timing.firstHold : timing.secondHold;
                    Load = Mathf.MoveTowards(Load, held ? green : 0f, dt * green / (held ? Mathf.Max(.05f, hold) : transition));
                    if (held && Advance(dt, hold))
                        Enter(intro ? FishLessonStage.EnterYellow : FishLessonStage.StaminaFocus);
                    break;
                case FishLessonStage.EnterYellow:
                    Load = Mathf.MoveTowards(Load, held ? Caution : 0f, dt * (Caution - green) / transition);
                    if (held && Load >= Caution) Enter(FishLessonStage.YellowWarning);
                    break;
                case FishLessonStage.YellowWarning:
                    if (released)
                    {
                        Enter(FishLessonStage.ReturnGreen);
                        break;
                    }
                    if (Advance(dt, timing.reaction))
                    {
                        Load = Danger;
                        Enter(FishLessonStage.RedFailure);
                    }
                    else Load = Mathf.Lerp(Caution, Danger, elapsed / Mathf.Max(.05f, timing.reaction));
                    break;
                case FishLessonStage.ReturnGreen:
                    float target = green * .55f;
                    Load = Mathf.MoveTowards(Load, target, dt * (Danger - target) / transition);
                    if (Load <= target) Enter(FishLessonStage.GreenResume);
                    break;
                case FishLessonStage.StaminaFocus:
                    Load = Mathf.MoveTowards(Load, 0, dt * green / transition);
                    if (!held) break;
                    if (Advance(dt, timing.exhaust))
                    {
                        Stamina = 0;
                        Load = 0;
                        Enter(FishLessonStage.Reeling);
                    }
                    else Stamina = initialStamina * Mathf.Clamp01(1 - elapsed / Mathf.Max(.05f, timing.exhaust));
                    break;
                case FishLessonStage.Reeling:
                    if (held && !ReadyToLand) ReadyToLand = Advance(dt, timing.finalReel);
                    break;
                case FishLessonStage.RedFailure:
                    Failed = Advance(dt, timing.redWarning);
                    break;
            }
        }
    }
}
