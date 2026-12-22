using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Your own robot: a URDF file or a folder of URDFs from anywhere, turned
    /// into the same kind of prefab as the dataset robots.
    ///
    /// WHY IT HAS TO BE UNDER ASSETS
    /// -----------------------------
    /// The URDF importer builds the robot from <b>assets</b>: Collada and OBJ
    /// meshes must have gone through Unity's model importer, STL meshes are
    /// turned into mesh assets next to the file, and the materials it creates
    /// are asset files too. None of that works on a path outside the project.
    /// So a folder from outside is copied to
    /// <c>Assets/Robots/Own/&lt;folder name&gt;</c> first. That folder is
    /// gitignored like the rest of <c>Assets/Robots</c>: the geometry belongs
    /// to its authors, not to this repository.
    ///
    /// WHAT TO COPY FOR A SINGLE FILE
    /// ------------------------------
    /// A URDF names its meshes relative to its ROS package
    /// (<c>package://my_robot/meshes/...</c>), and the package is usually the
    /// folder above <c>urdf/</c>. So for one file the whole package folder is
    /// taken: the URDF's own folder, or its parent if that folder is called
    /// <c>urdf</c>, <c>urdfs</c> or <c>robots</c>.
    /// </summary>
    public static class RobotLibraryOwn
    {
        public const string OwnRoot = "Assets/Robots/Own";

        /// <summary>
        /// Points <paramref name="o"/> at the folder (and for a single file:
        /// the file) inside Assets, copying from outside if needed. Returns a
        /// sentence for the log.
        /// </summary>
        public static string Prepare(RobotLibraryOptions o, string folderOrFile)
        {
            string path = Path.GetFullPath(folderOrFile.Trim().Trim('"')).Replace('\\', '/');
            bool isFile = File.Exists(path);
            if (!isFile && !Directory.Exists(path))
                throw new FileNotFoundException("Neither a file nor a folder: " + folderOrFile);
            if (isFile && !path.EndsWith(".urdf", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Not a .urdf file: " + folderOrFile);

            string package = isFile ? PackageFolder(Path.GetDirectoryName(path).Replace('\\', '/')) : path;
            string packageAsset = ToAssetPath(package);
            string note;

            if (packageAsset == null)
            {
                string target = OwnRoot + "/" + RobotLibraryImporter.SafeName(Path.GetFileName(package));
                CopyFolder(package, RobotLibraryOptions.Absolute(target));
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                note = $"copied {package} to {target} (meshes must be project assets for the importer)";
                packageAsset = target;
            }
            else
            {
                note = $"using {packageAsset} in place";
            }

            o.UrdfRoot = packageAsset;
            if (isFile)
            {
                o.UrdfFilter.Clear();
                o.UrdfFilter.Add(path.Substring(package.Length).TrimStart('/'));
            }
            o.UrdfFile = "";
            return note;
        }

        /// <summary>
        /// An import of something other than the dataset gets its own report
        /// file (<c>robot-library-import-&lt;folder&gt;.json</c>), so it does not
        /// overwrite the dataset's. The check reads all of them.
        /// </summary>
        public static void OwnReport(RobotLibraryOptions o)
        {
            if (o.Report != RobotLibraryOptions.DefaultReport) return;
            if (!string.Equals(o.UrdfRoot, RobotLibraryOptions.DefaultUrdfRoot, StringComparison.OrdinalIgnoreCase))
            {
                // One file of a folder gets a report of its own, so it does
                // not replace the report of the whole folder.
                string part = o.UrdfFilter.Count == 1
                    ? "-" + Path.GetFileNameWithoutExtension(o.UrdfFilter[0])
                    : o.UrdfFilter.Count > 1 ? "-subset" : "";
                o.Report = "RobotImportLogs/robot-library-import-"
                           + RobotLibraryImporter.SafeName(Path.GetFileName(o.UrdfRoot) + part) + ".json";
            }
            // A part of the dataset (filter or limit) must not replace the
            // report of the whole: the check compares the folder against all
            // reports, and a subset report would make every other prefab
            // look unaccounted for.
            else if (o.UrdfFilter.Count > 0 || o.Limit > 0)
                o.Report = "RobotImportLogs/robot-library-import-subset.json";
        }

        /// <summary>The ROS package folder for a URDF folder.</summary>
        public static string PackageFolder(string urdfDir)
        {
            string name = Path.GetFileName(urdfDir).ToLowerInvariant();
            return name == "urdf" || name == "urdfs" || name == "robots"
                ? Path.GetDirectoryName(urdfDir).Replace('\\', '/')
                : urdfDir;
        }

        private static string ToAssetPath(string absolute)
        {
            string assets = Path.GetFullPath(Application.dataPath).Replace('\\', '/');
            if (string.Equals(absolute, assets, StringComparison.OrdinalIgnoreCase)) return "Assets";
            if (absolute.StartsWith(assets + "/", StringComparison.OrdinalIgnoreCase))
                return "Assets" + absolute.Substring(assets.Length);
            return null;
        }

        /// <summary>Copies files, overwriting older copies; never deletes anything.</summary>
        private static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            {
                string rel = file.Substring(from.Length).TrimStart('\\', '/');
                if (rel.Split('\\', '/')[0] == ".git") continue;
                string dest = Path.Combine(to, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(file, dest, true);
            }
        }
    }
}
