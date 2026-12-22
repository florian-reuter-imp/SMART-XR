using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Hauptachsenzerlegung einer symmetrischen 3x3-Matrix.
    ///
    /// Liefert die Eigenwerte absteigend sortiert und die zugehoerigen
    /// Eigenvektoren als rechtshaendiges Orthonormalsystem. Beides ist fuer
    /// die Darstellung wichtig: Ein Ellipsoid braucht eine echte Drehung als
    /// Ausrichtung, keine Spiegelung — sonst liefert
    /// <c>Matrix4x4.rotation</c> Unsinn.
    ///
    /// Verfahren: zyklisches Jacobi-Verfahren. Fuer 3x3 ist es robust,
    /// genau und konvergiert in wenigen Durchlaeufen, auch bei doppelten
    /// Eigenwerten.
    /// </summary>
    public static class SymmetricEigen3
    {
        /// <param name="a">Symmetrische 3x3-Matrix. Leichte Asymmetrie aus
        /// Rundungsfehlern wird durch Mitteln entfernt.</param>
        /// <param name="values">Eigenwerte, absteigend.</param>
        /// <param name="axes">Eigenvektoren passend zu <paramref name="values"/>,
        /// orthonormal und rechtshaendig.</param>
        public static void Decompose(double[,] a, out double[] values, out Vector3[] axes)
        {
            if (a.GetLength(0) != 3 || a.GetLength(1) != 3)
                throw new ArgumentException("SymmetricEigen3 erwartet eine 3x3-Matrix.");

            var m = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    m[i, j] = 0.5 * (a[i, j] + a[j, i]);

            var v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };

            double scale = Math.Max(SmallMatrix.MaxAbs(m), 1e-300);
            for (int sweep = 0; sweep < 64; sweep++)
            {
                double off = m[0, 1] * m[0, 1] + m[0, 2] * m[0, 2] + m[1, 2] * m[1, 2];
                if (off <= 1e-30 * scale * scale) break;

                Rotate(m, v, 0, 1);
                Rotate(m, v, 0, 2);
                Rotate(m, v, 1, 2);
            }

            // Absteigend sortieren.
            int[] order = { 0, 1, 2 };
            Array.Sort(order, (x, y) => m[y, y].CompareTo(m[x, x]));

            values = new double[3];
            axes = new Vector3[3];
            for (int k = 0; k < 3; k++)
            {
                int c = order[k];
                values[k] = m[c, c];
                axes[k] = new Vector3((float)v[0, c], (float)v[1, c], (float)v[2, c]).normalized;
            }

            // Rechtshaendig machen: dritte Achse aus den ersten beiden.
            axes[2] = Vector3.Cross(axes[0], axes[1]).normalized;
        }

        /// <summary>
        /// Eine Jacobi-Drehung, die das Element (p, q) zu null macht:
        /// m = P^T m P, v = v P.
        /// </summary>
        private static void Rotate(double[,] m, double[,] v, int p, int q)
        {
            double apq = m[p, q];
            if (Math.Abs(apq) < 1e-300) return;

            double theta = (m[q, q] - m[p, p]) / (2.0 * apq);
            double t = (theta >= 0 ? 1.0 : -1.0) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1.0));
            double c = 1.0 / Math.Sqrt(t * t + 1.0);
            double s = t * c;

            var P = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            P[p, p] = c; P[q, q] = c;
            P[p, q] = s; P[q, p] = -s;

            var mp = SmallMatrix.Multiply(SmallMatrix.Transpose(P), SmallMatrix.Multiply(m, P));
            var vp = SmallMatrix.Multiply(v, P);
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    m[i, j] = mp[i, j];
                    v[i, j] = vp[i, j];
                }
            m[p, q] = 0; m[q, p] = 0;
        }
    }
}
