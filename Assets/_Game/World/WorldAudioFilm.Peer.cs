#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using Raid.UI;
using UnityEngine;

namespace Raid
{
    internal sealed partial class WorldAudioFilm
    {
        string peerMedium;
        bool peerSpeech;
        string PeerPoseFile => Path.Combine(Directory.GetParent(folder).FullName, "spatial-peer-pose.json");

        bool SpatialScope(UiRoot ui)
        {
            if (peerMedium == null) return LocalOnly(ui);
            var session = ui ? ui.Context.Session : null;
            return session && session.Connected && !session.manager.IsServerStarted && !session.SteamMode &&
                !session.lobby.IsInitialized && session.Address == "127.0.0.1" &&
                ui.Context.Player && !UiInputGate.WorldLoading;
        }

        // Two explicitly launched loopback processes share only the (server chosen) test pose.
        // Ordinary network replication moves the remote diver into place.
        async void HoldPeerPosition()
        {
            bool placed = false;
            try {
                double deadline = Time.realtimeSinceStartupAsDouble + 160;
                Vector3 target = default;
                while (Time.realtimeSinceStartupAsDouble < deadline) {
                    var ui = UiRoot.Instance;
                    var session = ui ? ui.Context.Session : null;
                    if (session && !session.SteamMode && !session.lobby.IsInitialized &&
                        session.manager.IsServerStarted && ui.Context.Player && !UiInputGate.WorldLoading) {
                        if (session.manager.ServerManager.Clients.Count > 2) throw new InvalidOperationException("Extra peer");
                        DiverMotor peer = null;
                        foreach (var member in DiverMotor.ServerDivers) if (member && !member.IsOwner) peer = member;
                        if (peer) {
                            if (!placed) {
                                target = ReferenceEye(peerMedium == "water", false, out _);
                                File.WriteAllText(PeerPoseFile, JsonUtility.ToJson(target));
                                placed = true;
                            }
                            peer.Teleport(target - Vector3.up * .6f);
                            if (peerSpeech)
                                ui.Context.Player.Teleport(target + Nereid.NereidVessel.Active.transform.forward * 3f - Vector3.up * .6f);
                        } else if (placed) { Application.Quit(0); return; }
                    }
                    await Awaitable.NextFrameAsync();
                }
                throw new TimeoutException("Loopback peer trial");
            } catch (Exception e) { Debug.LogException(e); Application.Quit(1); }
        }
    }
}
#endif
