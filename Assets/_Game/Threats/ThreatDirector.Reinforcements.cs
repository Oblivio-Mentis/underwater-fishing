using System.Collections.Generic;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        enum PopulationRole { Habitat, Base, Isolated }

        double nextBasePulse, nextPressureSurvey;
        int baseArrivalsRemaining;
        readonly Dictionary<int,int> isolatedIssued = new();
        const float OutlierPackRadius = 38f;

        bool RaidHuntsOutliers => Defense.phase is DefensePhase.Encirclement or DefensePhase.Assault;

        void TickReinforcements(double now)
        {
            if(now<nextPressureSurvey)return;
            var vessel=NereidVessel.Active;
            if(!vessel)return;
            if(!DefenseActive)
            {
                nextPressureSurvey=now+3;
                if(nextBasePulse<=0)nextBasePulse=now+defenseTuning.baseReinforcementInterval;
                int crew=0;
                foreach(var diver in DiverMotor.ServerDivers)if(diver && !diver.IsDead)crew++;
                int cap=crew*defenseTuning.basePredatorsPerDiver;
                if(now>=nextBasePulse)
                {
                    nextBasePulse=now+Mathf.Max(10f,defenseTuning.baseReinforcementInterval);
                    baseArrivalsRemaining=cap;
                }
                if(baseArrivalsRemaining==0)return;
                float perimeter=Mathf.Max(18f,vessel.predatorArrivalClearance*.75f);
                int nearby=0;
                foreach(var a in attackers)
                    if(a.labRoom==null && (a.populationRole==PopulationRole.Base ||
                        vessel.HullDistanceSquared(a.data.position)<perimeter*perimeter))nearby++;
                if(nearby>=cap){baseArrivalsRemaining=0;return;}
                if(TryReinforcement(DefenseCenter,PopulationRole.Base,null))
                {
                    baseArrivalsRemaining--;
                    nextPressureSurvey=now+7;
                }
                return;
            }

            nextPressureSurvey=now+Mathf.Max(.5f,defenseTuning.isolatedArrivalSpacing);
            if(!RaidHuntsOutliers || defenseTuning.isolatedPredatorsPerDiver<=0)return;
            int quota=Mathf.Min(10,defenseTuning.isolatedPredatorsPerDiver);
            float threshold=defenseTuning.isolatedDiverDistance;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!ExposedDiver(diver) || vessel.HullDistanceSquared(diver.transform.position)<threshold*threshold)continue;
                isolatedIssued.TryGetValue(diver.OwnerId,out int issued);
                if(issued>=quota || CreaturesNear(diver.transform.position)>=quota)continue;
                if(TryReinforcement(CaptiveChest(diver),PopulationRole.Isolated,diver))
                    isolatedIssued[diver.OwnerId]=issued+1;
            }
        }

        int CreaturesNear(Vector3 center)
        {
            int count=0;
            foreach(var a in attackers)
                if((a.data.position-center).sqrMagnitude<OutlierPackRadius*OutlierPackRadius)count++;
            return count;
        }

        bool TryReinforcement(Vector3 center,PopulationRole role,DiverMotor diver)
        {
            var vessel=NereidVessel.Active;
            if(!MarineSpawn.TryBounds(depthTier,out var bed))return false;
            var species=defenseTuning.species;
            if(species==null || species.Length==0)return false;
            var card=species[oceanRandom.Next(species.Length)];
            if(card==null || card.kind==DefenseSpecies.Stalker && SpawnLayout?.anglerEnabled==false)return false;
            float scale=OceanScale(card);
            float minimum=diver?18f:vessel.predatorArrivalClearance+5f;
            float angle=(float)oceanRandom.NextDouble()*360f;
            for(int i=0;i<8;i++)
            {
                var radial=Quaternion.AngleAxis(angle+137.5f*i,Vector3.up)*Vector3.forward;
                var point=center+radial*(minimum+(float)oceanRandom.NextDouble()*(diver?9f:21f));
                if(!MarineSpawn.WithinExpedition(point,scale) || !MarineSpawn.Floor(depthTier,point,out var floor))continue;
                float rise=(card.kind==DefenseSpecies.Remora?2.3f:4.5f)+(float)oceanRandom.NextDouble()*3f;
                point.y=diver?Mathf.Max(floor.point.y+rise,center.y+radial.x*3f):floor.point.y+rise;
                var heading=OceanSpawnHeading(point);
                if(!MarineSpawn.InOpenWater(depthTier,point,scale*.65f) ||
                    !OutsideAttackEntry(card.kind,point,heading,scale) ||
                    !SquidScenery.PredatorFits(card.kind,point,Quaternion.LookRotation(heading),scale) ||
                    !HiddenOceanArrival(point,scale*2f) || CrewSeesEscape(point,80) ||
                    !SquidScenery.HasEntrance(point,bed.max.y+1f))continue;
                if(diver && FullNeighbouringPack(point))continue;
                var a=SpawnOceanPredator(card,point,role);
                if(diver)
                {
                    // Enter from cover, then let normal sight and safe-territory checks select prey.
                    a.stockApproach=center;
                    a.oceanLureUntil=DefenseClock+6;
                }
                else
                {
                    // Spawn outside the normal hull clearance, then swim into the perimeter.
                    var mooring=center+radial*Mathf.Max(25f,vessel.predatorArrivalClearance*.80f);
                    if(TryOceanWater(card.kind,mooring,rise,scale,out var home))
                    {
                        a.exit=home;
                        a.stockApproach=home;
                        a.oceanLureUntil=DefenseClock+16;
                    }
                }
                return true;
            }
            return false;
        }

        bool FullNeighbouringPack(Vector3 arrival)
        {
            foreach(var diver in DiverMotor.ServerDivers)
                if(diver && !diver.IsInside && !diver.IsDead &&
                    (diver.transform.position-arrival).sqrMagnitude<OutlierPackRadius*OutlierPackRadius &&
                    CreaturesNear(diver.transform.position)>=Mathf.Min(10,defenseTuning.isolatedPredatorsPerDiver))return true;
            return false;
        }
    }
}
