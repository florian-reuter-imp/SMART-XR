using System.Collections.Generic;
using System.Linq;
using System.Text;
using SmartXR.Kinematics.Drives;
using UnityEditor;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// Makes an imported robot stand still instead of flying off: exactly one
    /// articulation root, immovable, gravity off, drives armed.
    ///
    /// WHAT THE URDF IMPORTER LEAVES OPEN
    /// ----------------------------------
    /// It puts an Articulation Body on every link that hangs on a joint. The
    /// root link has no joint and often gets no body. On the KR 10 that is
    /// <c>base_link</c>, with two bodies below it: <c>base</c> (fixed) and
    /// <c>link_1</c> (revolute). That makes two independent articulation
    /// roots, both movable, both with gravity: the arm drops away from its
    /// foot as soon as physics runs.
    ///
    /// The fix is not to nail both roots down (the arm would be rigid), but
    /// to give their <b>common parent</b> a body. Then foot and arm are its
    /// children, the joint types from the URDF stay as they are, and there
    /// is exactly one root to make immovable.
    ///
    /// The same rule runs at play time in
    /// <c>SmartXR.Showcase.ShowcaseRobots.Anchor</c> for models that did not
    /// go through this tool. Doing it on the prefab means a robot dragged
    /// into any scene already stands.
    /// </summary>
    public static class RobotLibraryAnchor
    {
        /// <summary>
        /// Anchors a hierarchy in place (scene object or loaded prefab
        /// contents). Returns false if it could not be brought to one root.
        /// </summary>
        public static bool Anchor(GameObject root, StringBuilder log, out bool changed,
                                  List<string> restPoseClamped = null)
        {
            changed = false;
            ArticulationBody[] all = root.GetComponentsInChildren<ArticulationBody>(true);
            if (all.Length == 0)
            {
                log?.Append("no Articulation Bodies; ");
                return false;
            }

            List<ArticulationBody> roots = Roots(all);

            if (roots.Count > 1)
            {
                Transform common = CommonParent(roots);
                if (common != null && common.GetComponent<ArticulationBody>() == null)
                {
                    ArticulationBody top = common.gameObject.AddComponent<ArticulationBody>();
                    log?.Append($"{roots.Count} roots ({string.Join(", ", roots.Select(r => r.name))}) "
                                + $"merged under '{common.name}'; ");
                    roots = new List<ArticulationBody> { top };
                    all = root.GetComponentsInChildren<ArticulationBody>(true);
                    changed = true;
                }
                else
                {
                    log?.Append($"{roots.Count} roots and no common parent without a body; ");
                    return false;
                }
            }

            foreach (ArticulationBody b in all)
            {
                if (b.useGravity) changed = true;
                ArticulationJointActuator.PrepareForPositionControl(b);
                if (ClampRestPose(b, out string note))
                {
                    changed = true;
                    restPoseClamped?.Add(note);
                }
            }
            if (restPoseClamped != null && restPoseClamped.Count > 0)
                log?.Append($"rest pose outside the limits in {restPoseClamped.Count} joint(s), "
                            + "drive target set to the nearest limit; ");

            foreach (ArticulationBody r in roots)
            {
                if (r.immovable) continue;
                r.immovable = true;
                changed = true;
            }

            return true;
        }

        /// <summary>
        /// A joint whose rest pose lies outside its limits gets the nearest
        /// valid value as drive target.
        ///
        /// WHY
        /// ---
        /// The prefab stands in the URDF's zero pose. Some URDFs limit a
        /// joint to a range that does not contain zero: the Kinova arms
        /// (<c>joint_3</c> from 0.33 rad), the Franka FR3 (<c>joint4</c> up to
        /// -0.45 rad, <c>joint6</c> from 0.85 rad), the KR 150 (<c>a2</c> up to
        /// -0.09 rad). PhysX pushes such a joint into its range as soon as the
        /// simulation runs, and the drive (target 0) pulls against the limit.
        /// The first full test run saw the arm swing up to 58 cm. With the
        /// target on the limit the drive agrees with the limit; the
        /// Showcase additionally sets the joint position itself when it
        /// places the model (<c>ShowcaseRobots.Anchor</c>), so the arm starts
        /// there instead of swinging there.
        /// </summary>
        private static bool ClampRestPose(ArticulationBody b, out string note)
        {
            note = null;
            if (!ArticulationJointActuator.IsJoint(b)) return false;

            bool revolute = b.jointType == ArticulationJointType.RevoluteJoint;
            bool limited = revolute
                ? b.twistLock == ArticulationDofLock.LimitedMotion
                : b.linearLockX == ArticulationDofLock.LimitedMotion;
            ArticulationDrive d = b.xDrive;
            if (!limited || d.upperLimit < d.lowerLimit) return false;

            float target = Mathf.Clamp(0f, d.lowerLimit, d.upperLimit);
            if (Mathf.Approximately(target, 0f) || Mathf.Approximately(d.target, target)) return false;

            d.target = target;
            b.xDrive = d;
            note = b.name + ": 0 -> " + target.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                   + (revolute ? " deg" : " m");
            return true;
        }

        /// <summary>Anchors a prefab asset and saves it if anything changed.</summary>
        public static bool AnchorPrefab(string assetPath, StringBuilder log, out bool changed)
        {
            changed = false;
            GameObject contents = PrefabUtility.LoadPrefabContents(assetPath);
            try
            {
                var line = new StringBuilder();
                bool ok = Anchor(contents, line, out changed);
                if (changed) PrefabUtility.SaveAsPrefabAsset(contents, assetPath);
                log?.AppendLine($"  {assetPath}: " + (ok ? (changed ? "anchored. " : "already fine. ") : "NOT anchorable: ")
                                + line);
                return ok;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        /// <summary>Bodies with no body above them.</summary>
        public static List<ArticulationBody> Roots(IEnumerable<ArticulationBody> bodies)
        {
            var roots = new List<ArticulationBody>();
            foreach (ArticulationBody b in bodies)
                if (BodyAbove(b.transform) == null) roots.Add(b);
            return roots;
        }

        private static ArticulationBody BodyAbove(Transform t)
        {
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                var b = p.GetComponent<ArticulationBody>();
                if (b != null) return b;
            }
            return null;
        }

        private static Transform CommonParent(List<ArticulationBody> bodies)
        {
            for (Transform candidate = bodies[0].transform.parent; candidate != null; candidate = candidate.parent)
            {
                bool forAll = true;
                for (int i = 1; i < bodies.Count && forAll; i++)
                {
                    bool found = false;
                    for (Transform p = bodies[i].transform.parent; p != null; p = p.parent)
                        if (p == candidate) { found = true; break; }
                    forAll = found;
                }
                if (forAll) return candidate;
            }
            return null;
        }
    }
}
