#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Raid.Nereid
{
    internal sealed partial class TourReview
    {
        async Awaitable GatePeer(string action,int rank)
        {
            Step(action+" crew "+rank);
            Signal(action+"-"+rank);
            await Until(()=>File.Exists(Mark(action+"-done-"+rank)),48);
        }

        async Awaitable BoardLock(int rank)
        {
            await Walk("Cross service hall",.66f,-14.08f);
            await Walk("Equipment entry",1.24f,-17.35f);
            await Walk("Pass expedition lockers",.2f,-23.25f);
            await Walk("Vestibule below bridge",0,-28.50f);
            await LockMove("Cross cabin gate",1.43f,0);
            await ChamberBerth(rank,false);
        }

        async Awaitable ChamberBerth(int rank,bool returning)
        {
            Vector3 seat=rank switch {
                1=>new(3.42f,1.01f,-1.43f),
                2=>new(4.86f,1.04f,1.35f),
                3=>new(6.34f,1.01f,1.38f),
                _=>returning?new(2.31f,1.00f,1.60f):new(6.69f,1.0f,-1.62f)
            };
            await LockMove("Along central chamber aisle",seat.x,0,seat.y);
            await LockMove("Chamber station "+rank,seat.x,seat.z,seat.y);
        }

        async Awaitable LeaveForOcean(int rank)
        {
            await LockMove("Leave the pressure station",chamber.transform.InverseTransformPoint(owner.transform.position).x,0,1.18f);
            await LockMove("Approach open sea sill",7.65f,0,1.18f);
            await LockMove("Swim across outer door",10.02f,0,1.21f);
            // Remain in the boarding approach, before the procedural seabed beyond the stern.
            await LockMove("Ocean muster "+rank,rank==0?14.8f:16.5f,(rank-1.5f)*1.77f,2.4f);
            if(chamber.Contains(owner.transform.position) || owner.IsInside)throw new InvalidOperationException("The diver did not leave the wet chamber. "+this);
        }

        async Awaitable ReturnToLock(int rank)
        {
            await LockMove("Align with the sea gate from open water",14.8f,0,2.4f);
            await LockMove("Approach from sea",10.05f,0,1.2f);
            await LockMove("Return across sea sill",7.39f,0,1.20f);
            await ChamberBerth(rank,true);
        }

        async Awaitable BackAboard(int rank)
        {
            await LockMove("Dry side of chamber",1.36f,0);
            await LockMove("Walk through cabin gate",-1.47f,0);
            // Park beyond the crossing; never stand in the door's occupancy volume.
            await Walk("Clear the transverse passage",0,-28.0f);
            await Walk("Dry muster "+rank,-.95f+rank*.61f,-26.4f+rank*.40f);
            if(!owner.IsInside || chamber.Contains(owner.transform.position))
                throw new InvalidOperationException("Dry deck handoff failed. "+this);
        }

        async Awaitable Press(int index)
        {
            var pad=chamber.GetPad(index);
            if(!pad)throw new InvalidOperationException("Missing physical pressure pad "+index);
            var target=pad.GetComponent<Collider>().bounds.center;
            await Look(index==2?"Aim at inlet control":"Aim at drain control",target,.65f);
            double until=Now+3.5;
            while(AirlockPad.Aimed(owner,camera)!=pad || !chamber.ValidatePress(owner,(byte)index,camera.transform.forward,out _))
            {if(Now>until)throw new InvalidOperationException("Physical and server pressure-pad sight mismatch. "+this);owner.TourDrive(Vector3.zero,target);await Tick();}
            pad.Press(owner);
            await Until(()=>world.Airlock.Busy,3);
        }

        async Awaitable Transition(bool flooding)
        {
            var target=flooding?AirlockPhase.OuterOpen:AirlockPhase.InnerOpen;
            var doors=chamber.GetComponent<NereidPressureDoors>();
            Step(flooding?"Observe both doors seal and chamber flood":"Observe both doors seal and chamber drain");
            double deadline=Now+26;
            bool captured=false, outletCaptured=false;
            bool artwork = Array.IndexOf(Environment.GetCommandLineArgs(), "-nereid-art-pairs") >= 0;
            while(world.Airlock.Phase!=target)
            {
                if(Now>deadline)throw new TimeoutException(ToString());
                var stage=world.Airlock;
                if(stage.Water>.20f && stage.Water<.78f && !captured && stage.Inner<.01f && stage.Outer<.01f)
                {
                    if(!doors.waterSurface || !doors.waterSurface.gameObject.activeInHierarchy)
                        throw new InvalidOperationException("The filling chamber has no visible water surface.");
                    var center=chamber.transform.TransformPoint(new Vector3(4.65f,doors.waterSurface.localPosition.y,.28f));
                    owner.TourDrive(Vector3.zero,center);
                    if((flooding?state.fill:state.drain) && Vector3.Dot(camera.transform.forward,(center-camera.transform.position).normalized)>.78f)
                    {
                        UI.UiQaProbe.CaptureArtView(Path.Combine(folder,flooding?"chamber-filling.png":"chamber-draining.png"),960);
                        captured=true;
                    }
                }
                else if (artwork && flooding && captured && !outletCaptured && stage.Water>.34f && stage.Water<.76f && doors.floodOutlet)
                {
                    Vector3 targetPoint=doors.floodOutlet.position + chamber.transform.TransformVector(new Vector3(0,-.48f,-.38f));
                    owner.TourDrive(Vector3.zero,targetPoint);
                    if (Vector3.Dot(camera.transform.forward,(targetPoint-camera.transform.position).normalized)>.98f)
                    {
                        UI.UiQaProbe.CaptureArtView(Path.Combine(folder,"discharge-and-foam.png"));
                        outletCaptured=true;
                    }
                }
                else owner.TourDrive(Vector3.zero,chamber.transform.TransformPoint(new Vector3(flooding?3.5f:5.8f,1.22f,0)));
                await Tick();
            }
            if((flooding?!state.fill:!state.drain) || Mathf.Abs(doors.MeasuredOpening(flooding)-1)>.13f ||
                doors.MeasuredOpening(!flooding)>.13f)
            {
                // The state and interpolated physical leaves can arrive on different frames.
                await Until(()=>(flooding?state.fill:state.drain) && doors.MeasuredOpening(flooding)>.91f &&
                    doors.MeasuredOpening(!flooding)<.09f,2);
            }
        }

        async Awaitable LockHost()
        {
            for(int i=1;i<crew.Length;i++)await GatePeer("enter",i);
            await BoardLock(0);
            state.allAboard=DiverMotor.ServerDivers.Count==expected && DiverMotor.ServerDivers.All(d=>d && chamber.Contains(d.transform.position));
            if(!state.allAboard)throw new InvalidOperationException("The complete crew did not fit inside the working chamber.");
            await Look("Four watch positions in the lock",chamber.transform.TransformPoint(new(4.35f,1.44f,.50f)),1.15f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"crew-aboard.png"),960);
            await Press(2);
            await Transition(true);
            for(int i=1;i<crew.Length;i++)await GatePeer("sea",i);
            await LeaveForOcean(0);
            state.allInOcean=DiverMotor.ServerDivers.All(d=>d && !chamber.Contains(d.transform.position) && !d.IsInside);
            if(!state.allInOcean)throw new InvalidOperationException("One or more crew failed to reach the ocean through the open sluice.");
            await Look("Ocean looking back at the sponson",chamber.transform.TransformPoint(new(5.66f,1.55f,0)),1.40f);
            UI.UiQaProbe.CapturePeerCamera(Path.Combine(folder,"crew-in-ocean.png"),960);
            for(int i=1;i<crew.Length;i++)await GatePeer("return",i);
            await ReturnToLock(0);
            if(!DiverMotor.ServerDivers.All(d=>d && chamber.Contains(d.transform.position)))
                throw new InvalidOperationException("Cannot start drainage until the whole crew returns.");
            await Press(1);
            await Transition(false);
            for(int i=1;i<crew.Length;i++)await GatePeer("deck",i);
            await BackAboard(0);
            state.allBackOnDeck=DiverMotor.ServerDivers.All(d=>d && d.IsInside && !chamber.Contains(d.transform.position)) &&
                world.Airlock.Water<.01f;
            if(!state.allBackOnDeck)throw new InvalidOperationException("Crew or water disagrees with the dry terminal state.");
            await Look("Return to the lit deck",hull.TransformPoint(new(0,1.5f,-9.94f)),1f);
        }

        async Awaitable PeerTurn(string command,Func<Awaitable> movement)
        {
            Step("Hold for "+command);
            await Until(()=>File.Exists(Mark(command+"-"+state.rank)),235);
            await movement();
            Signal(command+"-done-"+state.rank);
        }

        async Awaitable LockPeer()
        {
            await PeerTurn("enter",async ()=>
            {
                await Walk("Guest aft crossover",0,-7.10f);
                await Walk("Guest main arch",0,-9.94f);
                await BoardLock(state.rank);
            });
            await PeerTurn("sea",()=>LeaveForOcean(state.rank));
            await PeerTurn("return",()=>ReturnToLock(state.rank));
            await PeerTurn("deck",()=>BackAboard(state.rank));
            Step("Wait for crew sign-off");
            await Until(()=>File.Exists(Mark("finish")),30);
        }
    }
}
#endif
