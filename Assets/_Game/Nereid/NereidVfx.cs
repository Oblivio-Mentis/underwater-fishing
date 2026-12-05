using Raid.Vfx;
using UnityEngine;

namespace Raid.Nereid
{
    // Liquid inside the transparent pipe is rendered by PipeInteriorWater. These
    // small, detached pockets belong only to submerged working mouths and receivers.
    public sealed class NereidVfx : MonoBehaviour
    {
        Factory.FactoryVisuals factory;
        NereidVessel vessel;
        float nextDischarge, nextReceiver;

        void Awake()
        {
            gameObject.AddComponent<NereidDecorativeShoals>();
            factory=Object.FindAnyObjectByType<Factory.FactoryVisuals>();
            vessel=GetComponent<NereidVessel>();
        }

        static void Discharge(NereidPipeRoute pipe)
        {
            if (pipe && pipe.destination)
                WaterFx.Emit(WaterFxKind.MicroBubbles,pipe.destination.transform.position,pipe.destination.transform.forward,.49f);
        }

        void Update()
        {
            var world=RaidWorld.Instance;
            if(!world || !world.NetworkObject || !world.IsClientInitialized || !factory)return;
            if(Time.time>=nextDischarge)
            {
                if(world.FeedingRoute.active) Discharge(factory.feedRoute);
                if(factory.ProcessTransportActive) Discharge(factory.processRoute);
                nextDischarge=Time.time+.31f;
            }
            if(!vessel || vessel.PresentedHoistPhase!=HoistPhase.Unloading || world.View==null ||
                world.View.cargo.Count==0 || Time.time<nextReceiver)return;
            var rail=vessel.authoredRail;
            if(rail && rail.inlet && rail.inlet.source)
            {
                var inlet=rail.inlet.source.transform;
                WaterFx.Emit(WaterFxKind.BubbleBurst,inlet.position,inlet.forward,
                    .74f*Mathf.Sin(Mathf.PI*vessel.HoistAnimation));
                nextReceiver=Time.time+.37f;
            }
        }
    }
}
