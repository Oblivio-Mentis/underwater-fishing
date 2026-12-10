namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        void ResetPipeCamera()
        {
            if (owner && owner.TutorialControlsLook) owner.TutorialControlsLook = false;
        }

        void OnDisable()
        {
            HideTutorial();
            profile?.Flush();
        }
    }
}
