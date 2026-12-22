using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Unity.Robotics.UrdfImporter;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Turns a folder of URDF files into a folder of robot prefabs: the
    /// library the Showcase lists.
    ///
    /// ONE PREFAB PER NAME
    /// -------------------
    /// The prefab is named after the URDF file. The dataset has the same
    /// file name in several places (<c>panda</c>, <c>ur5</c>, <c>fetch</c>
    /// ...); earlier imports let them overwrite each other silently, so
    /// which one ended up in the library depended on the file order.
    ///
    /// Rule now (decided 13.11.): sources are taken in sorted path order, and
    /// the <b>first one without an obvious defect wins</b>. A defect is a
    /// missing mesh or texture, an empty material slot that cannot be
    /// filled, no Articulation Body or no movable joint, an articulation that
    /// cannot be brought to one root, or an exception. The other sources of
    /// that name are listed in the report with the reason.
    ///
    /// SYNCHRONOUS, NO DIALOGS
    /// -----------------------
    /// <c>UrdfRobotExtensions.Create</c> is an iterator, but with
    /// <c>loadStatus = false</c> it only yields once, at the very end. So
    /// <c>while (it.MoveNext())</c> runs it to completion in one call, also
    /// in batch mode, without Editor coroutines. The importer opens dialogs
    /// only for assets it cannot find; <see cref="UrdfResolver"/> finds them
    /// beforehand and never lets an incomplete URDF through.
    /// </summary>
    public static class RobotLibraryImporter
    {
        private const string Tag = "[RobotImport]";

        public static RobotLibraryReport Run(RobotLibraryOptions o, bool interactive)
        {
            var total = Stopwatch.StartNew();
            var report = new RobotLibraryReport
            {
                unityVersion = Application.unityVersion,
                started = DateTime.Now.ToString("o"),
                urdfRoot = o.UrdfRoot,
                prefabOut = o.PrefabOut,
                filter = string.Join(";", o.UrdfFilter),
                limit = o.Limit,
            };

            if (!AssetDatabase.IsValidFolder(o.UrdfRoot))
                throw new DirectoryNotFoundException(
                    $"{o.UrdfRoot} is not a folder of this project. Clone the dataset first "
                    + "(Assets/SmartXR.RobotImport/Tools~/roboterbibliothek-holen.ps1 or docs/Roboter-holen.md).");
            if (!o.PrefabOut.StartsWith("Assets/"))
                throw new ArgumentException("-prefabOut must be inside Assets/: " + o.PrefabOut);

            report.datasetCommit = GitHead(RobotLibraryOptions.Absolute(o.UrdfRoot));
            LoadReportedSources(o.Report);

            // All URDFs, in a fixed order: ordinal on the path below the root.
            string rootAbs = RobotLibraryOptions.Absolute(o.UrdfRoot);
            List<string> all = Directory.GetFiles(rootAbs, "*.urdf", SearchOption.AllDirectories)
                .Select(f => f.Replace('\\', '/').Substring(rootAbs.Length).TrimStart('/'))
                .OrderBy(rel => rel, StringComparer.Ordinal)
                .ToList();
            report.urdfsFound = all.Count;

            List<string> selected = all.Where(o.Matches).ToList();
            report.urdfsSelected = selected.Count;

            // Group by prefab name, groups ordered by their first source.
            var groups = new List<KeyValuePair<string, List<string>>>();
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var renamedFrom = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var packagesPerFileName = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string rel in selected)
            {
                string fileName = SafeName(Path.GetFileNameWithoutExtension(rel));
                string name = PrefabName(o.UrdfRoot + "/" + rel, o);
                if (!string.Equals(name, fileName, StringComparison.Ordinal))
                {
                    renamedFrom[name] = fileName;
                    report.renamed.Add($"{fileName} -> {name}  ({o.UrdfRoot}/{rel})");
                }
                if (!packagesPerFileName.TryGetValue(fileName, out SortedSet<string> pk))
                    packagesPerFileName[fileName] = pk = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                pk.Add(Package(o.UrdfRoot + "/" + rel));

                if (!index.TryGetValue(name, out int gi))
                {
                    gi = groups.Count;
                    index[name] = gi;
                    groups.Add(new KeyValuePair<string, List<string>>(name, new List<string>()));
                }
                groups[gi].Value.Add(rel);
            }
            report.namesSelected = groups.Count;

            // Not renamed, but worth a look: the same file name in several
            // packages. Mostly copies of one robot (panda, ur5); where they
            // are different robots, add the name to -genericNames.
            foreach (var kv in packagesPerFileName.Where(k => k.Value.Count > 1).OrderBy(k => k.Key, StringComparer.Ordinal))
                if (!o.GenericNames.Contains(kv.Key))
                    report.sameNameInSeveralPackages.Add($"{kv.Key}: {string.Join(", ", kv.Value)}");
            if (o.Limit > 0 && groups.Count > o.Limit) groups = groups.Take(o.Limit).ToList();

            Debug.Log($"{Tag} {all.Count} URDFs under {o.UrdfRoot}, {selected.Count} selected, "
                      + $"{report.namesSelected} names, processing {groups.Count}. {o}");

            UrdfResolver.EnsureFolder(o.PrefabOut);
            Material fallback = RobotLibraryMaterials.Fallback();
            report.Save(o.Report);

            for (int g = 0; g < groups.Count; g++)
            {
                string name = groups[g].Key;
                List<string> sources = groups[g].Value;
                string prefabPath = o.PrefabOut + "/" + name + ".prefab";

                if (interactive && EditorUtility.DisplayCancelableProgressBar("Robot library import",
                        $"{g + 1}/{groups.Count}  {name}", (float)g / groups.Count))
                {
                    Debug.LogWarning($"{Tag} cancelled by the user after {g} names.");
                    break;
                }

                var entry = new RobotLibraryReport.Robot
                {
                    name = name,
                    renamedFrom = renamedFrom.TryGetValue(name, out string was) ? was : null,
                };
                var watch = Stopwatch.StartNew();

                if (o.SkipExisting && File.Exists(RobotLibraryOptions.Absolute(prefabPath)))
                {
                    entry.status = RobotLibraryReport.SkippedExisting;
                    entry.prefab = prefabPath;
                    entry.reason = "prefab exists and -skipExisting was given";
                    report.skippedExisting++;
                }
                else
                {
                    foreach (string rel in sources)
                    {
                        var cand = new RobotLibraryReport.Candidate { source = o.UrdfRoot + "/" + rel };
                        entry.candidates.Add(cand);

                        if (entry.status == RobotLibraryReport.Imported)
                        {
                            cand.result = RobotLibraryReport.SkippedDuplicate;
                            cand.reason = $"name '{name}' already taken by {entry.source}";
                            report.skippedDuplicates++;
                            continue;
                        }

                        var cw = Stopwatch.StartNew();
                        string problem = ImportCandidate(o, cand.source, rel, name, prefabPath, fallback, entry);
                        cand.seconds = (float)cw.Elapsed.TotalSeconds;

                        if (problem == null)
                        {
                            cand.result = RobotLibraryReport.Imported;
                            entry.status = RobotLibraryReport.Imported;
                            entry.source = cand.source;
                            if (entry.renameReason != null)
                                report.renamed.Add($"{entry.renamedFrom} -> {entry.name}  ({cand.source}; {entry.renameReason})");
                        }
                        else
                        {
                            cand.result = RobotLibraryReport.Failed;
                            cand.reason = problem;
                        }
                    }

                    if (entry.status == RobotLibraryReport.Imported)
                    {
                        report.imported++;
                        if (entry.restPoseClamped.Count > 0) report.robotsWithRestPoseClamped++;
                    }
                    else
                    {
                        entry.status = RobotLibraryReport.Failed;
                        entry.reason = sources.Count == 1
                            ? entry.candidates[0].reason
                            : $"all {sources.Count} sources defective";
                        report.failed++;
                    }
                }

                entry.seconds = (float)watch.Elapsed.TotalSeconds;
                report.robots.Add(entry);
                report.namesProcessed = g + 1;
                report.seconds = (float)total.Elapsed.TotalSeconds;
                report.Save(o.Report);

                Debug.Log($"{Tag} {g + 1}/{groups.Count} {name}: {entry.status} "
                          + $"({entry.seconds:F1} s){(entry.reason != null ? " - " + entry.reason : "")}");

                // Keep a run over hundreds of robots from growing without bound.
                Undo.ClearAll();
                if ((g + 1) % 10 == 0)
                {
                    AssetDatabase.SaveAssets();
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    GC.Collect();
                }
            }

            if (interactive) EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Who else lies in the folder? Not deleted, but named.
            var made = new HashSet<string>(report.robots.Where(r => r.prefab != null).Select(r => r.prefab),
                                           StringComparer.OrdinalIgnoreCase);
            string[] inFolder = AssetDatabase.FindAssets("t:Prefab", new[] { o.PrefabOut })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            report.prefabsInFolder = inFolder.Length;
            report.stalePrefabs = inFolder.Where(p => !made.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();

            report.complete = report.namesProcessed == groups.Count;
            report.finished = DateTime.Now.ToString("o");
            report.seconds = (float)total.Elapsed.TotalSeconds;
            report.Save(o.Report);

            Debug.Log($"{Tag} done in {report.seconds / 60f:F1} min: {report.imported} imported, "
                      + $"{report.failed} failed, {report.skippedDuplicates} duplicate sources skipped, "
                      + $"{report.skippedExisting} existing kept, {report.stalePrefabs.Count} other prefabs in "
                      + $"{o.PrefabOut}. Report: {RobotLibraryOptions.Absolute(o.Report)}");
            return report;
        }

        /// <summary>Imports one URDF. Returns null on success, otherwise why it was rejected.</summary>
        private static string ImportCandidate(RobotLibraryOptions o, string urdfAssetPath, string rel,
                                              string name, string prefabPath, Material fallback,
                                              RobotLibraryReport.Robot entry)
        {
            // A previous candidate of this name may have been renamed and failed.
            if (entry.renameReason != null)
            {
                entry.name = entry.renamedFrom;
                entry.renamedFrom = null;
                entry.renameReason = null;
            }

            string generated = RobotLibraryOptions.GeneratedRoot + "/" + name + "_" + Hash8(rel);
            UrdfResolver.Result resolved;
            try
            {
                resolved = UrdfResolver.Resolve(urdfAssetPath, o.UrdfRoot, generated);
            }
            catch (Exception e)
            {
                return "resolving failed: " + e.Message;
            }
            if (!resolved.Ok) return resolved.Problem();

            Scene scene = SceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(scene.GetRootGameObjects());
            var errors = new List<string>();
            Application.LogCallback catchErrors = (msg, stack, type) =>
            {
                if ((type == LogType.Error || type == LogType.Exception) && errors.Count < 5)
                    errors.Add(msg.Split('\n')[0]);
            };

            GameObject robot = null;
            Application.logMessageReceived += catchErrors;
            try
            {
                entry.daeYUp = resolved.DaeYUp;
                entry.daeZUp = resolved.DaeZUp;
                string urdf = RobotLibraryOptions.Absolute(resolved.ResolvedAssetPath);

                // MESH AXIS: y first (the importer's default, meshes as Unity
                // imported them). If the geometric check finds the meshes
                // turned against their kinematics, import again with z and
                // keep the better one. See RobotAxisCheck.
                bool wantZ = o.Axis == "z";
                robot = ImportOnce(urdf, wantZ);
                if (robot == null)
                    return "importer produced nothing" + (errors.Count > 0 ? ": " + errors[0] : "");

                int objTurnedFirst = lastObjTurned;
                entry.objMeshesTurned = objTurnedFirst;
                RobotAxisCheck.Result first = RobotAxisCheck.Score(robot);
                if (wantZ) entry.axisScoreZ = first.Score; else entry.axisScoreY = first.Score;
                entry.axis = wantZ ? "z" : "y";
                entry.axisCheck = first.ToString();
                entry.axisFailedLinks = first.Failed.Take(5).ToList();

                bool tryOther = o.Axis == "both" || (o.Axis == "auto" && !first.Plausible);
                if (tryOther)
                {
                    GameObject other = ImportOnce(urdf, !wantZ);
                    if (other != null)
                    {
                        RobotAxisCheck.Result second = RobotAxisCheck.Score(other);
                        if (wantZ) entry.axisScoreY = second.Score; else entry.axisScoreZ = second.Score;

                        // Only switch for a clear gain: ties stay with y.
                        if (second.Score > first.Score + 0.05f)
                        {
                            Object.DestroyImmediate(robot);
                            robot = other;
                            entry.objMeshesTurned = wantZ ? lastObjTurned : 0;
                            entry.axis = wantZ ? "y" : "z";
                            entry.axisCheck = second.ToString();
                            entry.axisFailedLinks = second.Failed.Take(5).ToList();
                        }
                        else
                        {
                            Object.DestroyImmediate(other);
                        }
                    }
                }
                entry.axisDecision = !tryOther ? (first.Plausible ? "y plausible, kept" : "kept (axis forced)")
                    : $"y {Fmt(entry.axisScoreY)} vs z {Fmt(entry.axisScoreZ)} -> {entry.axis}";
                if (!RobotAxisCheck.Score(robot).Plausible)
                    entry.axisDecision += "; NOT plausible with either axis, look at it";

                robot.transform.SetParent(null, true);
                robot.name = name;

                // The importer's keyboard demo ("Press left/right arrow keys
                // to select a robot joint"). Switched off, not removed: a
                // disabled MonoBehaviour gets no Start, Update or OnGUI, so it
                // adds no JointControl children, sets no force limit of zero
                // and draws nothing; the importer's own inspector only asks
                // whether it exists. Tick it in the inspector to get it back.
                // The Showcase removes it at run time anyway
                // (ShowcaseRobots.RemoveForeignControllers).
                var demo = robot.GetComponent<Unity.Robotics.UrdfImporter.Control.Controller>();
                if (demo != null)
                {
                    demo.enabled = false;
                    entry.controlScriptDisabled = true;
                }

                entry.filledMaterialSlots = RobotLibraryMaterials.RepairRenderers(robot, fallback, out _);

                RobotLibraryInspection before1 = RobotLibraryInspection.Of(robot, requireAnchored: false);
                if (!before1.Usable) return string.Join("; ", before1.Defects);

                var anchorLog = new StringBuilder();
                var clamped = new List<string>();
                if (!RobotLibraryAnchor.Anchor(robot, anchorLog, out _, clamped))
                    return "articulation not anchorable: " + anchorLog;
                entry.anchoring = anchorLog.Length > 0 ? anchorLog.ToString().Trim() : "one root, made immovable";
                entry.restPoseClamped = clamped;

                // A prefab of this name from a DIFFERENT source (an earlier
                // run, e.g. the dataset when you now import your own robot)
                // is never overwritten: this one gets the package prefix.
                string taken = ForeignSource(prefabPath, urdfAssetPath);
                if (taken != null)
                {
                    string alternative = SafeName(Package(urdfAssetPath) + "_" + name);
                    string altPath = o.PrefabOut + "/" + alternative + ".prefab";
                    string alsoTaken = ForeignSource(altPath, urdfAssetPath);
                    if (alsoTaken != null)
                        return $"name '{name}' taken by {taken}, '{alternative}' taken by {alsoTaken}";
                    entry.renamedFrom = name;
                    entry.renameReason = $"'{name}' already in the library from {taken}";
                    entry.name = alternative;
                    prefabPath = altPath;
                }

                PrefabUtility.SaveAsPrefabAsset(robot, prefabPath, out bool saved);
                if (!saved) return "saving the prefab failed";

                // Remember where it came from, for the next run.
                AssetImporter importer = AssetImporter.GetAtPath(prefabPath);
                if (importer != null && importer.userData != SourceMark + urdfAssetPath)
                {
                    importer.userData = SourceMark + urdfAssetPath;
                    importer.SaveAndReimport();
                }
                entry.prefab = prefabPath;
            }
            catch (Exception e)
            {
                return $"import exception: {e.GetType().Name}: {e.Message.Split('\n')[0]}";
            }
            finally
            {
                Application.logMessageReceived -= catchErrors;
                foreach (GameObject go in scene.GetRootGameObjects())
                    if (!before.Contains(go)) Object.DestroyImmediate(go);
            }

            // Check what was written, not what was in the scene: references
            // that do not survive saving show up only here.
            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            RobotLibraryInspection after;
            try { after = RobotLibraryInspection.Of(contents, requireAnchored: true); }
            finally { PrefabUtility.UnloadPrefabContents(contents); }

            entry.bodies = after.Bodies;
            entry.movableJoints = after.MovableJoints;
            entry.meshes = after.MeshFilters;

            if (!after.Usable)
            {
                AssetDatabase.DeleteAsset(prefabPath);
                return "after saving: " + string.Join("; ", after.Defects);
            }
            return null;
        }

        /// <summary>One run of the URDF importer, synchronous. Null if it produced nothing.</summary>
        private static GameObject ImportOnce(string urdfAbsolute, bool zAxis)
        {
            Selection.activeObject = null;   // the importer parents the robot under the selection
            var settings = new ImportSettings
            {
                chosenAxis = zAxis ? ImportSettings.axisType.zAxis : ImportSettings.axisType.yAxis,
                convexMethod = ImportSettings.convexDecomposer.unity,
            };
            GameObject robot = null;
            IEnumerator<GameObject> it = UrdfRobotExtensions.Create(urdfAbsolute, settings, false, false);
            while (it.MoveNext())
                if (it.Current != null) robot = it.Current;

            // With y, OBJ meshes are turned one by one (they carry no axis
            // and are written z-up); with z the importer has turned all of
            // them already. See RobotAxisCheck.CorrectObjMeshes.
            lastObjTurned = robot != null && !zAxis ? RobotAxisCheck.CorrectObjMeshes(robot) : 0;
            return robot;
        }

        private static int lastObjTurned;

        private static string Fmt(float score) =>
            score < 0f ? "-" : score.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Prefix of the source note in the prefab's import settings (userData).</summary>
        public const string SourceMark = "smartxr-urdf-source:";

        /// <summary>
        /// The source of an existing prefab at <paramref name="prefabPath"/>,
        /// if it is not <paramref name="source"/>; otherwise null. A prefab
        /// without a note (made by hand or by the old window) counts as
        /// foreign: it is not ours to overwrite.
        /// </summary>
        private static string ForeignSource(string prefabPath, string source)
        {
            if (!File.Exists(RobotLibraryOptions.Absolute(prefabPath))) return null;
            string data = AssetImporter.GetAtPath(prefabPath)?.userData ?? "";
            string existing = data.StartsWith(SourceMark) ? data.Substring(SourceMark.Length) : null;

            // Older prefabs carry no note; then the import reports decide.
            // Without any record the prefab is replaced (the import of
            // 13.11. and the old window wrote no notes, and renaming all of
            // them would break every reference by name).
            if (existing == null && !reportedSources.TryGetValue(prefabPath, out existing)) return null;
            return string.Equals(existing, source, StringComparison.OrdinalIgnoreCase) ? null : existing;
        }

        /// <summary>prefab path -> source, from every import report in RobotImportLogs.</summary>
        private static Dictionary<string, string> reportedSources =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static void LoadReportedSources(string reportPath)
        {
            reportedSources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string dir = Path.GetDirectoryName(RobotLibraryOptions.Absolute(reportPath));
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "robot-library-import*.json"))
            {
                RobotLibraryReport r = RobotLibraryReport.Load(f);
                if (r == null) continue;
                foreach (RobotLibraryReport.Robot x in r.robots)
                    if (x.status == RobotLibraryReport.Imported && x.prefab != null && x.source != null)
                        reportedSources[x.prefab] = x.source;
            }
        }

        /// <summary>
        /// The prefab name for a URDF: its file name, unless that name is
        /// generic (<see cref="RobotLibraryOptions.GenericNames"/>, e.g.
        /// <c>model</c>, <c>robot</c>); then <c>&lt;package&gt;_&lt;name&gt;</c>.
        /// Good names stay as they are, so references by name keep working.
        /// </summary>
        public static string PrefabName(string relativeUrdfPath, RobotLibraryOptions o)
        {
            string fileName = SafeName(Path.GetFileNameWithoutExtension(relativeUrdfPath));
            if (!o.GenericNames.Contains(fileName)) return fileName;
            string package = Package(relativeUrdfPath);
            return package.Length == 0 ? fileName : SafeName(package + "_" + fileName);
        }

        /// <summary>Folder names that say where a URDF lies, not what it is.</summary>
        private static readonly HashSet<string> LayoutFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "urdf", "urdfs", "robots", "robot", "model", "models", "xacro", "xacro_generated", "description",
        };

        /// <summary>
        /// The package a URDF belongs to: the nearest folder above it that is
        /// not a layout folder (<c>urdf</c>, <c>robots</c>, ...). For
        /// <c>oems/spot_boston_dynamics/spot_base_urdf/model.urdf</c> that is
        /// <c>spot_base_urdf</c>; for <c>random/robot-assets/kuka_iiwa/model.urdf</c>
        /// it is <c>kuka_iiwa</c>.
        /// </summary>
        public static string Package(string relativeUrdfPath)
        {
            string[] parts = relativeUrdfPath.Replace('\\', '/').Split('/');
            for (int i = parts.Length - 2; i >= 0; i--)
                if (!LayoutFolders.Contains(parts[i])) return parts[i];
            return "";
        }

        public static string SafeName(string name)
        {
            var sb = new StringBuilder(name.Length);
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name)
                sb.Append(Array.IndexOf(bad, c) >= 0 || char.IsWhiteSpace(c) ? '_' : c);
            return sb.ToString();
        }

        private static string Hash8(string text)
        {
            using (var md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(text));
                return BitConverter.ToString(h, 0, 4).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>The commit of the dataset clone, if it is a git checkout.</summary>
        public static string GitHead(string start)
        {
            try
            {
                string assets = Path.GetFullPath(Application.dataPath);
                for (string d = Path.GetFullPath(start); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                {
                    // Not above Assets: that would be the project's own repository.
                    if (string.Equals(d.TrimEnd('\\', '/'), assets.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                        break;
                    string git = Path.Combine(d, ".git");
                    if (!Directory.Exists(git)) continue;
                    string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                    if (!head.StartsWith("ref:")) return head;
                    string refName = head.Substring(4).Trim();
                    string refFile = Path.Combine(git, refName.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(refFile)) return File.ReadAllText(refFile).Trim();
                    string packed = Path.Combine(git, "packed-refs");
                    if (File.Exists(packed))
                        foreach (string line in File.ReadAllLines(packed))
                            if (line.EndsWith(" " + refName)) return line.Split(' ')[0];
                    return head;
                }
            }
            catch (Exception) { }
            return "unknown (not a git checkout)";
        }
    }
}
