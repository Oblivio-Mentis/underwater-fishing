using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        [ServerRpc] public void CmdTechBuy(string id,string upgrade,int expectedRank,int revision) =>
            RaidWorld.Instance?.BuyTechnology(this,id,upgrade,expectedRank,revision);
        [ServerRpc] public void CmdTechUse(int serial,string action) => RaidWorld.Instance?.UseTechnology(this,serial,action);
        internal float equipmentPace=1;
    }

    public sealed partial class RaidWorld
    {
        readonly Dictionary<int,float> rigRequests=new();
        bool RigRequest(DiverMotor diver,bool throttle=true)
        {
            if(!IsServerInitialized || team==null || saveFailed || transitionRemaining>0 || !diver || diver.IsHelpless ||
               diver.Owner?.IsAuthenticated!=true || diver.Owner.FirstObject!=diver.NetworkObject) return false;
            if(!throttle)return true;
            if(rigRequests.TryGetValue(diver.OwnerId,out float previous) && Time.unscaledTime-previous<.18f)return false;
            rigRequests[diver.OwnerId]=Time.unscaledTime;
            return true;
        }

        internal void BuyTechnology(DiverMotor diver,string id,string upgrade,int rank,int revision)
        {
            if(team?.CanBuyUpgrades!=true){if(diver)SkillReply(diver.Owner,false,"Покупка улучшений доступна ночью");return;}
            if(!RigRequest(diver) || team.Player(ProgressKey(diver))==null || !ShipConsole.CanUseKind(diver,ShipConsoleKind.SkillTree))return;
            bool ok=team.TryBuyTech(id,upgrade,rank,revision,SaveTransaction,out var reason);
            if(ok){Publish();diver.ConfirmInteraction();}
            SkillReply(diver.Owner,ok,reason,purchased:ok);
        }

        bool Engaged(int owner) => team.rigs.Exists(r=>r.operatorId==owner || r.helperId==owner || r.baitId==owner);
        internal bool HaulingEquipment(DiverMotor diver)
        {
            if(!diver || !NetworkObject || diver.OwnerId<0)return false;
            var state=IsServerInitialized?team:view;
            if(state?.rigs==null)return false;
            foreach(var r in state.rigs)if(r.Carrying(diver.OwnerId))return true;
            return false;
        }

        void ReleaseTechOwner(int owner)
        {
            if(team?.rigs==null || owner<0)return;
            rigRequests.Remove(owner);
            CancelRackOrder(owner);
            foreach(var r in team.rigs)
            {
                if(r.mode=="netting" && (r.operatorId==owner || r.helperId==owner)){DropNet(r);continue;}
                if(r.baitId==owner){r.Detach();r.mode="placed";r.progress=r.timer=0;}
                if(r.helperId==owner)r.helperId=-1;
                if(r.towDiver==owner)r.towDiver=-1;
                if(r.operatorId!=owner)continue;
                if(r.mode=="carried" && r.helperId>=0){r.operatorId=r.helperId;r.helperId=-1;continue;}
                if(r.flight=="piloted")LoseRobotSignal(r);
                if(r.baitId>=0)r.operatorId=-1;
                else r.Detach();
            }
        }
        static DiverMotor TechDiver(int id)
        {
            if(id<0)return null;
            foreach(var diver in DiverMotor.ServerDivers)if(diver && diver.OwnerId==id && !diver.IsHelpless)return diver;
            return null;
        }
        static bool Heavy(TechRig rig) => rig.kind is "cage" or "net" or "winch" or "vacuum" || rig.contents.Count>2;
        static float Footprint(string kind) => ExpeditionEquipmentArt.Size(kind) * (kind=="vacuum"?.82f*TechRigShell.VacuumScale:kind=="cage"?.82f:kind is "farm" or "robot"?.55f:kind=="charge"?.14f:.38f);
        // The cage frame's two side rails and the top lifting bar are visible from
        // different sides of its carrier. A second hand must reach exposed steel.
        static readonly Vector3[] CageGrips={
            new(-.72f,.48f,0),new(.72f,.48f,0),new(0,.93f,-.46f)
        };
        static readonly RaycastHit[] cageFrameHits=new RaycastHit[12];
        static bool GripOnThisSide(Vector3 center,Vector3 point,int carrier)
        {
            Vector3 frame=center-point;
            float length=frame.magnitude;
            int count=Physics.RaycastNonAlloc(point,frame/length,cageFrameHits,length,~0,QueryTriggerInteraction.Ignore);
            if(count==cageFrameHits.Length)return false;
            for(int i=0;i<count;i++)
            {
                var person=cageFrameHits[i].collider.GetComponentInParent<DiverMotor>();
                if(!person || person.OwnerId!=carrier)return false;
            }
            return true;
        }

        internal static bool ReachableCageGrip(Vector3 eye,TechRig rig,float range,out Vector3 grip)
        {
            grip=rig.position;
            if(rig.kind!="cage" || rig.mode!="carried" || (grip-eye).sqrMagnitude>range*range)return false;
            var rotation=Quaternion.Euler(0,rig.yaw,0);
            float scale=ExpeditionEquipmentArt.Size("cage");
            var center=rig.position+Vector3.up*TechRigShell.MountLift("cage");
            foreach(var frame in CageGrips)
            {
                var point=center+rotation*(frame*scale);
                if((point-eye).sqrMagnitude>range*range ||
                   Physics.Linecast(eye,point,~0,QueryTriggerInteraction.Ignore) || !GripOnThisSide(center,point,rig.operatorId))continue;
                grip=point;return true;
            }
            return false;
        }

        internal void UseTechnology(DiverMotor diver,int serial,string action)
        {
            if(!RigRequest(diver))return;
            var r=team.rigs.Find(x=>x.serial==serial);
            if(r==null || r.depth!=CurrentDepth || r.mode=="dropped" ||
                r.kind!="basket" && team.TechRank(r.kind,"unlock")==0)return;
            int who=diver.OwnerId;
            bool carried=r.Carrying(who), bound=carried || r.baitId==who || r.operatorId==who || r.helperId==who;
            bool remote=r.kind=="cage" && r.baitId>=0 ||
                r.kind=="winch" && team.TechRank("winch","remote")>0;
            if(r.kind=="mail" && r.flight=="transit")return;
            var eye=diver.transform.position+Vector3.up*.65f;
            float range=remote && (action is "use" or "alternate")?Mathf.Max(4,r.kind=="cage"?TechCatalog.Find("cage").radius*3:TechCatalog.Find(r.kind).range):tuning.interactionRange;
            if(!bound && (Vector3.Distance(eye,r.position)>range || Physics.Linecast(eye,r.position,~0,QueryTriggerInteraction.Ignore)))
            {
                if(action!="carry" || !ReachableCageGrip(eye,r,range,out _))return;
            }
            if(diver.IsTrapped && r.baitId!=who)return;
            if(action=="carry")
            {
                if(carried)
                {
                    if(r.helperId==who){r.helperId=-1;}
                    else
                    {
                        if(r.kind=="charge")return;
                        if(!FindInstallationSite(diver,r.kind,r.serial,diver.AimDirection,team,out var at,out var yaw,out var reason))
                        {SkillReply(diver.Owner,false,reason);return;}
                        r.Detach();r.position=r.anchor=at;r.yaw=yaw;r.localStock=null;r.timer=0;r.progress=0;
                    }
                }
                else if(!Engaged(who) && r.mode=="carried" && r.helperId<0 && Heavy(r) && diver.GetComponent<HarpoonTool>()?.HandsFull!=true){r.helperId=who;}
                else if(!Engaged(who) && r.baitId<0 && r.operatorId<0 && (r.mode is "placed" or "captured" or "damaged" or "closed" or "working") &&
                    diver.GetComponent<HarpoonTool>()?.HandsFull!=true)
                {r.mode="carried";r.operatorId=who;r.helperId=-1;}
                else return;
            }
            else if(action=="release" && carried)
            {
                if(r.operatorId==who && r.helperId>=0){r.operatorId=r.helperId;r.helperId=-1;}
                else if(r.helperId==who)r.helperId=-1;
                else r.Detach();
            }
            else if(action=="unload")
            {
                if(r.contents.Count==0)return;
                bool onboard=Vector3.Distance(r.position,CargoLoadingPosition)<=tuning.interactionRange;
                if(onboard)
                {
                    int moved=team.SettleRigCargo(r,progression,false,SaveTransaction);
                    if(moved==0){SkillReply(diver.Owner,false,"Разгрузка не завершена. Проверьте грузовую клеть и сохранение");return;}
                    if(r.contents.Count>0){SkillReply(diver.Owner,false,"Клеть занята или заполнена");}
                }
                else if(r.kind!="cage" && r.kind!="basket" && !Engaged(who) && diver.GetComponent<HarpoonTool>()?.HandsFull!=true &&
                    team.rigs.FindAll(x=>x.kind=="basket").Count<tuning.maxSampleBaskets)
                {
                    if(!team.PackRigBasket(r,tuning.sampleBasketCapacity,diver.transform.position,who,SaveTransaction))
                    {SkillReply(diver.Owner,false,"Не удалось записать передачу улова");return;}
                }else return;
                Publish();return;
            }
            else if(action=="repair")
            {
                if(!team.RepairRig(r,tuning.rigRepairScrap,SaveTransaction))
                {SkillReply(diver.Owner,false,"Ремонт не завершён. Проверьте состояние, материалы и сохранение");return;}
                Publish();return;
            }
            else if(action is "use" or "alternate")
            {
                if(diver.IsInside || r.health<=0 || (r.mode=="carried" && !carried) || (!bound && Engaged(who)))return;
                if(!UseActiveRig(r,diver,action,diver.AimDirection) && !UseIndustrialRig(r,diver,action,diver.AimDirection))return;
            }
            else return;
            Publish();Save();
        }

        void StartTech()
        {
            rigRequests.Clear();
            netSweeps.Clear();
            foreach(var r in team.rigs)
            {
                bool lostBait=r.baitId>=0 && r.kind=="cage";
                bool armedLure=r.baitId<0 && r.kind=="cage" && r.mode=="armed";
                r.Detach();
                if(lostBait){r.mode="placed";r.timer=r.progress=0;}
                else if(armedLure)r.mode="armed";
                if(r.flight=="piloted")LoseRobotSignal(r);
            }
        }
        void TickTech(float dt)
        {
            foreach(var diver in DiverMotor.ServerDivers)if(diver)diver.equipmentPace=1;
            for(int i=team.rigs.Count-1;i>=0;i--)
            {
                var r=team.rigs[i];
                if(r.mode=="dropped" || r.kind!="basket" && team.TechRank(r.kind,"unlock")==0)continue;
                var carrier=TechDiver(r.operatorId);
                var helper=TechDiver(r.helperId);
                if(r.baitId>=0 && !TechDiver(r.baitId)){r.baitId=-1;if(r.mode=="armed")r.mode="placed";}
                if(r.helperId>=0 && !helper)r.helperId=-1;
                if(r.operatorId>=0 && !carrier && r.mode!="carried")r.operatorId=-1;
                if(r.mode=="carried")
                {
                    if(!carrier && helper){carrier=helper;r.operatorId=r.helperId;r.helperId=-1;helper=null;}
                    if(!carrier){r.Detach();}
                    else
                    {
                        if(helper && Vector3.Distance(carrier.transform.position,helper.transform.position)>tuning.interactionRange)
                        {helper=null;r.helperId=-1;}
                        Vector3 target=helper?(carrier.transform.position+helper.transform.position)*.5f:
                            carrier.transform.position+carrier.transform.forward*(Footprint(r.kind)+.35f);
                        target+=Vector3.up*.45f;
                        float factor=Heavy(r)?(helper?tuning.teamTowSpeed:tuning.soloTowSpeed):.9f;
                        if(r.kind=="cage" && r.contents.Count>0)
                        {
                            if(!helper && team.TechRank("cage","compact")==0)
                            {
                                // Keep the first grip so a teammate can take the second handle.
                                carrier.equipmentPace = 0;
                                continue;
                            }
                            if(!helper)factor=tuning.teamTowSpeed;
                        }
                        carrier.equipmentPace=factor;if(helper)helper.equipmentPace=factor;
                        var delta=target-r.position;
                        float len=delta.magnitude;
                        if(len>0.001f)
                        {
                            var dir=delta/len;
                            if(Physics.SphereCast(r.position,Footprint(r.kind)*.75f,dir,out var hit,len,~0,QueryTriggerInteraction.Ignore) &&
                               !hit.collider.GetComponentInParent<DiverMotor>())target=r.position+dir*Mathf.Max(0,hit.distance-.02f);
                        }
                        r.position=Vector3.MoveTowards(r.position,target,Mathf.Max(1,carrier.tuning.swimSpeed)*dt*1.5f);
                        if(Vector3.Distance(r.position,carrier.transform.position)>tuning.interactionRange)r.Detach();
                    }
                }
                TickActiveRig(r,dt);
                TickIndustrialRig(r,dt);
                TickV6EquipmentDelivery(r,dt);
                if(r.mode=="spent")team.rigs.RemoveAt(i);
            }
            SendChargeMotion();
        }
    }
}
