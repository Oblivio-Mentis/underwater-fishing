using System;
using System.Collections.Generic;
using System.Linq;
using Raid.Factory;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Raid.Nereid.Editor
{
    public static class ProcessorAuthoringCheck
    {
        const string ScenePath = "Assets/_Game/Scenes/InterfaceVerticalSlice.unity";

        [MenuItem("RAID/QA/Verify processor re-authoring")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run the authoring check in Edit Mode.");
            var scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                var ship = roots.SelectMany(r => r.GetComponentsInChildren<NereidVessel>(true)).Single();
                var mill = roots.SelectMany(r => r.GetComponentsInChildren<FactoryVisuals>(true)).Single();
                var motion = mill.workingDrive;
                var before = Bindings(mill);
                int objectCount = roots.Sum(r => r.GetComponentsInChildren<Transform>(true).Length);

                // Recreate the missing serialized reference in a previously assembled ship.
                motion.tracks[2].cassette = null;
                for (int pass = 1; pass <= 2; pass++)
                {
                    NereidMillRevision02.Install(ship.transform);
                    if (!before.SequenceEqual(Bindings(mill)) ||
                        objectCount != roots.Sum(r => r.GetComponentsInChildren<Transform>(true).Length))
                        throw new InvalidOperationException($"Catch works hierarchy or ordered bindings changed on pass {pass}.");
                }
                Debug.Log("[PROCESS-01-R1] P31 passed: four cassettes repaired and re-authored twice in a preview of the production scene.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        static List<Object> Bindings(FactoryVisuals mill)
        {
            var motion = mill.workingDrive;
            if (!motion || !mill.tankCenter || !mill.processRoute || !mill.feedRoute ||
                !mill.processRoute.IsConnected || !mill.feedRoute.IsConnected || mill.processRoute.line != PipeLine.Process ||
                mill.feedRoute.line != PipeLine.Feed || mill.processRoute.destination == mill.feedRoute.destination ||
                motion.tracks.Length != 4 || mill.processingLanes.Length != 4 ||
                motion.tracks.Select(track => track.cassette).Distinct().Count()!=4)
                throw new InvalidOperationException("The reservoir, its two delivery pipes and four ordered cassettes must be connected.");
            var refs = new List<Object> { mill.tankCenter, mill.processRoute.source, mill.processRoute.destination,
                mill.feedRoute.source, mill.feedRoute.destination };
            for (int i=0;i<4;i++)
            {
                var track = motion.tracks[i];
                var lane = mill.processingLanes[i];
                if (!lane.spout || !lane.landing || !lane.intake || !lane.cutter || !track.cassette ||
                    !track.cassette.gameObject.activeInHierarchy || track.cassette.parent!=lane.landing ||
                    !track.tensionDrum || !track.tensionDrum.IsChildOf(track.cassette) ||
                    track.cleats == null || track.cleats.Length==0 || track.cleats.Any(c=>!c || !c.IsChildOf(track.cassette)))
                    throw new InvalidOperationException($"Lane {i+1} has lost its own track, conveyor or outlet.");
                var underframe = lane.landing.parent.Find("Belt underframe");
                if (!underframe || !underframe.TryGetComponent<BoxCollider>(out var contact) || !contact.enabled ||
                    !track.cassette.Find("Service/Starboard removable take-up cover") ||
                    !track.cassette.Find("Bed/Lower return belt"))
                    throw new InvalidOperationException($"Lane {i+1} has lost its collision or repair geometry.");
                refs.AddRange(new Object[]{lane.spout,lane.landing,lane.intake,lane.cutter,track.cassette,track.tensionDrum,contact});
                refs.AddRange(track.cleats);
            }
            var presses = mill.processingLanes.Select(l=>l.spout.GetComponentInParent<ProcessorDriveVisual>()).Distinct().ToArray();
            if (presses.Length != 2 || presses.Any(p=>!p) ||
                (presses[0].dischargedFractions | presses[1].dischargedFractions) != 15 ||
                (presses[0].dischargedFractions & presses[1].dischargedFractions) != 0)
                throw new InvalidOperationException("The two presses must discharge all four material fractions once.");
            foreach (var press in presses)
            {
                if (press.outlets.Length!=4) throw new InvalidOperationException("Missing press outlets.");
                for (int fraction=0;fraction<4;fraction++)
                {
                    if ((press.dischargedFractions & (1<<fraction))==0) continue;
                    var output = press.outlets[fraction];
                    if (!output.bin || !output.gate || !output.sample || !output.bin.Find("Fraction inspection tray"))
                        throw new InvalidOperationException($"Material outlet {fraction} has lost its tray or discharge path.");
                    refs.AddRange(new Object[]{output.bin,output.gate,output.sample});
                }
            }
            return refs;
        }
    }
}
