using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class DiverMotor
    {
        [ServerRpc(RequireOwnership=true)]
        internal void CmdTakeEquipmentCatch(int serial,long catchId,Vector3 aim) =>
            RaidWorld.Instance?.TakeEquipmentCatch(this,serial,catchId,aim);
    }

    public sealed partial class RaidWorld
    {
        internal static bool HasCatchOutlet(TechRig rig) => rig.kind == "vacuum";

        TechRig SightCatchOutlet(DiverMotor diver,Vector3 aim,TeamProgress state) =>
            SightCatchOutlet(diver.transform.position+Vector3.up*.6f,aim,state);

        TechRig SightCatchOutlet(Vector3 eye,Vector3 aim,TeamProgress state)
        {
            TechRig target=null;
            float best=tuning.interactionRange;
            foreach(var rig in state.rigs)
            {
                if(rig.depth!=CurrentDepth || !HasCatchOutlet(rig) || state.TechRank(rig.kind,"unlock")==0 ||
                   rig.mode!="placed")continue;
                var center=rig.position+TechRigShell.MountedOffset("vacuum",TechRigShell.VacuumOutletCenter);
                var radii=TechRigShell.VacuumOutletRadii*ExpeditionEquipmentArt.Size("vacuum");
                // Ray against the volume inside the visible basket, in unit-sphere coordinates.
                var scale=new Vector3(1/radii.x,1/radii.y,1/radii.z);
                var origin=Vector3.Scale(eye-center,scale);
                var ray=Vector3.Scale(aim,scale);
                float b=Vector3.Dot(origin,ray);
                float discriminant=b*b-ray.sqrMagnitude*(origin.sqrMagnitude-1);
                if (discriminant<0) continue;
                float root=Mathf.Sqrt(discriminant);
                if (-b+root<0) continue;
                float along=Mathf.Max(0,(-b-root)/ray.sqrMagnitude);
                if (along>=best || !ClearGearPath(eye,eye+aim*along)) continue;
                target=rig;
                best=along;
            }
            return target;
        }

        internal TechRig AimedCatchOutlet(DiverMotor diver,Camera camera) =>
            diver && camera && !diver.IsHelpless && !diver.IsTrapped && view?.rigs!=null ?
            SightCatchOutlet(camera.transform.position,camera.transform.forward,view) : null;

        internal bool PointAtCatchOutlet(DiverMotor diver,Camera camera,bool click)
        {
            var rig=AimedCatchOutlet(diver,camera);
            if(rig==null)return false;
            if(click)
            {
                if(rig.contents.Count==0)UI.UiRoot.Instance?.Toast("Контейнер пуст");
                else diver.CmdTakeEquipmentCatch(rig.serial,rig.contents[0].id,camera.transform.forward);
            }
            return true;
        }

        internal void TakeEquipmentCatch(DiverMotor diver,int serial,long catchId,Vector3 aim)
        {
            if(!(aim.sqrMagnitude>.99f && aim.sqrMagnitude<1.01f) || !RigRequest(diver) || Vector3.Dot(diver.AimDirection,aim)<.85f || diver.IsTrapped)return;
            var rig=SightCatchOutlet(diver,aim,team);
            if(rig==null || rig.serial!=serial || !diver.TryGetComponent<HarpoonTool>(out var tool))return;
            int row=rig.contents.FindIndex(item=>item.id==catchId);
            if(row<0 || rig.catchRevision == long.MaxValue){Publish();SkillReply(diver.Owner,false,"Этот экземпляр уже забрали");return;}
            var catchItem=rig.contents[row];
            bool saveFailedForCatch=false;
            bool CommitCatch()
            {
                saveFailedForCatch=!SaveTransaction();
                return !saveFailedForCatch;
            }
            if(!tool.TakeVacuumCatch(rig,catchItem,CommitCatch))
            {
                SkillReply(diver.Owner,false,saveFailedForCatch?"Не удалось сохранить выдачу":"Освободите руки и место для рыбы");
                return;
            }
            Publish();
            diver.ConfirmInteraction();
            SkillReply(diver.Owner,true,UI.ReelReadout.Species(catchItem.species));
        }
    }
}
