using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Writes what can be measured on every prefab of a folder into one JSON
    /// file: bodies, joints with type and axis, link names, size and "up"
    /// axis, missing meshes and materials, roots, and the geometric axis
    /// check. Two snapshots (an old library and a new import) can then be
    /// compared robot by robot, outside Unity
    /// (<c>Tools~/bibliothek-vergleichen.py</c>).
    /// </summary>
    public static class RobotLibrarySnapshot
    {
        [Serializable]
        public sealed class Joint
        {
            public string name;
            public string type;
            public Vector3 axis;   // in the robot root frame
        }

        [Serializable]
        public sealed class Robot
        {
            public string name;
            public string prefab;
            public int bodies;
            public int movableJoints;
            public int roots;
            public int immovableRoots;
            public List<Joint> joints = new List<Joint>();
            public List<string> links = new List<string>();
            public Vector3 size;
            public Vector3 center;
            public string up;
            public int meshFilters;
            public int missingMeshes;
            public int emptyMaterialSlots;
            public int legacyMaterials;
            public float axisScore;
            public int axisTested;
            public List<string> axisFailed = new List<string>();
            public string error;
        }

        [Serializable]
        public sealed class Snapshot
        {
            public string taken;
            public string folder;
            public List<Robot> robots = new List<Robot>();
        }

        public static Snapshot Take(string folder, string output)
        {
            var s = new Snapshot { taken = DateTime.Now.ToString("o"), folder = folder };
            string[] prefabs = AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:Prefab", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => p.EndsWith(".prefab")).OrderBy(p => p, StringComparer.Ordinal).ToArray()
                : new string[0];

            foreach (string path in prefabs)
            {
                var r = new Robot { name = Path.GetFileNameWithoutExtension(path), prefab = path };
                GameObject root = null;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(path);
                    Measure(root, r);
                }
                catch (Exception e) { r.error = e.Message; }
                finally { if (root != null) PrefabUtility.UnloadPrefabContents(root); }
                s.robots.Add(r);
            }

            string abs = RobotLibraryOptions.Absolute(output);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            File.WriteAllText(abs, JsonUtility.ToJson(s, true));
            Debug.Log($"[RobotImport] snapshot of {folder}: {s.robots.Count} prefabs -> {abs}");
            return s;
        }

        private static void Measure(GameObject root, Robot r)
        {
            RobotLibraryInspection i = RobotLibraryInspection.Of(root, requireAnchored: false);
            r.bodies = i.Bodies;
            r.movableJoints = i.MovableJoints;
            r.roots = i.Roots;
            r.immovableRoots = i.ImmovableRoots;
            r.meshFilters = i.MeshFilters;
            r.missingMeshes = i.MissingMeshes;
            r.emptyMaterialSlots = i.EmptyMaterialSlots;
            r.legacyMaterials = i.LegacyMaterials;

            foreach (ArticulationBody b in root.GetComponentsInChildren<ArticulationBody>(true))
            {
                r.links.Add(b.name);
                if (b.jointType == ArticulationJointType.FixedJoint) continue;
                Vector3 axis = root.transform.InverseTransformDirection(
                    b.transform.rotation * b.anchorRotation * Vector3.right).normalized;
                r.joints.Add(new Joint
                {
                    name = b.name,
                    type = b.jointType.ToString(),
                    axis = new Vector3(Round(axis.x), Round(axis.y), Round(axis.z)),
                });
            }
            r.links.Sort(StringComparer.Ordinal);

            bool any = false;
            Bounds box = default;
            foreach (Renderer rend in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!rend.enabled) continue;
                if (rend is MeshRenderer && rend.GetComponent<MeshFilter>()?.sharedMesh == null) continue;
                if (!any) { box = rend.bounds; any = true; }
                else box.Encapsulate(rend.bounds);
            }
            if (any)
            {
                r.size = new Vector3(Round(box.size.x), Round(box.size.y), Round(box.size.z));
                r.center = new Vector3(Round(box.center.x), Round(box.center.y), Round(box.center.z));
                r.up = box.size.y >= box.size.x && box.size.y >= box.size.z ? "y (tallest)"
                     : box.size.z >= box.size.x ? "z (longest)" : "x (longest)";
            }

            RobotAxisCheck.Result a = RobotAxisCheck.Score(root);
            r.axisScore = a.Score;
            r.axisTested = a.Tested;
            r.axisFailed = a.Failed.Take(5).ToList();
        }

        private static float Round(float v) => (float)Math.Round(v, 3);
    }
}
