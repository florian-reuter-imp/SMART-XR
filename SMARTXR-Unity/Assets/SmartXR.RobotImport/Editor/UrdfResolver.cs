using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Finds every mesh and texture a URDF names, before the importer runs.
    ///
    /// WHY THIS EXISTS
    /// ---------------
    /// The Unity URDF importer resolves <c>package://pkg/meshes/x.stl</c>
    /// relative to the folder of the URDF file: it expects
    /// <c>&lt;urdf folder&gt;/pkg/meshes/x.stl</c>. In a ROS package the URDF
    /// sits in <c>pkg/urdf/</c>, so the mesh is really at
    /// <c>pkg/meshes/x.stl</c>, one level up. Most of the dataset is laid out
    /// that way, and for every such mesh the importer opens a dialog ("Asset
    /// Not Found: Locate Asset / Ignore / Locate Root Folder"). In batch
    /// mode nobody answers it, in the Editor somebody has to answer it 300
    /// times.
    ///
    /// So the resolver looks the files up itself (first the importer's own
    /// rule, then a folder named like the package above the URDF, then the
    /// path relative to an ancestor), writes a copy of the URDF with
    /// <c>file://Assets/...</c> paths into <c>Assets/Robots/Generated</c> and
    /// hands that copy to the importer. The importer's own materials land
    /// next to the copy, one folder per robot, instead of mixing in the
    /// dataset folder.
    ///
    /// A mesh that cannot be found, or whose format Unity cannot import, is a
    /// defect of that URDF. It is reported, and the importer is never
    /// started for it, so no dialog can appear.
    /// </summary>
    public static class UrdfResolver
    {
        public sealed class Result
        {
            public string SourceAssetPath;
            public string ResolvedAssetPath;
            public string RobotName;
            public int MeshReferences;

            /// <summary>Referenced Collada files by declared &lt;up_axis&gt; (for the report).</summary>
            public int DaeYUp;
            public int DaeZUp;
            public readonly List<string> Missing = new List<string>();
            public readonly List<string> NotImportable = new List<string>();
            public string Error;

            public bool Ok => Error == null && Missing.Count == 0 && NotImportable.Count == 0;

            public string Problem()
            {
                if (Error != null) return "URDF not readable: " + Error;
                var parts = new List<string>();
                if (Missing.Count > 0)
                    parts.Add($"missing meshes/textures ({Missing.Count}): " + string.Join(", ", Missing.Take(5))
                              + (Missing.Count > 5 ? ", ..." : ""));
                if (NotImportable.Count > 0)
                    parts.Add($"mesh format not importable ({NotImportable.Count}): "
                              + string.Join(", ", NotImportable.Take(5)) + (NotImportable.Count > 5 ? ", ..." : ""));
                return string.Join("; ", parts);
            }
        }

        /// <summary>
        /// Resolves one URDF and, if everything is found, writes the resolved
        /// copy to <paramref name="generatedFolder"/> (an Assets path).
        /// </summary>
        /// <param name="urdfAssetPath">e.g. Assets/Robots/repo/urdf_files/.../x.urdf</param>
        /// <param name="datasetRoot">Upper bound for the ancestor search, e.g. Assets/Robots/repo/urdf_files</param>
        public static Result Resolve(string urdfAssetPath, string datasetRoot, string generatedFolder)
        {
            var r = new Result { SourceAssetPath = urdfAssetPath };
            XDocument doc;
            try
            {
                doc = XDocument.Load(RobotLibraryOptions.Absolute(urdfAssetPath));
                XElement robot = doc.Element("robot");
                if (robot == null) throw new FormatException("no <robot> element");
                r.RobotName = (string)robot.Attribute("name") ?? "";
            }
            catch (Exception e)
            {
                r.Error = e.Message;
                return r;
            }

            string urdfDir = Path.GetDirectoryName(urdfAssetPath).Replace('\\', '/');

            foreach (XElement el in doc.Descendants())
            {
                string local = el.Name.LocalName;
                if (local != "mesh" && local != "texture") continue;
                XAttribute attr = el.Attribute("filename");
                if (attr == null || string.IsNullOrWhiteSpace(attr.Value)) continue;

                r.MeshReferences++;
                string found = Find(attr.Value.Trim(), urdfDir, datasetRoot);
                if (found == null)
                {
                    if (!r.Missing.Contains(attr.Value)) r.Missing.Add(attr.Value);
                    continue;
                }

                if (local == "mesh" && found.EndsWith(".stl", StringComparison.OrdinalIgnoreCase))
                {
                    string prefab = StlPrefab(found);
                    if (prefab == null)
                    {
                        if (!r.NotImportable.Contains(found)) r.NotImportable.Add(found);
                        continue;
                    }
                    attr.Value = "file://" + prefab;
                    continue;
                }

                if (!Importable(found, local == "texture"))
                {
                    if (!r.NotImportable.Contains(found)) r.NotImportable.Add(found);
                    continue;
                }

                if (found.EndsWith(".dae", StringComparison.OrdinalIgnoreCase))
                {
                    string up = ColladaUpAxis(found);
                    if (up == "Y_UP") r.DaeYUp++;
                    else if (up == "Z_UP") r.DaeZUp++;
                }

                attr.Value = "file://" + found;
            }

            if (!r.Ok) return r;

            EnsureFolder(generatedFolder);
            string target = generatedFolder + "/" + Path.GetFileName(urdfAssetPath);
            doc.Save(RobotLibraryOptions.Absolute(target));
            r.ResolvedAssetPath = target;
            return r;
        }

        /// <summary>
        /// Where the file named in the URDF really is, as an Assets path, or
        /// null. Candidates, first match wins:
        /// 1. the importer's own rule: relative to the URDF folder;
        /// 2. an ancestor folder named like the ROS package;
        /// 3. the package as a subfolder of an ancestor;
        /// 4. the path without the package name, relative to an ancestor.
        /// The search never leaves <paramref name="datasetRoot"/>.
        /// </summary>
        public static string Find(string reference, string urdfDir, string datasetRoot)
        {
            string pkg = null, rest;

            if (reference.StartsWith("package://", StringComparison.OrdinalIgnoreCase))
            {
                string p = reference.Substring("package://".Length).Replace('\\', '/');
                int slash = p.IndexOf('/');
                pkg = slash > 0 ? p.Substring(0, slash) : p;
                rest = slash > 0 ? p.Substring(slash + 1) : "";
            }
            else if (reference.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                string p = reference.Substring("file://".Length).Replace('\\', '/');
                string asAsset = ToAssetPath(p);
                if (asAsset != null && FileExists(asAsset)) return asAsset;
                rest = p.TrimStart('/');
            }
            else
            {
                rest = reference.Replace('\\', '/');
            }

            var candidates = new List<string>();
            if (pkg != null) candidates.Add(Combine(urdfDir, pkg + "/" + rest));
            else candidates.Add(Combine(urdfDir, rest));

            foreach (string ancestor in Ancestors(urdfDir, datasetRoot))
            {
                if (pkg != null)
                {
                    if (string.Equals(Path.GetFileName(ancestor), pkg, StringComparison.OrdinalIgnoreCase))
                        candidates.Add(Combine(ancestor, rest));
                    candidates.Add(Combine(ancestor, pkg + "/" + rest));
                }
                candidates.Add(Combine(ancestor, rest));
            }

            foreach (string c in candidates)
                if (c != null && FileExists(c)) return ActualCase(c);

            // Last resort, for URDFs whose "package" is really a subfolder
            // (ros-industrial: package://visual/base_link.dae for
            // meshes/irb2400/visual/base_link.dae): exactly one file below
            // the package folder (the parent of the URDF folder) that ends in
            // that path. Two or more matches are ambiguous and stay missing.
            string tail = "/" + (pkg != null ? pkg + "/" + rest : rest).Replace('\\', '/').TrimStart('/');
            string packageRoot = Path.GetDirectoryName(urdfDir)?.Replace('\\', '/');
            if (packageRoot != null && packageRoot.StartsWith("Assets/") && tail.Length > 1)
            {
                var hits = FilesBelow(packageRoot)
                    .Where(f => f.EndsWith(tail, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
                if (hits.Count == 1) return hits[0];
            }
            return null;
        }

        private static readonly Dictionary<string, List<string>> filesBelow =
            new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        private static List<string> FilesBelow(string assetFolder)
        {
            if (filesBelow.TryGetValue(assetFolder, out List<string> list)) return list;
            list = new List<string>();
            string abs = RobotLibraryOptions.Absolute(assetFolder);
            if (Directory.Exists(abs))
                foreach (string f in Directory.GetFiles(abs, "*", SearchOption.AllDirectories))
                    if (!f.EndsWith(".meta"))
                        list.Add(assetFolder + "/" + f.Substring(abs.Length).Replace('\\', '/').TrimStart('/'));
            filesBelow[assetFolder] = list;
            return list;
        }

        /// <summary>
        /// The path with the spelling it has on disk. URDFs often write
        /// <c>.STL</c> for a file called <c>.stl</c>; Windows does not mind,
        /// the asset database and the files the importer writes next to the
        /// mesh might.
        /// </summary>
        private static string ActualCase(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string dir = RobotLibraryOptions.Absolute(current);
                string match = null;
                try
                {
                    foreach (string entry in Directory.GetFileSystemEntries(dir))
                    {
                        string name = Path.GetFileName(entry);
                        if (string.Equals(name, parts[i], StringComparison.OrdinalIgnoreCase))
                        {
                            match = name;
                            if (name == parts[i]) break;
                        }
                    }
                }
                catch (IOException) { }
                current += "/" + (match ?? parts[i]);
            }
            return current;
        }

        private static IEnumerable<string> Ancestors(string dir, string stopAt)
        {
            string stop = (stopAt ?? "Assets").TrimEnd('/');
            for (string d = dir; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d)?.Replace('\\', '/'))
            {
                yield return d;
                if (string.Equals(d, stop, StringComparison.OrdinalIgnoreCase) || d == "Assets") yield break;
            }
        }

        /// <summary>Combines and normalises <c>..</c> and <c>.</c>; null if it climbs out of Assets.</summary>
        private static string Combine(string dir, string rel)
        {
            var parts = new List<string>(dir.Split('/'));
            foreach (string seg in rel.Split('/'))
            {
                if (seg.Length == 0 || seg == ".") continue;
                if (seg == "..")
                {
                    if (parts.Count <= 1) return null;
                    parts.RemoveAt(parts.Count - 1);
                }
                else parts.Add(seg);
            }
            string path = string.Join("/", parts);
            return path.StartsWith("Assets/") ? path : null;
        }

        private static string ToAssetPath(string p)
        {
            if (p.StartsWith("Assets/")) return p;
            string root = RobotLibraryOptions.ProjectRoot + "/";
            if (p.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return p.Substring(root.Length);
            return null;
        }

        private static bool FileExists(string assetPath) =>
            File.Exists(RobotLibraryOptions.Absolute(assetPath));

        /// <summary>
        /// STL is read by the importer itself. Everything else must be an
        /// asset Unity has already imported (.dae, .obj, .fbx, images);
        /// otherwise the importer would open its dialog.
        /// </summary>
        private static bool Importable(string assetPath, bool texture)
        {
            if (!texture && assetPath.EndsWith(".stl", StringComparison.OrdinalIgnoreCase)) return true;
            if (texture) return AssetDatabase.LoadAssetAtPath<Texture>(assetPath) != null;
            return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath) != null;
        }

        /// <summary>
        /// The mesh prefab for an STL file, created once and then reused.
        ///
        /// WHY NOT LET THE IMPORTER DO IT
        /// ------------------------------
        /// The importer turns every STL into <c>x.prefab</c> plus
        /// <c>x_0.asset</c> next to it, and is meant to skip that when the
        /// prefab already exists. Its existence check
        /// (<c>RuntimeUrdf.AssetExists</c>) compares a path with backslashes
        /// against the asset database's forward slashes and is therefore
        /// always false on Windows. So the meshes are recreated for <b>every</b>
        /// reference: a URDF that uses one STL twice, or a second robot that
        /// shares meshes with the first, deletes the mesh the earlier one points
        /// to, and its MeshFilters end up empty. (Found with <c>fetch</c>: five
        /// empty MeshFilters. It is also why the old batch window re-saved
        /// every nested prefab after the import.)
        ///
        /// Pointing the URDF at the prefab instead of the STL skips that code
        /// path: the importer post-processes only names ending in .stl.
        /// </summary>
        private static string StlPrefab(string stlAssetPath)
        {
            string prefab = stlAssetPath.Substring(0, stlAssetPath.Length - 4) + ".prefab";
            if (PrefabUsable(prefab)) return prefab;

            if (File.Exists(RobotLibraryOptions.Absolute(prefab))) AssetDatabase.DeleteAsset(prefab);
            Unity.Robotics.UrdfImporter.StlAssetPostProcessor.PostprocessStlFile(stlAssetPath);
            return PrefabUsable(prefab) ? prefab : null;
        }

        private static bool PrefabUsable(string prefab)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
            if (go == null) return false;
            MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>(true);
            return filters.Length > 0 && filters.All(f => f.sharedMesh != null);
        }

        /// <summary>The &lt;up_axis&gt; a Collada file declares (Y_UP, Z_UP, X_UP), or null.</summary>
        public static string ColladaUpAxis(string assetPath)
        {
            try
            {
                using (var reader = new StreamReader(RobotLibraryOptions.Absolute(assetPath)))
                {
                    char[] buffer = new char[8192];
                    int n = reader.Read(buffer, 0, buffer.Length);
                    string head = new string(buffer, 0, n);
                    int i = head.IndexOf("<up_axis>", StringComparison.Ordinal);
                    if (i < 0) return null;
                    int j = head.IndexOf("</up_axis>", i, StringComparison.Ordinal);
                    return j < 0 ? null : head.Substring(i + 9, j - i - 9).Trim();
                }
            }
            catch (IOException) { return null; }
        }

        public static void EnsureFolder(string assetFolder)
        {
            assetFolder = assetFolder.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(assetFolder)) return;
            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(assetFolder));
        }
    }
}
