using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>Was beim Anfahren einer Wunschpose herauskommt.</summary>
    public struct FiveAxisIkResult
    {
        /// <summary>Gelenkwerte der gefundenen Stellung.</summary>
        public float[] Joints;

        /// <summary>Die Pose, die der Arm damit wirklich einnimmt.</summary>
        public Pose Reached;

        /// <summary>Abstand zur gewünschten Position, in Metern.</summary>
        public float PositionError;

        /// <summary>Abweichung zur gewünschten Ausrichtung, in Grad (alles, Gierung eingeschlossen).</summary>
        public float OrientationErrorDegrees;

        /// <summary>
        /// Die Gierung, die nicht verlangt wurde: die Drehung um die
        /// Senkrechte durch den Werkzeugpunkt zwischen erreichter und
        /// gewünschter Ausrichtung, als Betrag in Grad. Das ist die Drehung,
        /// die die Bauart nicht unabhängig stellen kann.
        /// </summary>
        public float DroppedYawDegrees;

        /// <summary>
        /// Dieselbe Gierung mit Vorzeichen, in Grad: um wie viel die
        /// erreichte Ausrichtung um <see cref="YawAxis"/> gedreht werden
        /// müsste, um die gewünschte zu sein (rechte Hand).
        /// </summary>
        public float DroppedYawSignedDegrees;

        /// <summary>Die Gierachse, also die Achse des ersten Gelenks, im Rahmen von basis.</summary>
        public Vector3 YawAxis;

        /// <summary>
        /// Rest von Nicken und Rollen, in Grad: was von der Ausrichtung
        /// <em>ohne</em> die Gierung noch fehlt.
        /// </summary>
        public float PitchRollErrorDegrees;

        /// <summary>
        /// Winkel zwischen der Achse der ganzen Restdrehung (erreicht nach
        /// gewuenscht) und <see cref="YawAxis"/>, in Grad, 0 bis 90. Null
        /// heisst: Der Rest ist eine reine Gierung. Unter 0,5 Grad
        /// Restdrehung ist die Achse unbestimmt, dann steht hier 0.
        /// </summary>
        public float ErrorAxisDeviationDegrees;

        /// <summary>Die Position wurde erreicht (im Rahmen der Toleranz).</summary>
        public bool PositionReached;

        /// <summary>
        /// Nicken und Rollen ließen sich nicht ganz einhalten (Gelenkgrenzen
        /// oder Reichweite). Die Position hatte Vorrang.
        /// </summary>
        public bool OrientationSacrificed;
    }

    /// <summary>
    /// Rückwärtstransformation für Fünfachser mit fünf Bedingungen statt
    /// sechs.
    ///
    /// Einem Arm mit fünf Gelenken fehlt eine Drehung: die Gierung um die
    /// Senkrechte durch den Werkzeugpunkt (siehe
    /// <see cref="FiveAxisProjection"/>). Verlangt werden deshalb genau die
    /// fünf Dinge, die er stellen kann: Position (3), Nicken und Rollen (2).
    /// Die Gierung wird nie verlangt. Fünf Bedingungen für fünf Gelenke, also
    /// arbeiten die Handgelenkachsen 4 und 5 immer mit.
    ///
    /// Rangfolge: <b>die Position zuerst</b>. Nicken und Rollen werden im
    /// Nullraum der Position geregelt (gedämpfte kleinste Quadrate mit
    /// Prioritäten). Gehen sie nicht ganz auf, etwa an einer Gelenkgrenze,
    /// bleibt die Position und die Ausrichtung kommt so nah wie möglich.
    ///
    /// Zurückgegeben wird immer die Pose, die der Arm <em>wirklich</em>
    /// einnimmt.
    /// </summary>
    public sealed class FiveAxisIk
    {
        /// <summary>Ab wann die Position als erreicht gilt, in Metern.</summary>
        public float PositionTolerance = 0.002f;

        /// <summary>Ab wann Nicken und Rollen als eingehalten gelten, in Grad.</summary>
        public float PitchRollToleranceDegrees = 1f;

        /// <summary>
        /// Rückfall für die Position und Quelle der Einstellungen:
        /// <see cref="NumericIkSolver.MaxIterations"/> und
        /// <see cref="NumericIkSolver.LocalRestarts"/> gelten auch für die
        /// eigene Iteration.
        /// </summary>
        public NumericIkSolver Solver = new NumericIkSolver
        {
            MaxIterations = 200,
            LocalRestarts = 4
        };

        /// <summary>
        /// Welche Werkzeugachse die Anfahrrichtung ist. Wirkt nicht mehr auf
        /// das Lösen, weil die ganze Ausrichtung ohne Gierung zählt; bleibt
        /// für Aufrufer, die sie setzen.
        /// </summary>
        public Vector3 ApproachAxis = Vector3.forward;

        // Innere Schranken der Iteration, enger als die Toleranzen nach außen.
        private const float InnerPosition = 1e-4f;
        private const float InnerRotation = 2e-4f;

        public FiveAxisIkResult Solve(SerialChain chain, in FiveAxisStructure structure,
                                      Pose basis, Pose desired, float[] seed)
        {
            int n = chain.Dof;
            var result = new FiveAxisIkResult { Joints = new float[n] };

            Vector3 up = structure.Up.sqrMagnitude > 1e-8f
                ? structure.Up.normalized
                : basis.rotation * Vector3.up;
            result.YawAxis = up;

            var start = new float[n];
            for (int i = 0; i < n; i++) start[i] = seed != null && i < seed.Length ? seed[i] : 0f;
            chain.ClampToLimits(start);

            // 1) Vom Startwert aus, Position vor Nicken und Rollen.
            var best = (float[])start.Clone();
            Measure(chain, basis, desired, up, Iterate(chain, basis, desired, up, best),
                    out float bestPos, out float bestRot);

            // 2) Lokale Neustarts, falls die Position nicht aufgeht oder die
            //    Ausrichtung haengt. Deterministisch.
            var rng = new System.Random(1234567);
            for (int r = 0; r < Solver.LocalRestarts && !Done(bestPos, bestRot); r++)
            {
                var q = new float[n];
                for (int i = 0; i < n; i++)
                    q[i] = chain.Joints[i].Clamp(
                        start[i] + (float)(rng.NextDouble() * 2 - 1) * Solver.LocalRestartRadius);
                Measure(chain, basis, desired, up, Iterate(chain, basis, desired, up, q),
                        out float p, out float o);
                if (Better(p, o, bestPos, bestRot))
                {
                    best = q; bestPos = p; bestRot = o;
                }
            }

            // 3) Rueckfall wie bisher: Wird der Punkt verfehlt, den
            //    allgemeinen Loeser nur auf die Position ansetzen und von
            //    dort aus Nicken und Rollen nachziehen.
            if (bestPos > PositionTolerance)
            {
                var positionOnly = new float[n];
                bool vorher = Solver.PositionOnly;
                Solver.PositionOnly = true;
                Solver.Solve(chain, basis, desired, start, positionOnly);
                Solver.PositionOnly = vorher;

                Measure(chain, basis, desired, up, Iterate(chain, basis, desired, up, positionOnly),
                        out float p, out float o);
                if (Better(p, o, bestPos, bestRot))
                {
                    best = positionOnly; bestPos = p; bestRot = o;
                }
            }

            System.Array.Copy(best, result.Joints, n);
            Pose reached = chain.Forward(result.Joints, basis);

            result.Reached = reached;
            result.PositionError = Vector3.Distance(reached.position, desired.position);
            result.OrientationErrorDegrees = Quaternion.Angle(reached.rotation, desired.rotation);
            result.PositionReached = result.PositionError <= PositionTolerance;

            float yaw = YawBetween(reached.rotation, desired.rotation, up);
            result.DroppedYawSignedDegrees = yaw * Mathf.Rad2Deg;
            result.DroppedYawDegrees = Mathf.Abs(result.DroppedYawSignedDegrees);
            result.PitchRollErrorDegrees = YawFreeError(desired.rotation, reached.rotation, up)
                                           .magnitude * Mathf.Rad2Deg;
            result.OrientationSacrificed = result.PitchRollErrorDegrees > PitchRollToleranceDegrees;
            result.ErrorAxisDeviationDegrees = AxisDeviation(reached.rotation, desired.rotation, up);
            return result;
        }

        /// <summary>
        /// Winkel zwischen der Achse der Drehung <paramref name="from"/> nach
        /// <paramref name="to"/> (im Rahmen von basis) und <paramref name="up"/>,
        /// in Grad, 0 bis 90. Unter 0,5 Grad Drehung 0.
        /// </summary>
        public static float AxisDeviation(Quaternion from, Quaternion to, Vector3 up)
        {
            Vector3 v = NumericIkSolver.RotationVector(to * Quaternion.Inverse(from));
            if (v.magnitude * Mathf.Rad2Deg < 0.5f) return 0f;
            float c = Mathf.Abs(Vector3.Dot(v.normalized, up.normalized));
            return Mathf.Acos(Mathf.Clamp01(c)) * Mathf.Rad2Deg;
        }

        /// <summary>Gut genug nach aussen: dann keine weiteren Neustarts.</summary>
        private bool Done(float pos, float rot)
            => pos <= PositionTolerance && rot * Mathf.Rad2Deg <= PitchRollToleranceDegrees;

        /// <summary>
        /// Lexikographisch: Wer die Position haelt, gewinnt; halten beide sie,
        /// entscheidet der Rest von Nicken und Rollen.
        /// </summary>
        private bool Better(float pa, float ra, float pb, float rb)
        {
            bool aHolds = pa <= PositionTolerance, bHolds = pb <= PositionTolerance;
            if (aHolds != bHolds) return aHolds;
            if (!aHolds) return pa < pb;
            return ra < rb;
        }

        private static void Measure(SerialChain chain, Pose basis, Pose desired, Vector3 up,
                                    float[] q, out float pos, out float rot)
        {
            Pose cur = chain.Forward(q, basis);
            pos = Vector3.Distance(cur.position, desired.position);
            rot = YawFreeError(desired.rotation, cur.rotation, up).magnitude;
        }

        /// <summary>
        /// Gedaempfte kleinste Quadrate mit zwei Stufen. Stufe 1 regelt die
        /// Position, Stufe 2 Nicken und Rollen im Nullraum von Stufe 1.
        /// Veraendert und liefert <paramref name="q"/>.
        /// </summary>
        private float[] Iterate(SerialChain chain, Pose basis, Pose desired, Vector3 up, float[] q)
        {
            int n = chain.Dof;

            // Zwei Richtungen quer zur Gierachse: In ihnen wird die
            // Ausrichtung verlangt, entlang der Gierachse nicht.
            Vector3 e1 = Vector3.Cross(up, Mathf.Abs(up.x) < 0.9f ? Vector3.right : Vector3.forward)
                         .normalized;
            Vector3 e2 = Vector3.Cross(up, e1).normalized;

            float lambda = Mathf.Max(Solver.Damping, 1e-4f);
            var trial = new float[n];

            Pose cur = chain.Forward(q, basis);
            Vector3 ep = desired.position - cur.position;
            Vector3 eo = YawFreeError(desired.rotation, cur.rotation, up);

            for (int it = 0; it < Solver.MaxIterations; it++)
            {
                float pos = ep.magnitude, rot = eo.magnitude;
                if (pos < InnerPosition && rot < InnerRotation) break;

                double[,] j = chain.Jacobian(q, basis);

                // Stufe 1: Position. Jp# = Jp^T (Jp Jp^T + l^2 I)^-1
                var jp = new double[3, n];
                var jo = new double[2, n];
                for (int c = 0; c < n; c++)
                {
                    jp[0, c] = j[0, c]; jp[1, c] = j[1, c]; jp[2, c] = j[2, c];
                    var w = new Vector3((float)j[3, c], (float)j[4, c], (float)j[5, c]);
                    jo[0, c] = Vector3.Dot(e1, w);
                    jo[1, c] = Vector3.Dot(e2, w);
                }

                double[,] jpPinv = DampedPinv(jp, lambda);
                if (jpPinv == null) { lambda *= 4f; if (lambda > 1e4f) break; continue; }

                double[] dq1 = SmallMatrix.Multiply(jpPinv, new double[] { ep.x, ep.y, ep.z });

                // Nullraum N = I - Jp# Jp
                double[,] proj = SmallMatrix.Multiply(jpPinv, jp);
                var nullraum = new double[n, n];
                for (int r = 0; r < n; r++)
                    for (int c = 0; c < n; c++)
                        nullraum[r, c] = (r == c ? 1.0 : 0.0) - proj[r, c];

                // Stufe 2: Nicken und Rollen, soweit der Nullraum es erlaubt.
                double[] joDq1 = SmallMatrix.Multiply(jo, dq1);
                double[] rest2 = { Vector3.Dot(e1, eo) - joDq1[0], Vector3.Dot(e2, eo) - joDq1[1] };
                double[,] joN = SmallMatrix.Multiply(jo, nullraum);
                double[,] joNPinv = DampedPinv(joN, lambda);

                var dq = new double[n];
                for (int i = 0; i < n; i++) dq[i] = dq1[i];
                if (joNPinv != null)
                {
                    double[] dq2 = SmallMatrix.Multiply(joNPinv, rest2);
                    for (int i = 0; i < n; i++) dq[i] += dq2[i];
                }

                double maxAbs = 0;
                for (int i = 0; i < n; i++) maxAbs = System.Math.Max(maxAbs, System.Math.Abs(dq[i]));
                double s = maxAbs > Solver.MaxStep ? Solver.MaxStep / maxAbs : 1.0;
                for (int i = 0; i < n; i++)
                    trial[i] = chain.Joints[i].Clamp(q[i] + (float)(dq[i] * s));

                Pose next = chain.Forward(trial, basis);
                Vector3 epNew = desired.position - next.position;
                Vector3 eoNew = YawFreeError(desired.rotation, next.rotation, up);
                float posNew = epNew.magnitude, rotNew = eoNew.magnitude;

                // Annehmen nur ohne Rueckschritt in der Position, es sei
                // denn, sie liegt ohnehin innerhalb der inneren Schranke.
                bool accept = posNew <= Mathf.Max(pos, InnerPosition) &&
                              (posNew < pos - 1e-7f || rotNew < rot);

                if (accept)
                {
                    System.Array.Copy(trial, q, n);
                    ep = epNew; eo = eoNew;
                    lambda = Mathf.Max(lambda * 0.5f, 1e-4f);
                }
                else
                {
                    lambda *= 4f;
                    if (lambda > 1e4f) break;   // steckt fest, meist an einer Grenze
                }
            }
            return q;
        }

        /// <summary>A^T (A A^T + l^2 I)^-1, oder null, wenn nicht loesbar.</summary>
        private static double[,] DampedPinv(double[,] a, float lambda)
        {
            int m = a.GetLength(0);
            double[,] at = SmallMatrix.Transpose(a);
            double[,] aat = SmallMatrix.Multiply(a, at);
            for (int d = 0; d < m; d++) aat[d, d] += (double)lambda * lambda;
            if (!SmallMatrix.TryInvert(aat, out double[,] inv)) return null;
            return SmallMatrix.Multiply(at, inv);
        }

        /// <summary>
        /// Ausrichtungsfehler ohne Gierung, als Drehvektor quer zu
        /// <paramref name="up"/>, im Rahmen von basis.
        ///
        /// Aus D = Soll * Ist^-1 wird der Anteil um <paramref name="up"/>
        /// (die Gierung) herausgezogen; uebrig bleibt die kleinste Drehung,
        /// die nach einer beliebigen Gierung noch fehlt. Ihr Drehvektor hat
        /// keinen Anteil entlang <paramref name="up"/>.
        /// </summary>
        public static Vector3 YawFreeError(Quaternion desired, Quaternion current, Vector3 up)
        {
            Quaternion d = desired * Quaternion.Inverse(current);
            Quaternion twist = Twist(d, up);
            Quaternion swing = Quaternion.Inverse(twist) * d;
            return NumericIkSolver.RotationVector(swing);
        }

        /// <summary>
        /// Gierung von <paramref name="from"/> nach <paramref name="to"/> um
        /// <paramref name="up"/>, in Radiant, in (-pi, pi].
        /// </summary>
        public static float YawBetween(Quaternion from, Quaternion to, Vector3 up)
        {
            Quaternion d = to * Quaternion.Inverse(from);
            if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            float along = d.x * up.x + d.y * up.y + d.z * up.z;
            return 2f * Mathf.Atan2(along, d.w);
        }

        /// <summary>Der Anteil einer Drehung um die Achse <paramref name="up"/>.</summary>
        private static Quaternion Twist(Quaternion d, Vector3 up)
        {
            float along = d.x * up.x + d.y * up.y + d.z * up.z;
            var t = new Quaternion(up.x * along, up.y * along, up.z * along, d.w);
            float norm = Mathf.Sqrt(t.x * t.x + t.y * t.y + t.z * t.z + t.w * t.w);
            if (norm < 1e-9f) return Quaternion.identity;
            return new Quaternion(t.x / norm, t.y / norm, t.z / norm, t.w / norm);
        }
    }
}
