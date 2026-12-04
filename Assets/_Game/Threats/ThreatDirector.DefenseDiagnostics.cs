#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;

namespace Raid
{
    public sealed partial class ThreatDirector
    {
        // Consumed only when an actual failed meal creates its authoritative raid record.
        internal int NextTrialSeed { private get; set; }

        partial void ApplyNextTrialSeed(ref int seed)
        {
            if(NextTrialSeed<=0)return;
            seed=NextTrialSeed;
            NextTrialSeed=0;
        }

        bool defenseTools;
        float debugDeficit=.65f, debugIntegrity=100;
        string debugAppetite="60", debugCycle="0";
        bool debugLarge;

        public bool HasRetiredRiftCreature()
        {
            var state=Reef;
            if(state.HasKraken || state.KrakenPhase!=0 || state.Sweep!=default || state.Kraken!=default)return true;
            foreach(var part in GetComponentsInChildren<Transform>(true))
                if(part.name is "РљСЂР°РєРµРЅ" or "Kraken mantle" or "Mantle over the rift" or "Resting arms at the fissure" or
                    "Rift eyes" or "Sweeping arm" or "Rising silt" or "Sweep shadow")return true;
            return false;
        }

        internal bool DefenseFixtureSpawn(DefenseSpecies species,bool large,int group,float distance)
        {
            if(!IsServerInitialized || Defense.phase!=DefensePhase.Assault || attackers.Count>=defenseTuning.maximumActive)return false;
            var card=defenseTuning.For(species);
            if(card==null)return false;
            var center=DefenseCenter;
            float shape=Mathf.Max(defenseTuning.small,defenseTuning.large)*card.silhouetteScale*Nereid.DefenseAtmosphereView.Stock.bodyScale*(large?1.16f:1f);
            if(species==DefenseSpecies.Remora && fieldView)
            {
                // Look down the requested end of the open bay, as an incoming swimmer
                // would. Distance from the centre can place the fixture behind the armor.
                float end=Mathf.Sin(group*38*Mathf.Deg2Rad)>=0?1:-1;
                float firstSide=Mathf.Cos(group*38*Mathf.Deg2Rad)>=0?1:-1;
                for(int i=0;i<8;i++)
                {
                    float side=firstSide*(i%2==0?1:-1);
                    float station=end*(i<4?.83f:.58f);
                    float depth=(i/2)%2==0?.50f:.70f;
                    var section=new Vector3(side*Nereid.DefenseFieldView.BeamAtDepth(depth,station),
                        -depth*Nereid.DefenseFieldView.DepthAt(station),station);
                    var site=fieldView.transform.TransformPoint(Vector3.up*fieldView.RimHeight+
                        Vector3.Scale(section,fieldView.EnvelopeScale));
                    var body=ContactPosition(new AttackerSnapshot{kind=species,scale=shape},site,out var outward);
                    var point=body+outward*distance+fieldView.transform.forward*(end*distance*.70f);
                    if(!MarineSpawn.InOpenWater(depthTier,point,.55f*shape) ||
                        !TrySpawnAttacker(card,point,-1,group,large))continue;
                    PublishAttackers();
                    return true;
                }
                return false;
            }
            // The squid approaches from open water and turns outside the hull.
            // Stage it on the same outer lanes as the incoming wave.
            bool outerLane=species==DefenseSpecies.Abductor;
            if(outerLane)distance=Mathf.Max(distance,defenseTuning.squidTongueRange);
            for(int shell=0;shell<4;shell++)
            for(int i=0;i<24;i++)
            {
                float angle=(i*15+group*38)*Mathf.Deg2Rad;
                float radius=distance+shell*2.25f;
                float height=outerLane?2+shell*1.7f:-1.8f;
                var at=center+new Vector3(Mathf.Sin(angle)*radius,height,Mathf.Cos(angle)*radius);
                if(!OutsideAttackEntry(species,at,(center-at).normalized,shape))continue;
                if(!MarineSpawn.InOpenWater(depthTier,at,.4f))continue;
                if(outerLane ? !FindPath(at,FieldContact(at),out _) : !DefensePathClear(at,FieldContact(at)))continue;
                if(!TrySpawnAttacker(card,at,-1,group,large))continue;
                PublishAttackers();
                return true;
            }
            return false;
        }

        internal void DefenseFixturePauseGroups()
        {
            if(IsServerInitialized && DefenseActive)nextGroupAt=DefenseClock+90;
        }

        internal bool DefenseFixtureThief(int group,float side,float distance)
        {
            var card=defenseTuning.For(DefenseSpecies.Thief);
            if(!IsServerInitialized || Defense.phase!=DefensePhase.Assault || card==null)return false;
            var pickup=TheftPickup();
            var broadside=(fieldAnchor?fieldAnchor.right:Vector3.right)*side;
            for(int i=0;i<7;i++)
            {
                float yaw=((i+1)/2)*(i%2==0?-14:14);
                var at=pickup+Quaternion.AngleAxis(yaw,Vector3.up)*broadside*distance;
                if(!MarineSpawn.InOpenWater(depthTier,at,.55f) || !DefensePathClear(at,pickup))continue;
                if(!TrySpawnAttacker(card,at,-1,group,false))continue;
                PublishAttackers();
                return true;
            }
            return false;
        }

        internal bool DefenseFixtureOpenWaterDuel(DefenseSpecies kind,DiverMotor player,int group,out int id,bool large=false, float standOff=17f)
        {
            id=0;
            if(!IsServerInitialized || Defense.phase!=DefensePhase.Assault || !player)return false;
            var card=defenseTuning.For(kind);
            var ship=Nereid.NereidVessel.Active;
            if(card==null || !ship)return false;
            var center=DefenseCenter;
            for(int ring=0;ring<5;ring++)
            for(int sector=0;sector<18;sector++)
            {
                var outward=Quaternion.AngleAxis(sector*20f,Vector3.up)*ship.transform.right;
                var predator=center+outward*(standOff+ring*3)+Vector3.up*(1.8f+ring*.78f);
                float distance=kind==DefenseSpecies.Abductor?defenseTuning.squidTongueRange*.91f:5.45f;
                var captain=predator+outward*distance-Vector3.up*.60f;
                if(!MarineSpawn.InOpenWater(depthTier,predator,.7f) || !MarineSpawn.InOpenWater(depthTier,captain,.66f) ||
                    !ship.OutsideDefenseHull(predator,outward,1.46f) ||
                    !ship.OutsideDefenseHull(captain+Vector3.up*.6f,outward,1.46f) ||
                    !DefensePathClear(predator,captain+Vector3.up*.6f) ||
                    !DefensePathClear(captain+Vector3.up*.55f,predator+outward*8))continue;
                if(large)
                {
                    var right=Vector3.Cross(Vector3.up,-outward).normalized;
                    float scale=defenseTuning.large*1.16f*card.silhouetteScale*Nereid.DefenseAtmosphereView.Stock.bodyScale;
                    bool wet=true;
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        var run=PredatorLineStroke.Course(-outward,right,card.runAngle,card.runElevation,sign,20);
                        if(!ClearPatrolLeg(kind,predator,predator+run*8,run,scale))wet=false;
                    }
                    if(!wet)continue;
                }
                if(!TrySpawnAttacker(card,predator,-1,group,large))continue;
                player.Teleport(captain);
                id=attackers[attackers.Count-1].data.id;
                PublishAttackers();
                return true;
            }
            return false;
        }

        internal bool DefenseFixtureCapture(DiverMotor victim)
        {
            if(!IsServerInitialized || !DefenseActive)return false;
            foreach(var a in attackers)
            {
                if(a.data.kind!=DefenseSpecies.Abductor || a.data.victim>=0 || a.hooks.Count!=0)continue;
                var away=(a.data.position-DefenseCenter).normalized;
                a.exit=a.data.position+away*10;
                if(TonguePathClear(SquidMouth(a.data),CaptiveChest(victim),victim) && TryCapture(a,victim))return true;
            }
            return false;
        }

        internal bool DefenseFixtureGrip(int id,out float gap)
        {
            gap=float.PositiveInfinity;
            if(!visibleAttackers.TryGetValue(id,out var view) || !view.cargo || !view.mouth)return false;
            gap=Vector3.Distance(view.cargo.position,view.mouth.position);
            return true;
        }

        internal bool DefenseFixtureCarrier(int id,out Vector3 position)
        {
            foreach(var actor in attackers)
            {
                if(actor.data.id!=id || actor.haul==null)continue;
                position=actor.data.position;
                return true;
            }
            position=default;
            return false;
        }

        internal bool DefenseFixtureTongueWrap(int id,out float span,out Vector3 center)
        {
            span=0;
            center=default;
            return visibleAttackers.TryGetValue(id,out var view) && view.tongue &&
                view.tongue.TrialWrap(out span,out center);
        }

        internal string DefenseFixtureMotion(int id,DiverMotor victim=null)
        {
            foreach(var a in attackers)
            {
                if(a.data.id!=id)continue;
                Vector3 contact=FieldContact(a.data.position);
                Vector3 fit=ContactPosition(a.data,contact,out var normal);
                string state=$"{a.data.pose} position {a.data.position:F2} velocity {a.data.velocity:F2} " +
                    $"goal {a.goal:F2} waypoint {a.waypoint:F2} prospective {fit:F2} " +
                    $"wet {FitsOutsideShield(a.data,a.data.position,Quaternion.LookRotation(a.data.forward))} " +
                    $"fit {FitsOutsideShield(a.data,fit,Quaternion.LookRotation(-normal))} " +
                    $"hull {Nereid.NereidVessel.Active.OutsideDefenseHull(fit,-normal,a.data.scale)}";
                if(a.data.kind==DefenseSpecies.Remora)
                {
                    var socket=a.data.shieldContact;
                    var landing=ContactPosition(a.data,socket!=Vector3.zero?socket:contact,out var outward);
                    var entry=LatchEntry(landing,outward);
                    var leg=a.waypoint-a.data.position;
                    var heading=leg.sqrMagnitude>.0001f?leg.normalized:a.data.forward;
                    var next=a.data.position+heading*.14f;
                    state+=$" socket {socket:F2} entry {entry:F2} scale {a.data.scale:F2} " +
                        $"entryLeg {DefenseSwimLegClear(a.data.position,entry,null,a)} " +
                        $"next hull+field {OutsideAttackEntry(a.data.kind,next,heading,a.data.scale)} " +
                        $"next scenery {SquidScenery.PredatorFits(a.data.kind,next,Quaternion.LookRotation(heading),a.data.scale,next-a.data.position)} " +
                        $"turnout {(a.turnoutUntil>DefenseClock)} run {a.latchLeg}/{a.latchLegCount} backout {a.latchBackout}";
                    if(socket==Vector3.zero)
                    {
                        int hull=0,occupied=0,clear=0,sweep=0,viable=0;
                        string obstruction="";Vector3 open=default;
                        for(int k=0;k<LatchSocketCount;k++)
                        {
                            var site=LatchSocket(a,k);
                            var body=ContactPosition(a.data,site,out var surface);
                            var gate=LatchEntry(body,surface);
                            if(!OutsideAttackEntry(a.data.kind,body,-surface,a.data.scale) || !OutsideAttackEntry(a.data.kind,gate,-surface,a.data.scale))hull++;
                            else if(DefenseOccupied(body,null)||DefenseOccupied(gate,null))occupied++;
                            else if(!DefensePathClear(gate,body))clear++;
                            else if(!ClearPatrolLeg(a.data.kind,gate,body,-surface,a.data.scale))
                            {
                                sweep++;
                                if(string.IsNullOrEmpty(obstruction))
                                {
                                    var rot=Quaternion.LookRotation(-surface);
                                    var center=body+rot*Vector3.up*(.03f*a.data.scale);
                                    var shapes=Physics.OverlapCapsule(center+surface*(1.11f*a.data.scale),center-surface*(.69f*a.data.scale),.4f*a.data.scale,
                                        (Physics.DefaultRaycastLayers&~(1<<RaiderLayer))|(1<<Nereid.SquidCover.QueryLayer),QueryTriggerInteraction.Ignore);
                                    foreach(var shape in shapes)obstruction+=shape.name+"/";
                                }
                            }
                            else{viable++;open=site;}
                        }
                        state+=$" projected hull={hull} occupied={occupied} ray={clear} body={sweep} viable={viable} last={open:F2} obstruction={obstruction}";
                    }
                }
                if(victim)state+=$" target {a.target?.OwnerId} eligible {EligibleVictim(victim)} " +
                    $"mouth range {Vector3.Distance(SquidMouth(a.data),CaptiveChest(victim)):F2} " +
                    $"line {TonguePathClear(SquidMouth(a.data),CaptiveChest(victim),victim)} " +
                    $"diver {victim.transform.position:F2}";
                return state;
            }
            return "actor unavailable";
        }

        internal Collider DefenseFixtureBody(int id)
        {
            foreach(var a in attackers)if(a.data.id==id)return a.collider;
            return null;
        }

        internal bool DefenseFixtureContact(int id,out float gap,out Vector3 anchor)
        {
            gap=float.PositiveInfinity;
            anchor=default;
            if(!fieldView || fieldView.RaiderContactCount==0 ||
                !TryDefenseFight(id,out var actor) || !actor.shieldAttached ||
                !visibleAttackers.TryGetValue(id,out var view))return false;
            anchor=actor.shieldContact;
            gap=Vector3.Distance(anchor,view.root.TransformPoint(ShieldSnout(actor.kind)));
            return gap<=.087f && FitsOutsideShield(actor,view.root.position,view.root.rotation) &&
                FitsOutsideShield(actor,actor.position,Quaternion.LookRotation(actor.forward));
        }

        internal bool DefenseFixtureStretch(int id,Vector3 towards,out float extension)
        {
            extension=0;
            if(!visibleAttackers.TryGetValue(id,out var view) || view.remora.inverseLength<=0)return false;
            var s=view.remora;
            Vector3 grip=s.mouth+s.direction/s.inverseLength;
            Vector3 delta=s.Point(grip)-grip;
            extension=delta.magnitude;
            return extension>.65f && Vector3.Dot(delta.normalized,(towards-grip).normalized)>.90f &&
                (s.Point(s.mouth)-s.mouth).sqrMagnitude<.00001f;
        }

        internal void CapturePeelSkin(int id,string path)
        {
            UI.UiQaProbe.CapturePeerCamera(path,960,false);
            if(!visibleAttackers.TryGetValue(id,out var view) || view.remoraSkin==null)return;
            var saved=new System.Collections.Generic.List<(Renderer skin,MaterialPropertyBlock data)>();
            try
            {
                foreach(var skin in view.remoraSkin)
                {
                    if(!skin || !skin.enabled || !skin.sharedMaterial || !skin.sharedMaterial.HasProperty(PeelGrip))continue;
                    var original=new MaterialPropertyBlock();
                    skin.GetPropertyBlock(original);
                    saved.Add((skin,original));
                    skin.GetPropertyBlock(view.remoraMaterial);
                    view.remoraMaterial.SetVector(PeelGrip,Vector4.zero);
                    skin.SetPropertyBlock(view.remoraMaterial);
                }
                // Same camera, same simulation frame. Only the skin emission is muted.
                UI.UiQaProbe.CapturePeerCamera(System.IO.Path.ChangeExtension(path,"control.png"),960,false);
            }
            finally
            {
                foreach(var entry in saved)if(entry.skin)entry.skin.SetPropertyBlock(entry.data);
            }
        }

        internal bool SamplePeelGrip(int id,out Vector4 grip,out float radius)
        {
            grip=default;
            radius=0;
            if(!visibleAttackers.TryGetValue(id,out var view) || view.remoraSkin==null)return false;
            foreach(var part in view.remoraSkin)
            {
                if(!part || !part.enabled || !part.sharedMaterial || !part.sharedMaterial.HasProperty(PeelGrip))continue;
                part.GetPropertyBlock(view.remoraMaterial);
                grip=view.remoraMaterial.GetVector(PeelGrip);
                radius=view.remoraMaterial.GetFloat(PeelRadius)*Mathf.Lerp(.16f,1,grip.w);
                return true;
            }
            return false;
        }

        internal void DefenseFixtureSetIntegrity(float integrity)
        {
            if(!IsServerInitialized || Defense.phase!=DefensePhase.Assault)return;
            var s=Defense;
            integrity=Mathf.Clamp(integrity,0,s.maximum);
            if(integrity<s.integrity)HitField(s.integrity-integrity,FieldContact(DefenseCenter+Vector3.down*3+Vector3.right));
            else{s.integrity=integrity;activeRaid.integrity=integrity;defenseState.Value=s;}
        }

        internal void DefenseFixtureForceAssault()
        {
            if(!IsServerInitialized || !DefenseActive || Defense.breached)return;
            nextGroupAt=DefenseClock+1;
            AdvanceDefense(DefensePhase.Assault);
        }

        internal void DefenseFixtureEnd()
        {
            if(IsServerInitialized && DefenseActive)
                AdvanceDefense(DefensePhase.Resolution);
        }

        internal bool DefenseFixtureBegin(float deficit,int food)
        {
            if(food<=0 || deficit<=0)return false;
            return BeginDefense(new HungerReport{paid=Mathf.Clamp(Mathf.RoundToInt(food*(1-deficit)),0,food-1),
                required=food,deficit=deficit,outcome=FeedingOutcome.Underfed});
        }

        void OnGUI()
        {
            if(!NetworkObject || !IsServerInitialized || RaidWorld.Instance?.Team==null || !Nereid.NereidVessel.Active)return;
            if(Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.F9)
            {
                defenseTools=!defenseTools;
                if(defenseTools){Cursor.visible=true;Cursor.lockState=CursorLockMode.None;}
                Event.current.Use();
            }
            if(!defenseTools)return;
            GUILayout.BeginArea(new Rect(Screen.width-350,60,338,Screen.height-120),GUI.skin.box);
            GUILayout.Label("РћР±РѕСЂРѕРЅР° NEREID В· РґРёР°РіРЅРѕСЃС‚РёРєР° [F9]");
            var world=RaidWorld.Instance;var s=Defense;
            GUILayout.Label($"{s.phase}   В·   Р’РѕР»РЅР° {s.wave}   В·   {attackers.Count} РІ РІРѕРґРµ");
            GUILayout.Label($"Р‘СЋРґР¶РµС‚ {s.budget}   В·   Р Р°Р·СЂРµС€РµРЅРѕ {s.spent}   В·   РџРѕС‚РµСЂРё {s.lost}   В·   Р’РѕР·РІСЂР°С‚ {s.returned}");
            GUILayout.Label($"РќРµРґРѕРєРѕСЂРј {debugDeficit:P0}");
            debugDeficit=GUILayout.HorizontalSlider(debugDeficit,.01f,1);
            GUILayout.BeginHorizontal();GUILayout.Label("РђРїРїРµС‚РёС‚ / С†РёРєР»");
            debugAppetite=GUILayout.TextField(debugAppetite,6);debugCycle=GUILayout.TextField(debugCycle,6);
            GUILayout.EndHorizontal();
            if(GUILayout.Button("РќР°С‡Р°С‚СЊ РѕР±РѕСЂРѕРЅСѓ"))
            {
                if(int.TryParse(debugCycle,out int cycle))world.Team.feedingCycle=Mathf.Max(0,cycle);
                int food=int.TryParse(debugAppetite,out int units)?Mathf.Clamp(units,1,20000)*TeamProgress.FoodScale:world.Team.RequiredFood(world.progression);
                DefenseFixtureBegin(debugDeficit,food);
            }
            if(GUILayout.Button("РќР°С‡Р°С‚СЊ РїРµСЂРІС‹Р№ РЅР°Р»С‘С‚"))DefenseFixtureForceAssault();
            debugLarge=GUILayout.Toggle(debugLarge,"РљСЂСѓРїРЅР°СЏ РѕСЃРѕР±СЊ");
            foreach(DefenseSpecies kind in System.Enum.GetValues(typeof(DefenseSpecies)))
                if(GUILayout.Button(DefenseCreatureAssets.Name(kind)))DefenseFixtureSpawn(kind,debugLarge,groupSerial+1,7.5f);
            debugIntegrity=GUILayout.HorizontalSlider(debugIntegrity,0,Mathf.Max(1,s.maximum));
            if(GUILayout.Button("РЈСЃС‚Р°РЅРѕРІРёС‚СЊ РїСЂРѕС‡РЅРѕСЃС‚СЊ "+Mathf.RoundToInt(debugIntegrity)))DefenseFixtureSetIntegrity(debugIntegrity);
            if(GUILayout.Button("РџСЂРѕР»РѕРјРёС‚СЊ РїРѕР»Рµ"))DefenseFixtureSetIntegrity(0);
            if(GUILayout.Button("Р—Р°РІРµСЂС€РёС‚СЊ РѕР±РѕСЂРѕРЅСѓ"))DefenseFixtureEnd();
            foreach(var actor in attackers)
                GUILayout.Label($"{actor.data.id} / {actor.data.group}   {DefenseCreatureAssets.Name(actor.data.kind)}   {actor.data.pose}");
            GUILayout.EndArea();
        }
    }
}
#endif
