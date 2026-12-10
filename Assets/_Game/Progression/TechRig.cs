using System;
using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    [Serializable]
    public sealed class TechRig
    {
        public long catchRevision;
        public string netOwnerKey, netHelperKey, lastNetRequest;
        public long netOpenedRevision;
        public int netPocket = -1;
        public bool NetOpen => kind == "net" && mode == "netting";
        public bool HoldsNetEdge(int owner) => owner >= 0 && NetOpen && (operatorId == owner || helperId == owner);
        public static string NetCatchCount(int count)
        {
            int last=count%10, lastTwo=count%100;
            string noun=lastTwo is >=11 and <=14 ? "рыб" : last==1 ? "рыба" : last is >=2 and <=4 ? "рыбы" : "рыб";
            return count+" "+noun;
        }
        public int serial, depth=1, operatorId=-1, helperId=-1, baitId=-1;
        public string kind, mode="placed", flight="";
        public Vector3 position, anchor, destination;
        public float timer, progress, health=1, air=-1, care, yaw;
        public int targetSerial, selection, cycle, towDiver=-1;
        public long towCargo;
        public bool CanRecall => operatorId<0 && helperId<0 && baitId<0 && contents.Count==0 && brood.Count==0 &&
            towCargo==0 && string.IsNullOrEmpty(flight) && (mode=="placed" || mode=="damaged");
        public CatchItem localStock;
        public List<CatchItem> contents=new(), brood=new();
        public bool Carrying(int player) => mode=="carried" && (operatorId==player || helperId==player);
        public static bool HasTeamLimit(string kind) => TechCatalog.Find(kind) != null;
        public static int TotalLimit(TeamProgress team,TechItem item)
        {
            if(item==null)return 0;
            if (item.id == "trap") return Mathf.RoundToInt(team.TechValue(item.id, "limit", item.limit));
            if (item.id == "charge") return item.limit + Mathf.RoundToInt(team.TechValue(item.id, "limit"));
            return item.limit;
        }
        public void Detach()
        {
            if (NetOpen) return; // Closing must reconcile the reserved pocket in the same save.
            operatorId=helperId=baitId=towDiver=-1;
            if(mode=="carried" || mode=="netting" || mode=="pumping" || mode=="armed")
                mode=kind=="net"?"dropped":kind=="cage" && contents.Count>0?"captured":"placed";
        }

        public TechRig PublicCopy()
        {
            var r=(TechRig)MemberwiseClone();
            r.contents=contents.ConvertAll(x=>x.PublicCopy());
            r.brood=brood.ConvertAll(x=>x.PublicCopy());
            r.netOwnerKey=r.netHelperKey=r.lastNetRequest=null; r.netPocket=-1;
            r.localStock=null;
            return r;
        }
    }

    public sealed partial class TeamProgress
    {
        public List<TechRig> rigs=new();
        public bool netIntroductionStarted;
        public int netSchoolsIssued;
        public List<Vector3> netIntroSites = new();
        public float nextNetSchoolSeconds;
        public long techCatchSequence;
        public int lastRigSerial;
        const long TechIdPrefix=1L<<60;
        [NonSerialized] HashSet<long> occupiedFutureIds;
        public long NewTechCatchId()
        {
            if(!TryNewTechCatchId(out long id))throw new InvalidOperationException("No remaining industrial catch IDs.");
            return id;
        }
        bool TryNewTechCatchId(out long id)
        {
            id=0;
            long next=techCatchSequence;
            do
            {
                if(next>=TechIdPrefix-1)return false;
                next++;
            }while(occupiedFutureIds!=null && occupiedFutureIds.Contains(TechIdPrefix+next));
            techCatchSequence=next;
            id=TechIdPrefix+next;
            return true;
        }
        public bool CanPlaceVacuum(int existingSerial,out string reason)
        {
            int limit=TechRig.TotalLimit(this,TechCatalog.Find("vacuum"));
            int placed=0;
            foreach(var rig in rigs)
            {
                if(rig.serial==existingSerial || rig.kind!="vacuum" || rig.mode is "carried" or "stored" or "pending" or "dropped")continue;
                placed++;
            }
            if(placed>=limit)
            {
                reason=$"Уже установлено рыбососов: {placed}/{limit}.";
                return false;
            }
            reason=null;
            return true;
        }

        public TechRig AddRig(string kind,Vector3 position,int owner)
        {
            var rig=new TechRig{ serial=checked(++lastRigSerial),kind=kind,depth=expeditionDepth,
                operatorId=owner,mode="carried",position=position,anchor=position };
            rigs.Add(rig);
            return rig;
        }

        void ValidateTechRigs()
        {
            rigs??=new List<TechRig>();
            netIntroSites ??= new List<Vector3>();
            if (netIntroSites.Count>netSchoolsIssued || netIntroSites.Exists(p=>!FiniteRig(p)) || netSchoolsIssued<0 || !netIntroductionStarted && netSchoolsIssued!=0 ||
                !float.IsFinite(nextNetSchoolSeconds) || nextNetSchoolSeconds<0)
                throw new InvalidOperationException("Invalid fishing school ticket.");
            if(rigs.Count>400 || techCatchSequence<0 || techCatchSequence>=TechIdPrefix || lastRigSerial<0)
                throw new InvalidOperationException("Invalid equipment ledger.");
            var serials=new HashSet<int>();
            var used=new HashSet<long>(deliveredIds);
            foreach(var item in cargo) if(item!=null)used.Add(item.id);
            foreach(var rig in rigs)
            {
                if(rig==null || rig.serial<=0 || !serials.Add(rig.serial) || rig.depth<1 || rig.depth>2 ||
                    (TechRank(rig.kind,"unlock")==0 || rig.mode == "pending" && (rig.operatorId >= 0 || rig.helperId >= 0)) || string.IsNullOrEmpty(rig.mode) ||
                    !FiniteRig(rig.position) || !FiniteRig(rig.anchor) || !FiniteRig(rig.destination) ||
                    !float.IsFinite(rig.health) || !float.IsFinite(rig.timer) || !float.IsFinite(rig.progress) ||
                    !float.IsFinite(rig.care) || !float.IsFinite(rig.air) || !float.IsFinite(rig.yaw) ||
                    rig.contents==null || rig.brood==null)
                    throw new InvalidOperationException("Invalid installation.");
                if (rig.kind=="net" && (rig.contents.Count>TechUnitCapacity("net") || rig.NetOpen &&
                    (rig.operatorId<0 || rig.helperId<0 || rig.helperId==rig.operatorId ||
                     rig.netOpenedRevision<=0 || rig.netOpenedRevision>rig.catchRevision ||
                     rig.netOwnerKey==rig.netHelperKey || Player(rig.netHelperKey)==null)))
                    throw new InvalidOperationException("Invalid seine manifest or crew.");
                lastRigSerial=Math.Max(lastRigSerial,rig.serial);
                foreach(var group in new[]{rig.contents,rig.brood})
                    foreach(var fish in group)
                        if(fish==null || !fish.IsValid || !used.Add(fish.id))throw new InvalidOperationException("Invalid equipment cargo.");
            }
            // Legacy manifests accepted arbitrary positive IDs. Preserve any that fall ahead of
            // the industrial allocator without letting one large imported ID exhaust the sequence.
            occupiedFutureIds?.Clear();
            foreach(long id in used)
                if(id>TechIdPrefix+techCatchSequence && id<TechIdPrefix*2)
                    (occupiedFutureIds??=new HashSet<long>()).Add(id);
        }
        static bool FiniteRig(Vector3 p) => float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
    }
}
