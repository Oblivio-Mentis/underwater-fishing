namespace Raid.UI
{
    public sealed partial class TutorialDirector
    {
        TutorialHint AttackerHint(string id, string message, ThreatDirector.AttackerSnapshot actor, bool timed = false, float seconds = 0)
        {
            if (Ctx.Threats.TryDefenseSurface(actor.id, out var body)) return Aim(id, message, body, timed, seconds);
            return Point(id, message, actor.position, timed, seconds);
        }

    }
}
