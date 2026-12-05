#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Raid.Editor
{
    [InitializeOnLoad]
    public static class ProcessingReviewEditor
    {
        const string FolderKey = "RAID.ProcessReview.Output";
        const string ModeKey = "RAID.ProcessReview.PeerMode";
        static ProcessingReviewEditor() => EditorApplication.playModeStateChanged += OnPlayMode;

        // peerMode: 0 = solo, 1 = ordinary LAN peer, 2 = instrumented Development LAN peer.
        public static void StartReview(string outputDirectory, int peerMode = 2)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Start the review from Edit Mode.");
            string folder = Path.GetFullPath(outputDirectory);
            ProcessingReview.CheckNewFolder(folder);
            SessionState.SetString(FolderKey, folder);
            SessionState.SetInt(ModeKey, peerMode);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            string folder = SessionState.GetString(FolderKey, "");
            if (string.IsNullOrEmpty(folder)) return;
            SessionState.EraseString(FolderKey);
            ProcessingReview.StartHost(folder, SessionState.GetInt(ModeKey, 2),
                path => Nereid.Editor.ProcessorEvidence.StartCapture(path));
        }
    }
}
#endif
