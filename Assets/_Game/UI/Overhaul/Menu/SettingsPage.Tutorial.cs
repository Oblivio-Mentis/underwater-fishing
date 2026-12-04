using TMPro;
using UnityEngine.UI;

namespace Raid.UI
{
    public sealed partial class SettingsPage
    {
        TMP_Text tutorialHeading;
        UiSettingRowView tutorialEnabledRow, tutorialResetRow;
        Button tutorialSwitch, tutorialReset;

        void BindTutorial()
        {
            tutorialHeading = VoiceLabel("ОБУЧЕНИЕ", 22);
            tutorialEnabledRow = VoiceRow(rows[3], "Обучающие подсказки");
            tutorialResetRow = VoiceRow(rows[3], "Прогресс обучения");
            tutorialSwitch = ActionButton(tutorialEnabledRow, () =>
            {
                if (!open || pending || app.HasDialog) return;
                app.Tutorial.EnableHints(!app.Tutorial.HintsEnabled);
                RefreshTutorial();
            });
            tutorialReset = ActionButton(tutorialResetRow, () =>
            {
                if (!open || pending || app.HasDialog) return;
                app.SettingsDialog("Начать обучение заново?", "Освоенные подсказки снова появятся для вашего игрока.",
                    "Сбросить", "Отмена", app.Tutorial.ResetProgress, Focus);
            });
            UiKit.Set(tutorialResetRow.value, "Сбросить…");
        }

        void RefreshTutorial()
        {
            tutorialSwitch.interactable = tutorialReset.interactable = !pending;
            UiKit.Set(tutorialEnabledRow.value, Switch(app.Tutorial.HintsEnabled ? 1 : 0));
        }
    }
}
