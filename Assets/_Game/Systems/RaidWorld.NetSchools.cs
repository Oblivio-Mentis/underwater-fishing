using System.Collections.Generic;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly List<CatchableSchool> schools=new();
        readonly List<FishActor> schoolPool=new();
        float nextSchoolSearch;
        int schoolDiverIndex;
        void ResetNetSession()
        {
            sweeps.Clear();
            schools.Clear();
            nextSchoolSearch=0;
            schoolDiverIndex=0;
        }

        void TickNetSchools()
        {
            if (CurrentDepth!=1 || GeneratingWorld || crewProfiles.Count==0) return;
            team.nextNetSchoolSeconds=Mathf.Max(0,team.nextNetSchoolSeconds-Time.fixedDeltaTime);
            if (Time.time<nextSchoolSearch) return;
            nextSchoolSearch=Time.time+Fishery.schoolSearchInterval;
            schools.RemoveAll(s=>!s.HasWildFish());
            schoolPool.Clear();
            int occupied=0;
            foreach (var fish in FishActor.ServerSchool)
            {
                if (!fish || !fish.schoolReserve) continue;
                fish.RecycleSchoolMember();
                if (fish.ReadyForSchool) schoolPool.Add(fish);
                else if (fish.InHabitat) occupied++;
            }
            if (team.nextNetSchoolSeconds>0) return;
            var rig=team.rigs.Find(r=>r.NetOpen);
            bool intro=rig!=null && team.netSchoolsIssued<Fishery.schoolIntroCount;
            Vector3 focus;
            if (intro) focus=rig.position;
            else
            {
                var crew=DiverMotor.ServerDivers;
                DiverMotor diver=null;
                for (int i=0;i<crew.Count;i++)
                {
                    int index=(schoolDiverIndex+i)%crew.Count;
                    var member=crew[index];
                    if (!member || member.IsInside || member.IsHelpless || ReefHabitats.InShelter(member.transform.position)) continue;
                    diver=member;
                    schoolDiverIndex=(index+1)%crew.Count;
                    break;
                }
                if (!diver) return;
                focus=diver.transform.position;
            }
            float offshore=FishActor.OffshoreFraction(focus);
            int budget=Mathf.RoundToInt(Mathf.Lerp(Fishery.schoolSize,Fishery.schoolBudget,offshore));
            int groupSize=intro ? Fishery.schoolSize : Mathf.RoundToInt(Mathf.Lerp(6,Fishery.schoolSize,offshore));
            int count=Mathf.Min(groupSize,Mathf.Min(schoolPool.Count,budget-occupied));
            if (count<5) return;
            for(int attempt=0;attempt<Fishery.schoolSearchAttempts;attempt++)
            {
                float angle=Random.Range(0f,360f);
                Vector3 radial=Quaternion.Euler(0,angle,0)*Vector3.forward;
                var at=focus+radial*Random.Range(Fishery.schoolMinDistance,Fishery.schoolMaxDistance);
                at.y-=1.4f;
                if (!MarineSpawn.Floor(1,at,out var floor)) continue;
                at.y=Mathf.Max(at.y,floor.point.y+2);
                float separation=Fishery.schoolSeparation;
                if (Mathf.Abs(at.y-focus.y)>Fishery.netHeight || schools.Exists(s=>Vector3.Distance(s.origin,at)<separation) ||
                    intro && team.netIntroSites.Exists(p=>Vector3.Distance(p,at)<separation)) continue;
                var school=new CatchableSchool(at,-radial,count,intro?Fishery.schoolIntroSpeed:Fishery.schoolSpeed,intro);
                if (!SchoolSiteClear(school)) continue;
                if (intro) { team.netSchoolsIssued++; team.netIntroSites.Add(at); }
                team.nextNetSchoolSeconds=intro ? Fishery.schoolIntroInterval :
                    Fishery.schoolCooldown*Mathf.Lerp(.48f,.12f,offshore);
                if (intro && !SaveTransaction())
                {
                    team.netSchoolsIssued--; team.netIntroSites.RemoveAt(team.netIntroSites.Count-1);
                    team.nextNetSchoolSeconds=0;
                    return;
                }
                for(int i=0;i<count;i++) schoolPool[i].JoinSchool(school,i);
                schools.Add(school);
                return;
            }
        }

        static bool SchoolSiteClear(CatchableSchool school)
        {
            Bounds bounds=new(school.origin,Vector3.zero);
            for (int i=0;i<school.size;i++) bounds.Encapsulate(school.Position(i,0));
            bounds.Expand(1.2f);
            var c=bounds.center; var e=bounds.extents;
            if (!ReefHabitats.CanEnterWildHabitat(c,e.magnitude,false,12,65)) return false;
            if (!CatchableSchool.OutOfView(c,e.magnitude)) return false;
            for(int k=0;k<8;k++)
            {
                var corner=c+Vector3.Scale(e,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1));
                if (!MarineSpawn.InOpenWater(1,corner,.35f) || !ReefHabitats.CanArrive(corner,12,65,true)) return false;
            }
            for (int i=0;i<school.size;i++)
            {
                var at=school.Position(i,0);
                if (!MarineSpawn.InOpenWater(1,at,.5f) ||
                    !MarineSpawn.ClearLeg(at,at+school.heading*5,.45f,5)) return false;
            }
            return true;
        }
    }
}
