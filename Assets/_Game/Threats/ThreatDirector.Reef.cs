using FishNet.Object.Synchronizing;
using Raid.Nereid;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        // Watching = patrol. Investigate/Circle/Overshoot were added for the full hunt; Display/Pursuit/Recovery keep their meaning.
        public enum HuntStage : byte { Watching, Display, Pursuit, Recovery, Investigate, Circle, Overshoot, Survey }
        [System.Serializable]
        public struct ReefSnapshot
        {
            public bool Active,Deep,ClamClosed,HasClam,HasKraken,HasEel;
            public Vector3 Eel,EelHeading,Sweep,Clam,Kraken;
            public byte EelPhase,KrakenPhase;
        }
        internal static readonly Vector3[] DefaultEelPatrol = {new(45,-8.5f,-36),new(52,-9,-54),new(43,-8,-45),new(38,-8.3f,-34),new(41,-9,-29)};
        int EelPatrolCount=>SpawnLayout?.eelPatrol is {Length:>0} patrol?patrol.Length:DefaultEelPatrol.Length;
        bool EelEnabled=>SpawnLayout?.eelEnabled==true;
        Vector3 EelPoint(int index)
        {
            var marker=ExpeditionLayout.At(SpawnLayout?.eelPatrol,index);
            return marker?marker.position:DefaultEelPatrol[Mathf.Clamp(index,0,DefaultEelPatrol.Length-1)];
        }
        readonly RaycastHit[] huntHits = new RaycastHit[16];
        public static Vector3 Rift => new(48,-14,-50);
        readonly SyncVar<ReefSnapshot> reefState=new();
        public ReefSnapshot Reef => reefState.Value;
        const float ThinkPeriod=.12f;
        float reefArrivalAt, nextThink;
        sealed class EelMemory
        {
            internal float cooldown,delay,blindTime,routeAt;
            internal Vector3 decoy,seen,previousTarget;
            internal int waypoint;
            internal DiverMotor target;
        }
        EelMemory mainEel=new();
        GameObject reefGroup;
        NereidFauna reefView;
        ReefEncounterAudio reefAudio;
        void ResetReef()
        {
            reefState.Value=default;
            ResetNightEncounters();
            mainEel.target=null;ResetAngler();
            nextThink=mainEel.cooldown=mainEel.delay=0;
            reefArrivalAt=0; mainEel.blindTime=mainEel.routeAt=0;
            mainEel.waypoint=0;
        }

        float tutorialEelRetreatUntil;

        void TickReef(ref ThreatSnapshot main,float delta)
        {
            var w=RaidWorld.Instance;
            if(w==null || w.Team==null)
            {
                if(reefState.Value.Active)ResetReef();
                return;
            }
            nextThink+=delta;
            if(nextThink<ThinkPeriod)return;
            float dt=nextThink;nextThink=0;
            var reef=reefState.Value;
            reef.Active = true;
            reef.Deep = depthTier > 1;
            // Keep the legacy fields in the published snapshot for existing FishNet readers.
            reef.HasClam=reef.ClamClosed=false;
            reef.Clam=default;
            reef.HasKraken=false;
            reef.KrakenPhase=0;
            reef.Kraken=reef.Sweep=default;
            if(!EelEnabled && reef.HasEel)
            {
                reef.HasEel=false;
                reef.EelPhase=0;
                mainEel.target=null;
            }
            if(!w.PauseTutorialSeaSpawns && EelEnabled && !reef.HasEel && Time.time>=reefArrivalAt && Time.time>=nextCagedEelArrival)
            {
                reefArrivalAt=Time.time+1;
                reef.HasEel=TryEelEntry(ref reef);
            }
            if (w.PauseTutorialSeaSpawns || tutorialEelRetreatUntil > 0)
            {
                if (reef.HasEel)
                {
                    if (tutorialEelRetreatUntil == 0)
                    {
                        tutorialEelRetreatUntil = Time.time + 8f;
                        DistractEel(ref reef, EelPoint(mainEel.waypoint), 8f, mainEel);
                    }
                    SwimEel(ref reef, mainEel.decoy, 4f, dt);
                    if (Time.time >= tutorialEelRetreatUntil)
                    {
                        reef.HasEel = false;
                        tutorialEelRetreatUntil = 0;
                    }
                }
            }
            else
            {
                tutorialEelRetreatUntil = 0;
                if (reef.HasEel) TickEel(ref reef,dt,ref main);
                TickNightEncounters(ref main,dt);
            }
            reefState.Value=reef;
        }

        bool TryEelEntry(ref ReefSnapshot reef,EelMemory mainEel=null)
        {
            mainEel??=this.mainEel;
            int start = anglerRandom.Next(EelPatrolCount);
            for (int i = 0; i < 20; i++)
            {
                int from = (start + i) % EelPatrolCount;
                int to = (from + 1) % EelPatrolCount;
                var point = Vector3.Lerp(EelPoint(from), EelPoint(to), Rand(.05f, .95f)) +
                            MarineSpawn.Scatter(anglerRandom, tuning.eelArrivalRadius) + Vector3.up * Rand(-1.1f,1.1f);
                var heading = (EelPoint(to) - point).normalized;
                var tail = point - heading * (3.7f * tuning.eelScale);
                if (!ReefHabitats.CanEnterWildHabitat(point, .65f*tuning.eelScale, true, 9, 42) ||
                    !ReefHabitats.CanEnterWildHabitat(tail, .2f*tuning.eelScale, true, 9, 42) ||
                    !MarineSpawn.InOpenWater(depthTier, point, .65f*tuning.eelScale) ||
                    !MarineSpawn.ClearLeg(point, EelPoint(to), .45f*tuning.eelScale, 2.7f)) continue;
                reef.Eel = point;
                reef.EelHeading = heading;
                mainEel.waypoint = to;
                return true;
            }
            return false;
        }

        public float NearbyDanger(Vector3 eye, bool engagedAnglerOnly=false)
        {
            var r=reefState.Value;
            var main=state.Value;
            float nearest=main.WaveActive && !main.WaveAwaitingEntry?Vector3.Distance(eye,main.WavePosition):float.PositiveInfinity;
            if(r.Active)
            {
                foreach(var actor in defenseActors)
                    if(actor.ocean && (!engagedAnglerOnly || OceanThreatening(actor)))nearest=Mathf.Min(nearest,Vector3.Distance(eye,actor.position));
                if(main.PredatorHealth>0 && (!engagedAnglerOnly || main.AnglerStage == HuntStage.Pursuit))
                    nearest=Mathf.Min(nearest,Vector3.Distance(eye,main.PredatorPosition));
                if(r.HasEel)nearest=Mathf.Min(nearest,Vector3.Distance(eye,r.Eel));
                if(nightEelState.Value.HasEel)nearest=Mathf.Min(nearest,Vector3.Distance(eye,nightEelState.Value.Eel));
            }
            return 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,13,nearest));
        }

        void TickEel(ref ReefSnapshot reef,float dt,ref ThreatSnapshot main,EelMemory mainEel=null)
        {
            mainEel??=this.mainEel;
            mainEel.cooldown -= dt;
            if (reef.EelPhase == 3 && mainEel.cooldown <= 0) reef.EelPhase = 0;
            if (reef.EelPhase == 0 && mainEel.cooldown <= 0)
            {
                mainEel.target = NearestVisible(reef.Eel,15,needsFish:true);
                if (mainEel.target != null)
                {
                    mainEel.delay = 1.38f;
                    mainEel.blindTime = 0;
                    mainEel.seen = mainEel.previousTarget = BodyPoint(mainEel.target);
                    reef.EelPhase = 1;
                }
                else mainEel.cooldown = .34f;
            }

            if (mainEel.target != null)
            {
                if (!CanPursue(mainEel.target))
                    DistractEel(ref reef,EelPoint(mainEel.waypoint),4,mainEel);
                else if (!CarriesFish(mainEel.target) && !(RaidWorld.Instance && RaidWorld.Instance.IsCageBait(mainEel.target)))
                    DistractEel(ref reef,mainEel.target.transform.position,5,mainEel);
            }

            if (mainEel.target == null)
            {
                if (reef.EelPhase == 3 && mainEel.cooldown > 3)
                {
                    SwimEel(ref reef,mainEel.decoy,2.8f,dt);
                    return;
                }
                Vector3 goal = EelPoint(mainEel.waypoint);
                if (Time.time >= mainEel.routeAt || (goal - reef.Eel).sqrMagnitude < 1.5f)
                {
                    if (mainEel.routeAt > 0) mainEel.waypoint = (mainEel.waypoint + 1) % EelPatrolCount;
                    goal = EelPoint(mainEel.waypoint);
                    mainEel.routeAt = Time.time + 11;
                }
                SwimEel(ref reef,goal,2.2f,dt);
                return;
            }

            mainEel.delay -= dt;
            bool visible = ClearTo(reef.Eel,mainEel.target);
            Vector3 point = BodyPoint(mainEel.target);
            if (visible)
            {
                mainEel.blindTime = 0;
                mainEel.seen = point;
            }
            else mainEel.blindTime += dt;
            if (mainEel.blindTime > .65f || (point - reef.Eel).sqrMagnitude > 19 * 19)
            {
                DistractEel(ref reef,EelPoint(mainEel.waypoint),4.6f,mainEel);
                return;
            }

            if (reef.EelPhase == 1)
            {
                SwimEel(ref reef,mainEel.seen,.55f,dt);
                mainEel.previousTarget = point;
                if (mainEel.delay <= 0) { reef.EelPhase = 2; mainEel.delay = 2.8f; }
                return;
            }
            if (mainEel.delay <= 0)
            {
                DistractEel(ref reef,EelPoint(mainEel.waypoint),5,mainEel);
                return;
            }

            Vector3 lead = visible ? Vector3.ClampMagnitude((point - mainEel.previousTarget) / dt * .32f,1.65f) : Vector3.zero;
            mainEel.previousTarget = point;
            SwimEel(ref reef,mainEel.seen + lead,5.9f,dt);
            if ((reef.Eel - point).sqrMagnitude > Mathf.Pow(.78f*tuning.eelScale+.72f,2) || !ClearTo(reef.Eel,mainEel.target)) return;
            var inventory = mainEel.target.GetComponent<HarpoonTool>();
            bool stoleFish = inventory != null && !inventory.ResistPocketTheft() && inventory.DropPocketCatch();
            mainEel.target.DamageFromCreature(7);
            DistractEel(ref reef,point,7,mainEel);
            main.Message = stoleFish ? "Сетевик сорвал рыбу и отвлёкся на добычу." : "Сетевик наскочил на водолаза.";
        }

        void DistractEel(ref ReefSnapshot reef,Vector3 point,float seconds,EelMemory mainEel=null)
        {
            mainEel??=this.mainEel;
            mainEel.target = null;
            mainEel.decoy = point;
            mainEel.cooldown = seconds;
            reef.EelPhase = 3;
        }

        void SwimEel(ref ReefSnapshot reef,Vector3 goal,float speed,float dt)
        {
            var step = SwimToward(reef.Eel,goal,speed * NightSpeed * dt,.36f*tuning.eelScale);
            if(ShieldContains(step))step=reef.Eel;
            var travel = step - reef.Eel;
            if (travel.sqrMagnitude > .00001f)
                reef.EelHeading = Vector3.RotateTowards(reef.EelHeading,travel.normalized,dt * 4.7f,0);
            reef.Eel = step;
        }

        bool StrikeReef(Vector3 origin,Vector3 direction)
        {
            if(StrikeNightEel(origin,direction))return true;
            var reef=reefState.Value;
            if(!reef.Active)return false;
            if(reef.HasEel&&HitsEel(origin,direction,reef)){DistractEel(ref reef,EelPoint(EelPatrolCount-1),6);reefState.Value=reef;return true;}
            return false;
        }

        static bool CanHunt(DiverMotor diver) => diver!=null && diver.IsServerInitialized && !diver.IsInside && !diver.IsDead;
        static DiverMotor Nearest(Vector3 point,float radius)
        {
            DiverMotor best=null;
            foreach(var diver in DiverMotor.ServerDivers)
            {
                if(!CanHunt(diver))continue;
                float distance=Vector3.Distance(point,diver.transform.position);
                if(distance<radius){radius=distance;best=diver;}
            }
            return best;
        }

        static Vector3 BodyPoint(DiverMotor diver) => diver.transform.position + Vector3.up * .27f;

        static bool CanPursue(DiverMotor diver) => CanHunt(diver) && !ReefHabitats.InShelter(BodyPoint(diver));

        static bool CarriesFish(DiverMotor diver)
        {
            if (!diver.TryGetComponent<HarpoonTool>(out var inventory)) return false;
            int count = 0;
            for (int slot = TechSlot.FirstPocket; slot < inventory.SlotCount; slot++)
                if (inventory.CatchIdInSlot(slot) > 0 && ++count >= 3) return true;
            return false;
        }

        DiverMotor NearestVisible(Vector3 point,float radius,bool needsFish=false)
        {
            radius*=NightEncounterRadius;
            DiverMotor best = null;
            float bestDistance = radius * radius;
            foreach (var diver in DiverMotor.ServerDivers)
            {
                if (!CanPursue(diver) || needsFish && !CarriesFish(diver)) continue;
                float distance = (BodyPoint(diver) - point).sqrMagnitude;
                if (distance >= bestDistance || !ClearTo(point,diver)) continue;
                best = diver;
                bestDistance = distance;
            }
            return best;
        }

        bool ClearTo(Vector3 start,DiverMotor diver) => PredatorClear(start,BodyPoint(diver),0);

        bool PredatorClear(Vector3 start,Vector3 end,float radius)
        {
            if(ShieldContains(end))return false;
            if (ReefHabitats.InShelter(end)) return false;
            Vector3 path = end - start;
            if (path.sqrMagnitude < .00001f) return true;
            int count = radius <= 0
                ? Physics.RaycastNonAlloc(start,path.normalized,huntHits,path.magnitude,obstacleMask,QueryTriggerInteraction.Ignore)
                : Physics.SphereCastNonAlloc(start,radius,path.normalized,huntHits,path.magnitude,obstacleMask,QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var collider = huntHits[i].collider;
                if (collider.GetComponentInParent<DiverMotor>() == null && collider.GetComponentInParent<FishActor>() == null) return false;
            }
            return true;
        }

        Vector3 SwimToward(Vector3 position,Vector3 goal,float distance,float radius)
        {
            Vector3 direct = Vector3.ClampMagnitude(goal - position,distance);
            if (direct.sqrMagnitude < .00001f) return position;
            Vector3 head = direct.normalized;
            float look = direct.magnitude + radius;
            if (PredatorClear(position,position + head * look,radius)) return position + direct;
            for (int i = 0; i < 6; i++)
            {
                float turn = (i % 2 == 0 ? 1 : -1) * (38 + (i / 2) * 38);
                var side = Quaternion.AngleAxis(turn,Vector3.up) * head;
                if (PredatorClear(position,position + side * look,radius)) return position + side * direct.magnitude;
            }
            return position;
        }

        void ShowReef()
        {
            ShowNightEncounters();
            var reef=reefState.Value;
            if(!reefGroup && reef.Active && (reef.HasEel || P.waterBed))
            {
                reefGroup=new GameObject("Fishing-ground encounters");
                reefGroup.transform.SetParent(transform,true);
                if(P.waterBed)
                {
                    reefAudio=reefGroup.AddComponent<ReefEncounterAudio>();
                    reefAudio.Bind(P);
                }
            }
            if(!reefGroup)return;
            reefGroup.SetActive(reef.Active);
            if(!reef.Active)return;
            if(reef.HasEel && !reefView)
            {
                reefView=reefGroup.AddComponent<NereidFauna>();
                reefView.BuildEelOnly(tuning);
            }
            if(reefView)reefView.PresentEelOnly(reef);
        }
    }
}
