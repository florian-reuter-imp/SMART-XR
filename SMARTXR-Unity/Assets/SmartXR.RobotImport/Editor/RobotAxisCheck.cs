using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Unity.Robotics.UrdfImporter;
using UnityEngine;

namespace SmartXR.RobotImport
{
    /// <summary>
    /// "Was this robot read in correctly?", answered without looking at it.
    ///
    /// WHAT CAN GO WRONG
    /// -----------------
    /// The URDF itself is unambiguous (REP-103: z up, x forward), and the
    /// importer converts every joint and link frame correctly. What it cannot
    /// know is how the <b>mesh files</b> are oriented. Its setting
    /// <c>chosenAxis</c> does exactly one thing (see
    /// <c>UrdfRobotExtensions.CorrectAxis</c>): with <c>zAxis</c> it turns
    /// every visual and every mesh collision by <c>Euler(-90, 0, 90)</c>; with
    /// <c>yAxis</c> (the default) it leaves them as Unity imported them. Link
    /// frames, joints, primitives (box, cylinder, sphere) and the inertial
    /// data are never touched. So a wrong setting shows up as meshes that
    /// are rotated 90 degrees <b>against their own kinematics</b>.
    ///
    /// THE TEST
    /// --------
    /// (1) A link's meshes reach towards its child joints: the link is what
    /// connects one joint to the next. For every child joint at least 5 cm
    /// away, the mesh box (in the link frame) must extend from the link
    /// origin at least 35 % of that distance in the joint's direction. A
    /// mesh turned by 90 degrees about its origin extends sideways instead.
    /// (2) Primitive collision shapes (box, cylinder, sphere) are never
    /// turned by chosenAxis; their centre must lie within 30 % of the mesh
    /// box diagonal of the link's own meshes. The score is the share of
    /// checks that pass.
    ///
    /// Earlier versions (14.11.) tested whether joint points lie inside a
    /// mesh box. That cannot see a wrong axis: the turn is about the mesh's
    /// own origin, and a link's origin is usually in its own mesh, so the
    /// y and z imports scored the same for 222 of 269 robots.
    /// </summary>
    public static class RobotAxisCheck
    {
        public sealed class Result
        {
            public int Tested;
            public int Passed;
            public readonly List<string> Failed = new List<string>();

            /// <summary>Share of tested links that pass; 1 if nothing could be tested.</summary>
            public float Score => Tested == 0 ? 1f : (float)Passed / Tested;

            public bool Plausible => Tested == 0 || Score >= PassScore;

            public override string ToString() =>
                Tested == 0 ? "not testable" : $"{Passed}/{Tested} checks plausible";
        }

        /// <summary>A robot counts as plausible from this share of plausible links on.</summary>
        public const float PassScore = 0.9f;


        public static Result Score(GameObject robot)
        {
            var r = new Result();
            var boxes = new Dictionary<Transform, Bounds>();
            foreach (UrdfLink link in robot.GetComponentsInChildren<UrdfLink>(true))
                if (VisualBounds(link.transform, out Bounds b)) boxes[link.transform] = b;

            foreach (UrdfLink link in robot.GetComponentsInChildren<UrdfLink>(true))
            {
                Transform lt = link.transform;

                // 1. A link's meshes reach towards its child joints: the link
                //    is what connects its joint to the next one. Measured as
                //    how far the mesh box extends from the link origin in the
                //    direction of the child joint; at least 35 % of the
                //    distance. A mesh turned by 90 degrees about its origin
                //    extends sideways instead, so it fails; whether the joint
                //    point itself is inside some box is no test, because a
                //    turned mesh still contains its own origin.
                if (boxes.TryGetValue(lt, out Bounds pb))
                {
                    foreach (Transform child in lt)
                    {
                        if (child.GetComponent<UrdfLink>() == null) continue;
                        Vector3 d = child.localPosition;
                        float length = d.magnitude;
                        if (length < 0.05f) continue;
                        Vector3 dir = d / length;
                        float reach = float.MinValue;
                        for (int i = 0; i < 8; i++)
                        {
                            var corner = new Vector3(
                                (i & 1) == 0 ? pb.min.x : pb.max.x,
                                (i & 2) == 0 ? pb.min.y : pb.max.y,
                                (i & 4) == 0 ? pb.min.z : pb.max.z);
                            reach = Mathf.Max(reach, Vector3.Dot(corner, dir));
                        }
                        float need = 0.35f * length - 0.01f;
                        Count(r, reach >= need, string.Format(CultureInfo.InvariantCulture,
                            "{0}: meshes reach {1:F2} m towards joint {2}, need {3:F2} m",
                            lt.name, reach, child.name, need));
                    }
                }

                // 2. Primitive collision shapes (box, cylinder, sphere) are
                //    never turned by chosenAxis: their centre should lie in
                //    the link's own meshes. Collision shapes are rough, so
                //    the tolerance is wider.
                if (!boxes.TryGetValue(lt, out Bounds own)) continue;
                foreach (UrdfCollision c in link.GetComponentsInChildren<UrdfCollision>(true))
                {
                    if (c.geometryType == GeometryTypes.Mesh) continue;
                    if (NearestLink(c.transform) != link) continue;
                    float d = Mathf.Sqrt(own.SqrDistance(lt.InverseTransformPoint(c.transform.position)));
                    float tol = Mathf.Max(0.03f, 0.3f * own.size.magnitude);
                    Count(r, d <= tol, string.Format(CultureInfo.InvariantCulture,
                        "{0}: collision {1} {2:F2} m from the meshes (tolerance {3:F2} m)",
                        link.name, c.geometryType, d, tol));
                }
            }
            return r;
        }

        /// <summary>The importer's own z correction (UrdfRobotExtensions.CorrectAxis).</summary>
        public static readonly Quaternion ZCorrection = Quaternion.Euler(-90, 0, 90);

        /// <summary>
        /// Turns every visual and mesh collision whose mesh is an OBJ file by
        /// the importer's z correction, and returns how many.
        ///
        /// WHY PER FILE FORMAT
        /// -------------------
        /// Each mesh format arrives differently: STL is read by the importer
        /// itself and converted from ROS to Unity axes; Collada is turned by
        /// the importer's ColladaAssetPostProcessor according to its
        /// &lt;up_axis&gt;; OBJ carries no axis at all, Unity reads it as y-up,
        /// but ROS (and Drake) write it z-up. So with the importer's single
        /// global switch an OBJ robot needs "z", an STL robot "y", and a robot
        /// that mixes both cannot be right either way. Correcting the OBJ
        /// meshes one by one makes "y" right for all three. Measured on the
        /// 14 OBJ robots of the dataset (14.11.): z scored at least as well as
        /// y on every one, Spot 0.67 -> 1.00.
        /// </summary>
        public static int CorrectObjMeshes(GameObject robot)
        {
            int n = 0;
            var holders = new List<Transform>();
            foreach (UrdfVisual v in robot.GetComponentsInChildren<UrdfVisual>(true)) holders.Add(v.transform);
            foreach (UrdfCollision c in robot.GetComponentsInChildren<UrdfCollision>(true))
                if (c.geometryType == GeometryTypes.Mesh) holders.Add(c.transform);

            foreach (Transform h in holders)
            {
                bool obj = false;
                foreach (Transform child in h)
                {
                    Object source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(child.gameObject);
                    string path = source != null ? UnityEditor.AssetDatabase.GetAssetPath(source) : null;
                    if (path != null && path.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase)) obj = true;
                }
                if (!obj) continue;
                h.localRotation = h.localRotation * ZCorrection;
                n++;
            }
            return n;
        }

        private static void Count(Result r, bool ok, string failure)
        {
            r.Tested++;
            if (ok) r.Passed++;
            else r.Failed.Add(failure);
        }

        /// <summary>Box around the link's own visual meshes, in the link frame.</summary>
        private static bool VisualBounds(Transform link, out Bounds box)
        {
            box = default;
            bool any = false;
            foreach (UrdfVisual v in link.GetComponentsInChildren<UrdfVisual>(true))
            {
                if (NearestLink(v.transform) == null || NearestLink(v.transform).transform != link) continue;
                foreach (MeshFilter mf in v.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    Bounds mb = mf.sharedMesh.bounds;
                    Vector3 c = mb.center, e = mb.extents;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3(
                            c.x + ((i & 1) == 0 ? -e.x : e.x),
                            c.y + ((i & 2) == 0 ? -e.y : e.y),
                            c.z + ((i & 4) == 0 ? -e.z : e.z));
                        Vector3 p = link.InverseTransformPoint(mf.transform.TransformPoint(corner));
                        if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
                        else box.Encapsulate(p);
                    }
                }
            }
            return any;
        }

        private static UrdfLink NearestLink(Transform t)
        {
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                var l = p.GetComponent<UrdfLink>();
                if (l != null) return l;
            }
            return null;
        }
    }
}
