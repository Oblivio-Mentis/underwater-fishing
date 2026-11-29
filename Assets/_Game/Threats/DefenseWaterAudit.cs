#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Raid.Vfx;
using UnityEngine;

namespace Raid
{
    // Passive local instrumentation. The ordinary LAN fixture owns all gameplay and test positions.
    public sealed class DefenseWaterAudit : MonoBehaviour
    {
        internal static DefenseWaterAudit Active {get;private set;}
        internal int InkBursts {get;private set;}
        StreamWriter rows;
        readonly Dictionary<int,string> actors=new();
        string directory;
        float nextSnapshot;
        int lastShot=-1,lastImpact=-1;
        bool started,wet,lastAlive;
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-raid-defense-evidence");
            if(i<0 || i+1>=args.Length)return;
            var probe=new GameObject("Development defense evidence").AddComponent<DefenseWaterAudit>();
            Active=probe;
            probe.directory=Path.GetFullPath(args[i+1]);
            Directory.CreateDirectory(probe.directory);
            probe.rows=new StreamWriter(Path.Combine(probe.directory,"observations.tsv")){AutoFlush=true};
            probe.rows.WriteLine("seconds	networkTime	type	subject	state	x	y	z	count");
            WaterFx.Emitted+=probe.Emitted;
        }

        void Row(string type,string subject,string state,Vector3 at,int count)
        {
            if(rows==null)return;
            var raid=ThreatDirector.Instance;
            double clock=raid && raid.IsClientInitialized?raid.DefenseClock:0;
            rows.WriteLine(FormattableString.Invariant($"{Time.realtimeSinceStartupAsDouble:F3}	{clock:F3}	{type}	{subject}	{state}	{at.x:F3}	{at.y:F3}	{at.z:F3}	{count}"));
        }

        void Emitted(WaterFxKind kind,Vector3 at,int births)
        {
            if(kind==WaterFxKind.Ink)InkBursts++;
            Row("emission",kind.ToString(),WaterFx.WaterAt(at)?"wet":"dry",at,births);
        }

        void LateUpdate()
        {
            var raid=ThreatDirector.Instance;
            var diver=UI.UiRoot.Instance?UI.UiRoot.Instance.Context.Player:null;
            if(!raid || !raid.IsClientInitialized || !diver || !diver.IsOwner || Time.unscaledTime<nextSnapshot)return;
            nextSnapshot=Time.unscaledTime+.09f;
            if(!started)
            {
                started=true;
                if(raid.IsServerInitialized)
                {
                    var clip=FishingRecorder.Begin(Path.Combine(directory,"film"),230,9,true);
                    Row("film","camera","start",diver.transform.position,clip.Frames);
                }
            }
            bool submerged=WaterFx.WaterAt(diver.transform.position+Vector3.up*.6f);
            if(submerged!=wet || diver.IsDead!=lastAlive || lastShot<0)
            {
                wet=submerged;lastAlive=diver.IsDead;
                Row("diver",diver.OwnerId.ToString(Invariant),wet?"wet":"dry",diver.transform.position,diver.IsDead?0:1);
            }
            var tool=diver.GetComponent<HarpoonTool>();
            if(tool.ShotSequence!=lastShot)
            {
                lastShot=tool.ShotSequence;
                Row("shot",tool.LastShotSurface.ToString(),tool.HasDefenseLine?"hooked":"free",diver.transform.position,lastShot);
            }
            if(raid.Defense.impact!=lastImpact)
            {
                lastImpact=raid.Defense.impact;
                Row("shield",raid.Defense.phase.ToString(),raid.Defense.condition.ToString(),raid.Defense.impactPoint,lastImpact);
            }
            for(int i=0;i<raid.DefenseActorCount;i++)
            {
                var actor=raid.DefenseActorAt(i);
                var state=actor.pose+"/victim="+actor.victim+"/cargo="+actor.stolenId+"/hooks="+actor.hookCount+
                    "/tug="+actor.fightTug+"/latch="+(actor.shieldAttached?1:0);
                if(actors.TryGetValue(actor.id,out var previous) && state==previous)continue;
                actors[actor.id]=state;
                Row("actor",actor.kind.ToString(),state,actor.position,actor.id);
            }
        }

        void OnDestroy()
        {
            if(Active==this)Active=null;
            WaterFx.Emitted-=Emitted;
            rows?.Dispose();
        }
    }
}
#endif
