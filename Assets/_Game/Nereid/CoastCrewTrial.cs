#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Raid.World;

namespace Raid.Nereid
{
    // Run with -raid-coast-trial <unique directory> on both development players.
    // The host moves two test divers. Each peer records its own replicated view.
    public sealed class CoastCrewTrial : MonoBehaviour
    {
        string output;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-raid-coast-trial");
            if(i<0 || i+1>=args.Length) return;
            AudioListener.volume=0;
            var go=new GameObject("Coastal crew trial");
            go.AddComponent<CoastCrewTrial>().output=args[i+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!RaidWorld.Instance || !RaidWorld.Instance.NetworkObject || !RaidWorld.Instance.IsClientInitialized ||
                RaidWorld.Instance.WorldSeed==0 || ProceduralReef.Active?.Layout==null) yield return new WaitForSecondsRealtime(.25f);
            var reef=ProceduralReef.Active;
            if(!RaidWorld.Instance.IsServerInitialized) { yield return ObserveClient(reef); yield break; }
            File.WriteAllText(Path.Combine(output,"ready.txt"),reef.BuiltSeed.ToString());
            while(DiverMotor.ServerDivers.Count<2 || RaidWorld.Instance.TravelRemaining>0) yield return new WaitForSecondsRealtime(.25f);
            var divers=DiverMotor.ServerDivers.OrderBy(d=>d.OwnerId).ToArray();
            var coast=reef.Layout;
            var station=coast.Dungeons.First(d=>d.inRift && d.kind==DungeonKind.FloodedStation);
            var gallery=coast.CaveRoutes.First(c=>c.leadsToStation);
            Vector3 Bed(Vector3 p,float h)
            {
                return reef.Bed.Raycast(new Ray(p+Vector3.up*160,Vector3.down),out var hit,360)?hit.point+Vector3.up*h:p+Vector3.up*h;
            }
            var direction=Enumerable.Range(0,32).Select(i=>Quaternion.Euler(0,i*360f/32,0)*Vector3.forward)
                .OrderBy(v=>coast.OuterCoastRelief(new Vector2(v.x,v.z)*(coast.Settings.radius+32))).First();
            var edge=Bed(direction*(coast.Settings.radius+34),8);
            divers[0].Teleport(edge);
            divers[1].Teleport(Bed(gallery.floor[0],2.2f));
            float driftStart=Time.time;
            yield return new WaitForSeconds(1.6f);
            Log("idle inward metres "+Vector3.Dot(edge-divers[0].transform.position,direction).ToString("F2")+" seconds "+(Time.time-driftStart).ToString("F2"));
            var garden=coast.CoralReefs.OrderByDescending(c=>(c.position-station.origin).sqrMagnitude).First();
            divers[0].Teleport(Bed(garden.position,4.2f));
            var threats=ThreatDirector.Instance;
            int id=-1; bool entered=false, attacked=false, attached=false; float enterAt=0;
            Vector3 firstPerch=default; bool relocated=false;
            for(int step=0;step<110;step++)
            {
                if(step%6==0) Record(reef,"host");
                for(int j=0;j<threats.SonarActorCount;j++)
                {
                    var animal=threats.DefenseActorAt(j);
                    if(id<0 && animal.ceilingPerched && Vector3.Distance(animal.position,station.origin)<25)
                    {
                        id=animal.id; firstPerch=animal.position; Log("ceiling remora "+id+" at "+animal.position);
                    }
                    if(id<0 || animal.id!=id) continue;
                    if(!entered && animal.ceilingPerched && Vector3.Distance(firstPerch,animal.position)>.65f) relocated=true;
                    if(!entered && (relocated || step>=62) && animal.ceilingPerched)
                    {
                        entered=true; enterAt=Time.time; divers[1].Teleport(animal.position-Vector3.up*4.4f);
                        Log("diver entered below perch at "+divers[1].transform.position);
                    }
                    if(entered && (animal.pose==AttackerPose.Strike || animal.pose==AttackerPose.Windup || animal.victim>=0))
                        attacked=true;
                    if(animal.victim==divers[1].OwnerId) attached=true;
                }
                yield return new WaitForSeconds(.45f);
                if(attached && Time.time>enterAt+4) break;
            }
            Record(reef,"host"); Log("remora="+id+" relocated="+relocated+" entered="+entered+" attacked="+attacked+" attached="+attached);
            File.WriteAllText(Path.Combine(output,"done.txt"),"finished");
        }
        IEnumerator ObserveClient(ProceduralReef reef)
        {
            for(int i=0;i<180;i++){Record(reef,"peer");yield return new WaitForSeconds(1);}
        }
        void Record(ProceduralReef reef,string role)
        {
            var stock=LootActor.VisibleStock.Where(l=>l && l.IsFreeOnSeabed && l.HomeDepth==1 && l.IsClientInitialized)
                .Select(l=>l.CargoId).OrderBy(n=>n).ToArray();
            var fish=FindObjectsByType<FishActor>().Where(f=>f.InHabitat && f.Mode==FishMode.Roam).ToArray();
            var players=FindObjectsByType<DiverMotor>().Where(d=>d.IsClientInitialized).OrderBy(d=>d.OwnerId).ToArray();
            var threats=ThreatDirector.Instance;
            var predators=Enumerable.Range(0,threats?threats.SonarActorCount:0).Select(i=>threats.DefenseActorAt(i)).Where(a=>a.ocean).ToArray();
            var shoals=FindAnyObjectByType<NereidDecorativeShoals>();
            Log(role+" seed="+reef.BuiltSeed+" fingerprint="+reef.Layout.Fingerprint().ToString("X16")+" fish="+fish.Length+
                " near="+string.Join(",",players.Select(d=>fish.Count(f=>!f.RequiresPartner && Vector3.Distance(f.transform.position,d.transform.position)<46)))+
                " schools="+(shoals?shoals.CoastalSchoolCount:0)+"/"+(shoals?shoals.VisibleSchoolCount:0)+
                " predators="+predators.Length+" perches="+string.Join(",",predators.Where(a=>a.ceilingPerched).Select(a=>a.id))+
                " victims="+string.Join(",",predators.Where(a=>a.victim>=0).Select(a=>a.victim))+" stock="+string.Join(",",stock));
        }
        void Log(string line)=>File.AppendAllText(Path.Combine(output,"sampling.txt"),Time.time.ToString("F1")+" "+line+Environment.NewLine);
    }
}
#endif
