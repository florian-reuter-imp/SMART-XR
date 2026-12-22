using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Packs the library into an AssetBundle a built player can load, so the
    /// full library is available on the headset and in a Windows build
    /// without putting it into <c>Resources</c> (which would copy it into
    /// every build).
    ///
    /// WHERE THE BUNDLE GOES
    /// ---------------------
    /// <list type="bullet">
    /// <item><b>Default:</b> <c>RobotLibraryBundles/&lt;Platform&gt;/roboter</c>
    /// next to <c>Assets</c>, i.e. outside the build. A Windows player is
    /// pointed at it (command line <c>-robotLibrary &lt;folder&gt;</c>,
    /// environment variable <c>SMARTXR_ROBOT_LIBRARY</c>, or a file
    /// <c>robot-library.txt</c> next to the exe); see
    /// <c>SmartXR.Showcase.ShowcaseRobots</c>. Nothing is copied per
    /// build. For Android, push the file to
    /// <c>&lt;persistentDataPath&gt;/roboter/Android/roboter</c>.</item>
    /// <item><b>-bundleIntoStreamingAssets:</b> into
    /// <c>Assets/StreamingAssets/roboter/&lt;Platform&gt;/</c>; then it ships
    /// inside the next build. Meant for a chosen subset on Android
    /// (<c>-bundleFilter</c>).</item>
    /// </list>
    ///
    /// The names <c>roboter</c> (folder and file) and the platform folders
    /// must match <c>ShowcaseRobots.Folder</c>, <c>BundleName</c> and
    /// <c>PlatformFolder()</c>. They are repeated here so that the import
    /// tools do not depend on the Showcase assembly.
    /// </summary>
    public static class RobotLibraryBundle
    {
        public const string Folder = "roboter";
        public const string BundleName = "roboter";

        [Serializable]
        private sealed class Listing
        {
            public string built;
            public string unityVersion;
            public string platform;
            public string bundle;
            public long bytes;
            public List<string> robots = new List<string>();
        }

        /// <returns>Path of the bundle file, or null on failure.</returns>
        public static string Build(RobotLibraryOptions o)
        {
            BuildTarget target = Target(o.BundleTarget);
            string platform = PlatformFolder(target);

            if (!AssetDatabase.IsValidFolder(o.BundleSource))
            {
                Debug.LogError($"[RobotImport] bundle: {o.BundleSource} does not exist. Import the library first.");
                return null;
            }

            string[] prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { o.BundleSource })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".prefab"))
                .Where(p => o.UrdfFilter.Count == 0 || o.UrdfFilter.Any(f =>
                    string.Equals(Path.GetFileNameWithoutExtension(p), f, StringComparison.OrdinalIgnoreCase)
                    || p.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();

            if (prefabs.Length == 0)
            {
                Debug.LogError($"[RobotImport] bundle: no prefabs under {o.BundleSource}"
                               + (o.UrdfFilter.Count > 0 ? " matching the filter" : ""));
                return null;
            }

            string outDir = o.BundleIntoStreamingAssets
                ? $"Assets/StreamingAssets/{Folder}/{platform}"
                : $"{o.BundleOut.TrimEnd('/', '\\')}/{platform}";
            string outAbs = RobotLibraryOptions.Absolute(outDir);
            Directory.CreateDirectory(outAbs);

            var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = prefabs };
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                outAbs, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, target);

            if (manifest == null)
            {
                Debug.LogError("[RobotImport] bundle build failed; the cause is earlier in the log.");
                return null;
            }

            string file = Path.Combine(outAbs, BundleName).Replace('\\', '/');
            var listing = new Listing
            {
                built = DateTime.Now.ToString("o"),
                unityVersion = Application.unityVersion,
                platform = platform,
                bundle = file,
                bytes = File.Exists(file) ? new FileInfo(file).Length : 0,
                robots = prefabs.Select(Path.GetFileNameWithoutExtension).ToList(),
            };
            File.WriteAllText(Path.Combine(outAbs, "robot-library-bundle.json"), JsonUtility.ToJson(listing, true));

            if (o.BundleIntoStreamingAssets) AssetDatabase.Refresh();

            // Read it back where that is possible: a desktop bundle of the
            // Editor's own platform loads in the Editor.
            if (target == BuildTarget.StandaloneWindows64 && Application.platform == RuntimePlatform.WindowsEditor)
            {
                AssetBundle loaded = AssetBundle.LoadFromFile(file);
                if (loaded == null)
                {
                    Debug.LogError("[RobotImport] the bundle was written but does not load: " + file);
                    return null;
                }
                int inside = loaded.GetAllAssetNames().Count(n => n.EndsWith(".prefab"));
                loaded.Unload(true);
                if (inside != prefabs.Length)
                {
                    Debug.LogError($"[RobotImport] bundle holds {inside} prefabs, expected {prefabs.Length}");
                    return null;
                }
                Debug.Log($"[RobotImport] bundle read back: {inside} prefabs loadable.");
            }

            Debug.Log($"[RobotImport] bundle for {target} ({platform}): {prefabs.Length} robots, "
                      + $"{listing.bytes / (1024f * 1024f):F0} MB -> {file}");
            return file;
        }

        public static BuildTarget Target(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "": return EditorUserBuildSettings.activeBuildTarget;
                case "android": return BuildTarget.Android;
                case "linux": return BuildTarget.StandaloneLinux64;
                case "macos":
                case "osx": return BuildTarget.StandaloneOSX;
                case "windows":
                case "win64": return BuildTarget.StandaloneWindows64;
                default:
                    if (Enum.TryParse(name, true, out BuildTarget t)) return t;
                    throw new ArgumentException("unknown -bundleTarget " + name);
            }
        }

        /// <summary>Same folder names as ShowcaseRobots.PlatformFolder at run time.</summary>
        public static string PlatformFolder(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.Android: return "Android";
                case BuildTarget.StandaloneOSX: return "macOS";
                case BuildTarget.StandaloneLinux64: return "Linux";
                default: return "Windows";
            }
        }
    }
}
