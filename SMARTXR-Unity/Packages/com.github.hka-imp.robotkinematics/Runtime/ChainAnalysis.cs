using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Untersucht eine Kette daraufhin, zu welcher Bauart sie gehoert —
    /// und damit, welche Rueckwaertstransformation fuer sie passt.
    ///
    /// Geprueft wird in der Ruhelage auf die Bedingungen der OPW-Bauart
    /// (siehe <see cref="OpwParameters"/>):
    ///   - sechs Drehgelenke,
    ///   - Achse 1 senkrecht zu Achse 2,
    ///   - Achsen 2 und 3 parallel,
    ///   - spaerisches Handgelenk: Die Achsen 4, 5 und 6 schneiden sich in
    ///     einem Punkt, 4 steht senkrecht auf 5 und 5 senkrecht auf 6.
    ///
    /// Sind alle erfuellt, gibt es eine geschlossene Loesung mit acht
    /// Stellungen. Andernfalls bleibt die numerische Loesung — die
    /// funktioniert immer, liefert aber nur die naechstgelegene Stellung.
    ///
    /// Das Ergebnis ist bewusst als lesbarer Befund gedacht, nicht nur als
    /// Schalter: Es erklaert, *warum* ein Roboter in eine Klasse faellt.
    /// </summary>
    public sealed class ChainAnalysis
    {
        public int Dof;
        public int RevoluteCount;
        public int PrismaticCount;

        public bool SixRevolute;
        public bool AxisOnePerpendicularTwo;
        public bool AxesTwoThreeParallel;
        public bool SphericalWrist;

        /// <summary>Schnittpunkt der Handgelenkachsen, falls vorhanden (Bezug: Kettenfuss).</summary>
        public Vector3 WristCenter;

        public bool IsOpwConformant =>
            SixRevolute && AxisOnePerpendicularTwo && AxesTwoThreeParallel && SphericalWrist;

        public readonly List<string> Findings = new List<string>();

        /// <summary>Kurzurteil in einem Satz.</summary>
        public string Verdict
        {
            get
            {
                if (Dof == 0) return "No movable joints found.";
                if (IsOpwConformant)
                    return "OPW structure: closed-form solution with eight postures possible.";
                return $"{Dof} joints, not an OPW structure: numeric solution.";
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Verdict);
            foreach (var f in Findings) sb.Append("  • ").AppendLine(f);
            return sb.ToString();
        }

        /// <param name="angleTolerance">Toleranz fuer parallel/senkrecht, als Betrag
        /// von Kreuz- bzw. Skalarprodukt der Einheitsachsen (0,01 ≈ 0,6°).</param>
        /// <param name="distanceTolerance">Toleranz fuer den Achsschnitt in Metern.</param>
        public static ChainAnalysis Analyze(SerialChain chain,
                                            float angleTolerance = 0.01f,
                                            float distanceTolerance = 0.002f)
        {
            var a = new ChainAnalysis { Dof = chain.Dof };
            foreach (var j in chain.Joints)
            {
                if (j.Kind == JointKind.Revolute) a.RevoluteCount++;
                else a.PrismaticCount++;
            }

            string kinds = a.PrismaticCount == 0
                ? "all revolute"
                : $"{a.RevoluteCount} revolute and {a.PrismaticCount} prismatic";
            a.Findings.Add($"{a.Dof} joints, {kinds}");

            a.SixRevolute = a.Dof == 6 && a.PrismaticCount == 0;
            if (!a.SixRevolute)
            {
                a.Findings.Add("OPW requires exactly six revolute joints");
                return a;
            }

            var o = new Vector3[6];
            var ax = new Vector3[6];
            chain.Frames(new float[6], Pose.identity, o, ax);

            a.AxisOnePerpendicularTwo = Mathf.Abs(Vector3.Dot(ax[0], ax[1])) < angleTolerance;
            a.AxesTwoThreeParallel = Vector3.Cross(ax[1], ax[2]).magnitude < angleTolerance;
            a.Findings.Add("Axis 1 perpendicular to axis 2: " + JaNein(a.AxisOnePerpendicularTwo));
            a.Findings.Add("Axes 2 and 3 parallel: " + JaNein(a.AxesTwoThreeParallel));

            bool perp45 = Mathf.Abs(Vector3.Dot(ax[3], ax[4])) < angleTolerance;
            bool perp56 = Mathf.Abs(Vector3.Dot(ax[4], ax[5])) < angleTolerance;

            bool meet45 = ClosestPoints(o[3], ax[3], o[4], ax[4], out var p45a, out var p45b)
                          && Vector3.Distance(p45a, p45b) < distanceTolerance;
            bool meet56 = ClosestPoints(o[4], ax[4], o[5], ax[5], out var p56a, out var p56b)
                          && Vector3.Distance(p56a, p56b) < distanceTolerance;

            Vector3 c45 = 0.5f * (p45a + p45b);
            Vector3 c56 = 0.5f * (p56a + p56b);
            bool samePoint = meet45 && meet56 && Vector3.Distance(c45, c56) < distanceTolerance;

            a.SphericalWrist = perp45 && perp56 && samePoint;
            if (a.SphericalWrist)
            {
                a.WristCenter = 0.5f * (c45 + c56);
                a.Findings.Add("Spherical wrist: yes, axes 4 to 6 intersect in one point");
            }
            else
            {
                string why = !perp45 || !perp56 ? "axes are not perpendicular to each other"
                           : !meet45 || !meet56 ? "axes do not intersect"
                           : "intersection points do not coincide (offset wrist)";
                a.Findings.Add("Spherical wrist: no, " + why);
            }

            return a;
        }

        /// <summary>
        /// Naechstgelegene Punkte zweier Geraden. Liefert false, wenn die
        /// Geraden parallel sind (dann gibt es keinen eindeutigen Schnitt).
        /// </summary>
        private static bool ClosestPoints(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2,
                                          out Vector3 c1, out Vector3 c2)
        {
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1), b = Vector3.Dot(d1, d2), e = Vector3.Dot(d2, d2);
            float c = Vector3.Dot(d1, r), f = Vector3.Dot(d2, r);
            float den = a * e - b * b;
            if (Mathf.Abs(den) < 1e-9f)
            {
                c1 = p1; c2 = p2;
                return false;
            }
            float s = (b * f - c * e) / den;
            float t = (a * f - b * c) / den;
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
            return true;
        }

        private static string JaNein(bool b) => b ? "yes" : "no";
    }
}
