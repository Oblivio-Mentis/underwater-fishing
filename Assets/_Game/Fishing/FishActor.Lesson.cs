using UnityEngine;

namespace Raid
{
    public sealed partial class FishActor
    {
        FishLesson lesson;
        bool collectiveRelease;
        string LessonKey => RequiresPartner ? "fish.crew" : "fish.solo";
        public FishLessonStage LessonStage => _snapshot.Value.Lesson;

        void BeginLesson(ref FishSnapshot state)
        {
            if (!RaidWorld.Instance || RequiresPartner && lines.Count < 2) return;
            if (lesson != null)
            {
                var joined = lines.At(lines.Count - 1);
                joined.Learner = lesson.Stage == FishLessonStage.GreenIntro && RaidWorld.Instance.TutorialLearner(joined.Tool.Motor, LessonKey);
                return;
            }
            bool needed = false;
            foreach (var line in lines)
            {
                line.Learner = RaidWorld.Instance.TutorialLearner(line.Tool.Motor, LessonKey);
                needed |= line.Learner;
            }
            if (!needed) return;
            lesson = new FishLesson(tuning.lesson, Mathf.Max(1f, tuning.initialStamina * power));
            collectiveRelease = false;
            foreach (var line in lines)
            {
                line.LessonActions = 0;
                line.ReleaseNeeded = false;
                line.Tension = line.ReturnTugTime = line.TugSpeed = 0;
            }
            state.Lesson = lesson.Stage;
        }

        // RPC edges arrive independently of the 50 Hz fish tick. Retain the yellow release
        // even when a player presses again before the next simulation sample.
        internal void LessonReleased(HarpoonTool tool)
        {
            if (lesson?.Stage != FishLessonStage.YellowWarning || !lines.Contains(tool.OwnerId)) return;
            var released = lines[tool.OwnerId];
            if (released.ReleaseNeeded) released.LessonActions |= 2;
            int remaining = 0;
            foreach (var line in lines)
                if (line.Tool && line.Tool != tool && line.BlockedTime <= 0 && line.Tool.Reeling) remaining++;
            collectiveRelease |= remaining < (RequiresPartner ? 2 : 1);
        }

        void EndLesson()
        {
            if (lesson == null) return;
            lesson = null;
            collectiveRelease = false;
            foreach (var line in lines)
            {
                line.Tension = line.ReturnTugTime = line.TugSpeed = 0;
                line.ReleaseNeeded = line.Learner = false;
                line.LessonActions = 0;
            }
        }

        void CreditLesson()
        {
            if (lesson == null || !landingTool || !RaidWorld.Instance) return;
            if (!RequiresPartner && RaidWorld.Instance.Team.r2Tutorial)
            {
                RaidWorld.Instance.LearnTutorial(landingTool.Motor, LessonKey);
                return;
            }
            if (lesson.Stage != FishLessonStage.Reeling) return;
            foreach (var line in lines)
                if (line.Learner && line.LessonActions == 15 && line.Tool && line.BlockedTime == 0)
                    RaidWorld.Instance.LearnTutorial(line.Tool.Motor, LessonKey);
        }

        bool TickLesson(ref FishSnapshot state, float dt)
        {
            state.Lesson = FishLessonStage.None;
            if (lesson == null) return false;
            bool hasLearner = false;
            foreach (var line in lines) hasLearner |= line.Learner && RaidWorld.Instance &&
                RaidWorld.Instance.TutorialLearner(line.Tool.Motor, LessonKey);
            if (!hasLearner || lines.Count < (RequiresPartner ? 2 : 1))
            {
                EndLesson();
                return false;
            }

            if (RaidWorld.Instance.Team.r2Tutorial && LandWithinReach()) return true;
            var previous = lesson.Stage;
            int winding = 0;
            bool missingRelease = false;
            HookLine leader = null;
            foreach (var line in lines)
            {
                bool reeling = line.Tool.Reeling && line.BlockedTime == 0;
                if (reeling)
                {
                    line.Spool.TakeUpSlack(line.Distance, tuning.reelSpeed * line.Tool.ReelMultiplier, dt);
                    if (line.Spool.Loaded(line.Distance, tuning.slackAllowance))
                    {
                        leader ??= line;
                        winding++;
                        if (previous == FishLessonStage.GreenIntro) line.LessonActions |= 1;
                        if (previous == FishLessonStage.GreenResume) line.LessonActions |= 4;
                        if (previous == FishLessonStage.StaminaFocus) line.LessonActions |= 8;
                    }
                }
                else line.Spool.Slip(line.Distance);
                missingRelease |= line.ReleaseNeeded && (line.LessonActions & 2) == 0;
            }

            bool held = winding >= (RequiresPartner ? 2 : 1);
            lesson.Tick(dt, held, collectiveRelease && !missingRelease);
            var next = lesson.Stage;
            bool yellowEntry = next == FishLessonStage.YellowWarning && previous != next;
            state.HookCount = lines.Count;
            state.SoloTow = state.SurgeWarning = state.Surging = false;
            state.TugStrength = 0;
            state.Coordinated = RequiresPartner && held;
            state.Stamina = lesson.Stamina;
            state.Tension = 0;
            state.Lesson = next;
            foreach (var line in lines)
            {
                bool loaded = line.Tool.Reeling && line.BlockedTime == 0 && line.Spool.Loaded(line.Distance, tuning.slackAllowance);
                if (yellowEntry) line.ReleaseNeeded = line.Learner && loaded;
                if (!RequiresPartner) line.Tension = lesson.Load;
                else
                {
                    bool missedRelease = next == FishLessonStage.RedFailure && line.ReleaseNeeded && (line.LessonActions & 2) == 0;
                    float target = loaded || missedRelease ? lesson.Load : 0f;
                    float rate = loaded || missedRelease ? FishLesson.Danger / Mathf.Max(.05f, tuning.lesson.transition) : tuning.tensionRelease;
                    line.Tension = Mathf.MoveTowards(line.Tension, target, rate * dt);
                }
                state.Tension = Mathf.Max(state.Tension, line.Tension);
                line.Tool.UpdateFishingLine(line.Spool.PaidOut, line.Tension, line.Spool.Slack(line.Distance));
                line.SlackRecovered = false;
            }

            if (lesson.Failed)
            {
                foreach (var line in lines) line.Tool.FishingLessonLost(line.Tool.Owner, tuning.lesson.failureNotice);
                for (int i = lines.Count - 1; i >= 0; --i) RemoveLine(i);
                state.Lesson = FishLessonStage.None;
                state.HookCount = 0;
                return true;
            }

            if (next == FishLessonStage.Reeling)
            {
                // Capture still uses the real clear hand reach, capacity and heavy-fish rules.
                if (LandWithinReach()) return true;
                DesiredState = FishMode.Tired;
                if (held && leader != null)
                {
                    float speed = tuning.reelSpeed * Mathf.Clamp(leader.Tool.ReelMultiplier, .1f, 2.2f);
                    if (RequiresPartner) speed *= 1 + tuning.assistBonus +
                        (RaidWorld.Instance?.SkillFactor(leader.Tool.Motor, SkillLine.SyncPull) ?? 0);
                    leader.Spool.Wind(leader.Distance, tuning.slackAllowance, speed, dt);
                    Vector3 motion = leader.PullDirection * Mathf.Min(speed * dt, Mathf.Max(0, leader.Distance - leader.Spool.PaidOut));
                    if (!SolidAhead(transform.position, transform.position + motion)) transform.position += motion;
                }
            }
            else
            {
                DesiredState = FishMode.Struggling;
                // Keep the species' presentation and its bounded sideways swim while the learner
                // watches the arcs. Early approach cannot skip the lesson or force minimum distance.
                var lead = leader ?? lines.At(0);
                Vector3 away = -lead.PullDirection;
                fightInput.Dt = dt;
                fightInput.Stamina01 = Mathf.Clamp01(state.Stamina / Mathf.Max(1, tuning.initialStamina * power));
                fightInput.Hooks = lines.Count;
                fightInput.Reeling = held;
                fight.Tick(in fightInput);
                state.Behaviour = fight.CurrentPhase;
                Vector3 side = Vector3.Cross(Vector3.up, away).normalized;
                if (Nereid.NereidVessel.Active && side.sqrMagnitude > .01f)
                {
                    StruggleSideways(lead, side, dt * .30f);
                    StruggleFace(away, side, dt);
                }
            }
            return true;
        }
    }
}
