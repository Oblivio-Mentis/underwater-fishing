using System.Collections.Generic;
using UnityEngine;
using Raid.VisualSlice;

namespace Raid.Nereid
{
    // Only the rebuilt scene supplies this component. Previous scenes keep their original bounds/hoist presentation.
    [DefaultExecutionOrder(500)]
    public sealed class NereidVessel : MonoBehaviour
    {
        public static NereidVessel Active { get; private set; }
        public const float GalleryAftFoot=-6.75f, GalleryAftTop=-4.5f, GalleryBowTop=3f, GalleryBowFoot=5.45f;
        public Bounds[] sealedRooms;
        [Tooltip("Designer-editable mouth opening used by the diver swallow check.")]
        public NereidJawVolume jaws;
        [Header("Wildlife arrivals (metres from the hull)")]
        [Min(0)] public float fishArrivalClearance = 30f;
        [Min(0)] public float predatorArrivalClearance = 40f;
        [Min(.1f)] public float indoorGravity=18f;
        [Min(0)] public float indoorJumpHeight=.8f;
        [Min(0)] public float indoorWalkSpeed=4.5f;
        public Vector3[] cargoRail;
        public NereidCargoRail authoredRail;
        public LineRenderer hoistCable;
        readonly Dictionary<Material, Material> cladding = new();
        RaidWorld world;
        NereidAirlock airlock;
        NereidShipLayout authoredRooms;
        internal NereidDeckExtension DeckExtension { get; private set; }
        CargoBasket basket;
        CargoLandingSilt landingSilt;
        NereidReef grounds;
        CageReceivingHopper hopper;
        TeamProgress observed;
        float seenAt,railVisual=-1;
        internal float HoistAnimation {get;private set;}
        internal HoistPhase PresentedHoistPhase {get;private set;}


        void Awake()
        {
            Active=this;
            authoredRooms=GetComponentInChildren<NereidShipLayout>();
            airlock=NereidAirlock.Install(transform);
            DeckExtension=NereidDeckExtension.Install(this);
            if (!authoredRail) InstallLegacyDressing();
            grounds=FindAnyObjectByType<NereidReef>();
        }

        void InstallLegacyDressing()
        {
            NereidServiceFittings.Install(transform,airlock);
            gameObject.AddComponent<NereidHullLighting>();
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                NereidSurfaceFinish.Clad(transform, transform.Find("Nereid_Exterior"), cladding);
                var factory = FindAnyObjectByType<Factory.FactoryVisuals>();
                if (factory != null) NereidSurfaceFinish.Clad(factory.transform, null, cladding);
            }
        }
        void OnDestroy()
        {
            if (Active == this) Active = null;
            foreach (var material in cladding.Values) Destroy(material);
        }

        public bool ContainsSealed(Vector3 point)
        {
            if(airlock!=null&&airlock.Contains(point))return !airlock.IsSubmerged(point+Vector3.up*.6f);
            if(authoredRooms) return authoredRooms.ContainsSealed(point);
            point=transform.InverseTransformPoint(point);
            if(DeckExtension!=null && NereidDeckExtension.TryGround(point,out _))return true;
            if(sealedRooms==null)return false;
            foreach(var room in sealedRooms)if(room.Contains(point))return true;
            return false;
        }
        internal float HullDistanceSquared(Vector3 point)
        {
            float nearest = float.PositiveInfinity;
            if (authoredRooms)
                foreach (var volume in authoredRooms.dryCompartments)
                    if (volume.room)
                        nearest = Mathf.Min(nearest, DistanceToRoom(volume.room, volume.localBounds, point));
            if (float.IsPositiveInfinity(nearest) && sealedRooms != null)
                foreach (var room in sealedRooms)
                    nearest = Mathf.Min(nearest, DistanceToRoom(transform, room, point));
            return float.IsPositiveInfinity(nearest) ? (point - transform.position).sqrMagnitude : nearest;
        }

        static float DistanceToRoom(Transform frame, Bounds room, Vector3 point)
        {
            var closest = room.ClosestPoint(frame.InverseTransformPoint(point));
            return (frame.TransformPoint(closest) - point).sqrMagnitude;
        }

        public bool ContainsWalkingDeck(Vector3 point)
        {
            return airlock!=null&&airlock.Contains(point)?!airlock.IsSubmerged(point):ContainsSealed(point);
        }

        internal bool OutsideDefenseHull(Vector3 center,Vector3 heading,float scale)
        {
            Vector3 span=heading*(.85f*scale);
            Vector3 shoulders=Vector3.Cross(Vector3.up,heading)*(.40f*scale);
            return !ContainsSealed(center) && !ContainsSealed(center+span) && !ContainsSealed(center-span) &&
                !ContainsSealed(center+shoulders) && !ContainsSealed(center-shoulders) && !ContainsSealed(center+Vector3.up*(.42f*scale));
        }

        internal Transform ObservationRoom()
        {
            if(!authoredRooms)return null;
            foreach(var volume in authoredRooms.dryCompartments)
                if(volume.room && volume.room.name=="ObservationHall")return volume.room;
            return null;
        }

        public bool InsideJaws(Vector3 chest)
        {
            return jaws ? jaws.Contains(chest) : NereidJawVolume.LegacyContains(transform.InverseTransformPoint(chest));
        }

        void LateUpdate()
        {
            if(world==null)world=RaidWorld.Instance;
            if(world==null||world.NetworkObject==null||!world.IsClientInitialized&&!world.IsServerInitialized)return;
            var state=world.IsServerInitialized?world.Team:world.View;
            bool hasRail=authoredRail && authoredRail.Ready;
            if(state==null || world.container==null || (!hasRail && (cargoRail==null || cargoRail.Length<2)))return;
            if (state.rulesetId == TeamProgress.CurrentRuleset)
            {
                if (world.container.gameObject.activeSelf) world.container.gameObject.SetActive(false);
                if (hoistCable && hoistCable.enabled) hoistCable.enabled = false;
                return;
            }
            if(basket==null)
            {
                basket=CargoBasket.Install(world);
                if(basket==null)return;
                if(world.IsClientInitialized)WetCargoShoal.Attach(world);
                if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                    landingSilt=basket.GetComponent<CargoLandingSilt>();
                if(!hasRail)hopper=CageReceivingHopper.Install(this,world);
            }
            if(state!=observed){observed=state;seenAt=Time.time;}
            float duration=state.HoistDuration(state.hoistPhase,world.progression);
            float estimate=world.IsServerInitialized?0:Mathf.Min(world.tuning.snapshotInterval,Time.time-seenAt);
            PresentedHoistPhase=state.hoistPhase;
            HoistAnimation=state.hoistPhase==HoistPhase.Loading?0:Mathf.Clamp01(1-(state.hoistRemaining-estimate)/duration);
            float fraction=NereidCargoRail.TravelFraction(state.hoistPhase,HoistAnimation);
            railVisual=railVisual<0||state.hoistPhase==HoistPhase.Loading?fraction:
                Mathf.Lerp(railVisual,fraction,1-Mathf.Exp(-Time.deltaTime*19));
            world.container.position=hasRail ? authoredRail.Point(railVisual) : transform.TransformPoint(AlongRail(railVisual));
            if(hasRail) authoredRail.Present(railVisual,state.hoistPhase,HoistAnimation);
            basket.Meter(state.CargoUsed,state.Capacity(world.progression));
            basket.Present(state,HoistAnimation);
            if(world.IsClientInitialized && landingSilt && grounds)
                landingSilt.Present(state.hoistPhase,world.CargoLoadingPosition,grounds.Seabed);
            if(hopper!=null)hopper.Present(state,HoistAnimation);
            if(hasRail && authoredRail.davit)
                authoredRail.davit.PresentCycle(authoredRail.TrolleyPoint(basket.CableSocket.position),basket.CableSocket.position,
                    hoistCable,PresentedHoistPhase,HoistAnimation);
            else if(hoistCable!=null)
            {
                var liftingEye=basket.CableSocket.position;
                hoistCable.positionCount=3;
                var anchor=hasRail ? authoredRail.TrolleyPoint(liftingEye) : new Vector3(liftingEye.x,transform.TransformPoint(new Vector3(0,7.14f,-14)).y,liftingEye.z);
                hoistCable.SetPosition(0,anchor+Vector3.up*.05f);
                hoistCable.SetPosition(1,anchor-Vector3.up*.11f);
                hoistCable.SetPosition(2,liftingEye);
            }
        }

        Vector3 AlongRail(float fraction)
        {
            float length=0;for(int i=1;i<cargoRail.Length;i++)length+=Vector3.Distance(cargoRail[i-1],cargoRail[i]);
            float remaining=length*fraction;
            for(int i=1;i<cargoRail.Length;i++)
            {
                float segment=Vector3.Distance(cargoRail[i-1],cargoRail[i]);
                if(remaining<=segment)return Vector3.Lerp(cargoRail[i-1],cargoRail[i],segment>.001f?CargoBasket.Ease(remaining/segment):0);
                remaining-=segment;
            }
            return cargoRail[cargoRail.Length-1];
        }
    }
}
