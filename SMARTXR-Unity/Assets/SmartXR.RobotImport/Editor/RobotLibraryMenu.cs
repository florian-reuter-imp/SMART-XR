using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// The same steps as <see cref="RobotLibraryBatch"/>, from the menu
    /// <c>Tools &gt; SMART-XR &gt; Robot Library</c>, with the default paths.
    /// Numbered in the order they are meant to run.
    /// </summary>
    public static class RobotLibraryMenu
    {
        private const string Root = "Tools/SMART-XR/Robot Library/";

        [MenuItem(Root + "1 Prepare dataset materials", priority = 1)]
        private static void Materials()
        {
            var o = new RobotLibraryOptions();
            RobotLibraryMaterials.Summary s = RobotLibraryMaterials.PrepareDataset(o.UrdfRoot, true);
            EditorUtility.DisplayDialog("Robot library: materials",
                $"{s.ModelsExtracted} models with embedded legacy materials extracted.\n"
                + $"{s.MaterialsConverted} of {s.MaterialsChecked} materials converted to URP.\n"
                + $"{s.LegacyLeft} legacy materials left."
                + (s.Problems.Count > 0 ? "\n\n" + string.Join("\n", s.Problems) : ""), "OK");
        }

        [MenuItem(Root + "2 Import all URDFs of the dataset", priority = 2)]
        private static void ImportAll()
        {
            var o = new RobotLibraryOptions();
            if (!AssetDatabase.IsValidFolder(o.UrdfRoot))
            {
                EditorUtility.DisplayDialog("Robot library", $"{o.UrdfRoot} not found.\n\n"
                    + "Get the dataset first: Assets/SmartXR.RobotImport/Tools~/roboterbibliothek-holen.ps1 or docs/Roboter-holen.md.", "OK");
                return;
            }

            int n = Directory.GetFiles(RobotLibraryOptions.Absolute(o.UrdfRoot), "*.urdf",
                                       SearchOption.AllDirectories).Length;
            if (!EditorUtility.DisplayDialog("Robot library",
                    $"Import {n} URDF files from {o.UrdfRoot} into {o.PrefabOut}?\n\n"
                    + "This takes one to two hours and clears the undo history. "
                    + "You can cancel in the progress bar; the report keeps what was done.",
                    "Import", "Cancel"))
                return;

            RunImport(o);
        }

        // --- Your own robot ----------------------------------------------------

        [MenuItem(Root + "Import your own URDF folder...", priority = 10)]
        private static void ImportOwnFolder()
        {
            string folder = EditorUtility.OpenFolderPanel(
                "Folder with your URDF file(s) and their meshes", Application.dataPath, "");
            if (string.IsNullOrEmpty(folder)) return;
            ImportOwn(folder, showResult: false);
        }

        [MenuItem(Root + "Import your own URDF file...", priority = 11)]
        private static void ImportOwnFile()
        {
            string file = EditorUtility.OpenFilePanel("Your URDF file", Application.dataPath, "urdf");
            if (string.IsNullOrEmpty(file)) return;
            ImportOwn(file, showResult: true);
        }

        /// <summary>
        /// Same pipeline as the dataset: resolve, import, materials, anchor,
        /// check. A folder outside the project is copied to
        /// Assets/Robots/Own first (see <see cref="RobotLibraryOwn"/>).
        /// </summary>
        private static void ImportOwn(string path, bool showResult)
        {
            var o = new RobotLibraryOptions();
            string note;
            try { note = RobotLibraryOwn.Prepare(o, path); }
            catch (System.Exception e)
            {
                EditorUtility.DisplayDialog("Robot library", e.Message, "OK");
                return;
            }
            RobotLibraryOwn.OwnReport(o);
            Debug.Log("[RobotImport] " + note);

            // Materials only for this folder: quick, and needed before import.
            RobotLibraryMaterials.PrepareDataset(o.UrdfRoot, true);
            RobotLibraryReport r = RunImport(o);
            if (r == null) return;

            RobotLibraryCheck.Run(o.PrefabOut, RobotLibraryOptions.DefaultReport, RobotLibraryOptions.DefaultCheckReport);

            // One robot: put it into the open scene, like the old importer did.
            var made = r.robots.Where(x => x.status == RobotLibraryReport.Imported).ToList();
            if (showResult && made.Count == 1)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(made[0].prefab);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(go, "Place " + prefab.name);
                Selection.activeGameObject = go;
                EditorGUIUtility.PingObject(prefab);
            }
        }

        [MenuItem(Root + "2 Import selected URDF files", priority = 3)]
        private static void ImportSelected()
        {
            var o = new RobotLibraryOptions();
            string[] picked = Selection.assetGUIDs.Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".urdf", System.StringComparison.OrdinalIgnoreCase)).ToArray();
            if (picked.Length == 0)
            {
                EditorUtility.DisplayDialog("Robot library",
                    "Select one or more .urdf files in the Project window first.", "OK");
                return;
            }

            // A URDF outside the dataset folder: its own folder is the root.
            if (!picked.All(p => p.StartsWith(o.UrdfRoot + "/")))
                o.UrdfRoot = Path.GetDirectoryName(picked[0]).Replace('\\', '/');
            o.UrdfFilter.AddRange(picked.Select(p => p.StartsWith(o.UrdfRoot + "/")
                ? p.Substring(o.UrdfRoot.Length + 1) : Path.GetFileName(p)));
            RunImport(o);
        }

        private static RobotLibraryReport RunImport(RobotLibraryOptions o)
        {
            try
            {
                RobotLibraryReport r = RobotLibraryImporter.Run(o, true);
                string why = string.Join("\n", r.robots.Where(x => x.status == RobotLibraryReport.Failed)
                    .Take(5).Select(x => $"{x.name}: {x.reason}"));
                EditorUtility.DisplayDialog("Robot library",
                    $"{r.imported} imported into {o.PrefabOut}, {r.failed} failed, "
                    + $"{r.skippedDuplicates} duplicate sources skipped.\n\n"
                    + (why.Length > 0 ? why + "\n\n" : "")
                    + $"Report: {RobotLibraryOptions.Absolute(o.Report)}", "OK");
                return r;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Robot library", e.Message, "OK");
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem(Root + "3 Anchor prefabs", priority = 20)]
        private static void Anchor()
        {
            var o = new RobotLibraryOptions();
            int bad = RobotLibraryBatch.AnchorFolders(
                new[] { o.PrefabOut }.Concat(RobotLibraryBatch.ResourceFolders).ToArray(), out string log);
            Debug.Log(log);
            if (bad > 0) Debug.LogWarning($"[RobotImport] {bad} prefabs could not be anchored, see the log above.");
        }

        [MenuItem(Root + "4 Check library", priority = 21)]
        private static void Check()
        {
            var o = new RobotLibraryOptions();
            RobotLibraryCheck.Result r = RobotLibraryCheck.Run(o.PrefabOut, o.Report, RobotLibraryOptions.DefaultCheckReport);
            EditorUtility.DisplayDialog("Robot library", r.Passed
                ? $"All {r.prefabs} prefabs pass."
                : $"{r.failing} of {r.prefabs} prefabs fail, {r.notInReport.Count} not in the import report, "
                  + $"{r.reportedButMissing.Count} reported but missing.\n\nDetails in the console and in "
                  + RobotLibraryOptions.DefaultCheckReport, "OK");
        }

        [MenuItem(Root + "5 Build bundle for the active platform", priority = 40)]
        private static void Bundle()
        {
            string file = RobotLibraryBundle.Build(new RobotLibraryOptions());
            if (file != null) EditorUtility.RevealInFinder(file);
        }

        [MenuItem(Root + "Open report folder", priority = 60)]
        private static void OpenReports()
        {
            string dir = RobotLibraryOptions.Absolute("RobotImportLogs");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }
}
