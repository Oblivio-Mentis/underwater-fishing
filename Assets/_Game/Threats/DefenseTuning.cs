using System;
using UnityEngine;

namespace Raid
{
    public enum DefensePhase : byte { Idle, Warning, Encirclement, Assault, Resolution, Recovery }
    public enum FieldCondition : byte { Normal, UnderAttack, Damaged, Critical, Broken, Restoring }
    public enum DefenseSpecies : byte { Rammer, Remora, Thief, Abductor, Stalker }
    public enum AttackerPose : byte { Approach, Windup, Strike, Latch, Fight, Carry, Retreat, Stagger, Snatch, Tongue }
    public enum DefenseUrgency : byte { None, Shield, Stock, Rescue }

    [CreateAssetMenu(menuName="RAID/Оборона подлодки")]
    public sealed class DefenseTuning : ScriptableObject
    {
        [Serializable]
        public sealed class Species
        {
            public DefenseSpecies kind;
            [Min(1)] public int cost;
            [Min(1)] public int simultaneous;
            [Min(1)] public float health, speed, burstSpeed, shieldDamage, diverDamage;
            [Min(.1f)] public float windup, cooldown, fightSeconds;
            [Tooltip("Preparation before striking a diver, including open-water and ceiling ambushes. Zero uses the regular windup.")]
            [Min(0)] public float diverWindup;
            public float DiverWindup => diverWindup > 0 ? diverWindup : windup;
            [Range(0,1)] public float counterChance;
            [Range(.5f,2)] public float silhouetteScale=1;
            [Tooltip("Angle across the harpoon line during a run. Zero runs straight away.")]
            [Range(0,90)] public float runAngle=48f;
            [Tooltip("Rise or dive of a run's cross-line component, in degrees.")]
            [Range(-60,60)] public float runElevation=6f;
        }

        [Header("Shield")]
        [Min(1)] public float maximumIntegrity=100;
        [Range(0,1)] public float damaged=.60f, critical=.25f;
        [Min(.25f)] public float restorationSeconds=5, theftSeconds=17;
        [Range(0,.6f)] public float minorLossFraction=.10f, severeLossFraction=.35f;
        [Tooltip("Even a lightly stocked tank draws a pack. Late arrivals leave empty if the exposed fish are gone.")]
        [Range(2,32)] public int minimumTheftSchool=8;
        [Tooltip("Maximum number of predators in the simultaneous rush through a broken shield.")]
        [Range(2,32)] public int maximumTheftSchool=24;
        [Tooltip("Maximum number of real reservoir fish one carrier can take in a single bite.")]
        [Range(2,16)] public int maximumFishPerBite=12;

        internal int TheftSchoolSize(int exposedQuota)
        {
            if(exposedQuota<=0)return 0;
            int desired=Mathf.CeilToInt(2*Mathf.Sqrt(exposedQuota))+2;
            int maximum=Mathf.Clamp(maximumTheftSchool,2,32);
            return Mathf.Clamp(desired,Mathf.Clamp(minimumTheftSchool,2,maximum),maximum);
        }
        [Header("Escalation and passes")]
        [Min(.5f)] public float warningSeconds=37, encirclementSeconds=8;
        [Min(.1f)] public float retreatSeconds=4;
        [Min(1)] public float baseBudget=14, lateBudgetCap=96;
        [Range(0,2)] public float appetiteExponent=.54f, crewMultiplier=.34f;
        [Min(1)] public int baseActive=6, activePerExtraDiver=2, maximumActive=14, maximumGroup=5;
        [Tooltip("Time between a pass breaking off and the next shoal leaving its sector. Large raids use the shorter interval.")]
        [Min(.1f)] public float firstGroupGap=6.5f, lateGroupGap=4.5f, maximumAssaultSeconds=104;
        [Tooltip("Time allowed for a shoal to turn and commit once it has covered the distance from its orbit.")]
        [Min(1)] public float sortieContactSeconds=7;
        [Min(4)] public float arrivalDistance=21, sceneryClearance=.32f;
        [Min(8)] public float schoolTravelDistance=96;
        [Min(0)] public float schoolHeight=3.7f;
        [Range(0,1)] public float concealment=.85f;
        [Min(0)] public float blackoutHoldSeconds=6;
        [Min(.25f)] public float blackoutFadeSeconds=9;
        [Header("Прилипала · отрыв гарпуном")]
        [ColorUsage(false,true)] public Color remoraPeelTint=new(.83f,.31f,1.65f,1);
        [Min(.1f), Tooltip("Радиус свечения на теле при полной тяге в долях масштаба модели.")] public float remoraPeelRadius=.71f;
        [Header("Captures")]
        [Min(.2f)] public float snatchSeconds=.44f;
        [Min(1)] public float escapeSpeedMultiplier=1.42f;
        [Min(10)] public float escapeSightDistance=42f;
        [Min(1)] public float carrySeconds=11, inkSeconds=5;
        [Min(1)] public float soloCarrySeconds=11f;
        [Min(.45f)] public float soloEscapeSeconds=.95f;
        [Min(.25f)] public float inkRadius=4;
        [Min(.5f)] public float captiveCarrySpeed=3.8f, harpoonRangeMargin=1.4f;
        [Min(2)] public float squidTongueRange=23f;
        [Min(.1f)] public float squidTongueSeconds=.52f;
        [Min(.5f)] public float squidReelSpeed=6.2f;
        [Min(.5f)] public float remoraStretchMetres=5.6f;
        [Min(1)] public float squidMinimumPullSeconds=5.6f;
        [Min(.1f)] public float rescuePullSeconds=.74f;
        [Header("Open-ocean encounters")]
        [Range(0,1)] public float oceanFlankChance=.48f;
        [Min(4)] public float oceanHuntRadius=14, oceanTerritoryRadius=31, oceanRamRunout=27;
        [Min(1)] public float oceanRamSpeed=22, ramImpulse=19f, rammedLineTow=9.2f;
        [Min(.1f)] public float oceanRemoraLungeSpeed=15, oceanRemoraDamagePerSecond=5;
        [Min(4)] public float remoraSightRange=25;
        [Min(1)] public float remoraChaseSpeed=8.6f;
        public const int MaxLocalPredators=4;
        [Header("Predator reinforcements")]
        [Min(10)] public float baseReinforcementInterval=180;
        [UnityEngine.Serialization.FormerlySerializedAs("basePredatorsPerDiver")]
        [Tooltip("Shared by the whole crew while the submarine is not under attack.")]
        [Range(0,MaxLocalPredators)] public int basePredatorLimit=MaxLocalPredators;
        [Min(30)] public float isolatedDiverDistance=80;
        [Tooltip("Maximum offshore arrivals per distant diver during one raid. Nearby divers share arrivals.")]
        [Range(0,MaxLocalPredators)] public int isolatedPredatorsPerDiver=MaxLocalPredators;
        [Min(.5f)] public float isolatedArrivalSpacing=3.5f;
        [Min(.1f)] public float oceanBaitRange=6, oceanBaitReach=1.6f;
        [Min(1)] public float oceanBaitEscapeSeconds=7;
        [Min(1)] public float oceanRespawnSeconds=30;
        [Range(.3f,1)] public float small=.85f;
        [Range(1,2)] public float large=1.20f;
        [Range(0,1)] public float titanChance=.085f;
        [Min(0)] public int salvageBiomass=1, salvageOffering=1;
        public Species[] species={
            new(){kind=DefenseSpecies.Rammer,runAngle=27,runElevation=-6,cost=3,simultaneous=3,health=85,speed=5.8f,burstSpeed=16.2f,shieldDamage=10,diverDamage=28,windup=1.2f,diverWindup=1.2f,cooldown=5.8f,fightSeconds=5.5f,counterChance=.48f},
            new(){kind=DefenseSpecies.Remora,runAngle=67,runElevation=-24,cost=2,simultaneous=4,health=53,speed=4.6f,burstSpeed=6.2f,shieldDamage=1.5f,diverDamage=9,windup=.42f,diverWindup=1.35f,cooldown=4.5f,fightSeconds=5.1f,counterChance=.15f,silhouetteScale=.92f},
            new(){kind=DefenseSpecies.Thief,runAngle=74,runElevation=9,cost=1,simultaneous=4,health=36,speed=7.7f,burstSpeed=10.2f,shieldDamage=1.5f,diverDamage=6,windup=.42f,diverWindup=.95f,cooldown=6.4f,fightSeconds=3.1f,counterChance=.08f,silhouetteScale=.75f},
            new(){kind=DefenseSpecies.Abductor,runAngle=36,runElevation=34,cost=3,simultaneous=2,health=91,speed=4.9f,burstSpeed=8.3f,shieldDamage=2.5f,diverDamage=19,windup=1.1f,diverWindup=1.1f,cooldown=6.7f,fightSeconds=6.2f,counterChance=.5f,silhouetteScale=1.13f},
            new(){kind=DefenseSpecies.Stalker,runAngle=56,runElevation=-14,cost=2,simultaneous=3,health=64,speed=6.3f,burstSpeed=11,shieldDamage=4,diverDamage=23,windup=.7f,diverWindup=.90f,cooldown=6,fightSeconds=4.6f,counterChance=.42f}
        };

        public int Budget(float deficit,int required,int initial,int crew,float mitigation)
        {
            if(!(deficit>0) || float.IsInfinity(deficit))return 0;
            float appetite=Mathf.Pow(Mathf.Max(1f,(float)required/Mathf.Max(1,initial)),appetiteExponent);
            float players=1+(Mathf.Clamp(crew,1,4)-1)*crewMultiplier;
            float size=baseBudget*Mathf.Clamp01(deficit)*appetite*players*(1-Mathf.Clamp(mitigation,0,.85f));
            return Mathf.Clamp(Mathf.CeilToInt(size),1,Mathf.Max(1,Mathf.RoundToInt(lateBudgetCap)));
        }

        internal Species For(DefenseSpecies kind)
        {
            foreach(var entry in species)if(entry!=null && entry.kind==kind)return entry;
            return null;
        }
    }
}
