using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// The import report. Written after every robot, so a run that is
    /// stopped or crashes still leaves everything it did on disk.
    /// </summary>
    [Serializable]
    public sealed class RobotLibraryReport
    {
        public const string Imported = "imported";
        public const string Failed = "failed";
        public const string SkippedDuplicate = "skipped-duplicate";
        public const string SkippedExisting = "skipped-existing";

        [Serializable]
        public sealed class Candidate
        {
            public string source;
            public string result;
            public string reason;
            public float seconds;
        }

        [Serializable]
        public sealed class Robot
        {
            public string name;
            public string status;
            public string source;
            public string prefab;
            public string reason;
            public float seconds;
            public int bodies;
            public int movableJoints;
            public int meshes;
            public int filledMaterialSlots;
            public string anchoring;

            /// <summary>The URDF file name, if the prefab got a package prefix (generic name).</summary>
            public string renamedFrom;

            /// <summary>Why, if not a generic file name: the name was taken by another source.</summary>
            public string renameReason;

            /// <summary>
            /// Joints whose URDF rest pose (0) lies outside their limits: the
            /// drive target was set to the nearest limit, "joint: 0 -> 19.0 deg".
            /// </summary>
            public List<string> restPoseClamped = new List<string>();

            /// <summary>The importer's keyboard Controller was found and switched off.</summary>
            public bool controlScriptDisabled;

            /// <summary>Mesh axis used for import ("y" or "z"), see RobotAxisCheck.</summary>
            public string axis;

            /// <summary>Share of plausible links with y and with z; -1 = not tried.</summary>
            public float axisScoreY = -1f;
            public float axisScoreZ = -1f;
            public string axisCheck;
            public string axisDecision;
            public List<string> axisFailedLinks = new List<string>();

            /// <summary>Visuals/mesh collisions with an OBJ mesh turned to z-up (with axis y).</summary>
            public int objMeshesTurned;

            /// <summary>Collada files referenced by this URDF, by their declared up axis.</summary>
            public int daeYUp;
            public int daeZUp;

            public List<Candidate> candidates = new List<Candidate>();
        }

        public string tool = "SmartXR.RobotImport";
        public string unityVersion;
        public string started;
        public string finished;
        public bool complete;
        public string urdfRoot;
        public string prefabOut;
        public string filter;
        public int limit;
        public string datasetCommit;
        public int urdfsFound;
        public int urdfsSelected;
        public int namesSelected;
        public int namesProcessed;
        public int imported;
        public int failed;
        public int skippedDuplicates;
        public int skippedExisting;
        public int prefabsInFolder;
        public float seconds;
        public string materials;
        public List<string> stalePrefabs = new List<string>();

        /// <summary>"file name -> prefab name (source)" for generic file names.</summary>
        public List<string> renamed = new List<string>();

        /// <summary>File names found in several packages, kept as they are (see -genericNames).</summary>
        public List<string> sameNameInSeveralPackages = new List<string>();

        public int robotsWithRestPoseClamped;
        public List<Robot> robots = new List<Robot>();

        public void Save(string path)
        {
            string abs = RobotLibraryOptions.Absolute(path);
            Directory.CreateDirectory(Path.GetDirectoryName(abs));
            string tmp = abs + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(this, true));
            if (File.Exists(abs)) File.Delete(abs);
            File.Move(tmp, abs);
        }

        public static RobotLibraryReport Load(string path)
        {
            string abs = RobotLibraryOptions.Absolute(path);
            if (!File.Exists(abs)) return null;
            try { return JsonUtility.FromJson<RobotLibraryReport>(File.ReadAllText(abs)); }
            catch (Exception) { return null; }
        }
    }
}
