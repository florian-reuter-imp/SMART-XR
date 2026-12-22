using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>Ergebnis einer Ableitung, siehe <see cref="OpwFromChain"/>.</summary>
    public sealed class OpwDerivation
    {
        /// <summary>
        /// Nur wenn das hier stimmt, darf die geschlossene Loesung benutzt
        /// werden. Es steht erst nach der Gegenrechnung fest, nicht nach
        /// der Formelableitung.
        /// </summary>
        public bool Usable;

        public OpwParameters Parameters;

        /// <summary>Lage des Modellfusses im Rahmen des Kettenfusses.</summary>
        public Pose Base = Pose.identity;

        /// <summary>
        /// Lage des Werkzeugpunkts im Flanschrahmen des Modells. Wer mit dem
        /// Modell rechnet, braucht beide Enden:
        ///     Pose in der Kette = Base * Modell(q) * Tool
        /// </summary>
        public Pose Tool = Pose.identity;

        /// <summary>Groesster Abstand zwischen Kette und Modell, in Metern.</summary>
        public float MaxPositionError = float.PositiveInfinity;

        /// <summary>Groesster Drehungsunterschied, in Grad.</summary>
        public float MaxOrientationErrorDegrees = float.PositiveInfinity;

        public readonly List<string> Findings = new List<string>();

        public string Verdict => Usable
            ? $"Closed-form solution usable, cross-check within {MaxPositionError * 1000f:F2} mm "
              + $"and {MaxOrientationErrorDegrees:F3}°."
            : "No closed-form solution; solve numerically.";

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Verdict);
            foreach (string f in Findings) sb.Append("  • ").AppendLine(f);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Liest aus einer beliebigen Kette die OPW-Kennwerte ab — also die
    /// Antwort auf die Frage: Laesst sich dieser Roboter geschlossen loesen,
    /// und mit welchen Massen?
    ///
    /// WOZU
    /// ----
    /// <see cref="ChainAnalysis"/> sagt, ob die Bauart passt. Das genuegt
    /// aber nicht: Um <see cref="OpwRobot"/> wirklich zu benutzen, braucht
    /// es die sieben Laengen, und die stehen in einem importierten Modell
    /// nirgends — sie stecken in der Geometrie.
    ///
    /// WORAUF MAN SICH VERLASSEN KANN
    /// ------------------------------
    /// Nur auf Achsrichtungen und Achslagen. Die *Rahmen* der Gelenke sind
    /// beliebig: In einem aus URDF importierten Modell kann die z-Achse
    /// eines Gelenkrahmens irgendwohin zeigen, waehrend die Bewegungsachse
    /// davon ganz unabhaengig ist. Wer den Flanschrahmen der Kette mit dem
    /// des Modells gleichsetzt, bekommt eine Kinematik, die in der Ruhelage
    /// stimmt und sonst nicht. Deshalb wird hier alles aus Achsen und
    /// Punkten aufgebaut.
    ///
    /// DIE ZWEIDEUTIGKEIT, DIE MAN NICHT WEGRECHNEN KANN
    /// -------------------------------------------------
    /// Eine Gelenkachse ist nur bis aufs Vorzeichen bestimmt. Fuer die
    /// Drehrichtung genuegt eine Vorzeichenkorrektur, fuer die Geometrie
    /// nicht: Die Richtung der vierten Achse legt die Armstellung fest, die
    /// der sechsten den Flanschversatz. Statt zu raten werden deshalb alle
    /// acht Vorzeichenkombinationen der Achsen 4, 5 und 6 durchgerechnet und
    /// die genommen, die die Kette am besten trifft.
    ///
    /// DER ENTSCHEIDENDE PUNKT: GEGENRECHNUNG
    /// --------------------------------------
    /// Das Ergebnis wird nicht geglaubt, sondern geprueft: Das abgeleitete
    /// Modell rechnet eine Reihe von Stellungen vorwaerts, und zwar gegen
    /// die Kette. Erst wenn die Abweichung unter der Schranke bleibt, gilt
    /// <see cref="OpwDerivation.Usable"/>. Schlaegt die Probe fehl, bleibt
    /// es beim numerischen Loeser — langsamer, aber nie falsch.
    /// </summary>
    public static class OpwFromChain
    {
        public static OpwDerivation Derive(SerialChain chain,
                                           float positionTolerance = 5e-4f,
                                           float orientationTolerance = 0.1f)
        {
            var result = new OpwDerivation();
            if (chain == null)
            {
                result.Findings.Add("No chain given.");
                return result;
            }

            ChainAnalysis analysis = ChainAnalysis.Analyze(chain);
            if (!analysis.IsOpwConformant)
            {
                result.Findings.AddRange(analysis.Findings);
                result.Findings.Add("Structure does not match OPW, so no derivation.");
                return result;
            }

            var o = new Vector3[6];
            var ax = new Vector3[6];
            Pose tcpRest = chain.Frames(new float[6], Pose.identity, o, ax);
            for (int i = 0; i < 6; i++) ax[i] = ax[i].normalized;

            // --- Modellrahmen: z entlang Achse 1, y entlang Achse 2 in der
            // Ruhelage. Damit steht die erste Achse per Festlegung auf null,
            // und x ergibt sich rechtshaendig.
            Vector3 ez = ax[0];
            Vector3 ey = ax[1];
            Vector3 ex = Vector3.Cross(ey, ez).normalized;
            Quaternion basisDrehung = Quaternion.LookRotation(ez, ey);
            Vector3 basisPunkt = o[0] - ez * Vector3.Dot(o[0], ez);
            result.Base = new Pose(basisPunkt, basisDrehung);

            // --- c1 und a1: gemeinsame Senkrechte zwischen Achse 1 und 2.
            if (!CommonPerpendicular(o[0], ez, o[1], ey, out Vector3 aufAchse1, out Vector3 aufAchse2))
            {
                result.Findings.Add("Axes 1 and 2 are parallel, which contradicts the structure.");
                return result;
            }
            float c1 = Vector3.Dot(aufAchse1 - basisPunkt, ez);
            float a1 = Vector3.Dot(aufAchse2 - aufAchse1, ex);

            // --- b: seitlicher Versatz der Armebene, abgelesen am Handgelenk.
            float b = Vector3.Dot(analysis.WristCenter - aufAchse2, ey);

            // --- c2: senkrechter Abstand der parallelen Achsen 2 und 3.
            Vector3 nachAchse3 = o[2] - aufAchse2;
            Vector3 oberarm = nachAchse3 - ey * Vector3.Dot(nachAchse3, ey);
            float c2 = oberarm.magnitude;
            if (c2 < 1e-6f)
            {
                result.Findings.Add("Axes 2 and 3 coincide, no upper arm measurable.");
                return result;
            }
            float versatz2 = SignedAngleRad(ez, oberarm.normalized, ey);

            // --- Unterarm: vom Ellbogen zum Handgelenkmittelpunkt.
            Vector3 aufAchse3 = o[2] + ey * Vector3.Dot(analysis.WristCenter - o[2], ey);
            Vector3 unterarm = analysis.WristCenter - aufAchse3;
            unterarm -= ey * Vector3.Dot(unterarm, ey);
            float unterarmlaenge = unterarm.magnitude;
            if (unterarmlaenge < 1e-6f)
            {
                result.Findings.Add("Wrist lies on axis 3, no forearm measurable.");
                return result;
            }
            float richtungUnterarm = SignedAngleRad(ez, unterarm.normalized, ey);

            Vector3 zumFlansch = tcpRest.position - analysis.WristCenter;

            // --- Alle acht Vorzeichenkombinationen durchrechnen.
            OpwDerivation bester = null;
            foreach (int s4 in new[] {1, -1})
            foreach (int s5 in new[] {1, -1})
            foreach (int s6 in new[] {1, -1})
            {
                OpwDerivation kandidat = Candidate(
                    chain, analysis, ax, tcpRest, zumFlansch,
                    ez, ey, ex, basisDrehung, basisPunkt,
                    c1, a1, b, c2, versatz2, unterarmlaenge, richtungUnterarm,
                    s4, s5, s6);

                if (bester == null || kandidat.MaxPositionError < bester.MaxPositionError)
                    bester = kandidat;
            }

            result.Parameters = bester.Parameters;
            result.Tool = bester.Tool;
            result.MaxPositionError = bester.MaxPositionError;
            result.MaxOrientationErrorDegrees = bester.MaxOrientationErrorDegrees;

            OpwParameters p = result.Parameters;
            result.Findings.Add($"c1 = {p.c1:F4}, a1 = {p.a1:F4}, b = {p.b:F4}, "
                                + $"c2 = {p.c2:F4}, a2 = {p.a2:F4}, c3 = {p.c3:F4}, c4 = {p.c4:F4}");
            if (result.Tool.position.magnitude > 1e-4f
                || Quaternion.Angle(result.Tool.rotation, Quaternion.identity) > 0.01f)
                result.Findings.Add(
                    $"Tool sits {result.Tool.position.magnitude * 1000f:F1} mm and "
                    + $"{Quaternion.Angle(result.Tool.rotation, Quaternion.identity):F1}° off the "
                    + "flange; recorded as a pose of its own.");

            result.Usable = result.MaxPositionError < positionTolerance
                            && result.MaxOrientationErrorDegrees < orientationTolerance;
            if (!result.Usable)
                result.Findings.Add("The cross-check does not hit the chain; the numeric "
                                    + "solver stays.");
            return result;
        }

        /// <summary>
        /// Baut einen Kandidaten fuer eine bestimmte Wahl der Achsrichtungen
        /// und rechnet ihn gegen die Kette nach.
        /// </summary>
        private static OpwDerivation Candidate(
            SerialChain chain, ChainAnalysis analysis, Vector3[] ax, Pose tcpRest,
            Vector3 zumFlansch, Vector3 ez, Vector3 ey, Vector3 ex,
            Quaternion basisDrehung, Vector3 basisPunkt,
            float c1, float a1, float b, float c2, float versatz2,
            float unterarmlaenge, float richtungUnterarm,
            int s4, int s5, int s6)
        {
            Vector3 achse4 = s4 * ax[3];
            Vector3 achse5 = s5 * ax[4];
            Vector3 achse6 = s6 * ax[5];

            var p = OpwParameters.Default;
            p.c1 = c1;
            p.a1 = a1;
            p.b = b;
            p.c2 = c2;

            // Die Stellung der Achsen 2 und 3 zusammen steckt in der Richtung
            // der vierten Achse: Im Modell ist Achse 4 = Rz(q1) Ry(q2+q3) z.
            float stellung23 = SignedAngleRad(ez, achse4, ey);

            // a2 ist die Verkippung des Unterarms gegen genau diese Richtung.
            // Wichtig: a2 verschiebt die Lage des Handgelenks, ohne die
            // Drehung zu aendern. Ein Nullpunktversatz der dritten Achse
            // koennte das nicht leisten, denn er nimmt die Drehung mit.
            float psi3 = Mathf.DeltaAngle(stellung23 * Mathf.Rad2Deg,
                                          richtungUnterarm * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            p.a2 = unterarmlaenge * Mathf.Sin(psi3);
            p.c3 = unterarmlaenge * Mathf.Cos(psi3);
            p.c4 = Vector3.Dot(zumFlansch, achse6);

            // Die Handgelenkwinkel der Ruhelage, ausschliesslich aus den
            // Achsrichtungen. Im Modell gilt
            //     Achse 5 = Ry(q2+q3) Rz(q4) y
            //     Achse 6 = Ry(q2+q3) Rz(q4) Ry(q5) z
            // Nach q4 und q5 aufgeloest. Die sechste Achse dreht nur das
            // Werkzeug; ihr Nullpunkt ist aus der Geometrie nicht ablesbar
            // und wird auf null gelegt — der Rest landet in der Werkzeuglage.
            Quaternion zumModell = Quaternion.Inverse(basisDrehung);
            Quaternion a = RotY(stellung23);
            Vector3 v = Quaternion.Inverse(a) * (zumModell * achse5);
            float versatz4 = Mathf.Atan2(-v.x, v.y);
            Vector3 w = Quaternion.Inverse(RotZ(versatz4)) * (Quaternion.Inverse(a) * (zumModell * achse6));
            float versatz5 = Mathf.Atan2(w.x, w.z);

            p.offsets = new[]
            {
                0f, versatz2, stellung23 - versatz2, versatz4, versatz5, 0f
            };

            // Drehrichtungen: zeigt die Achse der Kette so wie die des
            // Modells in derselben Stellung, oder entgegengesetzt?
            p.signCorrections = new float[6];
            Vector3[] modellachsen = ModelAxes(p.offsets);
            for (int i = 0; i < 6; i++)
            {
                Vector3 imModell = zumModell * ax[i];
                p.signCorrections[i] = Vector3.Dot(imModell, modellachsen[i]) >= 0f ? 1f : -1f;
            }

            var ergebnis = new OpwDerivation
            {
                Parameters = p,
                Base = new Pose(basisPunkt, basisDrehung)
            };

            // Werkzeuglage: alles, was zwischen Modellflansch und
            // Werkzeugpunkt uebrig bleibt. Der Modellflansch wird dabei aus
            // den abgeleiteten Winkeln gebaut, nicht aus einem Rahmen der
            // Kette — genau das war der Fehler, den diese Fassung behebt.
            Quaternion flanschImModell = a * RotZ(versatz4) * RotY(versatz5);
            var modellflansch = new Pose(analysis.WristCenter + achse6 * p.c4,
                                         basisDrehung * flanschImModell);
            ergebnis.Tool = SerialChain.Relative(modellflansch, tcpRest);

            Verify(chain, ergebnis);
            return ergebnis;
        }

        /// <summary>
        /// Rechnet eine Reihe fester Stellungen mit beiden Wegen und haelt
        /// die groesste Abweichung fest.
        /// </summary>
        private static void Verify(SerialChain chain, OpwDerivation result)
        {
            var robot = new OpwRobot(result.Parameters);
            float maxPos = 0f, maxRot = 0f;

            foreach (float[] q in Samples())
            {
                Pose ausKette = chain.Forward(q, Pose.identity);
                Pose ausModell = robot.Forward(q);

                // Beide Enden anbringen: Fusslage davor, Werkzeuglage danach.
                Pose imKettenfuss = SerialChain.Compose(result.Base,
                                                        ausModell.position, ausModell.rotation);
                Pose modellInKette = SerialChain.Compose(imKettenfuss,
                                                         result.Tool.position, result.Tool.rotation);

                maxPos = Mathf.Max(maxPos, Vector3.Distance(ausKette.position, modellInKette.position));
                maxRot = Mathf.Max(maxRot, Quaternion.Angle(ausKette.rotation, modellInKette.rotation));
            }

            result.MaxPositionError = maxPos;
            result.MaxOrientationErrorDegrees = maxRot;
        }

        private static IEnumerable<float[]> Samples()
        {
            yield return new[] { 0f, 0f, 0f, 0f, 0f, 0f };
            yield return new[] { 0.3f, -0.4f, 0.7f, 0.2f, -0.6f, 1.1f };
            yield return new[] { -1.2f, 0.5f, -0.9f, 2.0f, 0.8f, -1.5f };
            yield return new[] { 2.5f, -1.1f, 1.4f, -0.7f, 1.2f, 0.4f };
            yield return new[] { 0.9f, 1.0f, -1.3f, 0.5f, -0.2f, -2.2f };
        }

        /// <summary>
        /// Richtung der sechs Modellachsen in der Stellung
        /// <paramref name="internalAngles"/>, im Modellrahmen.
        /// </summary>
        private static Vector3[] ModelAxes(float[] internalAngles)
        {
            Quaternion r1 = RotZ(internalAngles[0]);
            Quaternion r23 = r1 * RotY(internalAngles[1] + internalAngles[2]);
            Quaternion r4 = r23 * RotZ(internalAngles[3]);
            Quaternion r5 = r4 * RotY(internalAngles[4]);
            return new[]
            {
                Vector3.forward,                            // Achse 1: z des Fusses
                r1 * Vector3.up,                            // Achse 2
                r1 * RotY(internalAngles[1]) * Vector3.up,  // Achse 3, parallel zu 2
                r23 * Vector3.forward,                      // Achse 4
                r4 * Vector3.up,                            // Achse 5
                r5 * Vector3.forward,                       // Achse 6
            };
        }

        private static Quaternion RotZ(float rad)
            => Quaternion.AngleAxis(rad * Mathf.Rad2Deg, Vector3.forward);

        private static Quaternion RotY(float rad)
            => Quaternion.AngleAxis(rad * Mathf.Rad2Deg, Vector3.up);

        private static float SignedAngleRad(Vector3 from, Vector3 to, Vector3 axis)
            => Vector3.SignedAngle(from, to, axis) * Mathf.Deg2Rad;

        /// <summary>
        /// Naechstgelegene Punkte zweier Geraden; false, wenn sie parallel
        /// sind.
        /// </summary>
        private static bool CommonPerpendicular(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2,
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
            c1 = p1 + d1 * ((b * f - c * e) / den);
            c2 = p2 + d2 * ((a * f - b * c) / den);
            return true;
        }
    }
}
