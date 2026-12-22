using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Entry points for <c>Unity.exe -batchmode -executeMethod ...</c>, one
    /// per step, each ending Unity with an exit code a script can check.
    /// The menu items in <see cref="RobotLibraryMenu"/> call the same code.
    ///
    /// <code>
    /// Unity.exe -batchmode -projectPath P -logFile L -executeMethod SmartXR.RobotImport.RobotLibraryBatch.PrepareMaterials
    /// Unity.exe -batchmode -projectPath P -logFile L -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Import [-urdfFilter a;b] [-limit N] [-report F] [-skipExisting]
    /// Unity.exe -batchmode -projectPath P -logFile L -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Anchor
    /// Unity.exe -batchmode -projectPath P -logFile L -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Check
    /// Unity.exe -batchmode -projectPath P -logFile L -executeMethod SmartXR.RobotImport.RobotLibraryBatch.Bundle [-bundleTarget Windows] [-bundleOut D] [-bundleFilter a;b] [-bundleIntoStreamingAssets]
    /// </code>
    ///
    /// Exit codes: 0 done; 1 the step could not run (exception, missing
    /// folder, check failed); 2 import stopped before the end; 3 nothing
    /// could be imported although URDFs were selected.
    ///
    /// Do not add <c>-quit</c>: every entry point quits itself, with its
    /// code. With <c>-quit</c> Unity would exit with 0 regardless.
    /// </summary>
    public static class RobotLibraryBatch
    {
        public static void PrepareMaterials() => Guard(() =>
        {
            RobotLibraryOptions o = RobotLibraryOptions.FromCommandLine();
            RobotLibraryMaterials.Summary s = RobotLibraryMaterials.PrepareDataset(o.UrdfRoot, Interactive);
            Debug.Log($"[RobotImport] materials under {o.UrdfRoot}: {s.ModelsChecked} models checked, "
                      + $"{s.ModelsExtracted} with embedded legacy materials extracted, "
                      + $"{s.MaterialsConverted} of {s.MaterialsChecked} materials converted to URP, "
                      + $"{s.LegacyLeft} legacy materials left."
                      + (s.Problems.Count > 0 ? " PROBLEMS: " + string.Join("; ", s.Problems) : ""));
            return s.Problems.Count > 0 ? 1 : 0;
        });

        public static void Import() => Guard(() =>
        {
            RobotLibraryOptions o = RobotLibraryOptions.FromCommandLine();
            if (Application.isBatchMode)
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Your own robot: one file, or a folder that is not yet a
            // project folder (outside Assets, or given as an absolute path).
            if (!string.IsNullOrEmpty(o.UrdfFile))
                Debug.Log("[RobotImport] " + RobotLibraryOwn.Prepare(o, o.UrdfFile));
            else if (!AssetDatabase.IsValidFolder(o.UrdfRoot) && System.IO.Directory.Exists(o.UrdfRoot))
                Debug.Log("[RobotImport] " + RobotLibraryOwn.Prepare(o, o.UrdfRoot));
            RobotLibraryOwn.OwnReport(o);

            // For the dataset the materials are a step of their own (it takes
            // minutes); for your own folder they are done right here.
            if (!string.Equals(o.UrdfRoot, RobotLibraryOptions.DefaultUrdfRoot, StringComparison.OrdinalIgnoreCase))
            {
                RobotLibraryMaterials.Summary m = RobotLibraryMaterials.PrepareDataset(o.UrdfRoot, false);
                Debug.Log($"[RobotImport] materials under {o.UrdfRoot}: {m.ModelsExtracted} models extracted, "
                          + $"{m.MaterialsConverted} materials converted");
            }

            RobotLibraryReport r = RobotLibraryImporter.Run(o, Interactive);
            if (!r.complete) return 2;
            if (r.urdfsSelected > 0 && r.imported == 0 && r.skippedExisting == 0) return 3;
            return 0;
        });

        /// <summary>
        /// Anchors every prefab in the library folder and in the folders the
        /// Showcase loads from <c>Resources</c>. The import already anchors
        /// what it writes; this step is for prefabs from elsewhere.
        /// </summary>
        public static void Anchor() => Guard(() =>
        {
            RobotLibraryOptions o = RobotLibraryOptions.FromCommandLine();
            int bad = AnchorFolders(new[] { o.PrefabOut }.Concat(ResourceFolders).ToArray(), out string log);
            Debug.Log(log);
            return bad > 0 ? 1 : 0;
        });

        public static void Check() => Guard(() =>
        {
            RobotLibraryOptions o = RobotLibraryOptions.FromCommandLine();
            RobotLibraryCheck.Result r = RobotLibraryCheck.Run(o.PrefabOut, o.Report,
                RobotLibraryOptions.DefaultCheckReport);
            return r.Passed ? 0 : 1;
        });

        /// <summary>
        /// Measures every prefab of <c>-prefabOut</c> into <c>-snapshotOut</c>
        /// (default RobotImportLogs/library-snapshot.json), for comparing an
        /// old library with a new import.
        /// </summary>
        public static void Snapshot() => Guard(() =>
        {
            RobotLibraryOptions o = RobotLibraryOptions.FromCommandLine();
            string output = "RobotImportLogs/library-snapshot.json";
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], "-snapshotOut", StringComparison.OrdinalIgnoreCase)) output = args[i + 1];
            RobotLibrarySnapshot.Take(o.PrefabOut, output);
            return 0;
        });

        public static void Bundle() => Guard(() =>
            RobotLibraryBundle.Build(RobotLibraryOptions.FromCommandLine()) != null ? 0 : 1);

        /// <summary>Folders the Showcase reads robot models from via Resources.</summary>
        public static readonly string[] ResourceFolders =
        {
            "Packages/com.github.hka-imp.robotmodels/Runtime/Resources/roboter",
            "Assets/SmartXR.Showcase.Robots/Resources/roboter",
        };

        /// <returns>Number of prefabs that could not be anchored.</returns>
        public static int AnchorFolders(string[] folders, out string log)
        {
            var sb = new StringBuilder("[RobotImport] anchoring\n");
            int changed = 0, bad = 0, total = 0;
            foreach (string folder in folders)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    total++;
                    if (!RobotLibraryAnchor.AnchorPrefab(path, sb, out bool c)) bad++;
                    if (c) changed++;
                }
            }
            AssetDatabase.SaveAssets();
            sb.Append($"  {total} prefabs, {changed} changed, {bad} not anchorable");
            log = sb.ToString();
            return bad;
        }

        private static bool Interactive => !Application.isBatchMode;

        /// <summary>
        /// Runs a step; in batch mode ends Unity with its exit code. An
        /// exception is code 1 and never a hanging Editor.
        /// </summary>
        private static void Guard(Func<int> step)
        {
            int code;
            try
            {
                code = step();
            }
            catch (Exception e)
            {
                Debug.LogError("[RobotImport] step failed: " + e);
                code = 1;
            }
            finally
            {
                if (Interactive) EditorUtility.ClearProgressBar();
            }

            if (Application.isBatchMode)
            {
                Debug.Log($"[RobotImport] exit code {code}");
                EditorApplication.Exit(code);
            }
        }
    }
}
