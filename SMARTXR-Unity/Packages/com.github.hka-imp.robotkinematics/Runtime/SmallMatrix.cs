using System;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Lineare Algebra fuer kleine, dichte Matrizen — gerade so viel, wie
    /// Kinematik und Steifigkeit brauchen: multiplizieren, transponieren,
    /// Gleichungssysteme loesen, invertieren.
    ///
    /// Bewusst ohne Fremdbibliothek. Die Matrizen sind hoechstens 6x6 bis
    /// 6x7, dafuer lohnt keine Abhaengigkeit, und so bleibt der Kern frei
    /// von allem, was man mitliefern oder lizenzieren muesste.
    /// </summary>
    public static class SmallMatrix
    {
        public static double[,] Multiply(double[,] a, double[,] b)
        {
            int n = a.GetLength(0), m = a.GetLength(1), p = b.GetLength(1);
            if (b.GetLength(0) != m)
                throw new ArgumentException($"Dimensionen passen nicht: {n}x{m} mal {b.GetLength(0)}x{p}");

            var r = new double[n, p];
            for (int i = 0; i < n; i++)
                for (int k = 0; k < m; k++)
                {
                    double aik = a[i, k];
                    if (aik == 0) continue;
                    for (int j = 0; j < p; j++)
                        r[i, j] += aik * b[k, j];
                }
            return r;
        }

        public static double[,] Transpose(double[,] a)
        {
            int n = a.GetLength(0), m = a.GetLength(1);
            var r = new double[m, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < m; j++)
                    r[j, i] = a[i, j];
            return r;
        }

        public static double[] Multiply(double[,] a, double[] x)
        {
            int n = a.GetLength(0), m = a.GetLength(1);
            var r = new double[n];
            for (int i = 0; i < n; i++)
            {
                double s = 0;
                for (int j = 0; j < m; j++) s += a[i, j] * x[j];
                r[i] = s;
            }
            return r;
        }

        /// <summary>Teilmatrix ab Zeile r0, Spalte c0 mit rows x cols Eintraegen.</summary>
        public static double[,] Block(double[,] a, int r0, int c0, int rows, int cols)
        {
            var r = new double[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                    r[i, j] = a[r0 + i, c0 + j];
            return r;
        }

        /// <summary>
        /// Loest A x = b per Gauss-Elimination mit Spaltenpivotsuche.
        /// Liefert null, wenn A (numerisch) singulaer ist.
        /// </summary>
        public static double[] Solve(double[,] a, double[] b)
        {
            int n = a.GetLength(0);
            if (a.GetLength(1) != n || b.Length != n)
                throw new ArgumentException("Solve erwartet eine quadratische Matrix passender Groesse.");

            var m = (double[,])a.Clone();
            var x = (double[])b.Clone();
            double scale = MaxAbs(m);
            if (scale == 0) return null;
            double tiny = scale * 1e-13;

            for (int col = 0; col < n; col++)
            {
                int piv = col;
                double best = Math.Abs(m[col, col]);
                for (int r = col + 1; r < n; r++)
                {
                    double v = Math.Abs(m[r, col]);
                    if (v > best) { best = v; piv = r; }
                }
                if (best < tiny) return null;

                if (piv != col)
                {
                    for (int c = 0; c < n; c++) (m[col, c], m[piv, c]) = (m[piv, c], m[col, c]);
                    (x[col], x[piv]) = (x[piv], x[col]);
                }

                for (int r = col + 1; r < n; r++)
                {
                    double f = m[r, col] / m[col, col];
                    if (f == 0) continue;
                    for (int c = col; c < n; c++) m[r, c] -= f * m[col, c];
                    x[r] -= f * x[col];
                }
            }

            for (int r = n - 1; r >= 0; r--)
            {
                double s = x[r];
                for (int c = r + 1; c < n; c++) s -= m[r, c] * x[c];
                x[r] = s / m[r, r];
            }
            return x;
        }

        /// <summary>
        /// Invertiert A. Liefert false, wenn A (numerisch) singulaer ist —
        /// bei einer Nachgiebigkeitsmatrix heisst das: In mindestens einer
        /// Richtung ist der Roboter beliebig weich, etwa in einer Singularitaet.
        /// </summary>
        public static bool TryInvert(double[,] a, out double[,] inverse)
        {
            int n = a.GetLength(0);
            inverse = new double[n, n];
            for (int c = 0; c < n; c++)
            {
                var e = new double[n];
                e[c] = 1;
                var col = Solve(a, e);
                if (col == null) { inverse = null; return false; }
                for (int r = 0; r < n; r++) inverse[r, c] = col[r];
            }
            return true;
        }

        public static double MaxAbs(double[,] a)
        {
            double m = 0;
            foreach (var v in a) m = Math.Max(m, Math.Abs(v));
            return m;
        }
    }
}
