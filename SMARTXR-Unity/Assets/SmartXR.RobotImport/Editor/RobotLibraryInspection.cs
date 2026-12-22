using System.Collections.Generic;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// What can be read off a robot hierarchy without running it. Used by the
    /// import (to decide whether a source is good enough) and by the check
    /// (acceptance criteria A3 to A5 of the library test import).
    /// </summary>
    public sealed class RobotLibraryInspection
    {
        public int Bodies;
        public int MovableJoints;
        public int Roots;
        public int ImmovableRoots;
        public int MeshFilters;
        public int MissingMeshes;
        public int VisibleRenderers;
        public int EmptyMaterialSlots;
        public int LegacyMaterials;
        public int MissingScripts;
        public int CollidersWithoutMesh;

        /// <summary>Defects in the sense of decision 4: the robot is not usable as it is.</summary>
        public readonly List<string> Defects = new List<string>();

        /// <summary>Things that are not right yet but are fixed by the pipeline (anchoring).</summary>
        public readonly List<string> Notes = new List<string>();

        public bool Usable => Defects.Count == 0;

        /// <param name="requireAnchored">Also demand exactly one immovable root (A5).</param>
        public static RobotLibraryInspection Of(GameObject root, bool requireAnchored)
        {
            var i = new RobotLibraryInspection();

            ArticulationBody[] bodies = root.GetComponentsInChildren<ArticulationBody>(true);
            i.Bodies = bodies.Length;
            foreach (ArticulationBody b in bodies)
                if (ArticulationJointActuator.IsJoint(b)) i.MovableJoints++;

            List<ArticulationBody> roots = RobotLibraryAnchor.Roots(bodies);
            i.Roots = roots.Count;
            foreach (ArticulationBody r in roots) if (r.immovable) i.ImmovableRoots++;

            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                i.MeshFilters++;
                if (mf.sharedMesh == null) i.MissingMeshes++;
            }

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.enabled && r.gameObject.activeInHierarchy) i.VisibleRenderers++;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) i.EmptyMaterialSlots++;
                    else if (RobotLibraryMaterials.IsLegacy(m.shader)) i.LegacyMaterials++;
                }
            }

            foreach (MeshCollider c in root.GetComponentsInChildren<MeshCollider>(true))
                if (c.sharedMesh == null) i.CollidersWithoutMesh++;

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                foreach (Component c in t.GetComponents<Component>())
                    if (c == null) i.MissingScripts++;

            if (i.Bodies == 0) i.Defects.Add("no ArticulationBody");
            else if (i.MovableJoints == 0) i.Defects.Add("no movable joint");
            if (i.MissingMeshes > 0) i.Defects.Add($"{i.MissingMeshes} missing meshes");
            if (i.MeshFilters > 0 && i.VisibleRenderers == 0) i.Defects.Add("nothing visible");
            if (i.MeshFilters == 0) i.Defects.Add("no meshes at all");
            if (i.EmptyMaterialSlots > 0) i.Defects.Add($"{i.EmptyMaterialSlots} empty material slots");
            if (i.LegacyMaterials > 0) i.Defects.Add($"{i.LegacyMaterials} legacy materials (magenta in URP)");
            if (i.MissingScripts > 0) i.Defects.Add($"{i.MissingScripts} missing scripts");

            if (i.Bodies > 0)
            {
                string roots1 = $"{i.Roots} articulation roots, {i.ImmovableRoots} immovable";
                if (i.Roots != 1 || i.ImmovableRoots != 1)
                {
                    if (requireAnchored) i.Defects.Add(roots1);
                    else i.Notes.Add(roots1);
                }
            }

            if (i.CollidersWithoutMesh > 0) i.Notes.Add($"{i.CollidersWithoutMesh} mesh colliders without mesh");
            return i;
        }

        public override string ToString() =>
            $"bodies={Bodies} movable={MovableJoints} roots={Roots}/{ImmovableRoots} immovable "
            + $"meshes={MeshFilters} missing={MissingMeshes} visible={VisibleRenderers} "
            + $"emptySlots={EmptyMaterialSlots} legacy={LegacyMaterials}";
    }
}
