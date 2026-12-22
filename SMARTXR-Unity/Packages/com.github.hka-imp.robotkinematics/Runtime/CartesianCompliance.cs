using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Kartesische Nachgiebigkeit eines Roboters am Werkzeugpunkt.
    ///
    /// Jedes Gelenk gibt unter Last ein wenig nach, beschrieben durch seine
    /// Steifigkeit k_i (Nm/rad bei Drehgelenken, N/m bei Schubgelenken).
    /// Wie sich das am Werkzeug auswirkt, haengt von der Stellung ab:
    ///
    ///     C = J · diag(1/k) · Jᵀ
    ///
    /// C ist 6x6 und verknuepft eine Last [F; M] mit der Auslenkung
    /// [δx; δθ]:  [δx; δθ] = C · [F; M].
    ///
    /// Die vier 3x3-Bloecke:
    ///   C_tt  Kraft → Verschiebung              (m/N)
    ///   C_rt  Kraft → Verdrehung                (rad/N)
    ///   C_tr  Moment → Verschiebung             (m/Nm)
    ///   C_rr  Moment → Verdrehung               (rad/Nm)
    ///
    /// Annahmen, die man beim Lesen der Zahlen kennen sollte: Nur die
    /// Gelenke geben nach, die Glieder gelten als starr. Das ist bei
    /// Industrierobotern meist der dominante Anteil, aber nicht der einzige.
    /// Getriebespiel, Reibung und Schwerkraft fehlen ebenfalls.
    /// </summary>
    public static class CartesianCompliance
    {
        /// <param name="jacobian">Geometrische Jacobi-Matrix, 6 x n, Bezug Werkzeugpunkt.</param>
        /// <param name="jointStiffness">Steifigkeit je Gelenk; n Eintraege.
        /// Werte ≤ 0 gelten als starr (tragen nichts zur Nachgiebigkeit bei).</param>
        public static ComplianceResult Compute(double[,] jacobian, float[] jointStiffness)
        {
            int n = jacobian.GetLength(1);
            if (jacobian.GetLength(0) != 6)
                throw new ArgumentException("Die Jacobi-Matrix muss sechs Zeilen haben.");
            if (jointStiffness == null || jointStiffness.Length != n)
                throw new ArgumentException(
                    $"Es werden {n} Gelenksteifigkeiten gebraucht, uebergeben wurden " +
                    $"{(jointStiffness == null ? 0 : jointStiffness.Length)}.");

            // J · diag(1/k) · Jᵀ, ohne die Diagonalmatrix auszumultiplizieren.
            var c = new double[6, 6];
            for (int k = 0; k < n; k++)
            {
                double ck = jointStiffness[k] > 0 ? 1.0 / jointStiffness[k] : 0.0;
                if (ck == 0) continue;
                for (int i = 0; i < 6; i++)
                {
                    double jik = jacobian[i, k] * ck;
                    if (jik == 0) continue;
                    for (int j = 0; j < 6; j++)
                        c[i, j] += jik * jacobian[j, k];
                }
            }
            return new ComplianceResult(c);
        }
    }

    /// <summary>Ergebnis von <see cref="CartesianCompliance.Compute"/>, fertig aufbereitet.</summary>
    public sealed class ComplianceResult
    {
        /// <summary>Volle 6x6-Nachgiebigkeit.</summary>
        public readonly double[,] C;

        /// <summary>Kraft → Verschiebung, m/N.</summary>
        public readonly double[,] Translational;

        /// <summary>Moment → Verdrehung, rad/Nm.</summary>
        public readonly double[,] Rotational;

        /// <summary>Kraft → Verdrehung, rad/N (untere linke Ecke von C).</summary>
        public readonly double[,] ForceToRotation;

        /// <summary>Hauptnachgiebigkeiten der Verschiebung in m/N, absteigend — die weichste Richtung zuerst.</summary>
        public readonly double[] TranslationalValues;

        /// <summary>Zu <see cref="TranslationalValues"/> gehoerende Richtungen, rechtshaendig.</summary>
        public readonly Vector3[] TranslationalAxes;

        /// <summary>Hauptnachgiebigkeiten der Verdrehung in rad/Nm, absteigend.</summary>
        public readonly double[] RotationalValues;

        /// <summary>Zu <see cref="RotationalValues"/> gehoerende Achsen, rechtshaendig.</summary>
        public readonly Vector3[] RotationalAxes;

        internal ComplianceResult(double[,] c)
        {
            C = c;
            Translational = SmallMatrix.Block(c, 0, 0, 3, 3);
            Rotational = SmallMatrix.Block(c, 3, 3, 3, 3);
            ForceToRotation = SmallMatrix.Block(c, 3, 0, 3, 3);

            SymmetricEigen3.Decompose(Translational, out TranslationalValues, out TranslationalAxes);
            SymmetricEigen3.Decompose(Rotational, out RotationalValues, out RotationalAxes);
        }

        /// <summary>
        /// Verschiebung des Werkzeugpunkts unter einer reinen Kraft, in Metern.
        /// Die Ausrichtung darf sich dabei frei einstellen.
        /// </summary>
        public Vector3 Deflection(Vector3 force) => Apply(Translational, force);

        /// <summary>Verdrehung des Werkzeugs unter einer reinen Kraft, als Drehvektor in Radiant.</summary>
        public Vector3 RotationUnderForce(Vector3 force) => Apply(ForceToRotation, force);

        /// <summary>
        /// Steifigkeit in eine Richtung (N/m): welche Kraft noetig ist, um
        /// den Werkzeugpunkt um einen Meter in diese Richtung zu verschieben.
        /// Unendlich, wenn der Roboter in dieser Richtung gar nicht nachgibt.
        /// </summary>
        public double StiffnessAlong(Vector3 direction)
        {
            Vector3 u = direction.normalized;
            double c = Vector3.Dot(u, Deflection(u));
            return c > 1e-300 ? 1.0 / c : double.PositiveInfinity;
        }

        /// <summary>
        /// Verhaeltnis von weichster zu steifster Richtung der Verschiebung.
        /// 1 heisst: in alle Richtungen gleich steif (isotrop). Grosse Werte
        /// zeigen eine ausgepraegte Vorzugsrichtung; unendlich heisst, dass
        /// der Roboter in einer Richtung gar nicht nachgibt.
        /// </summary>
        public double TranslationalAnisotropy
            => TranslationalValues[2] > 1e-300
               ? TranslationalValues[0] / TranslationalValues[2]
               : double.PositiveInfinity;

        /// <summary>
        /// Kartesische 6x6-Steifigkeit K = C⁻¹. Nur vorhanden, wenn C
        /// invertierbar ist — also mindestens sechs Gelenke, keine
        /// Singularitaet und kein Gelenk als starr markiert.
        /// </summary>
        public bool TryGetStiffness(out double[,] k) => SmallMatrix.TryInvert(C, out k);

        private static Vector3 Apply(double[,] m, Vector3 v)
            => new Vector3((float)(m[0, 0] * v.x + m[0, 1] * v.y + m[0, 2] * v.z),
                           (float)(m[1, 0] * v.x + m[1, 1] * v.y + m[1, 2] * v.z),
                           (float)(m[2, 0] * v.x + m[2, 1] * v.y + m[2, 2] * v.z));
    }
}
