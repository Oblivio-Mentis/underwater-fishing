using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly Dictionary<long,CatchItem> defenseLoot=new();
        FishActor defenseSpecimen;

        internal bool ArchiveDefense()
        {
            if(!IsServerInitialized)return false;
            Publish();
            return SaveTransaction();
        }

        bool ExposedStock(CatchItem item) => !item.IsSalvage && !team.InProcessor(item.id) && !team.InFeedPipe(item.id);

        internal int DefenseLossLimit(float severity,DefenseTuning options)
        {
            int available=0;
            foreach(var fish in team.tank)if(ExposedStock(fish))available++;
            float fraction=Mathf.Lerp(options.minorLossFraction,options.severeLossFraction,Mathf.Clamp01(severity));
            fraction=Mathf.Clamp01(Mathf.Min(progression.maximumStockLossFraction,fraction));
            return available>0 && fraction>0?Mathf.Max(1,Mathf.FloorToInt(available*fraction)):0;
        }

        internal List<CatchItem> TakeDefenseCatch(int requested)
        {
            var raid=team?.ongoingDefense;
            if(!IsServerInitialized || raid==null || !raid.breached)return null;
            int count=Mathf.Min(requested,raid.UnclaimedFish);
            if(count<=0)return null;
            var haul=new List<CatchItem>(count);
            var rollback=team.DispatchRollback();
            for(int i=team.tank.Count-1;i>=0 && haul.Count<count;i--)
            {
                var fish=team.tank[i];
                if(!ExposedStock(fish) || raid.rescuedIds.Contains(fish.id))continue;
                haul.Add(fish);
                team.RemoveWaitingAssignment(fish);
                team.tank.RemoveAt(i);
            }
            if(haul.Count==0)return null;
            raid.inTransit.AddRange(haul);
            if(SaveTransaction()){Publish();return haul;}
            raid.inTransit.RemoveRange(raid.inTransit.Count-haul.Count,haul.Count);
            rollback();
            return null;
        }

        internal bool ResolveDefenseCatch(List<CatchItem> haul,bool escaped)
        {
            var raid=team?.ongoingDefense;
            if(raid==null || haul.Count==0 || !haul.TrueForAll(raid.inTransit.Contains))return false;
            int selectionBefore = team.reservoirSelectionRevision;
            foreach(var fish in haul)raid.inTransit.Remove(fish);
            void ReturnToTank()
            {
                foreach(var fish in haul)raid.rescuedIds.Add(fish.id);
                team.tank.AddRange(haul);
                team.InvalidateSelection();
            }
            if(escaped)
            {
                raid.lost+=haul.Count;
                team.cumulativeRaidLoss+=haul.Count;
            }
            else ReturnToTank();
            bool saved=SaveTransaction();
            if(!saved)
            {
                if(escaped) { raid.lost-=haul.Count; team.cumulativeRaidLoss-=haul.Count; }
                else foreach(var fish in haul) { raid.rescuedIds.Remove(fish.id); team.tank.Remove(fish); }
                team.reservoirSelectionRevision = selectionBefore;
                raid.inTransit.AddRange(haul);
                return false;
            }
            int lost=escaped && saved?haul.Count:0;
            if(lost>0)stockLossDisplay.Value+=lost;
            Publish(lostFish:lost);
            return saved;
        }

        internal bool TryGetDefenseLoot(long id,out CatchItem item)=>defenseLoot.TryGetValue(id,out item);
        internal void ForgetDefenseLoot(long id)=>defenseLoot.Remove(id);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DefenseFixtureFallingRemora()
        {
            foreach(var item in dropped)
                if(item.defenseSpecies==(byte)DefenseSpecies.Remora+1 && item.dead &&
                    looseFishMotion.TryGetValue(item.id,out var motion) && motion.Velocity.y<-.10f)return true;
            return false;
        }
#endif

        internal void CreateDefenseCatch(DefenseSpecies kind,Vector3 at,Vector3 facing,HarpoonTool cutter,
            Vector3? blastOrigin=null,float blastRadius=0,bool fallFromShield=false)
        {
            if(!defenseSpecimen)
            {
                foreach(var fish in FishActor.ServerSchool)
                {
                    if(!fish || fish.RequiresPartner)continue;
                    defenseSpecimen=fish;
                    if(fish.SpeciesId=="Lanternfish")break;
                }
            }
            if(!defenseSpecimen)return;
            long id;
            do{id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0)&long.MaxValue;}
            while(id==0 || defenseLoot.ContainsKey(id) || team.deliveredIds.Contains(id));
            var rules=threats.defenseTuning;
            var item=new CatchItem(id,rules.salvageBiomass,0,rules.salvageOffering,1,CurrentDepth,
                species:DefenseCreatureAssets.Key(kind));
            defenseLoot.Add(id,item);
            if(cutter && cutter.StoreDefenseCatch(defenseSpecimen,id,kind))return;
            var corpse=new DroppedItem {
                id=id, kind=DroppedKind.Catch, species=defenseSpecimen.NetworkObject,
                position=at, yaw=facing.sqrMagnitude>.01f?Quaternion.LookRotation(facing).eulerAngles.y:0,
                dead=true, roll=82, defenseSpecies=(byte)((int)kind+1)
            };
            if(blastOrigin.HasValue && blastRadius>0)StartFishDrift(ref corpse,blastOrigin.Value,blastRadius);
            if(fallFromShield)
                looseFishMotion[id]=new LooseFishMotion{Position=at,Velocity=-Vector3.up*1.8f-facing*.73f,
                    Yaw=corpse.yaw,Side=1,Turn=18};
            RegisterDrop(corpse);
        }
    }

    public static class DefenseCreatureAssets
    {
        static readonly TripoSwimRig[] rigs=new TripoSwimRig[5];
        internal static TripoSwimRig Rig(DefenseSpecies kind)
        {
            int index=(int)kind;
            if(!rigs[index])
            {
                var prefab=TripoSwimRig.Prefab(kind.ToString());
                if(prefab)rigs[index]=prefab.GetComponent<TripoSwimRig>();
            }
            return rigs[index];
        }
        public static string Key(DefenseSpecies kind)=>"Defense."+kind;
        public static bool ReadKey(string value,out DefenseSpecies kind)
        {
            kind=default;
            return value!=null && value.StartsWith("Defense.",StringComparison.Ordinal) && Enum.TryParse(value[8..],out kind);
        }
        public static string Name(DefenseSpecies kind)=>kind switch {
            DefenseSpecies.Rammer=>"Таранщик",DefenseSpecies.Remora=>"Прилипала",DefenseSpecies.Thief=>"Вор",
            DefenseSpecies.Abductor=>"Кальмар",_=>"Сталкер"
        };
        public static GameObject Model(DefenseSpecies kind,Transform parent)
        {
            var model=TripoSwimRig.Prefab(kind.ToString());
            if(!model)model=Resources.Load<GameObject>("DefensePredators/"+kind);
            if(!model)model=Resources.Load<GameObject>("DefenseCreatures/"+kind);
            return model?UnityEngine.Object.Instantiate(model,parent,false):null;
        }

        internal static GameObject RemoraFragment(bool head,Transform parent)
        {
            var model=Resources.Load<GameObject>(head?"TripoFragments/Remora ink head":"TripoFragments/Remora ink tail");
            if(!model)model=Resources.Load<GameObject>(head?"DefensePredators/RemoraInkHead":"DefensePredators/RemoraInkTail");
            return model?UnityEngine.Object.Instantiate(model,parent,false):null;
        }
    }
}
