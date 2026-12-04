using System;
using System.Collections.Generic;

namespace Raid
{
    public enum RepelledThreat : byte { None, Rammer, LatchedRemora }

    [Serializable]
    public sealed class DefenseRecord
    {
        public int seed, budget, spent, lost, lossLimit, appetite;
        public float deficit, mitigation, integrity;
        public bool breached, resolutionComplete, provoked;
        public int remainingCarriers;
        public List<long> rescuedIds=new();
        public int Recovered => rescuedIds.Count;
        public int UnclaimedFish => lossLimit-lost-Recovered-inTransit.Count;
        public int initialStock;
        public bool initialStockValid;
        public RepelledThreat repelled;
        public float defendedBearing;
        public List<CatchItem> inTransit=new();
    }

    public sealed partial class TeamProgress
    {
        public int feedingCycle;
        public int cumulativeRaidLoss;
        public DefenseRecord ongoingDefense;

        internal int FeedingBase(ProgressionTuning tuning) =>
            checked(Math.Max(1,tuning.foodRequired+(highestDepth-1)*tuning.foodPerDepth)*FoodScale);

        internal int GrowingFood(ProgressionTuning tuning)
        {
            double initial = FeedingBase(tuning) / FoodScale;
            double growth = Math.Max(1, tuning.foodGrowthPerCycle);
            double cycles = tuning.foodGrowthCurve is {length:>0}
                ? Math.Max(0,tuning.foodGrowthCurve.Evaluate(feedingCycle)) : feedingCycle;
            double cap = Math.Min(int.MaxValue / FoodScale, Math.Max(initial, tuning.foodHardCap));
            double units = initial + cycles + (growth - 1) * cycles * (cycles - 1) / 2;
            return (int)Math.Min(cap, double.IsNaN(units) ? initial : units) * FoodScale;
        }

        internal int HeldRaidStock=>ongoingDefense?.inTransit?.Count??0;

        internal void ValidateDefense(HashSet<long> stock, HashSet<long> delivered)
        {
            if(feedingCycle<0 || cumulativeRaidLoss<0)throw new InvalidOperationException("Invalid feeding cycle.");
            var raid=ongoingDefense;
            if(raid==null)return;
            raid.rescuedIds??=new(); // Older checkpoints only tracked confirmed escapes.
            if(raid.seed==0 || raid.budget<=0 || raid.spent<0 || raid.spent>raid.budget || raid.appetite<=0 ||
                raid.lossLimit<0 || raid.lost<0 || raid.lost>raid.lossLimit || !float.IsFinite(raid.deficit) ||
                raid.deficit<=0 || raid.deficit>1 || !float.IsFinite(raid.mitigation) || raid.mitigation<0 || raid.mitigation>1 ||
                !float.IsFinite(raid.integrity) || raid.integrity<0 ||
                raid.remainingCarriers<0 || raid.remainingCarriers>32 || raid.initialStock<0 || raid.inTransit==null || (long)raid.inTransit.Count+raid.lost+raid.Recovered>raid.lossLimit ||
                (byte)raid.repelled>(byte)RepelledThreat.LatchedRemora || !float.IsFinite(raid.defendedBearing))
                throw new InvalidOperationException("Invalid raid checkpoint.");
            var rescued=new HashSet<long>();
            foreach(long id in raid.rescuedIds)
                if(!delivered.Contains(id) || !rescued.Add(id))throw new InvalidOperationException("Invalid recovered catch.");
            foreach(var item in raid.inTransit)
                if(item==null || !item.IsValid || item.dispatchCommitted || item.IsSalvage || rescued.Contains(item.id) || !delivered.Contains(item.id) || !stock.Add(item.id))
                    throw new InvalidOperationException("Invalid stolen catch checkpoint.");
        }
    }
}
