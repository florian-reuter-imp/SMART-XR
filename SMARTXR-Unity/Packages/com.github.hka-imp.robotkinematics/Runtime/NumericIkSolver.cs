using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>Ergebnis eines numerischen Loesungsversuchs.</summary>
    public struct IkResult
    {
        /// <summary>Wahr, wenn Lage und (falls verlangt) Ausrichtung innerhalb der Toleranz liegen.</summary>
        public bool Converged;

        /// <summary>Verbleibender Lagefehler in Metern.</summary>
        public float PositionError;

        /// <summary>Verbleibender Ausrichtungsfehler in Radiant.</summary>
        public float RotationError;

        public int Iterations;

        public override string ToString()
            => Converged
                ? $"erreicht ({PositionError * 1000f:0.0} mm, {RotationError * Mathf.Rad2Deg:0.0}°, {Iterations} Schritte)"
                : $"nicht erreicht — Restfehler {PositionError * 1000f:0.0} mm, {RotationError * Mathf.Rad2Deg:0.0}°";
    }

    /// <summary>
    /// Numerische Rueckwaertstransformation fuer beliebige serielle Ketten.
    ///
    /// Verfahren: gedaempfte kleinste Quadrate mit adaptiver Daempfung
    /// (Levenberg-Marquardt). Pro Schritt wird
    ///     dq = J^T (J J^T + lambda^2 I)^-1 e
    /// berechnet, mit J der Jacobi-Matrix und e dem Fehler zwischen Soll-
    /// und Istpose. Die Daempfung lambda haelt den Schritt in der Naehe von
    /// Singularitaeten beschraenkt; sie wird verkleinert, solange die
    /// Schritte den Fehler senken, und vergroessert, wenn nicht.
    ///
    /// Im Unterschied zur geschlossenen Loesung (<see cref="OpwRobot"/>)
    /// liefert das Verfahren genau eine Stellung — die, die vom Startwert
    /// aus am naechsten liegt. Beim Nachfuehren eines Ziels ist das
    /// erwuenscht: Der Roboter springt nicht zwischen Konfigurationen.
    ///
    /// Bei weniger als sechs Freiheitsgraden ist nicht jede Pose erreichbar;
    /// dann liefert das Verfahren die bestmoegliche Annaeherung und meldet
    /// <see cref="IkResult.Converged"/> = false.
    /// </summary>
    public sealed class NumericIkSolver
    {
        /// <summary>Hoechstzahl der Iterationen je Versuch.</summary>
        public int MaxIterations = 80;

        /// <summary>Zulaessiger Lagefehler in Metern.</summary>
        public float PositionTolerance = 1e-4f;

        /// <summary>Zulaessiger Ausrichtungsfehler in Radiant.</summary>
        public float RotationTolerance = 1e-3f;

        /// <summary>
        /// Gewicht der Ausrichtung gegenueber der Lage, in Metern je Radiant.
        /// 0,3 heisst: Ein Winkelfehler von einem Radiant zaehlt wie 30 cm
        /// Lagefehler. Das haelt beide Fehler in vergleichbarer Groessenordnung.
        /// </summary>
        public float OrientationWeight = 0.3f;

        /// <summary>Anfaengliche Daempfung.</summary>
        public float Damping = 0.02f;

        /// <summary>Groesster Gelenkschritt je Iteration (Radiant bzw. Meter).</summary>
        public float MaxStep = 0.25f;

        /// <summary>Nur die Lage regeln, die Ausrichtung frei lassen.</summary>
        public bool PositionOnly;

        /// <summary>
        /// Weitere Versuche nahe am Startwert, falls der erste in einem
        /// lokalen Minimum haengen bleibt. Die Startwerte streuen um hoechstens
        /// <see cref="LocalRestartRadius"/>, damit der Roboter beim Nachfuehren
        /// nicht in eine entfernte Stellung springt. Kostet nur dann Zeit, wenn
        /// der erste Versuch scheitert.
        /// </summary>
        public int LocalRestarts = 4;

        /// <summary>Streuung der lokalen Neustarts je Gelenk (Radiant bzw. Meter).</summary>
        public float LocalRestartRadius = 0.5f;

        /// <summary>
        /// Weitere Versuche mit Startwerten ueber den ganzen Gelenkbereich.
        /// Findet auch weit entfernte Stellungen — beim Nachfuehren deshalb
        /// besser 0 lassen.
        /// </summary>
        public int Restarts;

        /// <summary>
        /// Loest die Rueckwaertstransformation.
        /// </summary>
        /// <param name="chain">Die Kette.</param>
        /// <param name="basis">Pose des Kettenfusses; <paramref name="target"/>
        /// muss im selben Bezugssystem liegen.</param>
        /// <param name="target">Soll-Pose des Werkzeugpunkts.</param>
        /// <param name="seed">Startwerte, meist die aktuelle Stellung.</param>
        /// <param name="result">Hier landen die Gelenkwerte; darf <paramref name="seed"/> sein.</param>
        public IkResult Solve(SerialChain chain, Pose basis, Pose target, float[] seed, float[] result)
        {
            int n = chain.Dof;
            if (n == 0) return new IkResult { Converged = false, PositionError = float.PositiveInfinity };

            var best = new float[n];
            Array.Copy(seed, best, n);
            chain.ClampToLimits(best);
            IkResult bestResult = Attempt(chain, basis, target, best);

            // Deterministische Neustarts: gleiche Eingabe, gleiches Ergebnis.
            var rng = new System.Random(1234567);

            // Zuerst in der Naehe suchen — das haelt die Stellung stetig.
            for (int r = 0; r < LocalRestarts && !bestResult.Converged; r++)
            {
                var q = new float[n];
                for (int i = 0; i < n; i++)
                    q[i] = chain.Joints[i].Clamp(
                        seed[i] + (float)(rng.NextDouble() * 2 - 1) * LocalRestartRadius);
                IkResult res = Attempt(chain, basis, target, q);
                if (Better(res, bestResult))
                {
                    bestResult = res;
                    Array.Copy(q, best, n);
                }
            }

            // Erst dann ueber den ganzen Bereich.
            for (int r = 0; r < Restarts && !bestResult.Converged; r++)
            {
                var q = new float[n];
                for (int i = 0; i < n; i++)
                {
                    var j = chain.Joints[i];
                    float lo = j.HasLimits ? j.Lower : -Mathf.PI;
                    float hi = j.HasLimits ? j.Upper : Mathf.PI;
                    q[i] = lo + (float)rng.NextDouble() * (hi - lo);
                }
                IkResult res = Attempt(chain, basis, target, q);
                if (Better(res, bestResult))
                {
                    bestResult = res;
                    Array.Copy(q, best, n);
                }
            }

            Array.Copy(best, result, n);
            return bestResult;
        }

        /// <summary>Konvergiert schlaegt nicht konvergiert; sonst entscheidet der Restfehler.</summary>
        private bool Better(IkResult a, IkResult b)
        {
            if (a.Converged != b.Converged) return a.Converged;
            return Cost(a) < Cost(b);
        }

        private float Cost(IkResult r)
            => r.PositionError + (PositionOnly ? 0f : OrientationWeight * r.RotationError);

        /// <summary>Ein Versuch ab dem gegebenen Startwert; veraendert q.</summary>
        private IkResult Attempt(SerialChain chain, Pose basis, Pose target, float[] q)
        {
            int n = chain.Dof;
            int m = PositionOnly ? 3 : 6;
            float lambda = Damping;

            double[] e = Error(chain, basis, target, q, out float ep, out float er);
            double cost = Dot(e, e);
            var trial = new float[n];

            int it = 0;
            for (; it < MaxIterations; it++)
            {
                if (ep < PositionTolerance && (PositionOnly || er < RotationTolerance))
                    return new IkResult { Converged = true, PositionError = ep, RotationError = er, Iterations = it };

                double[,] jFull = chain.Jacobian(q, basis);
                var jac = new double[m, n];
                for (int r = 0; r < m; r++)
                {
                    double w = r < 3 ? 1.0 : OrientationWeight;
                    for (int c = 0; c < n; c++) jac[r, c] = jFull[r, c] * w;
                }

                // A = J J^T + lambda^2 I
                var jt = SmallMatrix.Transpose(jac);
                var a = SmallMatrix.Multiply(jac, jt);
                for (int d = 0; d < m; d++) a[d, d] += lambda * lambda;

                double[] y = SmallMatrix.Solve(a, e);
                if (y == null) { lambda *= 4f; continue; }
                double[] dq = SmallMatrix.Multiply(jt, y);

                // Schrittweite begrenzen.
                double maxAbs = 0;
                foreach (var v in dq) maxAbs = Math.Max(maxAbs, Math.Abs(v));
                double s = maxAbs > MaxStep ? MaxStep / maxAbs : 1.0;

                for (int i = 0; i < n; i++)
                    trial[i] = chain.Joints[i].Clamp(q[i] + (float)(dq[i] * s));

                double[] eNew = Error(chain, basis, target, trial, out float epNew, out float erNew);
                double costNew = Dot(eNew, eNew);

                if (costNew < cost)
                {
                    Array.Copy(trial, q, n);
                    e = eNew; cost = costNew; ep = epNew; er = erNew;
                    lambda = Mathf.Max(lambda * 0.5f, 1e-5f);
                }
                else
                {
                    lambda *= 4f;
                    if (lambda > 1e4f) break;   // steckt fest, typischerweise an einer Grenze
                }
            }

            bool ok = ep < PositionTolerance && (PositionOnly || er < RotationTolerance);
            return new IkResult { Converged = ok, PositionError = ep, RotationError = er, Iterations = it };
        }

        /// <summary>
        /// Fehlervektor [Lage; gewichtete Drehung] zwischen Soll und Ist.
        /// Die Drehung geht als Drehvektor (Achse mal Winkel) ein.
        /// </summary>
        private double[] Error(SerialChain chain, Pose basis, Pose target, float[] q,
                               out float posErr, out float rotErr)
        {
            Pose cur = chain.Forward(q, basis);
            Vector3 dp = target.position - cur.position;
            Vector3 dr = RotationVector(target.rotation * Quaternion.Inverse(cur.rotation));

            posErr = dp.magnitude;
            rotErr = dr.magnitude;

            if (PositionOnly)
                return new double[] { dp.x, dp.y, dp.z };

            float w = OrientationWeight;
            return new double[] { dp.x, dp.y, dp.z, dr.x * w, dr.y * w, dr.z * w };
        }

        /// <summary>Drehvektor (Achse mal Winkel in Radiant), Winkel in [0, pi].</summary>
        public static Vector3 RotationVector(Quaternion q)
        {
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            if (s < 1e-9f) return v * 2f;          // kleine Winkel: 2 * Vektorteil
            float angle = 2f * Mathf.Atan2(s, q.w);
            return v * (angle / s);
        }

        private static double Dot(double[] a, double[] b)
        {
            double s = 0;
            for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
            return s;
        }
    }
}
