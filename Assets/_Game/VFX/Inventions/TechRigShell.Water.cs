using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    public sealed partial class TechRigShell
    {
        DeviceWaterPorts.Outlets outlets;
        float nextWater, lastAir;
        int waterLoad, portIndex;
        string lastFlight;
        Vector3 lastPosition;

        void PresentWaterAtPorts(TechRig rig,bool first)
        {
            if(first)outlets=DeviceWaterPorts.Find(rig.kind);
            if(outlets==null)return;
            var at=transform.position;
            int load=rig.contents.Count;
            if(!first)
            {
                var travel=at-lastPosition;
                var velocity=Vector3.ClampMagnitude(travel/Mathf.Max(.001f,Time.deltaTime),8);
                if(rig.kind=="mail" && (lastFlight=="transit")!=(rig.flight=="transit"))
                    Port(WaterFxKind.Jet,.8f);
                if(rig.kind=="cage" && lastMode!="captured" && rig.mode=="captured")
                    Port(WaterFxKind.Mechanical,.65f);
                if(load!=waterLoad && rig.kind is "farm" or "trap" or "vacuum")
                    Port(load>waterLoad?WaterFxKind.TailWash:WaterFxKind.Feedback,.52f);
                if(rig.kind=="net" && rig.mode!=lastMode && rig.mode is "netting" or "working")
                    Port(WaterFxKind.Jet,.55f);
                if(rig.kind=="oxygen" && rig.air<lastAir-.001f && Time.time>=nextWater)
                {
                    Port(WaterFxKind.BubbleStream,.63f);
                }
                if(Time.time>=nextWater && rig.health>0)
                {
                    if(rig.kind=="bubbles" && rig.mode=="running")
                    {
                        Port(WaterFxKind.BubbleStream,.85f);
                    }
                    else if(rig.kind=="robot" && !string.IsNullOrEmpty(rig.flight) && travel.sqrMagnitude>.000001f && travel.sqrMagnitude<1)
                    {
                        Port(WaterFxKind.Jet,.48f,velocity*.32f);
                    }
                    else if(rig.kind=="lure" && rig.mode=="running")
                    {
                        Port(WaterFxKind.TailWash,.62f);
                    }
                    else if(rig.kind=="magnet" && (rig.mode=="running" || rig.flight=="pull"))
                    {
                        Port(WaterFxKind.Energy,.35f);
                    }
                    else if(rig.kind=="winch" && rig.operatorId>=0 && (rig.towDiver>=0 || rig.towCargo!=0))
                    {
                        Port(WaterFxKind.MicroBubbles,.36f);
                    }
                }
            }
            else nextWater=Time.time+Mathf.Repeat(rig.serial*.077f,.5f);
            waterLoad=load; lastFlight=rig.flight; lastAir=rig.air; lastPosition=at;
        }

        void Port(WaterFxKind kind,float power,Vector3 velocity=default)
        {
            if (outlets.ports == null || outlets.ports.Length == 0) return;
            portIndex %= outlets.ports.Length;
            var point=outlets.ports[portIndex];
            portIndex=(portIndex+1)%outlets.ports.Length;
            var direction=outlets.device=="lure"?point.normalized:outlets.direction;
            WaterFx.Emit(kind,transform.TransformPoint(point),transform.TransformDirection(direction),
                power*outlets.intensity,velocity);
            nextWater=Time.time+Mathf.Max(.04f,outlets.interval);
        }
    }
}
