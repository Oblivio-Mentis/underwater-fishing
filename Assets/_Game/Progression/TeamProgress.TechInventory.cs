using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    [Serializable]
    public struct TechSlot
    {
        public const int FirstPocket = 1; // Zero-based hotbar index immediately after the harpoon.
        public const int BasePocketCount = 4;
        public const int PocketCount = 9;
        public int serial;
        public string kind;
        public int count;
    }

    public sealed partial class TeamProgress
    {
        public const string TechnologyNotResearched = "Неизученная технология";

        public int TechStackLimit(string kind)
        {
            var definition=TechCatalog.Find(kind);
            return definition == null ? 0 : 1;
        }

        public int TechUnitCapacity(string kind)
        {
            var definition=TechCatalog.Find(kind);
            return definition==null?0:Mathf.Max(1,Mathf.RoundToInt(definition.capacity*TechValue(kind,"capacity",1)));
        }

        bool InventoryPocket(PlayerProgress profile,int index,out string reason)
        {
            if(profile==null || profile.starter.offline || Player(profile.key)!=profile){reason="Профиль не подключён";return false;}
            if(index<0 || index>=TechSlot.PocketCount || profile.pocketStacks?.Length!=TechSlot.PocketCount)
            {reason="Выберите обычный карман";return false;}
            if(profile.revision==int.MaxValue){reason="Достигнут предел ревизий";return false;}
            reason=null;return true;
        }

        bool CanFitTechInSlot(PlayerProgress profile, string kind, int slot, out string reason)
        {
            if(!InventoryPocket(profile,slot,out reason))return false;
            int capacity = Math.Max(TechSlot.BasePocketCount + SkillTreeDefinition.Value(profile.skills,SkillLine.Pockets),
                profile.OccupiedPocketExtent);
            if (slot >= capacity) { reason="Карман недоступен"; return false; }
            int limit=TechStackLimit(kind);
            if(limit==0 || TechRank(kind,"unlock")==0){reason=TechnologyNotResearched;return false;}
            var current=profile.pocketStacks[slot];
            if(profile.carriedCatch.Exists(row => !row.heavy && row.slot == slot + TechSlot.FirstPocket) || current.count>0 && current.kind!=kind){reason="В выбранном кармане уже есть другой предмет";return false;}
            if(current.count>=limit){reason="Карман занят";return false;}
            return true;
        }

        public bool CanTakeTechFromRack(PlayerProgress profile, string kind, int slot, out string reason)
        {
            if (!SkillTreeDefinition.ActiveDevice(kind)) { reason=TechnologyNotResearched; return false; }
            if (!CanFitTechInSlot(profile,kind,slot,out reason)) return false;
            if (teamRevision == int.MaxValue) { reason="Достигнут предел ревизий"; return false; }
            if (FindRackClaim(profile,kind,null) != null) return true;
            if (lastRigSerial == int.MaxValue) { reason="Закончились идентификаторы оборудования"; return false; }
            if (kind == "charge" && Spendable(null,false).biomass < SkillTreeDefinition.ChargePrice)
            { reason="Не хватает свободной биомассы"; return false; }
            return true;
        }

        public TechRig FindRackClaim(PlayerProgress profile, string kind, Predicate<int> inFlight)
        {
            foreach (var rig in rigs)
                if (rig.kind == kind && rig.mode == "pending" && (inFlight == null || !inFlight(rig.serial)) &&
                    (!rig.personalPending || profile?.rackClaims?.Contains(rig.serial) == true)) return rig;
            return null;
        }

        // A paid serial survives disconnection or a missed delivery. The parcel only reserves the pocket.
        public bool ReserveRackItem(PlayerProgress profile, string kind, int slot, Predicate<int> inFlight,
            Func<bool> persist, out int serial, out string reason)
        {
            serial = 0;
            if (!CanTakeTechFromRack(profile,kind,slot,out reason)) return false;
            var rig = FindRackClaim(profile,kind,inFlight);
            bool create = rig == null;
            int price = create && kind == "charge" ? SkillTreeDefinition.ChargePrice : 0;
            if (Spendable(null,false).biomass < price || create && lastRigSerial == int.MaxValue)
            { reason = "Заказ недоступен"; return false; }
            var claims = profile.rackClaims ??= new List<int>();
            int oldSerial = lastRigSerial;
            if (create)
            {
                rig = AddRig(kind,Vector3.zero,-1);
                rig.mode = "pending";
            }
            bool personal = rig.personalPending;
            if (!personal) claims.Add(rig.serial);
            rig.personalPending = true;
            biomass -= price;
            profile.revision++; teamRevision++;
            bool saved = false;
            try
            {
                if (!(saved = persist == null || persist())) { reason = "Не удалось записать заказ"; return false; }
                serial = rig.serial;
                return true;
            }
            finally
            {
                if (!saved)
                {
                    if (!personal) claims.Remove(rig.serial);
                    rig.personalPending = personal;
                    if (create) { rigs.Remove(rig); lastRigSerial = oldSerial; }
                    biomass += price;
                    profile.revision--; teamRevision--;
                }
            }
        }

        // Persist the private inventory change and any caller's staged world mutation as one team snapshot.
        static bool ChangePocketStack(PlayerProgress profile,int index,string kind,int delta,Func<bool> persist,int serial=0)
        {
            var before=profile.pocketStacks[index];
            int revision=profile.revision;
            int count=checked(before.count+delta);
            profile.pocketStacks[index]=count==0?default:new TechSlot{kind=kind,count=count,serial=serial};
            profile.revision++;
            bool committed=false;
            try{return committed=persist==null || persist();}
            finally
            {
                if(!committed){profile.pocketStacks[index]=before;profile.revision=revision;}
            }
        }

        public bool TakeTechFromRack(PlayerProgress profile,string kind,int preferredSlot,Func<bool> persist,out string reason)
        {
            if (!CanTakeTechFromRack(profile,kind,preferredSlot,out reason)) return false;
            var claim = FindRackClaim(profile,kind,null);
            return ReceiveRackItem(profile,kind,preferredSlot,claim?.serial ?? 0,persist,out reason);
        }

        public bool ReceiveRackItem(PlayerProgress profile,string kind,int slot,int serial,Func<bool> persist,out string reason)
        {
            if (!CanTakeTechFromRack(profile,kind,slot,out reason)) return false;
            var rig = serial > 0 ? rigs.Find(r => r.serial == serial) : null;
            if (serial > 0 && (rig == null || rig.kind != kind || rig.mode != "pending" ||
                rig.personalPending && profile.rackClaims?.Contains(serial) != true))
            { reason = "Посылка уже получена"; return false; }
            if (serial == 0 && kind == "charge" && Spendable(null,false).biomass < SkillTreeDefinition.ChargePrice)
            { reason = "Не хватает свободной биомассы"; return false; }
            int balance = biomass, previousSerial = lastRigSerial, revision = teamRevision;
            bool created = false, bound = rig != null && rig.personalPending, ok = false;
            int index = rig != null ? rigs.IndexOf(rig) : -1;
            try
            {
                if (rig == null && kind == "charge") biomass -= SkillTreeDefinition.ChargePrice;
                else if (rig == null) { rig = AddRig(kind,Vector3.zero,-1); created = true; }
                if (rig != null)
                {
                    if (bound) profile.rackClaims.Remove(serial);
                    rig.personalPending = false;
                    if (kind == "charge") rigs.RemoveAt(index);
                    else rig.mode = "stored";
                }
                teamRevision++;
                ok = ChangePocketStack(profile,slot,kind,1,persist,kind == "charge" ? 0 : rig.serial);
            }
            finally
            {
                if (!ok)
                {
                    biomass = balance; teamRevision = revision;
                    if (created) { rigs.Remove(rig); lastRigSerial = previousSerial; }
                    else if (rig != null)
                    {
                        if (kind == "charge") rigs.Insert(index,rig);
                        rig.mode = "pending"; rig.personalPending = bound;
                        if (bound) profile.rackClaims.Add(serial);
                    }
                }
            }
            reason=ok?null:"Не удалось записать выдачу";
            return ok;
        }

        public bool DeployTechFromSlot(PlayerProgress profile,int index,Vector3 position,int owner,Func<bool> persist,out string reason)
            => DeployTechFromSlot(profile,index,position,owner,null,persist,out reason);

        public bool DropPocketInvention(PlayerProgress profile,int index,string kind,Vector3 position,float yaw,
            Func<bool> persist,out string reason)
        {
            if(!InventoryPocket(profile,index,out reason))return false;
            var stack=profile.pocketStacks[index];
            if(stack.count<=0 || stack.kind!=kind || TechRank(kind,"unlock")==0 || !FiniteRig(position) || !float.IsFinite(yaw))
            {reason="Предмет уже перемещён";return false;}
            if (stack.serial > 0)
                return ReleaseStoredDevice(profile,index,position,yaw,-1,null,persist,out reason);
            if(lastRigSerial==int.MaxValue){reason="Нет места для предмета в мире";return false;}
            int previous=lastRigSerial;
            var loose=AddRig(kind,position,-1);
            loose.mode="dropped";
            loose.yaw=yaw;
            bool committed=false;
            try
            {
                committed=ChangePocketStack(profile,index,kind,-1,persist);
                reason=committed?"Предмет выложен":"Не удалось сохранить предмет";
                return committed;
            }
            finally{if(!committed){rigs.Remove(loose);lastRigSerial=previous;}}
        }

        public bool DropCarriedInvention(TechRig rig,int owner,Vector3 position,float yaw,Func<bool> persist,out string reason)
        {
            if(owner<0 || rig==null || TechRank(rig.kind,"unlock")==0 || !rigs.Contains(rig) || !rig.Carrying(owner) || !FiniteRig(position) || !float.IsFinite(yaw))
            {reason="Предмет уже перемещён";return false;}
            var before=(rig.operatorId,rig.helperId,rig.mode,rig.position,rig.anchor,rig.yaw);
            if(rig.helperId>=0)
            {
                if(rig.operatorId==owner)rig.operatorId=rig.helperId;
                rig.helperId=-1;
            }
            else
            {
                // Loaded or damaged equipment stays assembled, retaining its catch, repairs, and remaining air.
                bool pack=CanPackInvention(rig,owner,out _);
                rig.operatorId=-1;
                rig.mode=pack?"dropped":rig.kind=="cage" && rig.contents.Count>0?"captured":"placed";
                rig.position=rig.anchor=position;
                rig.yaw=yaw;
            }
            bool committed=false;
            try
            {
                committed=persist==null || persist();
                reason=committed?"Оборудование отпущено":"Не удалось сохранить предмет";
                return committed;
            }
            finally
            {
                if(!committed)(rig.operatorId,rig.helperId,rig.mode,rig.position,rig.anchor,rig.yaw)=before;
            }
        }

        public bool DeployTechFromSlot(PlayerProgress profile,int index,Vector3 position,int owner,
            Action<TechRig> configure,Func<bool> persist,out string reason)
        {
            if(!InventoryPocket(profile,index,out reason))return false;
            var slot=profile.pocketStacks[index];
            var definition=TechCatalog.Find(slot.kind);
            if(slot.count<=0 || definition==null || TechRank(slot.kind,"unlock")==0){reason="В кармане нет изобретения";return false;}
            if(owner<0 || !FiniteRig(position) || rigs.Exists(r=>r.operatorId==owner || r.helperId==owner || r.baitId==owner))
            {reason="Сначала освободите руки";return false;}
            if (slot.kind == "net") { reason="Нужен напарник"; return false; }
            if (slot.serial > 0)
                return ReleaseStoredDevice(profile,index,position,0,owner,configure,persist,out reason);
            if(slot.kind=="vacuum" && !CanPlaceVacuum(0,out reason))return false;
            if(lastRigSerial==int.MaxValue || slot.kind!="vacuum" && TechRig.HasTeamLimit(slot.kind) &&
                rigs.FindAll(r=>r.kind==slot.kind && r.mode is not ("dropped" or "spent")).Count>=TechRig.TotalLimit(this,definition))
            {reason="Достигнут лимит одновременно выставленного оборудования";return false;}
            int serial=lastRigSerial;
            var rig=AddRig(slot.kind,position,owner);
            bool committed=false;
            try
            {
                configure?.Invoke(rig);
                committed=ChangePocketStack(profile,index,slot.kind,-1,persist);
                reason=committed?"Снаряжение использовано":"Не удалось записать развёртывание";
                return committed;
            }
            finally
            {
                if(!committed){rigs.Remove(rig);lastRigSerial=serial;}
            }
        }

        bool ReleaseStoredDevice(PlayerProgress profile, int index, Vector3 position, float yaw, int owner,
            Action<TechRig> configure, Func<bool> persist, out string reason)
        {
            var slot = profile.pocketStacks[index];
            var rig = rigs.Find(r => r.serial == slot.serial && r.kind == slot.kind && r.mode == "stored");
            if (rig == null || rig.catchRevision == long.MaxValue || slot.kind is not ("net" or "vacuum") || slot.count != 1)
            { reason = "Предмет уже перемещён"; return false; }
            var before = (rig.position,rig.anchor,rig.depth,rig.operatorId,rig.mode,rig.yaw,rig.catchRevision);
            bool saved = false;
            try
            {
                rig.catchRevision++;
                rig.position = rig.anchor = position;
                rig.depth = expeditionDepth;
                rig.operatorId = owner;
                rig.mode = owner < 0 ? "dropped" : "carried";
                rig.yaw = yaw;
                configure?.Invoke(rig);
                saved = ChangePocketStack(profile,index,slot.kind,-1,persist);
                reason = saved ? null : "Не удалось сохранить снаряжение";
                return saved;
            }
            finally
            {
                if (!saved) (rig.position,rig.anchor,rig.depth,rig.operatorId,rig.mode,rig.yaw,rig.catchRevision) = before;
            }
        }

        public bool CanPackInvention(TechRig rig,int owner,out string reason)
        {
            if(rig==null || owner<0 || !rigs.Contains(rig) || TechRank(rig.kind,"unlock")==0)
            {reason="Оборудование недоступно";return false;}
            if(rig.kind=="oxygen" && rig.air>=0 && rig.air<TechUnitCapacity(rig.kind))
            {reason="Перед упаковкой заправьте кислородную станцию у корабля";return false;}
            bool ownCarry=rig.mode=="carried" && rig.operatorId==owner;
            bool parked=(rig.mode=="placed" || rig.mode=="dropped") && rig.operatorId<0;
            if(!(ownCarry || parked) || rig.helperId>=0 || rig.baitId>=0 || rig.towDiver>=0 || rig.towCargo!=0 ||
                rig.targetSerial!=0 || !string.IsNullOrEmpty(rig.flight) || rig.kind!="net" && rig.health<1 ||
                rig.kind is not ("net" or "vacuum") && rig.contents.Count>0 || rig.brood.Count>0 || rigs.Exists(other=>other.targetSerial==rig.serial))
            {reason="Освободите, разгрузите и отремонтируйте оборудование";return false;}
            reason=null;
            return true;
        }

        public bool StoreTechInSlot(PlayerProgress profile,int serial,int preferredSlot,int owner,Func<bool> persist,out string reason)
        {
            int row=rigs.FindIndex(r=>r.serial==serial);
            if(row<0){reason="Оборудование недоступно";return false;}
            var rig=rigs[row];
            if(!CanPackInvention(rig,owner,out reason) || !CanFitTechInSlot(profile,rig.kind,preferredSlot,out reason))return false;
            if (rig.kind is "net" or "vacuum")
            {
                if (rig.catchRevision == long.MaxValue) { reason = "Предмет недоступен"; return false; }
                var old = (rig.mode,rig.operatorId,rig.catchRevision);
                bool saved = false;
                try
                {
                    rig.catchRevision++;
                    rig.mode = "stored";
                    rig.operatorId = -1;
                    saved = ChangePocketStack(profile,preferredSlot,rig.kind,1,persist,rig.serial);
                    reason = saved ? null : "Не удалось сохранить снаряжение";
                    return saved;
                }
                finally { if (!saved) (rig.mode,rig.operatorId,rig.catchRevision) = old; }
            }
            rigs.RemoveAt(row);
            bool committed=false;
            try
            {
                committed=ChangePocketStack(profile,preferredSlot,rig.kind,1,persist);
                reason=committed?"Оборудование возвращено в карман":"Не удалось записать возврат";
                return committed;
            }
            finally{if(!committed)rigs.Insert(row,rig);}
        }

        public bool OpenNetPair(PlayerProgress owner,int pocket,TechRig rig,long revision,int first,int second,
            string helperKey,Vector3 position,string request,Func<bool> persist)
        {
            if (rig==null || !rigs.Contains(rig) || rig.kind!="net" || rig.mode!="stored" || rig.contents.Count!=0 ||
                !Guid.TryParseExact(request,"N",out _) || rig.lastNetRequest==request || rig.catchRevision!=revision || revision>=long.MaxValue-1 || owner==null || owner!=Player(owner.key) ||
                owner.starter.offline || Player(helperKey) is not PlayerProgress helper || helper.starter.offline || helperKey==owner.key || first<0 || second<0 || first==second ||
                pocket<0 || pocket>=owner.pocketStacks.Length || owner.pocketStacks[pocket].kind!="net" ||
                owner.pocketStacks[pocket].count!=1 || owner.pocketStacks[pocket].serial!=rig.serial ||
                TechRank("net","unlock")==0 || rigs.Exists(r=>r.NetOpen && (r.operatorId==first || r.operatorId==second || r.helperId==first || r.helperId==second))) return false;
            var oldPosition=rig.position;
            string previousRequest=rig.lastNetRequest;
            bool ticket=netIntroductionStarted, saved=false;
            try
            {
                rig.netOwnerKey=owner.key; rig.netHelperKey=helperKey; rig.netPocket=pocket;
                rig.position=position; rig.mode="netting"; rig.operatorId=first; rig.helperId=second;
                rig.lastNetRequest=request;
                rig.netOpenedRevision=++rig.catchRevision;
                netIntroductionStarted=true;
                return saved=persist();
            }
            finally
            {
                if (!saved)
                {
                    rig.position=oldPosition; rig.mode="stored"; rig.operatorId=rig.helperId=-1;
                    rig.netOwnerKey=rig.netHelperKey=null; rig.netPocket=-1; rig.netOpenedRevision=0;
                    rig.lastNetRequest=previousRequest; rig.catchRevision=revision; netIntroductionStarted=ticket;
                }
            }
        }

        public bool CloseNetPair(TechRig rig,bool drop,Vector3 at,Func<bool> persist)
        {
            if (rig==null || !rigs.Contains(rig) || !rig.NetOpen || rig.catchRevision==long.MaxValue) return false;
            var owner=Player(rig.netOwnerKey);
            int index=owner?.pocketStacks==null ? -1 : Array.FindIndex(owner.pocketStacks,s=>s.kind=="net" && s.serial==rig.serial);
            var old=(rig.netOwnerKey,rig.netHelperKey,rig.netPocket,rig.operatorId,rig.helperId,rig.position,rig.anchor,rig.netOpenedRevision);
            var slot=index>=0 ? owner.pocketStacks[index] : default;
            if (drop && index>=0 && owner.revision==int.MaxValue) return false;
            bool saved=false;
            try
            {
                rig.catchRevision++;
                rig.mode=drop ? "dropped" : index<0 ? "pending" : "stored";
                if (drop)
                {
                    rig.position=rig.anchor=at;
                    if (index>=0) { owner.pocketStacks[index]=default; owner.revision++; }
                }
                rig.operatorId=rig.helperId=rig.netPocket=-1;
                rig.netOwnerKey=rig.netHelperKey=null; rig.netOpenedRevision=0;
                return saved=persist();
            }
            finally
            {
                if (!saved)
                {
                    if (drop && index>=0) { owner.pocketStacks[index]=slot; owner.revision--; }
                    (rig.netOwnerKey,rig.netHelperKey,rig.netPocket,rig.operatorId,rig.helperId,rig.position,rig.anchor,rig.netOpenedRevision)=old;
                    rig.catchRevision--; rig.mode="netting";
                }
            }
        }

        public bool TakeVacuumCatch(PlayerProgress owner,TechRig rig,long id,int slot,Func<bool> persist,out CatchItem taken)
        {
            taken=null;
            int index=slot-TechSlot.FirstPocket;
            if (owner==null || owner!=Player(owner.key) || owner.starter.offline || owner.catchRevision==long.MaxValue ||
                rig==null || !rigs.Contains(rig) || rig.kind!="vacuum" || rig.mode!="placed" || rig.catchRevision==long.MaxValue ||
                index<0 || index>=owner.pocketStacks.Length || index>=Math.Max(owner.OccupiedPocketExtent,
                    TechSlot.BasePocketCount+SkillTreeDefinition.Value(owner.skills,SkillLine.Pockets)) ||
                owner.pocketStacks[index].count!=0) return false;
            int row=rig.contents.FindIndex(f=>f.id==id);
            if (row<0) return false;
            var fish=rig.contents[row];
            int stack=0;
            foreach (var held in owner.carriedCatch)
            {
                if (held.heavy) return false;
                if (held.slot!=slot) continue;
                if (fish.cargoSize!=1 || held.fish.species!=fish.species || held.fish.cargoSize!=1) return false;
                stack++;
            }
            if (stack>=1+SkillTreeDefinition.Value(owner.skills,SkillLine.CatchStack)) return false;
            var entry=new PocketCatch{slot=slot,fish=fish};
            rig.contents.RemoveAt(row);
            rig.catchRevision++;
            owner.carriedCatch.Add(entry);
            if (!SaveCatchMove(owner,persist,()=>
            {
                owner.carriedCatch.Remove(entry);
                rig.catchRevision--;
                rig.contents.Insert(row,fish);
            })) return false;
            taken=fish;
            return true;
        }

        bool CatchAlreadyStored(long id) => deliveredIds.Contains(id) || cargo.Exists(f=>f.id==id) ||
            looseCatches.Exists(drop=>drop.fish.id==id) || players.Exists(p=>p.carriedCatch.Exists(row=>row.fish.id==id)) ||
            rigs.Exists(r=>r.contents.Exists(f=>f.id==id) || r.brood.Exists(f=>f.id==id));

        public bool AppendVacuumCatch(TechRig rig,CatchItem item,Func<bool> persist)
        {
            if (rig==null || !rigs.Contains(rig) || rig.kind!="vacuum" || rig.mode!="placed" || rig.health<=0 ||
                rig.contents.Count>=TechUnitCapacity("vacuum") || rig.catchRevision==long.MaxValue ||
                item==null || !item.IsValid || item.IsSalvage || item.cargoSize!=1 || string.IsNullOrEmpty(item.species) ||
                CatchAlreadyStored(item.id)) return false;
            float previousTimer=rig.timer;
            rig.contents.Add(item);
            rig.catchRevision++;
            rig.timer=TechCatalog.Find("vacuum").interval;
            bool saved=false;
            try { return saved=persist(); }
            finally
            {
                if (!saved) { rig.contents.RemoveAt(rig.contents.Count-1); rig.catchRevision--; rig.timer=previousTimer; }
            }
        }

        public bool AppendSeineCatch(TechRig rig,List<CatchItem> fish,Func<bool> persist)
        {
            if (rig==null || !rigs.Contains(rig) || !rig.NetOpen || fish==null || fish.Count==0 || rig.contents.Count+fish.Count>TechUnitCapacity("net") ||
                rig.catchRevision>=long.MaxValue-1) return false;
            var ids=new HashSet<long>();
            foreach (var item in fish) if (item==null || !item.IsValid || item.IsSalvage || CatchAlreadyStored(item.id) || !ids.Add(item.id)) return false;
            int start=rig.contents.Count;
            var crew=new[]{rig.netOwnerKey,rig.netHelperKey};
            foreach (var item in fish)
            {
                var captured=item.Copy();
                captured.caughtBy=crew;
                rig.contents.Add(captured);
            }
            var newLandings = new List<PlayerProgress>(2);
            foreach (var key in crew)
            {
                var participant = Player(key);
                if (participant == null || participant.tutorialSteps.Contains(TutorialMilestones.Landing)) continue;
                participant.tutorialSteps.Add(TutorialMilestones.Landing);
                newLandings.Add(participant);
            }
            rig.catchRevision++;
            bool saved=false;
            try { return saved=persist(); }
            finally
            {
                if (!saved)
                {
                    rig.contents.RemoveRange(start,fish.Count);
                    rig.catchRevision--;
                    foreach (var participant in newLandings) participant.tutorialSteps.Remove(TutorialMilestones.Landing);
                }
            }
        }
        [NonSerialized] internal bool inventoryNormalized;
        internal void NormalizeEquipmentSlots()
        {
            if (players == null || rigs == null) return;
            foreach (var owner in players)
            {
                if (owner?.pocketStacks?.Length != TechSlot.PocketCount) continue;
                int capacity = Math.Min(TechSlot.PocketCount, Math.Max(owner.OccupiedPocketExtent,
                    TechSlot.BasePocketCount + SkillTreeDefinition.Value(owner.skills,SkillLine.Pockets)));
                for (int i = 0; i < owner.pocketStacks.Length; i++)
                {
                    var stack = owner.pocketStacks[i];
                    if (stack.count < 2) continue;
                    var item = TechCatalog.Find(stack.kind);
                    // Only split valid historical stacks. A duplicate serial or malformed save needs recovery.
                    if (item == null || stack.kind != "charge" || stack.serial != 0 ||
                        stack.count > Mathf.Max(item.stackBase,Mathf.RoundToInt(TechValue(stack.kind,"stack",item.stackBase))))
                        throw new InvalidOperationException("Invalid legacy equipment stack.");
                    int extra = stack.count - 1;
                    stack.count = 1;
                    owner.pocketStacks[i] = stack;
                    for (int j = 0; j < capacity && extra > 0; j++)
                        if (owner.pocketStacks[j].count == 0 &&
                            !owner.carriedCatch.Exists(row => !row.heavy && row.slot == j + TechSlot.FirstPocket))
                        {
                            owner.pocketStacks[j] = stack;
                            extra--;
                        }
                    while (extra-- > 0)
                    {
                        var claim = AddRig(stack.kind,Vector3.zero,-1);
                        claim.mode = "pending"; claim.personalPending = true;
                        (owner.rackClaims ??= new List<int>()).Add(claim.serial);
                    }
                    inventoryNormalized = true;
                }
            }
        }

        void ValidateTechInventory()
        {
            foreach(var player in players)
            {
                if(player.pocketStacks?.Length!=TechSlot.PocketCount)throw new InvalidOperationException("Invalid pocket count.");
                foreach(var slot in player.pocketStacks)
                {
                    if(slot.count==0 && string.IsNullOrEmpty(slot.kind))continue;
                    if ((slot.kind is "net" or "vacuum") && slot.serial <= 0 || slot.kind == "charge" && slot.serial != 0)
                        throw new InvalidOperationException("Invalid device identity.");
                    if(slot.count<=0 || string.IsNullOrEmpty(slot.kind) || TechRank(slot.kind,"unlock")==0 || slot.count>TechStackLimit(slot.kind))
                        throw new InvalidOperationException("Invalid pocket stack.");
                }
            }
            var claims = new HashSet<int>();
            foreach (var player in players)
                foreach (int serial in (player.rackClaims ??= new List<int>()))
                    if (!claims.Add(serial)) throw new InvalidOperationException("Duplicate rack entitlement.");
            foreach (var rig in rigs)
                if (rig.personalPending && (rig.mode != "pending" || !claims.Remove(rig.serial)))
                    throw new InvalidOperationException("Invalid rack entitlement.");
            if (claims.Count != 0) throw new InvalidOperationException("Missing reserved equipment.");
        }
    }
}
