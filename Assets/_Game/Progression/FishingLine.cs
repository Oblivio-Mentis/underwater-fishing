using System.Collections.ObjectModel;
using UnityEngine;

namespace Raid
{
    // Preserve attachment order for the landing diver, while enforcing distinct connection owners.
    public abstract class FishingHooks<T> : KeyedCollection<int,T> where T : class
    {
        public T At(int position) => Items[position];

        public bool Attach(T line)
        {
            if (line == null || Count >= 5 || Contains(GetKeyForItem(line))) return false;
            Add(line);
            return true;
        }
    }

    // One server-side spool per confirmed impact. Slack is taken up by the fish swimming out.
    public sealed class FishingLine
    {
        public float PaidOut { get; private set; }
        public float Wound { get; private set; }
        public float WindingTime { get; private set; }

        public FishingLine(float distance) => PaidOut = Mathf.Max(0, distance);

        public bool Loaded(float distance, float slack) => distance + slack >= PaidOut;
        public void Slip(float distance) => PaidOut = Mathf.Max(PaidOut, distance);

        public float Slack(float distance) => Mathf.Max(0, PaidOut - distance);
        public bool EscapingSlack { get; private set; }

        // Separate thresholds prevent animated contacts from retriggering a tug on a taut line.
        public bool ObserveSlack(float distance, float allowance, float approachSpeed, bool released)
        {
            float slack = Slack(distance);
            if (!released) EscapingSlack = false;
            else if (!EscapingSlack && approachSpeed > .02f && slack >= allowance) EscapingSlack = true;
            else if (EscapingSlack && slack <= .015f)
            {
                EscapingSlack = false;
                return true;
            }
            return false;
        }

        public static float ApproachLoad(float inwardSpeed, float reelSpeed) =>
            1f + Mathf.Clamp(inwardSpeed / Mathf.Max(.1f, reelSpeed), 0, 2);

        public void TakeUpApproach(float distance, float inwardTravel)
        {
            PaidOut -= Mathf.Min(Slack(distance), Mathf.Max(0, inwardTravel));
        }

        public void TakeUpSlack(float distance, float speed, float dt)
        {
            if(distance<PaidOut && dt>0 && speed>0)
                PaidOut=Mathf.MoveTowards(PaidOut,Mathf.Max(0,distance),speed*dt);
        }

        public void Wind(float distance, float slack, float speed, float dt)
        {
            if (!Loaded(distance, slack) || dt <= 0 || speed <= 0) return;
            float turn = Mathf.Min(PaidOut, speed * dt);
            PaidOut -= turn;
            Wound += turn;
            WindingTime += dt;
        }

        public bool AtHand(float distance, float reach, float minimumSeconds) =>
            Wound > 0 && WindingTime >= minimumSeconds && PaidOut <= reach && distance <= reach;

        public static bool RequiresSoloTow(bool requiresPartner, bool coordinated) => requiresPartner && !coordinated;
        public static bool CanLandHeavy(bool coordinated, int hookCount) => coordinated && hookCount >= 2;
    }
}
