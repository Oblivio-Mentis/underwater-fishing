using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Raid.Nereid.Editor
{
    public static class NereidReviewBake
    {
        public static void Apply()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-nereid-install");
            if (index < 0 || index + 1 >= args.Length)
                throw new ArgumentException("Supply -nereid-install layout,interior,exterior");

            var scene = EditorSceneManager.OpenScene(NereidReviewInspection.SceneFile);
            var vessel = UnityEngine.Object.FindAnyObjectByType<NereidVessel>();
            if (!vessel) throw new InvalidOperationException("NereidVessel is absent");
            foreach (string operation in args[index + 1].Split(','))
            {
                switch (operation)
                {
                    case "bow03": NereidBowAndPipes03.Install(vessel.transform); NereidBowAndPipes03.Validate(vessel.transform); break;
                    case "crew03": NereidCrewErgonomics03.Install(vessel.transform); NereidCrewErgonomics03.Verify(vessel.transform); break;
                    case "watch03": NereidWatchPolish03.Install(vessel.transform); break;
                    case "controls03": ShipControls03.Install(vessel.transform); break;
                    case "shiplight02": ShipPhotometryInstall.Install(vessel.transform); break;
                    case "interior02": NereidIndustrialInterior02.Install(vessel.transform); break;
                    case "mill02": NereidMillRevision02.Install(vessel.transform); break;
                    case "pressure02": NereidPressureRefit.Install(vessel); NereidPressureRefit.Validate(vessel); break;
                    case "outer02": NereidExteriorRevision02.Install(vessel); break;
                    case "layout": NereidFunctionalRedesign.Install(vessel.transform); break;
                    case "interior": NereidRedesignInterior.Install(vessel.transform); break;
                    case "audio": NereidAudioMounts.Install(vessel.transform); EditorSceneManager.MarkSceneDirty(scene); break;
                    case "bench-height": NereidFunctionalRedesign.LowerProcessingBenchesInOpenScene(); break;
                    case "validate": NereidFunctionalRedesign.ValidateInstalled(vessel.transform); break;
                    case "exterior": NereidExteriorInstall.Install(); break;
                    default: throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown ship assembly");
                }
            }
            AssetDatabase.SaveAssets();
            if (scene.isDirty && !EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Cannot persist the ship scene");
        }
    }
}
