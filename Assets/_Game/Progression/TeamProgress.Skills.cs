using System;
using System.Collections.Generic;
using System.Globalization;

namespace Raid
{
    [Serializable]
    public sealed class PlayerProgress
    {
        public List<PocketCatch> carriedCatch = new();
        public List<string> lastCatchRequests = new();
        public long catchRevision;
        public StarterClaim starter;
        public string key;
        public List<string> tutorialSteps = new();
        public bool optionalTutorial = true;
        public bool ShipIntroCompleted => tutorialSteps != null && tutorialSteps.Contains("tour.hud");
        public bool FirstFishingCycleComplete => tutorialSteps != null && tutorialSteps.Contains("practice.exit") &&
            tutorialSteps.Contains(TutorialMilestones.Landing) && tutorialSteps.Contains(TutorialMilestones.Processed);
        public List<SkillId> skills = new();
        public int revision;
        // Exact identities allow two crew members to preview the same catch independently.
        // Only a successful physical dispatch reserves it in the shared queue.
        public List<long> reservoirDraft = new();
        public int draftRevision;
        public List<long> firstDiveCatchIds = new();
        public List<long> firstDiveDeliveredIds = new();
        public List<int> rackClaims = new();

        public bool RecordFirstDiveCatch(long id)
        {
            if (id <= 0 || tutorialSteps.Contains("practice.delivery2")) return false;
            firstDiveCatchIds ??= new List<long>();
            if (firstDiveCatchIds.Contains(id)) return false;
            firstDiveCatchIds.Add(id);
            if (firstDiveCatchIds.Count <= 2) tutorialSteps.Add(firstDiveCatchIds.Count == 1 ? "practice.catch1" : "practice.catch2");
            return true;
        }

        public bool RecordFirstDiveDelivery(long id)
        {
            if (firstDiveCatchIds == null || !firstDiveCatchIds.Contains(id)) return false;
            firstDiveDeliveredIds ??= new List<long>();
            if (firstDiveDeliveredIds.Count >= 2 || firstDiveDeliveredIds.Contains(id)) return false;
            firstDiveDeliveredIds.Add(id);
            tutorialSteps.Add(firstDiveDeliveredIds.Count == 1 ? "practice.delivery1" : "practice.delivery2");
            return true;
        }

        public bool SaveDraft(List<long> next, Func<bool> persist, Action restoreStock = null)
        {
            var previous = reservoirDraft;
            int revision = draftRevision;
            reservoirDraft = next;
            draftRevision = revision == int.MaxValue ? 0 : revision + 1;
            bool saved = false;
            try { return saved = persist(); }
            finally
            {
                if (!saved)
                {
                    reservoirDraft = previous;
                    draftRevision = revision;
                    restoreStock?.Invoke();
                }
            }
        }

        public TechSlot[] pocketStacks=new TechSlot[TechSlot.PocketCount];
        public int OccupiedPocketExtent
        {
            get
            {
                if(pocketStacks==null)return 0;
                for(int i=pocketStacks.Length-1;i>=0;i--)
                    if(pocketStacks[i].count>0)return i+1;
                return 0;
            }
        }
    }

    public sealed partial class TeamProgress
    {
        public List<PlayerProgress> players = new();
        // Keep the landing separate from the confirmed hoist arrival. A stocked cage can still
        // come back containing the same fish when the tank is full.
        public List<long> secondDiveCatchIds = new(), secondDiveDeliveredIds = new();

        public bool HasFirstDiveDelivery(PlayerProgress player)
        {
            if (player.firstDiveDeliveredIds == null || player.firstDiveCatchIds == null) return false;
            long first = 0;
            foreach (long id in player.firstDiveDeliveredIds)
            {
                if (id <= 0 || !player.firstDiveCatchIds.Contains(id) || !deliveredIds.Contains(id)) continue;
                if (first == 0) first = id;
                else if (id != first) return true;
            }
            return false;
        }

        public void RestoreFirstDiveCatchHistory()
        {
            foreach (var owner in players)
            {
                if (owner?.firstDiveCatchIds == null) continue;
                foreach (long id in owner.firstDiveCatchIds)
                    if (id > 0 && deliveredIds.Contains(id) && !players.Exists(other =>
                        other != owner && other?.firstDiveCatchIds?.Contains(id) == true))
                        owner.RecordFirstDiveDelivery(id);
            }

            void Restore(CatchItem fish, bool received)
            {
                if (fish == null || fish.IsSalvage || fish.caughtBy == null || fish.caughtBy.Length != 1) return;
                var owner = Player(fish.caughtBy[0]);
                if (owner == null) return;
                owner.RecordFirstDiveCatch(fish.id);
                if (received) owner.RecordFirstDiveDelivery(fish.id);
            }
            foreach (var fish in cargo) Restore(fish, false);
            foreach (var fish in tank) Restore(fish, deliveredIds.Contains(fish.id));
        }

        public bool IsSecondDiveCatch(long id) => secondDiveDeliveredIds?.Contains(id) == true;

        public long SecondDiveFood(ProgressionTuning tuning)
        {
            if (!firstFeedingClockStarted || secondDiveDeliveredIds == null || secondDiveDeliveredIds.Count == 0) return 0;
            long available = 0;
            foreach (var fish in tank)
                if (fish != null && !fish.IsSalvage && !fish.dispatchCommitted && fish.offering > 0 && IsSecondDiveCatch(fish.id))
                    available += FoodValue(fish, tuning);
            return available;
        }

        public bool SecondDiveFoodReady(ProgressionTuning tuning) =>
            firstFeedingClockStarted && SecondDiveFood(tuning) >= CurrentFoodRequirement(tuning);

        public List<SkillId> teamSkills = new();
        public int teamRevision;
        public MaterialCost processingRemainder;
        public const int FoodScale = 100;
        public int offeringPoints;
        public int offering { get => offeringPoints / FoodScale; set => offeringPoints = checked(value * FoodScale); }

        public static string FoodText(long points) =>
            (points / (decimal)FoodScale).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU"));

        public int RequiredFood(ProgressionTuning tuning) => GrowingFood(tuning);

        public int TeamRank(SkillLine line) => SkillTreeDefinition.Rank(teamSkills,line);
        public int TeamValue(SkillLine line) => SkillTreeDefinition.Value(teamSkills,line);
        public int ProcessingSeconds => TeamValue(SkillLine.ProcessingSpeed);
        public int WorkingProcessorLanes => TeamValue(SkillLine.ProcessorRepair);
        public float TeamFactor(SkillLine line) => TeamValue(line)*.01f;
        public bool HasTeamLine(SkillLine line) => TeamRank(line)>0;

        public int FoodValue(CatchItem item, ProgressionTuning tuning)
        {
            return FoodValue(item.offering);
        }
        public int FoodValue(int baseOffering)
        {
            return checked(baseOffering*(FoodScale+TeamValue(SkillLine.Nutrition)));
        }

        public MaterialCost ProcessPreview(CatchItem item, ProgressionTuning tuning) =>
            ProcessPreview(new MaterialCost(item.biomass, item.chitin, item.scrap, item.electronics),
                item.IsSalvage ? 1 : FishProcessingMultiplier);

        const int FishProcessingMultiplier = 2;

        long ProcessingPoints(int units, SkillLine resource, int multiplier) =>
            (long)units * multiplier * (100 + TeamValue(SkillLine.Separator) + TeamValue(resource));

        public MaterialCost ProcessPreview(MaterialCost materials, int multiplier = 1)
        {
            checked
            {
                return new MaterialCost((int)ProcessingPoints(materials.biomass, SkillLine.Biomass, multiplier),
                    (int)ProcessingPoints(materials.chitin, SkillLine.Chitin, multiplier),
                    (int)ProcessingPoints(materials.scrap, SkillLine.Scrap, multiplier),
                    (int)ProcessingPoints(materials.electronics, SkillLine.Electronics, multiplier));
            }
        }

        bool TryQuoteFishBatch(MaterialCost raw, out MaterialCost payout, out MaterialCost remainder)
        {
            long b = ProcessingPoints(raw.biomass, SkillLine.Biomass, FishProcessingMultiplier) + processingRemainder.biomass;
            long c = ProcessingPoints(raw.chitin, SkillLine.Chitin, FishProcessingMultiplier) + processingRemainder.chitin;
            long s = ProcessingPoints(raw.scrap, SkillLine.Scrap, FishProcessingMultiplier) + processingRemainder.scrap;
            long e = ProcessingPoints(raw.electronics, SkillLine.Electronics, FishProcessingMultiplier) + processingRemainder.electronics;
            remainder = new MaterialCost((int)(b % 100), (int)(c % 100), (int)(s % 100), (int)(e % 100));
            payout = default;
            if (Math.Max(Math.Max(b, c), Math.Max(s, e)) / 100 > int.MaxValue) return false;
            payout = new MaterialCost((int)(b / 100), (int)(c / 100), (int)(s / 100), (int)(e / 100));
            return Treasury.CanAdd(payout);
        }

        public MaterialCost Treasury
        {
            get => new(biomass,chitin,scrap,electronics);
            set { biomass=value.biomass; chitin=value.chitin; scrap=value.scrap; electronics=value.electronics; }
        }

        public MaterialCost Spendable(PlayerProgress profile, bool personal)
        {
            int own = personal && profile != null && !profile.starter.purchaseDone ? profile.starter.reserveAmount : 0;
            return new MaterialCost(Math.Max(0, biomass - totalReserved + own), chitin, scrap, electronics);
        }

        public PlayerProgress Player(string key) =>
            string.IsNullOrEmpty(key) ? null : players.Find(player => player.key == key);

        public PlayerProgress RegisterPlayer(string key)
        {
            var record=Player(key);
            if(record!=null)return record;
            record=new PlayerProgress { key=key };
            players.Add(record);
            return record;
        }

        public TeamProgress PublicView()
        {
            var projection=(TeamProgress)MemberwiseClone();
            projection.processingQueue=new List<long>(processingQueue);
            projection.feedingFish=new List<long>(feedingFish);
            projection.processorLanes=(ProcessorLaneState[])processorLanes.Clone();
            projection.players=new List<PlayerProgress>();
            projection.looseCatches = new List<LooseCatch>();
            projection.ongoingDefense=null;
            projection.rigs=rigs.ConvertAll(r=>r.PublicCopy());
            projection.goshaDen=new List<GoshaJunkKind>(goshaDen);
            projection.collectedSeabedSalvage=new List<string>(collectedSeabedSalvage);
            projection.seabedSalvageSlots=new List<SeabedSalvageSlotState>();
            projection.tank=tank.ConvertAll(item=>item.PublicCopy());
            projection.cargo=cargo.ConvertAll(item=>item.PublicCopy());
            projection.reservoirSelection=reservoirSelection.ConvertAll(item=>new ReservoirSpeciesSelection{species=item.species,count=item.count});
            projection.feedingTimer=null;
            projection.lastFeedingPercent = -1;
            if (feedingHistory != null && feedingHistory.Count > 0)
            {
                var last = feedingHistory[feedingHistory.Count - 1];
                projection.lastFeedingPercent = (int)Math.Min(100L, 100L * last.actualFed / Math.Max(1, last.requiredFood));
            }
            projection.feedingHistory=null;
            projection.cycleFoodPeak=projection.cycleDivertedFood=0;
            projection.availableFoodBeforeFeeding=projection.reservoirFoodBeforeFeeding=0;
            projection.hungerRemaining=0;
            return projection;
        }

        public bool TryPurchase(PlayerProgress buyer, SkillId id, int treasuryRevision, int personalRevision,
            ProgressionTuning tuning, Func<bool> persist, out string reason, int giftSlot = -1)
        {
            if (buyer == null || buyer.starter.offline || Player(buyer.key) != buyer) { reason = "Профиль не подключён"; return false; }
            return CommitPerk(buyer, SkillTreeDefinition.Get(id), treasuryRevision, personalRevision, tuning, persist, out reason, giftSlot);
        }

        public bool CanPurchasePerk(PlayerProgress buyer, SkillNode perk, out string reason)
        {
            if(perk==null || (!perk.Team && buyer==null)){reason="Улучшение недоступно";return false;}
            if (!string.IsNullOrEmpty(perk.Definition.blocker)) { reason=perk.Definition.blocker; return false; }
            var id=perk.Id;
            var owned=perk.Team ? teamSkills : buyer.skills;
            if(owned.Contains(id)){reason="Уже приобретено";return false;}
            if(!SkillTreeDefinition.IsAvailable(id,owned)){reason="Сначала приобретите связанное улучшение";return false;}
            if(!Spendable(buyer,!perk.Team).Covers(perk.Cost)){reason="Не хватает материалов";return false;}
            if(teamRevision==int.MaxValue || buyer?.revision==int.MaxValue){reason="Достигнут предел ревизий";return false;}

            reason = null;
            return true;
        }

        bool CommitPerk(PlayerProgress buyer, SkillNode perk, int treasuryRevision, int personalRevision,
            ProgressionTuning tuning, Func<bool> persist, out string reason, int giftSlot = -1)
        {
            if (!CanPurchasePerk(buyer, perk, out reason)) return false;
            if (treasuryRevision != teamRevision || buyer != null && personalRevision != buyer.revision)
            { reason = "Баланс обновился. Повторите покупку"; return false; }
            var id = perk.Id;
            var owned = perk.Team ? teamSkills : buyer.skills;
            var before=Treasury;
            string gift = perk.Definition.IsUnlock ? perk.Definition.item : null;
            int previousSerial = lastRigSerial;
            TechRig issued = null;
            var oldSlot = default(TechSlot);
            if (gift != null && lastRigSerial == int.MaxValue)
            { reason = "Нет места для оборудования"; return false; }
            bool first = !perk.Team && !buyer.starter.purchaseDone;
            bool addMilestone = first && !buyer.tutorialSteps.Contains(TutorialMilestones.PersonalUpgrade);
            var priorStarter = buyer?.starter ?? default;
            bool quotaWasUnlocked = manualCycle.firstQuotaUnlocked;
            int priorReserved = totalReserved;
            bool fits = false, committed = false;
            try
            {
                if (buyer != null)
                {
                    buyer.starter.boughtUpgrade = true;
                    manualCycle.firstQuotaUnlocked = true;
                }
                if (!perk.Team)
                {
                    totalReserved -= buyer.starter.reserveAmount;
                    buyer.starter.reserveAmount = 0;
                    buyer.starter.pendingClaim = false;
                    buyer.starter.purchaseDone = true;
                }
                owned.Add(id);
                Treasury=before.Subtract(perk.Cost);
                teamRevision++;
                fits = gift != null && buyer != null && CanFitTechInSlot(buyer,gift,giftSlot,out _);
                if (gift != null)
                {
                    if (!fits || gift != "charge")
                    {
                        issued = AddRig(gift,UnityEngine.Vector3.zero,-1);
                        issued.mode = fits ? "stored" : "pending";
                        if (!fits && buyer != null)
                        {
                            issued.personalPending = true;
                            (buyer.rackClaims ??= new List<int>()).Add(issued.serial);
                        }
                    }
                    if (fits)
                    {
                        oldSlot = buyer.pocketStacks[giftSlot];
                        buyer.pocketStacks[giftSlot] = new TechSlot { kind=gift, count=oldSlot.count+1, serial=issued?.serial ?? 0 };
                    }
                }
                if (addMilestone) buyer.tutorialSteps.Add(TutorialMilestones.PersonalUpgrade);
                if (!perk.Team || fits || issued?.personalPending == true) buyer.revision++;
                committed = persist == null || persist();
            }
            finally
            {
                if (!committed)
                {
                    owned.Remove(id);
                    manualCycle.firstQuotaUnlocked = quotaWasUnlocked;
                    totalReserved = priorReserved;
                    if (buyer != null) buyer.starter = priorStarter;
                    Treasury=before;
                    teamRevision=treasuryRevision;
                    if (buyer != null) buyer.revision=personalRevision;
                    if (addMilestone) buyer.tutorialSteps.Remove(TutorialMilestones.PersonalUpgrade);
                    if (fits) buyer.pocketStacks[giftSlot] = oldSlot;
                    if (issued != null) { buyer?.rackClaims?.Remove(issued.serial); rigs.Remove(issued); lastRigSerial = previousSerial; }
                }
            }
            if (!committed) { reason="Ошибка записи. Материалы остались в казне"; return false; }
            reason = gift != null && !fits ? "Освободите слот — заберите " + perk.Name.ToLowerInvariant() :
                first ? perk.Name + ". Ресурсы общие на весь экипаж" : perk.Name;
            return true;
        }

        bool QuoteProcessedCatch(CatchItem fish, ProgressionTuning tuning, out MaterialCost total, out MaterialCost remainder)
        {
            total = remainder = default;
            if (rulesetId == CurrentRuleset || fish == null || teamRevision == int.MaxValue) return false;
            try
            {
                var points = ProcessPreview(fish, tuning);
                int b = checked(points.biomass + processingRemainder.biomass);
                int c = checked(points.chitin + processingRemainder.chitin);
                int s = checked(points.scrap + processingRemainder.scrap);
                int e = checked(points.electronics + processingRemainder.electronics);
                total = new MaterialCost(b / 100, c / 100, s / 100, e / 100);
                remainder = new MaterialCost(b % 100, c % 100, s % 100, e % 100);
                return Treasury.CanAdd(total);
            }
            catch (OverflowException) { return false; }
        }

        public bool CanCreditProcessedCatch(CatchItem fish, ProgressionTuning tuning) =>
            QuoteProcessedCatch(fish, tuning, out _, out _);

        public bool CreditProcessedCatch(long id, ProgressionTuning tuning, out MaterialCost yield)
        {
            yield = default;
            int index = tank.FindIndex(item => item.id == id);
            if (index < 0) return false;
            var fish = tank[index];
            bool atProcessor = InProcessor(id);
            if (fish.dispatchCommitted && !Array.Exists(processorLanes, lane =>
                lane.fishId == id && lane.stage == ProcessorStage.Ready)) return false;
            if (!QuoteProcessedCatch(fish, tuning, out var total, out var remainder)) return false;
            if (!atProcessor)
            {
                ObserveFoodOpportunity(ReservoirFood(tuning) + offeringPoints);
                RecordFoodDiversion(FoodValue(fish,tuning));
            }
            Treasury = Treasury.Add(total);
            teamRevision++;
            processingRemainder = remainder;
            tank.RemoveAt(index);
            manualCycle.RecordProcessed(fish);
            yield = total;
            return true;
        }

        void ValidateSkills()
        {
            if(teamRevision<0 || players==null || teamSkills==null ||
                !processingRemainder.IsValid || processingRemainder.biomass>=100 || processingRemainder.chitin>=100 ||
                processingRemainder.scrap>=100 || processingRemainder.electronics>=100)
                throw new InvalidOperationException("Invalid skill save.");
            ValidateNodes(teamSkills,true);
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var player in players)
            {
                if(player==null || string.IsNullOrEmpty(player.key) || !keys.Add(player.key) ||
                    player.revision<0 || player.skills==null)
                    throw new InvalidOperationException("Invalid player progress.");
                ValidateNodes(player.skills,false);
            }
        }

        static void ValidateNodes(List<SkillId> nodes, bool team)
        {
            var unique=new HashSet<SkillId>();
            foreach(var id in nodes)
            {
                var node=SkillTreeDefinition.Get(id);
                if(node==null || node.Team!=team || !string.IsNullOrEmpty(node.Definition.blocker) || !unique.Add(id))
                    throw new InvalidOperationException("Invalid or duplicated skill.");
            }
            foreach(var id in unique)
                foreach(var prerequisite in SkillTreeDefinition.Dependencies(id))
                    if(!unique.Contains(prerequisite))throw new InvalidOperationException("Missing prerequisite in save.");
        }
    }
}
