#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using Raid.Nereid;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable SurfaceShots(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var host=UI.UiRoot.Instance.Context.Player;
            var tool=host.GetComponent<HarpoonTool>();
            var field=UnityEngine.Object.FindAnyObjectByType<DefenseFieldView>();
            tool.DefenseFixtureSelect(0);
            await Wait(()=>tool.ActiveSlot==0,"equipped harpoon");
            Vector3 contact=default,stand=default;
            bool lane=false;
            for(int i=0;i<48 && !lane;i++)
            {
                var outward=Quaternion.AngleAxis(i*15,Vector3.up)*field.transform.right;
                var point=field.ContactFrame(field.transform.position+outward*10+Vector3.down*(2+i/24),out var normal);
                var eye=point+normal*3;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,eye-Vector3.up*.6f,.65f))continue;
                if(Physics.Linecast(eye,point-normal*.36f,out _,tool.tuning.hitMask,QueryTriggerInteraction.Ignore))continue;
                contact=point;stand=eye;lane=true;
            }
            report.Check(lane,"Found open water and a clear physical lane through the permeable membrane.");
            int impulses=0;
            void Transit(WaterFxKind k,Vector3 p,int n){if(k==WaterFxKind.Energy && Vector3.Distance(p,contact)<1)impulses+=n;}
            WaterFx.Emitted+=Transit;
            try { await Shoot(stand,contact,"01-field-crossing"); } finally {WaterFx.Emitted-=Transit;}
            report.Check(impulses>0,$"Actual shot crossed the membrane and produced {impulses} local energy particles.");
            lane=false;
            var reef=UnityEngine.Object.FindAnyObjectByType<NereidReef>();
            foreach(var rock in reef.GetComponentsInChildren<Collider>())
            {
                if(lane)break;
                if(!rock.enabled || rock.isTrigger || rock==reef.Seabed)continue;
                var bounds=rock.bounds;
                for(int i=0;i<10 && !lane;i++)
                {
                    var side=(Quaternion.AngleAxis(36*i,Vector3.up)*Vector3.forward+Vector3.up*.2f).normalized;
                    var eye=bounds.center+side*(bounds.extents.magnitude+2f);
                    if(!MarineSpawn.InOpenWater(world.CurrentDepth,eye-Vector3.up*.6f,.65f))continue;
                    if(!HarpoonTool.AimCast(tool.tuning,eye,-side,out var hit) || hit.collider!=rock || hit.distance<1.5f)continue;
                    stand=eye;contact=hit.point;lane=true;
                }
            }
            report.Check(lane,"Found a reachable rock face hit by the physical harpoon ray.");
            int rockFlecks=0;
            void Impact(WaterFxKind k,Vector3 p,int n){if(k==WaterFxKind.Impact && Vector3.Distance(p,contact)<1.1f)rockFlecks+=n;}
            WaterFx.Emitted+=Impact;
            try{await Shoot(stand,contact,"02-rock-contact");}finally{WaterFx.Emitted-=Impact;}
            report.Check(tool.LastShotSurface==HarpoonSurface.Reef && rockFlecks>0,
                $"Server recognized a reef face; {rockFlecks} local impact particles at the hit.");
            report.phase="done";

            async Awaitable Shoot(Vector3 eye,Vector3 aim,string name)
            {
                host.Teleport(eye-Vector3.up*.60f);
                float start=Time.unscaledTime,ready=start+1f;
                while(Time.unscaledTime<ready){host.LookAtConsole(aim);await Awaitable.NextFrameAsync();}
                host.LookAtConsole(aim);Physics.SyncTransforms();
                int prior=tool.ShotSequence;
                tool.DefenseFixtureFire();
                await Wait(()=>tool.ShotSequence>prior,"server accepted "+name,2);
                await Awaitable.WaitForSecondsAsync(.16f);
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,name+".png"));
                await Awaitable.WaitForSecondsAsync(1);
            }
        }
    }
}
#endif
