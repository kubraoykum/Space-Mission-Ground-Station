using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

public static class LunaReplayBuild
{
    public static void Build()
    {
        string output = Environment.GetEnvironmentVariable("LUNA_UNITY_BUILD");
        if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("LUNA_UNITY_BUILD is required.");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new[] { "Assets/Scenes/Scene3D.unity" }, output,
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Unity build: " + report.summary.result);
    }
}

