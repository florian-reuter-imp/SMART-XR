using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Baut die Schau als Player, aus dem Menue oder im Stapel.
///
///   Unity.exe -batchmode -quit -projectPath . -executeMethod SmartXrBuild.Windows -logFile build-win.log
///   Unity.exe -batchmode -quit -projectPath . -executeMethod SmartXrBuild.Android -logFile build-android.log
///
/// Ausgabe nach Builds/Windows/SMART-XR.exe bzw. Builds/Android/SMART-XR.apk.
/// Gebaut werden die Szenen, die in den Build Settings angehakt sind. Bei
/// einem Fehler endet der Stapel mit Exit-Code 1, damit ein Skript es merkt.
/// </summary>
public static class SmartXrBuild
{
    [MenuItem("SMART-XR/Build/Windows player")]
    public static void Windows() =>
        Bauen(BuildTarget.StandaloneWindows64, "Windows/SMART-XR.exe");

    [MenuItem("SMART-XR/Build/Android (Quest) APK")]
    public static void Android() =>
        Bauen(BuildTarget.Android, "Android/SMART-XR.apk");

    private static void Bauen(BuildTarget ziel, string datei)
    {
        string[] szenen = EditorBuildSettings.scenes
            .Where(s => s.enabled && File.Exists(s.path))
            .Select(s => s.path)
            .ToArray();

        if (szenen.Length == 0)
        {
            Ende("No scene is enabled in the Build Settings.", false);
            return;
        }

        string pfad = Path.Combine("Builds", datei);
        Directory.CreateDirectory(Path.GetDirectoryName(pfad));

        var optionen = new BuildPlayerOptions
        {
            scenes = szenen,
            locationPathName = pfad,
            target = ziel,
            targetGroup = BuildPipeline.GetBuildTargetGroup(ziel),
            options = BuildOptions.None,
        };

        Debug.Log($"[Build] {ziel}: {szenen.Length} scene(s) -> {pfad}");
        BuildReport bericht = BuildPipeline.BuildPlayer(optionen);
        BuildSummary s = bericht.summary;
        Ende($"[Build] {ziel}: {s.result}, {s.totalErrors} error(s), "
             + $"{s.totalWarnings} warning(s), {s.totalSize / (1024f * 1024f):F1} MB, "
             + $"{s.totalTime.TotalMinutes:F1} min -> {pfad}",
             s.result == BuildResult.Succeeded);
    }

    private static void Ende(string text, bool gut)
    {
        if (gut) Debug.Log(text); else Debug.LogError(text);
        if (Application.isBatchMode) EditorApplication.Exit(gut ? 0 : 1);
    }
}
