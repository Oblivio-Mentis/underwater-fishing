using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace Raid
{
    public sealed partial class ThreatDirector : NetworkBehaviour
    {
        public ThreatTuning tuning;
        public Nereid.ExpeditionLayout expeditionLayout;
        Nereid.ExpeditionLayout.Depth SpawnLayout=>expeditionLayout?expeditionLayout.ForDepth(depthTier):null;
        Vector3 AnglerArrival => SpawnLayout?.anglerTerritories is {Length:>0} points && points[0]
            ?points[0].position:tuning.predatorSpawn;
        Vector3 RaiderArrival => SpawnLayout?.raiderArrival is Transform marker && marker?marker.position:tuning.waveSpawn;
        public Vector3[] factoryWaveRoute;
        public static ThreatDirector Instance { get; private set; }
        public event Action<float> StockAttacked;
        public struct ThreatSnapshot
        {
            public Vector3 PredatorPosition, WavePosition,AnglerHeading;
            public HuntStage AnglerStage;
            public ReefPass Passage;
            public float PredatorHealth, WaveHealth;
            public bool WaveActive, WaveAwaitingEntry;
            public Vector3 WaveHeading;
            public int WaveHits;
            // One confirmed bite = one increment. Victim is the bitten diver's owner id; direction is from attacker to victim.
            public int BiteSequence, BiteVictim;
            public Vector3 BiteDirection;
            public string Message;
        }
        private readonly SyncVar<ThreatSnapshot> state = new();
        private Transform predatorView, waveView;
        Nereid.ReefStalkerView stalkerView;
        private bool ownsTuning, throughAirlock;
        private int depthTier = 1, stockAttacks;
        private int factoryWaypoint;
        private Collider reservoirWall;
        int obstacleMask;
        MeshCollider primitiveHitbox;
        internal static int RaiderLayer => LayerMask.NameToLayer("ReservoirRaider");
        internal void ShowPrimitiveHitbox(bool usePrimitive)
        {
            if (primitiveHitbox != null) primitiveHitbox.enabled = usePrimitive && IsServerInitialized;
        }
        public Vector3 WavePosition => DefenseActive?(defenseActors.Count>0?defenseActors[0].position:DefenseCenter):state.Value.WavePosition;
        public float WaveHealth => DefenseActive?Defense.integrity:state.Value.WaveHealth;
        public int WaveHits => state.Value.WaveHits;
        private float waveArrivalAt, predatorCooldown, respawn, waveRemaining, stockCooldown, waveDeficit, patrolTime;
        public bool WaveActive => DefenseActive || state.Value.WaveActive;
        public string Message => state.Value.Message ?? "";
        public HuntStage AnglerStage => TryGetOceanStalker(out var stalker) ? stalker.pose switch {
            AttackerPose.Windup => HuntStage.Display, AttackerPose.Strike => HuntStage.Pursuit,
            AttackerPose.Retreat or AttackerPose.Stagger => HuntStage.Recovery, _ => HuntStage.Watching
        } : state.Value.AnglerStage;
        public Vector3 AnglerPosition=>TryGetOceanStalker(out var stalker)?stalker.position:state.Value.PredatorPosition;
        public ReefPass ReefPassage => state.Value.AnglerStage == HuntStage.Survey ? state.Value.Passage : ReefPass.Open;
        public Vector3 ReefHunterHeading=>TryGetOceanStalker(out var stalker)?stalker.forward:state.Value.AnglerHeading;
        public Vector3 ReefHunterDisplayPosition=>TryGetOceanStalker(out var stalker)
            ? visibleAttackers.TryGetValue(stalker.id,out var view) && view.root ? view.root.position : stalker.position
            : predatorView.position;

        private void Awake()
        {
            Instance = this;
            if (tuning == null) { tuning = ScriptableObject.CreateInstance<ThreatTuning>(); ownsTuning = true; }
            EnsureProfile();
            LoadDefenseSettings();
            state.UpdateSettings(new SyncTypeSettings(Mathf.Max(.02f, tuning.snapshotInterval)));
            reefState.UpdateSettings(new SyncTypeSettings(.15f));
            predatorView = Primitive("Predator", new Vector3(1.4f, .8f, 2.8f), new Color(.8f, .23f, .12f));
            waveView = Primitive("Reservoir raider", new Vector3(1.1f, .7f, 1.8f), new Color(.8f, .1f, .6f));
        }

        private Transform Primitive(string label, Vector3 scale, Color color)
        {
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = label;
            visual.transform.SetParent(transform, false);
            visual.transform.localScale = scale;
            Collider collider = visual.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", color); properties.SetColor("_Color", color);
            visual.GetComponent<Renderer>().SetPropertyBlock(properties);
            visual.SetActive(false);
            return visual.transform;
        }

        public override void OnStartServer()
        {
            obstacleMask = Physics.DefaultRaycastLayers & ~(1 << RaiderLayer);
            waveView.gameObject.layer = RaiderLayer;
            primitiveHitbox = waveView.GetComponent<MeshCollider>();
            if (primitiveHitbox == null) primitiveHitbox = waveView.gameObject.AddComponent<MeshCollider>();
            primitiveHitbox.sharedMesh = waveView.GetComponent<MeshFilter>().sharedMesh;
            primitiveHitbox.enabled = true;
            ResetReef();
            ResetDefense();
            depthTier = 1; predatorCooldown = 0f; respawn = 0f; patrolTime = 0f;
            state.Value = new ThreatSnapshot { PredatorPosition = AnglerArrival, PredatorHealth = Nereid.NereidVessel.Active || SpawnLayout?.anglerEnabled==false ? 0 : tuning.predatorHealth, AnglerHeading = Vector3.forward };
        }

        public override void OnStopServer() => StopDefense();

        public override void OnStopClient() { StopDefensePresentation();if(nightEelView)nightEelView.gameObject.SetActive(false);if(reefView!=null)reefView.gameObject.SetActive(false); predatorView.gameObject.SetActive(false); waveView.gameObject.SetActive(false); }

        public void SetDepth(int tier)
        {
            if (!IsServerInitialized) return;
            depthTier = Mathf.Clamp(tier, 1, 2);
            ClearOceanPredators();
            ResetReef();
            ThreatSnapshot next = state.Value;
            next.PredatorPosition = AnglerArrival;
            next.PredatorHealth = Nereid.NereidVessel.Active || SpawnLayout?.anglerEnabled==false ? 0 : tuning.predatorHealth * Strength;
            next.AnglerStage=HuntStage.Watching;next.AnglerHeading=Vector3.forward;
            respawn = 0f; predatorCooldown = 0f;
            state.Value = next;
        }

        bool WorldReady => RaidWorld.Instance && RaidWorld.Instance.Team != null;
        bool BaseRaidsEnabled => false;

        private float Strength => depthTier > 1 ? Mathf.Max(1f, tuning.depthTwoStrength) : 1f;

        public void StartWave(float deficit, int masteredDepth, bool provoked=false)
        {
            if (!BaseRaidsEnabled || !IsServerInitialized || !WorldReady || SpawnLayout?.raiderEnabled==false || WaveActive || !Finite(deficit) || deficit <= 0f) return;
            var world=RaidWorld.Instance;
            if(Nereid.NereidVessel.Active && world?.Team!=null)
            {
                int need=world.Team.RequiredFood(world.progression);
                BeginDefense(new HungerReport{required=need,paid=Mathf.FloorToInt(need*(1-Mathf.Clamp01(deficit))),
                    deficit=Mathf.Clamp01(deficit),outcome=FeedingOutcome.Underfed},provoked);
                return;
            }
            ThreatSnapshot next = state.Value;
            waveDeficit = Mathf.Clamp01(deficit);
            next.WaveActive = true;
            next.WaveAwaitingEntry = Nereid.NereidVessel.Active != null;
            next.WavePosition = RaiderArrival;
            waveArrivalAt = 0;
            next.WaveHeading = Vector3.forward;
            var vessel = Nereid.NereidVessel.Active;
            var navigation = Nereid.NereidDeckNavigation.Active;
            reservoirWall = navigation ? navigation.reservoirGlass : vessel == null ? null : vessel.transform.Find("Cylindrical tank collision")?.GetComponent<Collider>();
            next.WaveHealth = tuning.waveHealth * Mathf.Max(1, masteredDepth - 1) * Mathf.Lerp(.5f, 1f, waveDeficit);
            next.Message = provoked ? string.Empty : "ГОЛОД: мелководный налётчик идёт к резервуару! Защитите запас гарпунами.";
            waveRemaining = Mathf.Max(1f, tuning.waveSeconds); stockCooldown = 0f; stockAttacks = 0; throughAirlock = false;factoryWaypoint=0;
            state.Value = next;
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || !WorldReady) return;
            if (RaidWorld.Instance.CrewOnFirstDive)
            {
                if (reefState.Value.Active)
                {
                    ClearOceanPredators();
                    ResetReef();
                }
                return;
            }
            ThreatSnapshot next = state.Value;
            float dt = Time.fixedDeltaTime;
            TickDefense(dt);
            next=state.Value;
            if(Nereid.NereidVessel.Active!=null)
            {
                TickReef(ref next,dt);
                TickOceanPredators(dt, ref next);
            }
            else TickPredator(ref next, dt);
            if (BaseRaidsEnabled && next.WaveActive && next.WaveAwaitingEntry && Time.time >= waveArrivalAt)
            {
                waveArrivalAt = Time.time + .75f;
                next.WaveAwaitingEntry = !TryWaveEntry(ref next);
            }
            if (BaseRaidsEnabled && next.WaveActive && !next.WaveAwaitingEntry)
            {
                waveRemaining -= dt;
                var approach = Nereid.NereidDeckNavigation.Active?.raiderApproach;
                int waypointCount = approach?.Length ?? factoryWaveRoute?.Length ?? 0;
                bool factoryPath = waypointCount > 0;
                Vector3 goal = approach != null && waypointCount > 0 ? approach[Mathf.Min(factoryWaypoint,waypointCount-1)].position : factoryPath?factoryWaveRoute[Mathf.Min(factoryWaypoint,waypointCount-1)]:throughAirlock ? tuning.reservoirPoint + tuning.reservoirApproachOffset : tuning.airlockWaypoint;
                Vector3 delta = goal - next.WavePosition;
                bool atTank = false;
                if (delta.sqrMagnitude > .0001f)
                {
                    var direction = delta.normalized;
                    next.WaveHeading = direction;
                    float step = Mathf.Min(delta.magnitude, Mathf.Max(.1f, tuning.pursuitSpeed) * dt);
                    float clearance = Mathf.Max(.05f, tuning.raiderBodyRadius);
                    bool blocked = Physics.SphereCast(next.WavePosition, clearance, direction, out var hit,
                        step + .03f, obstacleMask, QueryTriggerInteraction.Ignore);
                    if (blocked) step = Mathf.Clamp(hit.distance - .03f, 0, step);
                    next.WavePosition += direction * step;
                    atTank = blocked && hit.collider == reservoirWall && hit.distance <= .04f && factoryPath && factoryWaypoint == waypointCount - 1;
                }
                if (atTank || Vector3.Distance(next.WavePosition, goal) < .2f)
                {
                    if(factoryPath&&factoryWaypoint<waypointCount-1)factoryWaypoint++;
                    else if (!factoryPath&&!throughAirlock) throughAirlock = true;
                    else if ((Nereid.NereidVessel.Active == null || atTank) && (stockCooldown -= dt) <= 0f)
                    {
                        StockAttacked?.Invoke(waveDeficit);
                        ++stockAttacks;
                        stockCooldown = Mathf.Max(.1f, tuning.stockAttackInterval);
                        next.Message = "Налётчик повреждает резервуар! Часть необработанного улова под угрозой.";
                    }
                }
                if (waveRemaining <= 0f || stockAttacks >= Mathf.Max(1, tuning.maximumWaveAttacks))
                { next.WaveActive = false; next.Message = "Нападение окончено. Технологии и улучшения сохранены."; }
            }
            state.Value = next;
            PlaceRaider(next, false);
        }

        bool TryWaveEntry(ref ThreatSnapshot snapshot)
        {
            var approach = Nereid.NereidDeckNavigation.Active?.raiderApproach;
            var gate = approach != null && approach.Length > 0 && approach[0] ? approach[0].position :
                       factoryWaveRoute != null && factoryWaveRoute.Length > 0 ? factoryWaveRoute[0] : tuning.airlockWaypoint;
            for (int i = 0; i < 24; i++)
            {
                var point = RaiderArrival + MarineSpawn.Scatter(anglerRandom, tuning.raiderArrivalRadius) + Vector3.up * Rand(-1.25f, 1.25f);
                if (!MarineSpawn.InOpenWater(depthTier, point, tuning.raiderBodyRadius + .1f) ||
                    !ReefHabitats.CanArrive(point, 4.5f, 0) ||
                    !MarineSpawn.ClearLeg(point, gate, tuning.raiderBodyRadius, float.PositiveInfinity)) continue;
                snapshot.WavePosition = point;
                snapshot.WaveHeading = (gate - point).normalized;
                return true;
            }
            return false;
        }

        void PlaceRaider(ThreatSnapshot snapshot, bool interpolate)
        {
            bool appeared = !waveView.gameObject.activeSelf;
            bool visible = snapshot.WaveActive && !snapshot.WaveAwaitingEntry;
            waveView.gameObject.SetActive(visible);
            if (!visible) return;
            float blend = interpolate && !appeared ? 1 - Mathf.Exp(-Time.deltaTime / tuning.snapshotInterval) : 1;
            waveView.position = Vector3.Lerp(waveView.position, snapshot.WavePosition, blend);
            if (snapshot.WaveHeading.sqrMagnitude > .01f)
                waveView.rotation = Quaternion.Slerp(waveView.rotation, Quaternion.LookRotation(snapshot.WaveHeading), blend);
        }

        private void TickPredator(ref ThreatSnapshot next, float dt)
        {
            if(SpawnLayout?.anglerEnabled==false){next.PredatorHealth=0;return;}
            if (next.PredatorHealth <= 0f)
            {
                respawn -= dt;
                if (respawn <= 0f) { next.PredatorHealth = tuning.predatorHealth * Strength; next.PredatorPosition = AnglerArrival; }
                return;
            }
            predatorCooldown -= dt; patrolTime += dt;
            DiverMotor target = null;
            float nearest = tuning.detectionRange * tuning.detectionRange;
            foreach (DiverMotor diver in DiverMotor.ServerDivers)
            {
                if (diver == null || diver.IsInside || diver.Oxygen <= 0f) continue;
                float distance = (diver.transform.position - next.PredatorPosition).sqrMagnitude;
                if (distance < nearest) { nearest = distance; target = diver; }
            }
            Vector3 goal = target != null ? target.transform.position : AnglerArrival +
                new Vector3(Mathf.Sin(patrolTime * tuning.patrolSpeed), 0f, Mathf.Cos(patrolTime * tuning.patrolSpeed)) * tuning.patrolRadius;
            Vector3 step = Vector3.MoveTowards(next.PredatorPosition, goal, tuning.predatorSpeed * Mathf.Sqrt(Strength) * dt);
            if (!Physics.Linecast(next.PredatorPosition, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) next.PredatorPosition = step;
            if (target == null || predatorCooldown > 0f || Vector3.Distance(next.PredatorPosition, goal) > tuning.attackRange) return;
            if (Physics.Linecast(next.PredatorPosition, goal, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(target.transform)) return;
            target.DamageFromCreature(tuning.attackDamage * Strength);
            target.GetComponent<HarpoonTool>()?.DropCargo();
            predatorCooldown = Mathf.Max(.1f, tuning.attackInterval);
            next.Message = "Хищник ударил водолаза и сорвал улов. Укройтесь в подлодке или за скалой!";
        }

        public bool Strike(Vector3 origin, Vector3 direction, float power, RaycastHit firstHit)
        {
            if (!IsServerInitialized || !Finite(origin.x) || !Finite(origin.y) || !Finite(origin.z) ||
                !Finite(direction.x) || !Finite(direction.y) || !Finite(direction.z) || !Finite(power) || power <= 0f || direction.sqrMagnitude < .01f) return false;
            ThreatSnapshot next = state.Value;
            direction.Normalize();
            bool waveHit = next.WaveActive && !next.WaveAwaitingEntry && firstHit.collider != null && firstHit.distance <= tuning.strikeRange &&
                firstHit.collider.transform.IsChildOf(waveView);
            bool predatorHit = next.PredatorHealth > 0f && (Nereid.NereidVessel.Active
                ? HitsStalker(origin,direction,next.PredatorPosition,next.AnglerHeading) : Hits(origin,direction,next.PredatorPosition));
            if (!waveHit && !predatorHit) return StrikeReef(origin,direction);
            power = Mathf.Clamp(power, 0f, tuning.maximumStrikePower);
            if (waveHit)
            {
                next.WaveHealth -= power;
                next.WaveHits++;
                next.Message = "Гарпун попал в налётчика!";
                if (next.WaveHealth <= 0f) { next.WaveActive = false; next.Message = "Резервуар защищён. Налётчик не даёт ресурсов."; }
            }
            else
            {
                next.PredatorHealth -= power;
                if (next.PredatorHealth <= 0f) { respawn = Mathf.Max(1f, tuning.predatorRespawnSeconds); next.Message = "Хищник отступил. Путь временно безопасен."; }
                else if (Nereid.NereidVessel.Active != null) AnglerStruck(ref next);
            }
            state.Value = next;
            return true;
        }

        // Overlapping sections follow the actual skinned profile (nose +1.28 m, tail -1.76 m).
        // Test the first point on the shot, so rock covering the torso also covers its hit volume.
        bool HitsStalker(Vector3 origin, Vector3 aim, Vector3 centre, Vector3 forward)
        {
            float size=Nereid.DefenseAtmosphereView.Stock.bodyScale;
            return OnBody(.49f,.68f) || OnBody(-.35f,.59f) || OnBody(-1.02f,.36f) || OnBody(-1.47f,.23f);

            bool OnBody(float offset,float radius)
            {
                return ShotTouchesSphere(origin,aim,centre+forward*(offset*size),radius*size);
            }
        }

        bool HitsEel(Vector3 origin,Vector3 aim,ReefSnapshot reef)
        {
            float size=tuning.eelScale;
            for(int i=0;i<=10;i++)
            {
                float u=i*.1f;
                var centre=reef.Eel+reef.EelHeading*((.36f-4f*u)*size);
                if(ShotTouchesSphere(origin,aim,centre,Mathf.Lerp(.48f,.28f,u)*size))return true;
            }
            return false;
        }

        bool ShotTouchesSphere(Vector3 origin,Vector3 aim,Vector3 centre,float radius)
        {
            Vector3 to = centre - origin;
            float along = Vector3.Dot(to,aim);
            float squared = radius * radius - (to - aim * along).sqrMagnitude;
            if (squared < 0) return false;
            float half = Mathf.Sqrt(squared);
            float distance = Mathf.Max(0,along-half);
            return along+half >= 0 && distance <= tuning.strikeRange &&
                PredatorClear(origin,origin + aim * distance,0);
        }

        private bool Hits(Vector3 origin, Vector3 direction, Vector3 target)
        {
            float along = Vector3.Dot(target - origin, direction);
            if (along < 0f || along > tuning.strikeRange || (origin + direction * along - target).sqrMagnitude > tuning.strikeRadius * tuning.strikeRadius) return false;
            return !Physics.Linecast(origin, target, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        private void LateUpdate()
        {
            if (!IsClientInitialized) return;
            ThreatSnapshot snapshot = state.Value;
            bool nereid=Nereid.NereidVessel.Active!=null;
            if(nereid)ShowReef();
            if(!stalkerView && snapshot.PredatorHealth > 0)
                stalkerView=Nereid.ReefStalkerView.Attach(predatorView);
            Show(predatorView,snapshot.PredatorPosition,snapshot.PredatorHealth > 0f && (!nereid || reefState.Value.Active),!nereid);
            if (nereid && snapshot.AnglerHeading.sqrMagnitude > .01f)
                predatorView.rotation = Quaternion.RotateTowards(predatorView.rotation,Quaternion.LookRotation(snapshot.AnglerHeading),
                    Time.deltaTime * (snapshot.AnglerStage == HuntStage.Pursuit ? 240 : 120));
            if (stalkerView && predatorView.gameObject.activeSelf)
                stalkerView.Swim(snapshot.AnglerStage,snapshot.BiteSequence,anglerProfile);
            if (nereid && reefAudio && reefAudio.isActiveAndEnabled)
                reefAudio.Present(snapshot, predatorView, !WaveActive);
            if (!IsServerInitialized) PlaceRaider(snapshot, true);
            PresentDefense();
        }

        private void Show(Transform visual, Vector3 position, bool visible, bool faceTravel)
        {
            bool wasVisible = visual.gameObject.activeSelf;
            visual.gameObject.SetActive(visible);
            if (!visible) return;
            Vector3 previous = visual.position;
            visual.position = wasVisible ? Vector3.Lerp(previous, position, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(.02f, tuning.snapshotInterval))) : position;
            if (faceTravel && (position - previous).sqrMagnitude > .001f) visual.rotation = Quaternion.LookRotation(position - previous);
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private void OnDestroy() { if (Instance == this) Instance = null; if (ownsTuning) Destroy(tuning); if (ownsProfile) Destroy(anglerProfile); if(ownsDefenseTuning)Destroy(defenseTuning); if(inkMaterial)Destroy(inkMaterial); }
    }
}
