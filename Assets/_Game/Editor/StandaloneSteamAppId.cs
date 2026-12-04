using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Raid.Editor
{
    public sealed class StandaloneSteamAppId : IPostprocessBuildWithReport
    {
        const string FileName = "steam_appid.txt";

        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            var summary = report.summary;
            if (summary.platform != BuildTarget.StandaloneWindows64)
                return;

            var project = Path.GetDirectoryName(Application.dataPath);
            var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(summary.outputPath));
            var localBuilds = Path.Combine(project, "Builds");
            // Steam depot builds receive their App ID from Steam. Include the
            // development ID for QA and the project's local playtest builds.
            if (!summary.options.HasFlag(BuildOptions.Development) &&
                !outputDirectory.Equals(localBuilds, StringComparison.OrdinalIgnoreCase) &&
                !outputDirectory.StartsWith(localBuilds + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return;

            var destination = Path.Combine(outputDirectory, FileName);
            if (!File.Exists(destination))
                File.Copy(Path.Combine(project, FileName), destination);
        }
    }
}
