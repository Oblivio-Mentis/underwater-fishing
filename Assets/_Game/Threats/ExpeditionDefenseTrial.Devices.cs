#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    static partial class ExpeditionDefenseTrial
    {
        static async Awaitable DeviceOutlets(Report report,string folder)
        {
            var world=RaidWorld.Instance;
            var host=UI.UiRoot.Instance.Context.Player;
            Vector3 bay=default;bool clear=false;
            foreach(var fish in FishActor.ServerSchool)
            {
                if(!fish || fish.depthTier!=world.CurrentDepth)continue;
                var point=fish.transform.position+Vector3.up*2.7f;
                if(!MarineSpawn.InOpenWater(world.CurrentDepth,point,2.1f))continue;
                bay=point;clear=true;break;
            }
            report.Check(clear,"Found a wet bay outside the vessel.");
            foreach(var diver in DiverMotor.ServerDivers)
            {
                var spot=bay+Vector3.back*1.35f+Vector3.right*(diver==host?-.30f:.4f);
                diver.Teleport(spot);
                if(diver==host)host.LookAtConsole(bay);
            }
            var team=world.Team;
            var generator=team.AddRig("bubbles",bay,-1);
            var partner=team.AddRig("bubbles",bay+Vector3.right*1.8f,-1);
            generator.Detach();partner.Detach();
            team.techPurchases.Add(new TechPurchase{item="bubbles",upgrade="unlock",rank=1});
            await Awaitable.WaitForSecondsAsync(1.1f);
            host.LookAtConsole(generator.position);
            host.CmdTechUse(generator.serial,"alternate");
            await Wait(()=>generator.targetSerial==partner.serial,"authoritative pairing");
            await Awaitable.WaitForSecondsAsync(.4f);
            host.CmdTechUse(generator.serial,"use");
            await Wait(()=>generator.mode=="running","bubble curtain started via the owner's real use RPC");
            var ports=DeviceWaterPorts.Find("bubbles");
            int bursts=0,births=0,distinct=0;bool[] hit=new bool[ports.ports.Length];
            void Observe(WaterFxKind kind,Vector3 at,int count)
            {
                if(kind!=WaterFxKind.BubbleStream)return;
                for(int i=0;i<ports.ports.Length;i++)
                {
                    if((at-(bay+ports.ports[i])).sqrMagnitude>.02f*.02f)continue;
                    bursts++;births+=count;
                    if(!hit[i]){hit[i]=true;distinct++;}
                    break;
                }
            }
            WaterFx.Emitted+=Observe;
            float intensity=ports.intensity;
            try
            {
                await Wait(()=>distinct==ports.ports.Length,"stream emitted from each real generator socket",8);
                report.Check(true,$"Generator {generator.serial} reacted to normal paired/running state at {bay.ToString("F3")}; {distinct}/{ports.ports.Length} sockets within 2 cm, {births} actual particles.");
                UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"03-paired-generator.png"));
                int before=bursts;ports.intensity=0;
                await Awaitable.WaitForSecondsAsync(1.35f);
                report.Check(generator.mode=="running" && bursts==before,"Artist intensity zero suppressed all host births while the powered apparatus continued working.");
                ports.intensity=intensity;
                await Wait(()=>bursts>before,"restoring intensity resumed birth from an outlet");
                host.CmdTechUse(generator.serial,"use");
                await Wait(()=>generator.mode=="placed","shutdown accepted");
                await Awaitable.WaitForSecondsAsync(.35f);
                int stopped=bursts;
                await Awaitable.WaitForSecondsAsync(1.05f);
                report.Check(bursts==stopped,"An inactive unit produced no outlet bursts during the observation interval.");
            }
            finally{ports.intensity=intensity;WaterFx.Emitted-=Observe;}
            report.phase="done";
        }
    }
}
#endif
