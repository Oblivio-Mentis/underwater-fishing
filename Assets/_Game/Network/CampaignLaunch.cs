namespace Raid
{
    // One explicit Steam host attempt. RaidWorld retains this instance through its stop callback.
    internal sealed class CampaignLaunch
    {
        readonly CampaignSave confirmed;
        readonly CampaignSave.Replacement replacement;
        internal string Path => confirmed.Path;
        internal TeamProgress Progress { get; }
        internal bool IsNew => replacement != null;
        internal bool Committed { get; private set; }

        internal CampaignLaunch(CampaignSave confirmed, bool startNew, ProgressionTuning tuning)
        {
            this.confirmed = confirmed;
            if (startNew)
            {
                replacement = confirmed.PrepareNew(tuning);
                Progress = new TeamProgress(tuning);
            }
            else Progress = confirmed.LoadConfirmed(tuning);
        }

        internal void Commit(ProgressionTuning tuning)
        {
            if (IsNew) replacement.Commit(Progress);
            else confirmed.LoadConfirmed(tuning);
            Committed = true;
        }
    }
}
