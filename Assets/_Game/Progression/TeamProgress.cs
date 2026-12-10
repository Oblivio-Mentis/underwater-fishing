using System;
using System.Collections.Generic;

namespace Raid
{
    public enum CatchDestination : byte { Hold, Process, Feed, Selected }

    [Serializable]
    public sealed class CatchItem : UnityEngine.ISerializationCallbackReceiver
    {
        public long id;
        public string species;
        public string[] caughtBy;
        public CatchDestination destination;
        public bool dispatchCommitted;
        public bool dead; // Presentation provenance. Existing saves deserialize live catches by default.
        public bool salvage;
        public int biomass, chitin, offering, cargoSize, depthTier, scrap, electronics;
        public bool IsSalvage => salvage;
        void UnityEngine.ISerializationCallbackReceiver.OnBeforeSerialize() { }
        void UnityEngine.ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (species == "ReefAngler") species = "Defense.Stalker";
        }
        internal MaterialCost SalvageYield => new(0,0,scrap,electronics);
        public static CatchItem Salvage(long id,int tier,int scrap,int electronics) =>
            new CatchItem(id,0,0,0,1,tier,scrap,electronics){salvage=true};
        public CatchItem(long id, int biomass, int chitin, int offering, int cargoSize, int depthTier, int scrap=0, int electronics=0, string species=null)
        { this.id = id; this.biomass = biomass; this.chitin = chitin; this.offering = offering; this.cargoSize = cargoSize; this.depthTier = depthTier; this.scrap=scrap; this.electronics=electronics; this.species=species; }
        public bool IsValid => destination>=CatchDestination.Hold && destination<=CatchDestination.Selected &&
            id>0 && biomass>=0 && chitin>=0 && scrap>=0 && electronics>=0 && offering>=0 && cargoSize>0 && depthTier>0 &&
            (!dispatchCommitted || destination is CatchDestination.Process or CatchDestination.Feed) &&
            (!salvage || string.IsNullOrEmpty(species) && biomass==0 && chitin==0 && offering==0 && destination==CatchDestination.Hold);
        public string processingOperator;
        public CatchItem Copy()
        {
            var copy=PublicCopy();
            copy.processingOperator=processingOperator;
            copy.caughtBy=caughtBy==null?null:(string[])caughtBy.Clone();
            return copy;
        }
        public CatchItem PublicCopy() => new CatchItem(id, biomass, chitin, offering, cargoSize, depthTier,scrap,electronics,species)
            {destination=destination,dispatchCommitted=dispatchCommitted,salvage=salvage,dead=dead};
    }

    [Serializable]
    public struct HungerReport
    {
        public FeedingOutcome outcome;
        public int required, paid;
        public float deficit, mitigation;
        public bool Attack => required>0 && paid<required;
    }

    /// <summary>Host-owned rules. Call from the server thread; serialized fields are save/snapshot data.</summary>
    [Serializable]
    public sealed partial class TeamProgress
    {
        public const int CurrentSchema = 18;
        public const string CurrentRuleset = "manual-coop-2026-12";
        public const int CurrentTutorialVersion = 3;
        public int schemaVersion = CurrentSchema;
        public string rulesetId = CurrentRuleset;
        public int tutorialVersion = CurrentTutorialVersion;
        public ManualFeedingCycle manualCycle = ManualFeedingCycle.New;
        // Populated only in the public snapshot so clients can interpolate the published time.
        public int crewHeldFish;
        public double cycleSampleTime;
        public bool cycleRunning;
        public string tutorialCampaignId = Guid.NewGuid().ToString("N");
        public bool r2Tutorial = true;
        public bool tutorialStockReady, tutorialProcessingReleased, tutorialSecondExitReady, tutorialFed;
        public bool shipOnboardingReleased = true;
        public bool firstFeedingClockStarted, migratedOnboarding;
        public int biomass, chitin, scrap, electronics;
        public long lifetimeCatch;
        public bool goshaMet,goshaTamed;
        public int expeditionDepth = 1;
        // The first location is generated from this. 0 in older saves: a seed is minted on load.
        public int worldSeed;
        public List<string> collectedSeabedSalvage = new List<string>();
        public List<SeabedSalvageSlotState> seabedSalvageSlots = new List<SeabedSalvageSlotState>();
        public int highestDepth => HasTeamLine(SkillLine.DeepVessel) ? 2 : 1;
        public int rationCyclesUntilReady;
        public float hungerRemaining = 300f;
        [UnityEngine.SerializeField] float hungerWindowRoll = .5f;
        [UnityEngine.SerializeField] bool hungerTimingAssigned;
        public List<CatchItem> tank = new List<CatchItem>();
        public List<CatchItem> cargo = new List<CatchItem>();
        public List<long> deliveredIds = new List<long>();
        public HoistPhase hoistPhase;
        public float hoistRemaining;
        public TeamProgress() { }
        public TeamProgress(ProgressionTuning tuning) { manualCycle.SetCrew(1, tuning); }
        public int CargoUsed { get { int used = 0; foreach (CatchItem fish in cargo) used = checked(used + fish.cargoSize); return used; } }

        public int Capacity(ProgressionTuning tuning) => checked(tuning.cargoCapacity + TeamValue(SkillLine.Cage));
        public int ReservoirCapacity(ProgressionTuning tuning=null) =>
            checked((tuning!=null ? tuning.reservoirCapacity : 24) + TeamValue(SkillLine.Reservoir));
        public bool CanVisitDepth(int depth) => depth == 1;

        public float HungerInterval(ProgressionTuning tuning) => Math.Max(1f, tuning.hungerInterval + TeamValue(SkillLine.Satiety));

        public float HungerWindowSeconds(ProgressionTuning tuning) => gameCycleVersion>0 ? dayMaxTime-dayMinTime : HungerInterval(tuning)*UnityEngine.Mathf.Clamp(tuning.hungerWindow,0,.5f);
        public float HungerUntilRisk(ProgressionTuning tuning) =>
            gameCycleVersion>0 ? dayMinTime-dayElapsed : hungerRemaining-HungerWindowSeconds(tuning)*(hungerTimingAssigned?hungerWindowRoll:.5f);
        public float HungerLatest(ProgressionTuning tuning) => gameCycleVersion>0 ? dayMaxTime : HungerInterval(tuning)+HungerWindowSeconds(tuning)*.5f;

        void ScheduleHunger(ProgressionTuning tuning)
        {
            hungerWindowRoll=UnityEngine.Random.value;
            hungerTimingAssigned=true;
            hungerRemaining=HungerLatest(tuning)-HungerWindowSeconds(tuning)*(1-hungerWindowRoll);
        }

        public int StockLossLimit(ProgressionTuning tuning) => Math.Min(Math.Max(0,tuning.maximumStockLossCount),
            (int)Math.Floor(ReservoirCount * Math.Max(0f,Math.Min(1f,tuning.maximumStockLossFraction))));

        public bool LoadCargo(CatchItem item, ProgressionTuning tuning)
        {
            if (rulesetId == CurrentRuleset) return false;
            if (item == null || !item.IsValid || hoistPhase != HoistPhase.Loading || deliveredIds.Contains(item.id) ||
                cargo.Exists(f => f.id == item.id) || (long)CargoUsed + item.cargoSize > Capacity(tuning)) return false;
            cargo.Add(item.Copy());
            return true;
        }

        int CargoFishCount
        {
            get
            {
                int count=0;
                foreach(var item in cargo) if(!item.IsSalvage) count++;
                return count;
            }
        }

        public bool FitsReservoir(ProgressionTuning tuning) =>
            (long)ReservoirCount+HeldRaidStock+CargoFishCount<=ReservoirCapacity(tuning);

        public int HoistFishCount(ProgressionTuning tuning) =>
            Math.Min(CargoFishCount,Math.Max(0,ReservoirCapacity(tuning)-ReservoirCount-HeldRaidStock));

        public bool HasHoistSalvage => cargo.Exists(item=>item.IsSalvage);

        bool CanUnloadSalvage() => HasHoistSalvage && QuoteDelivery(cargo.FindAll(item=>item.IsSalvage),out _,out _);

        public bool BeginHoist(ProgressionTuning tuning)
        {
            if (rulesetId == CurrentRuleset) return false;
            if(hoistPhase!=HoistPhase.Loading || (HoistFishCount(tuning)==0 && !CanUnloadSalvage()))return false;
            hoistPhase=HoistPhase.Raising;
            hoistRemaining=HoistDuration(HoistPhase.Raising,tuning);
            return true;
        }

        MaterialCost UnloadHoist(ProgressionTuning tuning)
        {
            int remaining=HoistFishCount(tuning);
            bool salvage=CanUnloadSalvage();
            var batch=new List<CatchItem>();
            foreach(var item in cargo)
            {
                if(item.IsSalvage)
                {
                    if(salvage)batch.Add(item);
                    continue;
                }
                if(remaining<=0)continue;
                batch.Add(item);
                remaining--;
            }
            if(batch.Count==0)return default;
            if(!TryDeliver(batch,out var yield))
            {
                // Resource limits may change between departure and arrival. The fish still have reserved space.
                batch.RemoveAll(item=>item.IsSalvage);
                if(batch.Count==0 || !TryDeliver(batch,out yield))return default;
            }
            var moved=new HashSet<long>(batch.ConvertAll(item=>item.id));
            cargo.RemoveAll(item=>moved.Contains(item.id));
            return yield;
        }

        public float HoistDuration(HoistPhase phase,ProgressionTuning tuning)
        {
            float interval=phase switch
            {
                HoistPhase.Raising=>tuning.raisingSeconds,
                HoistPhase.Unloading=>tuning.unloadingSeconds,
                HoistPhase.Returning=>tuning.returningSeconds*(1-TeamFactor(SkillLine.Industrial)),
                _=>0
            };
            return Math.Max(.01f, phase == HoistPhase.Returning ? interval : interval/(1+TeamFactor(SkillLine.Winch)));
        }

        public MaterialCost TickHoist(float dt, ProgressionTuning tuning)
        {
            if (rulesetId == CurrentRuleset) return default;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt));
            MaterialCost recovered=default;
            while (hoistPhase != HoistPhase.Loading && dt >= hoistRemaining)
            {
                dt -= hoistRemaining;
                if (hoistPhase == HoistPhase.Raising)
                {
                    hoistPhase = HoistPhase.Unloading;
                    hoistRemaining = HoistDuration(HoistPhase.Unloading,tuning);
                }
                else if (hoistPhase == HoistPhase.Unloading)
                {
                    recovered=UnloadHoist(tuning);
                    hoistPhase = HoistPhase.Returning;
                    hoistRemaining = HoistDuration(HoistPhase.Returning,tuning);
                }
                else { hoistPhase = HoistPhase.Loading; hoistRemaining = 0f; }
            }
            if (hoistPhase != HoistPhase.Loading) hoistRemaining -= dt;
            return recovered;
        }

        /// <summary>Direct delivery for a server-authorized delivery point; cargo uses the timed hoist.</summary>
        public bool Deposit(CatchItem item, ProgressionTuning tuning=null)
        {
            if (rulesetId == CurrentRuleset) return false;
            if (item == null || !item.IsValid || deliveredIds.Contains(item.id) || cargo.Exists(f => f.id == item.id) ||
                (!item.IsSalvage && ReservoirRoom(tuning)==0)) return false;
            return TryDeliver(new[]{item},out _);
        }

        public bool CanCreditCargo() => QuoteDelivery(cargo,out _,out _);

        bool QuoteDelivery(IReadOnlyList<CatchItem> stock,out long total,out MaterialCost salvage)
        {
            total=lifetimeCatch;
            salvage=default;
            foreach(var item in stock)
            {
                long value=(long)item.biomass+item.chitin+item.scrap+item.electronics;
                if(value>long.MaxValue-total)return false;
                total+=value;
                if(!item.IsSalvage)continue;
                if(!salvage.CanAdd(item.SalvageYield))return false;
                salvage=salvage.Add(item.SalvageYield);
            }
            return (salvage.IsEmpty || teamRevision<int.MaxValue) && Treasury.CanAdd(salvage);
        }

        bool TryDeliver(IReadOnlyList<CatchItem> stock,out MaterialCost credited)
        {
            credited=default;
            if(!QuoteDelivery(stock,out long total,out var salvage))return false;
            var balance=Treasury.Add(salvage);
            int revision=salvage.IsEmpty?teamRevision:checked(teamRevision+1);
            foreach(var item in stock)
            {
                deliveredIds.Add(item.id);
                if(!item.IsSalvage) { tank.Add(item.Copy()); InvalidateSelection(); }
            }
            lifetimeCatch=total;
            Treasury=balance;
            teamRevision=revision;
            credited=salvage;
            return true;
        }

        public bool Process(long id) => CreditProcessedCatch(id,null,out _);

        public bool Feed(long id, ProgressionTuning tuning=null)
        {
            int index = tank.FindIndex(item => item.id == id);
            if (index < 0 || tank[index].offering<=0 || InProcessor(id) || processingQueue.Contains(id)) return false;
            int food=FoodValue(tank[index],tuning);
            if(food>int.MaxValue-offeringPoints)return false;
            int next=offeringPoints+food;
            tank.RemoveAt(index);
            offeringPoints = next;
            return true;
        }

        public bool TickHunger(float dt, ProgressionTuning tuning)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) throw new ArgumentOutOfRangeException(nameof(dt));
            hungerRemaining = Math.Max(0f, hungerRemaining - dt);
            return hungerRemaining <= 0f;
        }

        public HungerReport EvaluateHunger(ProgressionTuning tuning, bool scheduleNext = true)
        {
            int required=gameCycleVersion>0 && gamePhase==GameCyclePhase.Feeding ? cycleRequiredFood : RequiredFood(tuning);
            HungerReport report = new HungerReport { required = required, paid = offeringPoints,
                deficit = (float)Math.Max(0,required-offeringPoints) / required,
                outcome = offeringPoints == 0 ? FeedingOutcome.None : offeringPoints < required ? FeedingOutcome.Underfed :
                    offeringPoints == required ? FeedingOutcome.Enough : FeedingOutcome.Overfed };
            bool ready=rationCyclesUntilReady==0;
            if(!ready)rationCyclesUntilReady--;
            if(ready && report.Attack && HasTeamLine(SkillLine.PreparedRation))
            {
                report.mitigation=TeamFactor(SkillLine.PreparedRation);
                rationCyclesUntilReady=2;
            }
            long retained=(long)Math.Max(0,offeringPoints-required)*TeamValue(SkillLine.Carryover)/100;
            offeringPoints=(int)Math.Min((long)Math.Max(0,tuning.maximumFoodCarry)*FoodScale,retained);
            if(scheduleNext)ScheduleHunger(tuning);
            if(feedingCycle<int.MaxValue)feedingCycle++;
            return report;
        }

        public int ApplyStockLoss(ProgressionTuning tuning, float severity = 1f)
        {
            if (float.IsNaN(severity) || float.IsInfinity(severity)) throw new ArgumentOutOfRangeException(nameof(severity));
            float fraction = Math.Max(0f, Math.Min(1f, tuning.maximumStockLossFraction)) * Math.Max(0f, Math.Min(1f, severity));
            var exposed = tank.FindAll(fish => !InProcessor(fish.id) && !InFeedPipe(fish.id));
            int count = Math.Min(Math.Max(0, tuning.maximumStockLossCount), (int)Math.Floor(exposed.Count * fraction));
            for (int i = 0; i < count; i++)
            {
                var fish = exposed[exposed.Count - 1 - i];
                RemoveWaitingAssignment(fish);
                tank.Remove(fish);
            }
            return count;
        }

        public void Validate()
        {
            if (!Guid.TryParseExact(tutorialCampaignId,"N",out _) || firstFeedingClockStarted && !shipOnboardingReleased)
                throw new InvalidOperationException("Invalid ship tutorial state.");
            if (schemaVersion != CurrentSchema || rulesetId != CurrentRuleset || tutorialVersion != CurrentTutorialVersion)
                throw new InvalidOperationException("Unsupported team save rules.");
            manualCycle.Validate();
            if (gamePhase != GameCyclePhase.Day || feedingRoute.active || feedingFish is not { Count: 0 } || offeringPoints != 0 ||
                ongoingDefense != null)
                throw new InvalidOperationException("This campaign contains retired feeding or defense state.");
            if (biomass < 0 || chitin < 0 || scrap < 0 || electronics < 0 || lifetimeCatch < 0 || offeringPoints < 0 ||
                expeditionDepth < 1 || expeditionDepth > highestDepth || rationCyclesUntilReady < 0 || rationCyclesUntilReady > 2 ||
                !Enum.IsDefined(typeof(HoistPhase), hoistPhase) ||
                float.IsNaN(hoistRemaining) || float.IsInfinity(hoistRemaining) || hoistRemaining < 0 ||
                float.IsNaN(hungerRemaining) || float.IsInfinity(hungerRemaining) || hungerRemaining < 0 ||
                !float.IsFinite(hungerWindowRoll) || hungerWindowRoll<0 || hungerWindowRoll>1 ||
                tank == null || cargo == null || deliveredIds == null)
                throw new InvalidOperationException("Invalid team progress data.");
            ValidateSkills();
            ValidateReservoirSelection();
            ValidateTechnologies();
            ValidateTechRigs();
            ValidateTechInventory();
            ValidateCatchSources();
            ValidateGoshaDen();
            ValidateSeabedSalvage();
            HashSet<long> delivered = new HashSet<long>();
            foreach (long id in deliveredIds) if (id <= 0 || !delivered.Add(id)) throw new InvalidOperationException("Invalid delivery ledger.");
            HashSet<long> stock = new HashSet<long>();
            foreach (CatchItem item in tank)
                if (item == null || !item.IsValid || item.IsSalvage || !delivered.Contains(item.id) || !stock.Add(item.id))
                    throw new InvalidOperationException("Invalid tank contents.");
            ValidateProcessing();
            ValidateDefense(stock,delivered);
            foreach (CatchItem item in cargo)
                if (item == null || !item.IsValid || delivered.Contains(item.id) || !stock.Add(item.id))
                    throw new InvalidOperationException("Invalid cargo contents.");
        }
    }
}
