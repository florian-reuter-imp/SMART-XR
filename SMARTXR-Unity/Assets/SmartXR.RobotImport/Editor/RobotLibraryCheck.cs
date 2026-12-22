using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Checks the finished library folder against the acceptance criteria
    /// that can be read off the prefabs (A2 to A5 in
    /// the library test import):
    /// <list type="bullet">
    /// <item>A2: every prefab in the folder is in the import report, and
    /// every robot the report calls imported is in the folder;</item>
    /// <item>A3: Articulation Body and a movable joint;</item>
    /// <item>A4: no missing mesh, no empty material slot, no legacy
    /// (magenta) material;</item>
    /// <item>A5: exactly one articulation root, immovable.</item>
    /// </list>
    /// Physics (A7) needs play mode and lives in the PlayMode tests.
    /// </summary>
    public static class RobotLibraryCheck
    {
        [Serializable]
        public sealed class Entry
        {
            public string prefab;
            public bool ok;
            public string problems;
            public string details;
        }

        [Serializable]
        public sealed class Result
        {
            public string checkedAt;
            public string folder;
            public string importReport;
            public int prefabs;
            public int ok;
            public int failing;
            public List<string> notInReport = new List<string>();
            public List<string> reportedButMissing = new List<string>();
            public List<Entry> entries = new List<Entry>();

            public bool Passed => failing == 0 && notInReport.Count == 0 && reportedButMissing.Count == 0;
        }

        public static Result Run(string folder, string importReport, string output)
        {
            var result = new Result
            {
                checkedAt = DateTime.Now.ToString("o"),
                folder = folder,
                importReport = importReport,
            };

            string[] prefabs = AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(p => p, StringComparer.Ordinal).ToArray()
                : new string[0];
            result.prefabs = prefabs.Length;

            foreach (string path in prefabs)
            {
                var e = new Entry { prefab = path };
                GameObject contents = null;
                try
                {
                    contents = PrefabUtility.LoadPrefabContents(path);
                    RobotLibraryInspection i = RobotLibraryInspection.Of(contents, requireAnchored: true);
                    e.ok = i.Usable;
                    e.problems = string.Join("; ", i.Defects);
                    e.details = i + (i.Notes.Count > 0 ? " | " + string.Join("; ", i.Notes) : "");
                }
                catch (Exception ex)
                {
                    e.ok = false;
                    e.problems = "not loadable: " + ex.Message;
                }
                finally
                {
                    if (contents != null) PrefabUtility.UnloadPrefabContents(contents);
                }

                if (e.ok) result.ok++; else result.failing++;
                result.entries.Add(e);
            }

            // The dataset report plus the reports of own imports next to it
            // (robot-library-import-<folder>.json). Later files win for the
            // same prefab only in the sense that any report naming it counts.
            var reports = new List<RobotLibraryReport>();
            RobotLibraryReport main = RobotLibraryReport.Load(importReport);
            if (main != null) reports.Add(main);
            string dir = Path.GetDirectoryName(RobotLibraryOptions.Absolute(importReport));
            if (Directory.Exists(dir))
                foreach (string f in Directory.GetFiles(dir, "robot-library-import-*.json").OrderBy(f => f, StringComparer.Ordinal))
                {
                    RobotLibraryReport r = RobotLibraryReport.Load(f);
                    if (r != null) { reports.Add(r); result.importReport += "; " + Path.GetFileName(f); }
                }

            if (reports.Count > 0)
            {
                var reported = new HashSet<string>(
                    reports.SelectMany(rep => rep.robots)
                        .Where(r => r.status == RobotLibraryReport.Imported
                                    || r.status == RobotLibraryReport.SkippedExisting)
                        .Select(r => r.prefab), StringComparer.OrdinalIgnoreCase);
                result.notInReport = prefabs.Where(p => !reported.Contains(p)).ToList();
                result.reportedButMissing = reported
                    .Where(p => !File.Exists(RobotLibraryOptions.Absolute(p))).OrderBy(p => p).ToList();
            }
            else
            {
                result.importReport += " (not found: A2 not checked)";
            }

            string abs = RobotLibraryOptions.Absolute(output);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            File.WriteAllText(abs, JsonUtility.ToJson(result, true));

            Debug.Log($"[RobotImport] check of {folder}: {result.prefabs} prefabs, {result.ok} ok, "
                      + $"{result.failing} failing, {result.notInReport.Count} not in the import report, "
                      + $"{result.reportedButMissing.Count} reported but missing. Details: {abs}"
                      + string.Concat(result.entries.Where(x => !x.ok).Take(20)
                          .Select(x => $"\n  {x.prefab}: {x.problems}")));
            return result;
        }
    }
}
