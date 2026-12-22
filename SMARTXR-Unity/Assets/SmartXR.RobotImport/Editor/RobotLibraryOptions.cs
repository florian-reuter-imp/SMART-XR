using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Everything one run of the library tools needs to know, read either from
    /// the command line (batch mode) or filled in by a menu item.
    ///
    /// Defaults are the paths the rest of the project expects: the dataset
    /// under <c>Assets/Robots/repo/urdf_files</c>, the prefabs under
    /// <c>Assets/Robots/Prefabs</c> (that is where the Showcase looks in the
    /// Editor) and reports under <c>RobotImportLogs/</c> next to
    /// <c>Assets</c>.
    /// </summary>
    public sealed class RobotLibraryOptions
    {
        public const string DefaultUrdfRoot = "Assets/Robots/repo/urdf_files";
        public const string DefaultPrefabOut = "Assets/Robots/Prefabs";
        public const string GeneratedRoot = "Assets/Robots/Generated";
        public const string DefaultReport = "RobotImportLogs/robot-library-import.json";
        public const string DefaultCheckReport = "RobotImportLogs/robot-library-check.json";
        public const string DefaultBundleOut = "RobotLibraryBundles";

        /// <summary>Folder with the URDF files, searched recursively.</summary>
        public string UrdfRoot = DefaultUrdfRoot;

        /// <summary>Where the prefabs go. Must be inside <c>Assets</c>.</summary>
        public string PrefabOut = DefaultPrefabOut;

        /// <summary>
        /// Only URDFs whose dataset-relative path contains one of these parts
        /// (case-insensitive). Empty means all.
        /// </summary>
        public List<string> UrdfFilter = new List<string>();

        /// <summary>At most this many robot names; 0 means no limit.</summary>
        public int Limit;

        /// <summary>Report file, relative to the project folder or absolute.</summary>
        public string Report = DefaultReport;

        /// <summary>Do not import a name whose prefab already exists (resume a stopped run).</summary>
        public bool SkipExisting;

        /// <summary>
        /// One URDF file instead of a folder (<c>-urdfFile</c>). Inside or
        /// outside Assets; see <see cref="RobotLibraryOwn"/>.
        /// </summary>
        public string UrdfFile = "";

        /// <summary>
        /// Mesh axis (<c>-axis</c>): <c>auto</c> (default: y, and z if the
        /// geometric check fails and z is clearly better), <c>y</c>, <c>z</c>,
        /// or <c>both</c> (always import twice and record both scores; for
        /// checking the check).
        /// </summary>
        public string Axis = "auto";

        /// <summary>
        /// File names (without .urdf) that say nothing about the robot. Such
        /// a prefab is called <c>&lt;package&gt;_&lt;name&gt;</c> instead.
        /// Extended with <c>-genericNames a;b</c>.
        /// </summary>
        public readonly HashSet<string> GenericNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "model", "robot", "robots", "urdf", "main", "default", "description",
            "robot_description", "base", "arm", "test", "example", "simple", "full",
        };

        /// <summary>Bundle output folder (outside Assets by default).</summary>
        public string BundleOut = DefaultBundleOut;

        /// <summary>Bundle target platform name: Windows, Android, Linux, macOS. Empty: active target.</summary>
        public string BundleTarget = "";

        /// <summary>Write the bundle to Assets/StreamingAssets/roboter/&lt;Platform&gt; instead (ships inside the build).</summary>
        public bool BundleIntoStreamingAssets;

        /// <summary>Folder in which the bundle tool looks for prefabs.</summary>
        public string BundleSource = DefaultPrefabOut;

        public static string ProjectRoot =>
            Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');

        /// <summary>Turns a path relative to the project folder into an absolute one.</summary>
        public static string Absolute(string path)
        {
            if (string.IsNullOrEmpty(path)) return ProjectRoot;
            return (Path.IsPathRooted(path) ? path : Path.Combine(ProjectRoot, path)).Replace('\\', '/');
        }

        /// <summary>
        /// Reads <c>-urdfRoot</c>, <c>-prefabOut</c>, <c>-urdfFilter</c>,
        /// <c>-limit</c>, <c>-report</c>, <c>-skipExisting</c>,
        /// <c>-bundleOut</c>, <c>-bundleTarget</c>, <c>-bundleFilter</c>,
        /// <c>-bundleSource</c> and <c>-bundleIntoStreamingAssets</c>.
        ///
        /// Filters take a list separated by <c>;</c> or <c>,</c>, because a
        /// list in one argument survives every shell.
        /// </summary>
        public static RobotLibraryOptions FromCommandLine(string[] args = null)
        {
            args ??= Environment.GetCommandLineArgs();
            var o = new RobotLibraryOptions();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                bool hasValue = next != null && !next.StartsWith("-");

                switch (a.ToLowerInvariant())
                {
                    case "-urdfroot": if (hasValue) o.UrdfRoot = next; break;
                    case "-prefabout": if (hasValue) o.PrefabOut = next; break;
                    case "-report": if (hasValue) o.Report = next; break;
                    case "-urdffilter":
                    case "-bundlefilter":
                        if (hasValue) o.UrdfFilter.AddRange(SplitList(next));
                        break;
                    case "-limit":
                        if (hasValue && int.TryParse(next, out int n)) o.Limit = Math.Max(0, n);
                        break;
                    case "-skipexisting": o.SkipExisting = true; break;
                    case "-urdffile": if (hasValue) o.UrdfFile = next; break;
                    case "-axis":
                        if (hasValue)
                        {
                            string ax = next.Trim().ToLowerInvariant();
                            if (ax != "auto" && ax != "y" && ax != "z" && ax != "both")
                                throw new ArgumentException("-axis must be auto, y, z or both: " + next);
                            o.Axis = ax;
                        }
                        break;
                    case "-genericnames":
                        if (hasValue) foreach (string g in SplitList(next)) o.GenericNames.Add(g);
                        break;
                    case "-bundleout": if (hasValue) o.BundleOut = next; break;
                    case "-bundletarget": if (hasValue) o.BundleTarget = next; break;
                    case "-bundlesource": if (hasValue) o.BundleSource = next; break;
                    case "-bundleintostreamingassets": o.BundleIntoStreamingAssets = true; break;
                }
            }

            o.UrdfRoot = Clean(o.UrdfRoot);
            o.PrefabOut = Clean(o.PrefabOut);
            o.BundleSource = Clean(o.BundleSource);
            return o;
        }

        public static IEnumerable<string> SplitList(string value)
        {
            foreach (string part in value.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = part.Trim().Replace('\\', '/');
                if (t.Length > 0) yield return t;
            }
        }

        public bool Matches(string relativePath)
        {
            if (UrdfFilter.Count == 0) return true;
            foreach (string f in UrdfFilter)
                if (relativePath.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static string Clean(string p) => p.Replace('\\', '/').TrimEnd('/');

        public override string ToString() =>
            $"urdfRoot={UrdfRoot} prefabOut={PrefabOut} filter=[{string.Join(";", UrdfFilter)}] "
            + $"limit={Limit} report={Report} skipExisting={SkipExisting}";
    }
}
