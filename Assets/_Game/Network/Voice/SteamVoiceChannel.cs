using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Raid.Voice;
using Steamworks;
using UnityEngine;

namespace Raid
{
    public sealed class VoicePeer
    {
        public ulong Id { get; internal set; }
        public string Name { get; internal set; }
        internal string Key;
        internal SteamNetworkingIdentity Identity;
        internal readonly VoiceBudget Budget=new VoiceBudget();
        internal ulong Epoch;
        internal bool Seen, Muted;
        internal float Gain=1;
        internal DiverMotor Diver;
        internal VoicePlayback Playback;
        internal double LastFrame;
        internal long Sent, Received, Drops;
        internal void Silence(){Playback?.Dispose();Playback=null;}
    }

    internal sealed class SteamVoiceChannel : IDisposable
    {
        // FishySteamworks uses connection-oriented SteamNetworkingSockets, not Messages channels.
        const int Channel=4101;
        const string MemberKey="raid_voice_v1";
        readonly List<VoicePeer> peers=new List<VoicePeer>(4);
        internal IReadOnlyList<VoicePeer> Peers => peers;
        readonly byte[] packet=new byte[VoicePacket.Header+VoicePacket.MaxPayload];
        readonly IntPtr[] received=new IntPtr[16];
        GCHandle pin;
        readonly SteamLobby lobby;
        readonly VoicePreferences prefs;
        readonly Callback<SteamNetworkingMessagesSessionRequest_t> request;
        readonly Callback<PersonaStateChange_t> persona;
        readonly Callback<LobbyDataUpdate_t> memberData;
        readonly Callback<LobbyChatUpdate_t> membership;
        readonly ulong self;
        CSteamID room;
        ulong epoch;
        uint sequence;
        bool dirty;
        byte mode;
        double refreshAt;
        internal long SentBytes, ReceivedBytes, Dropped;

        internal SteamVoiceChannel(SteamLobby lobby,VoicePreferences prefs)
        {
            this.lobby=lobby;this.prefs=prefs;self=SteamUser.GetSteamID().m_SteamID;
            try {
                request=Callback<SteamNetworkingMessagesSessionRequest_t>.Create(OnRequest);
                persona=Callback<PersonaStateChange_t>.Create(_=>dirty=true);
                memberData=Callback<LobbyDataUpdate_t>.Create(e=>{if(e.m_ulSteamIDLobby==room.m_SteamID)dirty=true;});
                membership=Callback<LobbyChatUpdate_t>.Create(e=>{
                    if(e.m_ulSteamIDLobby!=room.m_SteamID)return;
                    dirty=true;
                    if((e.m_rgfChatMemberStateChange&~1u)!=0)Remove(e.m_ulSteamIDUserChanged);
                });
                pin=GCHandle.Alloc(packet,GCHandleType.Pinned);
            }
            catch {
                ReleaseCallbacks();
                throw;
            }
        }
        void OnRequest(SteamNetworkingMessagesSessionRequest_t value)
        {
            var id=value.m_identityRemote;
            if(epoch!=0 && room==lobby.VoiceRoom && lobby.ContainsMember(id.GetSteamID64()))
                SteamNetworkingMessages.AcceptSessionWithUser(ref id);
        }
        internal VoicePeer Find(ulong id)
        {
            foreach(var peer in peers)if(peer.Id==id)return peer;
            return null;
        }
        void Close(VoicePeer peer)
        {
            peer.Silence();
            if(!lobby.IsInitialized)return;
            try { SteamNetworkingMessages.CloseChannelWithUser(ref peer.Identity,Channel); }
            catch (InvalidOperationException) { /* Steam may already be shutting down. */ }
        }
        void Remove(ulong id)
        {
            var peer=Find(id);
            if(peer!=null){Close(peer);peers.Remove(peer);}
        }
        internal void Sync(CSteamID nextRoom,byte nextMode,double now)
        {
            if(nextRoom!=room || nextMode!=mode)
            {
                End();
                room=nextRoom;mode=nextMode;dirty=true;
                if(mode!=0 && room.IsLobby()){
                    epoch=BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0)|1;
                    SteamMatchmaking.SetLobbyMemberData(room,MemberKey,mode.ToString(CultureInfo.InvariantCulture)+":"+epoch.ToString(CultureInfo.InvariantCulture));
                }
            }
            if(!room.IsLobby() || (!dirty && now<refreshAt))return;
            refreshAt=now+5;dirty=false;
            int members=SteamMatchmaking.GetNumLobbyMembers(room);
            foreach(var p in peers)p.Seen=false;
            for(int i=0;i<Math.Min(5,members);i++)
            {
                var member=SteamMatchmaking.GetLobbyMemberByIndex(room,i);
                ulong id=member.m_SteamID;
                if(!member.IsValid() || id==self)continue;
                var peer=Find(id);
                if(peer==null){
                    peer=new VoicePeer{Id=id,Key=id.ToString(CultureInfo.InvariantCulture)};
                    peer.Identity.SetSteamID64(id);
                    var pref=prefs.Find(peer.Key);
                    if(pref!=null)peer.Muted=pref.muted;
                    peer.Gain=prefs.Gain(peer.Key);
                    peers.Add(peer);
                }
                peer.Name=SteamFriends.GetFriendPersonaName(member);
                peer.Seen=true;
                string state=SteamMatchmaking.GetLobbyMemberData(room,member,MemberKey);
                ulong remote=0;
                if(mode!=0 && state!=null && state.Length>2 && state.Length<=22 && state[0]=='0'+mode && state[1]==':')
                    ulong.TryParse(state.Substring(2),NumberStyles.None,CultureInfo.InvariantCulture,out remote);
                if(remote!=peer.Epoch)
                {
                    peer.Silence();peer.Epoch=remote;
                    // Establish the route before the first syllable. No speech in the ready message.
                    if(remote!=0){
                        packet[0]=0;
                        SteamNetworkingMessages.SendMessageToUser(ref peer.Identity,pin.AddrOfPinnedObject(),1,
                            Constants.k_nSteamNetworkingSend_Reliable | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession,Channel);
                    }
                }
            }
            for(int i=peers.Count-1;i>=0;i--)
                if(!peers[i].Seen){Close(peers[i]);peers.RemoveAt(i);}
        }
        internal void Send(byte[] data,int length)
        {
            if(epoch==0 || room!=lobby.VoiceRoom || length<=0 || length>VoicePacket.MaxPayload)return;
            Buffer.BlockCopy(data,0,packet,VoicePacket.Header,length);
            ++sequence;
            foreach(var peer in peers)
            {
                if(peer.Epoch==0 || (mode==2 && !peer.Diver) || !lobby.ContainsMember(peer.Id))continue;
                VoicePacket.Write(packet,room.m_SteamID,epoch,peer.Epoch,sequence,length);
                var result=SteamNetworkingMessages.SendMessageToUser(ref peer.Identity,pin.AddrOfPinnedObject(),
                    (uint)(length+VoicePacket.Header),Constants.k_nSteamNetworkingSend_UnreliableNoDelay |
                    Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession,Channel);
                if(result==EResult.k_EResultOK){SentBytes+=length+VoicePacket.Header;peer.Sent+=length+VoicePacket.Header;}
                else {Dropped++;peer.Drops++;}
            }
        }
        internal void Receive(double now,Action<VoicePeer,uint,byte[],int> accept)
        {
            if(epoch==0)return;
            int n=SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel,received,received.Length);
            try {
                long clock=(long)SteamNetworkingUtils.GetLocalTimestamp();
                for(int i=0;i<n;i++)
                {
                    var msg=SteamNetworkingMessage_t.FromIntPtr(received[i]);
                    int size=msg.m_cbSize;
                    var peer=Find(msg.m_identityPeer.GetSteamID64());
                    if(size==1 && peer!=null && Marshal.ReadByte(msg.m_pData)==0)continue;
                    if(peer==null || peer.Muted || peer.Epoch==0 || (mode==2 && !peer.Diver) ||
                        size<=VoicePacket.Header || size>packet.Length || !peer.Budget.Admit(size,now) ||
                        clock-(long)msg.m_usecTimeReceived>220000){Dropped++;continue;}
                    Marshal.Copy(msg.m_pData,packet,0,size);
                    if(!VoicePacket.Read(packet,size,room.m_SteamID,peer.Epoch,epoch,out uint seq)){Dropped++;continue;}
                    ReceivedBytes+=size;peer.Received+=size;accept(peer,seq,packet,size-VoicePacket.Header);
                }
            }
            finally{for(int i=0;i<n;i++)SteamNetworkingMessage_t.Release(received[i]);}
        }
        internal void End()
        {
            var oldRoom=room;
            bool published=epoch!=0;
            epoch=0;mode=0;room=default;sequence=0;
            if(lobby.IsInitialized && published && oldRoom==lobby.VoiceRoom)
            {
                try { SteamMatchmaking.SetLobbyMemberData(oldRoom,MemberKey,""); }
                catch (InvalidOperationException) { /* Local permissions are already revoked. */ }
            }
            foreach(var peer in peers)Close(peer);
            peers.Clear();
        }
        void ReleaseCallbacks()
        {
            request?.Dispose();persona?.Dispose();memberData?.Dispose();membership?.Dispose();
            if(pin.IsAllocated)pin.Free();
        }
        public void Dispose()
        {
            try { End(); }
            finally {
                foreach(var peer in peers)peer.Silence();
                peers.Clear();
                ReleaseCallbacks();
            }
        }
    }
}
