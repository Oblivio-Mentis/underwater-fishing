using UnityEngine;
using FishNet.Object.Synchronizing;
namespace Raid
{
    public sealed partial class ThreatDirector
    {
        readonly SyncVar<ReefSnapshot> nightEelState=new();
        EelMemory extraEel=new();
        float nextNightEelArrival;
        Nereid.NereidFauna nightEelView;
        public bool ExtraNightEelActive => nightEelState.Value.HasEel;
        float NightSpeed => RaidWorld.Instance && RaidWorld.Instance.IsNight
            ? Mathf.Max(1, RaidWorld.Instance.progression.feeding.nightThreatSpeed) : 1;
        float NightEncounterRadius => RaidWorld.Instance && RaidWorld.Instance.IsNight
            ? Mathf.Max(1, RaidWorld.Instance.progression.feeding.nightEncounterRadius) : 1;

        void ResetNightEncounters()
        {
            nightEelState.Value=default;
            extraEel=new();
            nextNightEelArrival=0;
        }
        void TickNightEncounters(ref ThreatSnapshot main,float dt)
        {
            var world=RaidWorld.Instance;
            if(!world || !world.IsNight || !EelEnabled || !world.progression.feeding.nightExtraEel)
            {
                if(nightEelState.Value.Active)ResetNightEncounters();
                return;
            }
            var reef=nightEelState.Value;
            reef.Active=true;
            if(!reef.HasEel && Time.time>=nextNightEelArrival)
            {
                nextNightEelArrival=Time.time+1;
                reef.HasEel=TryEelEntry(ref reef,extraEel);
            }
            if(reef.HasEel)TickEel(ref reef,dt,ref main,extraEel);
            nightEelState.Value=reef;
        }
        void ShowNightEncounters()
        {
            var reef=nightEelState.Value;
            if(!nightEelView && reef.HasEel)
            {
                var group=new GameObject("Additional night NetEel");
                group.transform.SetParent(transform,true);
                nightEelView=group.AddComponent<Nereid.NereidFauna>();
                nightEelView.BuildEelOnly(tuning);
            }
            if(!nightEelView)return;
            nightEelView.gameObject.SetActive(reef.Active && reef.HasEel);
            if(reef.HasEel)nightEelView.PresentEelOnly(reef);
        }
        bool NearNightEel(Vector3 point,float radius)=>nightEelState.Value.HasEel &&
            (nightEelState.Value.Eel-point).sqrMagnitude<=radius*radius && PredatorClear(nightEelState.Value.Eel,point,0);

        bool StrikeNightEel(Vector3 origin,Vector3 direction)
        {
            var reef=nightEelState.Value;
            if(!reef.HasEel || !HitsEel(origin,direction,reef))return false;
            DistractEel(ref reef,EelPoint(EelPatrolCount-1),6,extraEel);
            nightEelState.Value=reef;
            return true;
        }
    }
}
