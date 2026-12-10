using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace Raid
{
    public sealed partial class RaidWorld
    {
        readonly Dictionary<NetworkConnection,string> crewProfiles = new();
        readonly Dictionary<long,string[]> catchOwners = new();
        const string LanProfilePreference="RAID.profile.radial";
        public PlayerProgress LocalProgress { get; private set; }
        public event Action<bool,string> SkillResponded;
        internal event Action LocalUpgradePurchased;

        void UnbindProfile(NetworkConnection sender,FishNet.Transporting.RemoteConnectionStateArgs state)
        {
            if(state.ConnectionState==FishNet.Transporting.RemoteConnectionState.Stopped)
            {
                if (team == null) return;
                ReleaseTechOwner(sender.ClientId);
                ClearTrainingChoice(sender,TutorialPlayer(sender));
                crewProfiles.Remove(sender);
                tutorialGuests.Remove(sender);
                SyncCrewPresence(0);
            }
        }

        public string ProgressKey(DiverMotor diver)
        {
            if(diver==null || diver.Owner==null)return null;
            return crewProfiles.TryGetValue(diver.Owner,out var key)?key:null;
        }

        public int SkillRank(DiverMotor diver, SkillLine line) =>
            SkillTreeDefinition.Rank(team?.Player(ProgressKey(diver))?.skills,line);

        public bool HasSkill(DiverMotor diver, SkillLine line) => SkillRank(diver,line)>0;

        public int SkillValue(DiverMotor diver, SkillLine line) =>
            SkillTreeDefinition.Value(team?.Player(ProgressKey(diver))?.skills,line);

        public float SkillFactor(DiverMotor diver, SkillLine line) =>
            SkillTreeDefinition.Amount(team?.Player(ProgressKey(diver))?.skills,line) * .01f;
        public float TeamSkillFactor(SkillLine line) =>
            NetworkObject==null ? 0 : (IsServerInitialized ? team : view)?.TeamFactor(line) ?? 0;
        public int LocalRank(SkillLine line) => SkillTreeDefinition.Rank(LocalProgress?.skills,line);

        void PullPersonalMagnet(DiverMotor diver, float dt)
        {
            if (diver.IsInside || diver.IsHelpless) return;
            int radius = SkillValue(diver, SkillLine.PersonalMagnet);
            if (radius <= 0) return;
            var target = diver.transform.position + diver.transform.forward * .9f;
            foreach (var loot in LootActor.VisibleStock)
                if (loot && loot.tier == CurrentDepth && loot.IsFreeOnSeabed &&
                    (loot.transform.position - target).sqrMagnitude <= radius * radius)
                    loot.PullWithMagnet(target, dt * 3);
            // Dropped inventory objects are already authoritative replicated records.
            for (int i = 0; i < dropped.Count; i++)
            {
                var item = dropped[i];
                float distance = (item.position - target).sqrMagnitude;
                if (item.depth != CurrentDepth || item.crabCarried || distance > radius * radius ||
                    distance < .09f || !IndustryCanPull(item.position, target, .12f)) continue;
                item.position = Vector3.MoveTowards(item.position, target, dt * 3);
                dropped[i] = item;
            }
        }

        internal void RecordCatch(long id,IEnumerable<string> keys)
        {
            var owners=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var key in keys)
                if(team.Player(key)!=null)owners.Add(key);
            if(owners.Count==0)return;
            var array=new string[owners.Count];
            owners.CopyTo(array);
            catchOwners[id]=array;
        }

        internal CatchItem AttributeCatch(CatchItem item)
        {
            if(catchOwners.TryGetValue(item.id,out var owners))item.caughtBy=owners;
            return item;
        }

        void ConnectProfile() => BindProfile(LocalLanProfile());

        internal static string LocalLanProfile()
        {
            string key=PlayerPrefs.GetString(LanProfilePreference,"");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args=Environment.GetCommandLineArgs();
            int fixture=Array.IndexOf(args,"-raid-profile");
            if(fixture>=0 && fixture+1<args.Length && Guid.TryParse(args[fixture+1],out var fixtureKey))
            {
                return fixtureKey.ToString("N");
            }
#endif
            if(!Guid.TryParseExact(key,"N",out _))
            {
                key=Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(LanProfilePreference,key);
                PlayerPrefs.Save();
            }
            return key;
        }

        [ServerRpc(RequireOwnership=false)]
        void BindProfile(string localKey, NetworkConnection sender=null)
        {
            if(team==null || sender?.FirstObject==null || !sender.IsAuthenticated)return;
            if(crewProfiles.ContainsKey(sender)){SendProfile(sender,TutorialPlayer(sender));return;}
            string key;
            if(sender.TransportIndex==1)
            {
                string address=sender.GetAddress();
                if(!ulong.TryParse(address,out var steamId) || steamId==0){StartGuestPockets(sender);return;}
                key="steam:"+steamId;
            }
            else
            {
                if(!Guid.TryParseExact(localKey,"N",out var lanId)){StartGuestPockets(sender);return;}
                key="lan:"+lanId.ToString("N");
            }
            if (sender.TransportIndex != 1)
            {
                string installation = key;
                for (int seat = 2; crewProfiles.ContainsValue(key); seat++)
                    key = installation + "." + seat;
            }
            else if (crewProfiles.ContainsValue(key)) { StartGuestPockets(sender); return; }
            crewProfiles.Add(sender,key);
            var profile = team.RegisterPlayer(key);
            SyncCrewPresence(0);

            if (team.players.Count == 1) team.MigratePlayerDrafts();
            ClearTrainingChoice(sender,profile);
            SendProfile(sender,profile);
        }

        // An unbound guest can still catch fish and carry the ball without borrowing another diver's saved equipment.
        void StartGuestPockets(NetworkConnection connection)
        {
            crewProfiles.Add(connection,null);
            tutorialGuests[connection]=new PlayerProgress { key="guest:"+Guid.NewGuid().ToString("N") };

            SendReservoirDraft(connection,tutorialGuests[connection]);
            SendTutorialProfile(connection,tutorialGuests[connection]);
            connection.FirstObject.GetComponent<HarpoonTool>()?.SyncInventionPockets(Array.Empty<TechSlot>());
        }

        void SendProfile(NetworkConnection connection,PlayerProgress profile)
        {
            if(profile==null)return;
            var tool=connection.FirstObject ? connection.FirstObject.GetComponent<HarpoonTool>() : null;
            if(tool)
            {
                tool.RestoreCatch(profile);
                tool.SyncInventionPockets(profile.pocketStacks);
                tool.SetPocketCapacity(TechSlot.BasePocketCount+SkillTreeDefinition.Value(profile.skills,SkillLine.Pockets));
            }
            SendReservoirDraft(connection,profile);
            ApplyProfile(connection,profile.skills,profile.revision);
            SendTutorialProfile(connection,profile);
        }

        [TargetRpc]
        void ApplyProfile(NetworkConnection target,List<SkillId> skills,int revision) =>
            UpdateLocalSkills(skills,revision);

        void UpdateLocalSkills(List<SkillId> skills,int revision)
        {
            LocalProgress ??= new PlayerProgress { pocketStacks=null };
            LocalProgress.skills=new List<SkillId>(skills);
            LocalProgress.revision=revision;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void RefreshCrewProfilesForTrial()=>PublishProfiles();
#endif

        bool SyncCrewPresence(float elapsed)
        {
            bool publish = false, ready = true;
            foreach (var profile in team.players)
            {
                bool online = crewProfiles.ContainsValue(profile.key);
                ready &= team.SyncPresence(profile,online,elapsed,SaveTransaction,out bool changed);
                publish |= changed;
            }
            if (publish)
            {
                Publish();
                foreach (var binding in crewProfiles)
                    if (binding.Key.IsActive && team.Player(binding.Value) is PlayerProgress owner)
                        ReceiveStarter(binding.Key,owner.starter);
            }
            return ready;
        }

        void PublishProfiles()
        {
            foreach(var pair in crewProfiles)
                if(pair.Key.IsActive && pair.Key.FirstObject!=null)SendProfile(pair.Key,TutorialPlayer(pair.Key));
        }

        [ServerRpc(RequireOwnership=false)]
        public void RequestSkill(SkillId id,int revision,int profileRevision,NetworkConnection sender=null)
        {
            PurchaseSkill(id,revision,profileRevision,sender);
        }

        void PurchaseSkill(SkillId id,int revision,int profileRevision,NetworkConnection sender)
        {
            if(sender?.IsAuthenticated!=true)return;
            var diver=sender.FirstObject==null?null:sender.FirstObject.GetComponent<DiverMotor>();
            var player=team?.Player(ProgressKey(diver));
            if(player==null || diver.IsHelpless || transitionRemaining>0 ||
                !ShipConsole.CanUseKind(diver,ShipConsoleKind.SkillTree))
            {SkillReply(sender,false,"Подойдите к монитору прокачки");return;}
            RefreshManualCycle();
            if (!SyncCrewPresence(0)) { SkillReply(sender,false,"Не удалось сохранить состояние экипажа"); return; }
            var perk = SkillTreeDefinition.Get(id)?.Definition;
            var tool = diver.GetComponent<HarpoonTool>();
            int giftSlot = perk?.IsUnlock == true && tool ? tool.FindInventionPocket(perk.item,team.TechStackLimit(perk.item)) - FirstCargoSlot : -1;
            if(!team.TryPurchase(player,id,revision,profileRevision,progression,SaveTransaction,out var reason,giftSlot))
            {
                Publish();
                SendProfile(sender,player);
                SkillReply(sender,false,reason);
                return;
            }
            if (perk?.IsUnlock == true && giftSlot >= 0 && giftSlot < player.pocketStacks.Length &&
                player.pocketStacks[giftSlot].kind == perk.item && player.pocketStacks[giftSlot].count > 0)
                LaunchRackParcel(diver, perk.item, alreadyIssued:true);
            Publish();
            SendProfile(sender,player);
            diver.ConfirmInteraction();
            SkillReply(sender,true,reason,purchased:true);
        }

        bool SaveTransaction()
        {
            if(!CanSave)return false;
            try { SnapshotLoosePositions(); TeamSave.Save(savePath,team);return true; }
            catch(Exception error)
            {
                Debug.LogError("[RAID Save] "+error.Message);
                return false;
            }
        }

        [TargetRpc]
        void SkillReply(NetworkConnection target,bool accepted,string explanation,bool purchased=false)
        {
            if (!string.IsNullOrEmpty(explanation)) UI.UiRoot.Instance?.Toast(explanation);
            SkillResponded?.Invoke(accepted,explanation);
            if (accepted && purchased) LocalUpgradePurchased?.Invoke();
        }
    }
}
