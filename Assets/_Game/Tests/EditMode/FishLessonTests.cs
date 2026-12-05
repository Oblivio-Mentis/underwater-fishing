using NUnit.Framework;

namespace Raid.Tests
{
    public sealed class FishLessonTests
    {
        FishLesson lesson;
        [SetUp] public void Prepare() => lesson = new FishLesson(new FishLessonTiming(), 4);
        void Frames(int count, bool held = true, bool released = false)
        {
            for (int i = 0; i < count; ++i) lesson.Tick(.02f, held, released);
        }
        void ToYellow()
        {
            Frames(250);
            Assert.AreEqual(FishLessonStage.EnterYellow, lesson.Stage);
            for (int i = 0; i < 80 && lesson.Stage != FishLessonStage.YellowWarning; ++i) Frames(1);
            Assert.AreEqual(FishLessonStage.YellowWarning, lesson.Stage);
        }

        [Test] public void GreenCountsOnlyActiveHoldAndAnEarlyReleaseDoesNotAnswerYellow()
        {
            Frames(200);
            float load = lesson.Load;
            Frames(300, false, true);
            Assert.Less(lesson.Load, load);
            Frames(49);
            Assert.AreEqual(FishLessonStage.GreenIntro, lesson.Stage);
            Frames(1);
            Frames(24);
            load = lesson.Load;
            Frames(10, false, true);
            Assert.AreEqual(FishLessonStage.EnterYellow, lesson.Stage);
            Assert.Less(lesson.Load, load);
            while (lesson.Stage == FishLessonStage.EnterYellow) Frames(1);
            Frames(149, true);
            Assert.AreEqual(FishLessonStage.YellowWarning, lesson.Stage);
            Assert.Less(lesson.Load, FishLesson.Danger);
        }

        [Test] public void FailureHasFullYellowAndIrreversibleRedIntervals()
        {
            ToYellow();
            Frames(149);
            Assert.AreEqual(FishLessonStage.YellowWarning, lesson.Stage);
            Frames(1);
            Assert.AreEqual(FishLessonStage.RedFailure, lesson.Stage);
            Assert.AreEqual(FishLesson.Danger, lesson.Load);
            Frames(49, false, true);
            Assert.IsFalse(lesson.Failed);
            Frames(1);
            Assert.IsTrue(lesson.Failed);
        }

        [Test] public void ReleaseDuringYellowResumesAfterARepressAndStaminaWaitsForHolding()
        {
            ToYellow();
            Frames(148);
            Frames(1, true, true);
            Assert.AreEqual(FishLessonStage.ReturnGreen, lesson.Stage);
            while (lesson.Stage == FishLessonStage.ReturnGreen) Frames(1);
            Frames(149);
            Frames(100, false);
            Assert.AreEqual(FishLessonStage.GreenResume, lesson.Stage);
            Frames(1);
            Frames(100);
            Assert.AreEqual(2, lesson.Stamina, .001f);
            Frames(99, false);
            Assert.AreEqual(2, lesson.Stamina, .001f);
            Frames(100);
            Assert.AreEqual(FishLessonStage.Reeling, lesson.Stage);
            Assert.Zero(lesson.Stamina);
        }
    }
}
