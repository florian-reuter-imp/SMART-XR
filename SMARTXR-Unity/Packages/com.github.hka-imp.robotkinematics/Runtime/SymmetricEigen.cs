using System;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Eigenwerte und Eigenvektoren einer symmetrischen Matrix beliebiger
    /// Groesse, nach dem zyklischen Jacobi-Verfahren.
    ///
    /// WOFUER
    /// ------
    /// Fuer die Singulaerwerte einer Jacobi-Matrix. Die sind die Wurzeln der
    /// Eigenwerte von J·Jᵀ, und J·Jᵀ ist symmetrisch und positiv semidefinit.
    /// <see cref="SymmetricEigen3"/> loest nur den 3x3-Fall; J·Jᵀ ist bei
    /// einem Sechsachser 6x6.
    ///
    /// WARUM JACOBI UND NICHT QR
    /// -------------------------
    /// Weil es kurz, ableitungsfrei und fuer kleine symmetrische Matrizen
    /// genau genug ist. Es dreht wiederholt zwei Achsen so, dass ein
    /// Nebendiagonaleintrag verschwindet, bis nichts mehr danebensteht. Bei
    /// 6x6 sind das ein paar Dutzend Drehungen — nichts, was in einem Bild
    /// auffaellt. Eine Bibliothek dafuer hereinzuholen waere teurer als die
    /// hundert Zeilen hier, und das Paket soll abhaengigkeitsfrei bleiben.
    ///
    /// GENAUIGKEIT
    /// -----------
    /// Das Verfahren ist fuer symmetrische Matrizen gutartig; selbst bei
    /// mehrfachen Eigenwerten bleiben die Vektoren orthogonal. Was es nicht
    /// leistet: Bei einem Eigenwert nahe null ist die *Richtung* schlecht
    /// bestimmt, auch wenn der Wert stimmt. Genau das passiert in einer
    /// Singularitaet, und deshalb ist die verlorene Richtung dort eine
    /// Aussage mit Vorsicht — siehe <see cref="JacobianAnalysis"/>.
    /// </summary>
    public static class SymmetricEigen
    {
        /// <summary>
        /// Zerlegt eine symmetrische Matrix. Die Eigenwerte kommen
        /// **absteigend**, die Spalten von <paramref name="vectors"/> sind
        /// die zugehoerigen Eigenvektoren in derselben Reihenfolge.
        /// </summary>
        /// <param name="a">Symmetrische Matrix. Wird nicht veraendert.</param>
        /// <param name="values">Eigenwerte, absteigend.</param>
        /// <param name="vectors">Eigenvektoren als Spalten.</param>
        /// <param name="sweeps">Obergrenze der Durchlaeufe. Mehr als 30 hat
        /// bei kleinen Matrizen noch niemand gebraucht.</param>
        public static void Decompose(double[,] a, out double[] values,
                                     out double[,] vectors, int sweeps = 30)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            int n = a.GetLength(0);
            if (a.GetLength(1) != n)
                throw new ArgumentException("Nur quadratische Matrizen.", nameof(a));

            // Arbeitskopie, damit der Aufrufer seine Matrix behaelt.
            var m = new double[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    m[i, j] = a[i, j];

            var v = new double[n, n];
            for (int i = 0; i < n; i++) v[i, i] = 1.0;

            for (int sweep = 0; sweep < sweeps; sweep++)
            {
                double daneben = 0.0;
                for (int i = 0; i < n - 1; i++)
                    for (int j = i + 1; j < n; j++)
                        daneben += m[i, j] * m[i, j];

                // Fertig, wenn neben der Diagonale nichts mehr steht. Die
                // Schranke ist relativ zur Groesse der Matrix, damit sie bei
                // Werten um 1e-12 genauso greift wie bei Werten um 1e6.
                if (daneben <= 1e-30 * Massstab(m, n)) break;

                for (int i = 0; i < n - 1; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        if (Math.Abs(m[i, j]) < 1e-300) continue;

                        // Drehwinkel so, dass m[i,j] zu null wird.
                        double theta = (m[j, j] - m[i, i]) / (2.0 * m[i, j]);
                        double t = Math.Sign(theta) / (Math.Abs(theta)
                                   + Math.Sqrt(theta * theta + 1.0));
                        if (theta == 0.0) t = 1.0;
                        double c = 1.0 / Math.Sqrt(t * t + 1.0);
                        double s = t * c;

                        Drehen(m, v, n, i, j, c, s);
                    }
                }
            }

            // Diagonale einsammeln und absteigend sortieren.
            var paare = new (double wert, int spalte)[n];
            for (int i = 0; i < n; i++) paare[i] = (m[i, i], i);
            Array.Sort(paare, (x, y) => y.wert.CompareTo(x.wert));

            values = new double[n];
            vectors = new double[n, n];
            for (int k = 0; k < n; k++)
            {
                values[k] = paare[k].wert;
                int spalte = paare[k].spalte;
                for (int i = 0; i < n; i++) vectors[i, k] = v[i, spalte];
            }
        }

        /// <summary>
        /// Singulaerwerte einer beliebigen Matrix, absteigend.
        ///
        /// Gerechnet wird ueber die Eigenwerte von A·Aᵀ: σ_i = sqrt(λ_i).
        /// Das ist der kurze Weg und fuer unsere Groessen voellig
        /// ausreichend. Teuer bezahlt wird er bei sehr schlecht
        /// konditionierten Matrizen — das Quadrieren halbiert die
        /// Stellenzahl der kleinen Werte. Fuer die Frage „wie nah an der
        /// Singularitaet" reicht das; fuer eine Rangbestimmung auf
        /// Maschinengenauigkeit braeuchte man eine echte SVD.
        /// </summary>
        public static double[] SingularValues(double[,] matrix)
        {
            if (matrix == null) throw new ArgumentNullException(nameof(matrix));
            double[,] aat = SmallMatrix.Multiply(matrix, SmallMatrix.Transpose(matrix));
            Decompose(aat, out double[] lambda, out _);

            var sigma = new double[lambda.Length];
            for (int i = 0; i < lambda.Length; i++)
                sigma[i] = Math.Sqrt(Math.Max(lambda[i], 0.0));   // negativ nur durch Rundung
            return sigma;
        }

        /// <summary>
        /// Singulaerwerte samt der zugehoerigen Richtungen im Zielraum, also
        /// den Linkssingulaervektoren. Ein Wert nahe null heisst: in dieser
        /// Richtung kann der Roboter sich gerade nicht bewegen.
        /// </summary>
        public static void SingularValues(double[,] matrix, out double[] sigma,
                                          out double[,] directions)
        {
            if (matrix == null) throw new ArgumentNullException(nameof(matrix));
            double[,] aat = SmallMatrix.Multiply(matrix, SmallMatrix.Transpose(matrix));
            Decompose(aat, out double[] lambda, out directions);

            sigma = new double[lambda.Length];
            for (int i = 0; i < lambda.Length; i++)
                sigma[i] = Math.Sqrt(Math.Max(lambda[i], 0.0));
        }

        // -------------------------------------------------------------------

        private static double Massstab(double[,] m, int n)
        {
            double s = 0.0;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    s += m[i, j] * m[i, j];
            return s > 0.0 ? s : 1.0;
        }

        /// <summary>Eine Jacobi-Drehung in der Ebene (i, j), auf Matrix und Basis.</summary>
        private static void Drehen(double[,] m, double[,] v, int n,
                                   int i, int j, double c, double s)
        {
            double mii = m[i, i], mjj = m[j, j], mij = m[i, j];
            m[i, i] = c * c * mii - 2.0 * s * c * mij + s * s * mjj;
            m[j, j] = s * s * mii + 2.0 * s * c * mij + c * c * mjj;
            m[i, j] = m[j, i] = 0.0;

            for (int k = 0; k < n; k++)
            {
                if (k == i || k == j) continue;
                double mki = m[k, i], mkj = m[k, j];
                m[k, i] = m[i, k] = c * mki - s * mkj;
                m[k, j] = m[j, k] = s * mki + c * mkj;
            }

            for (int k = 0; k < n; k++)
            {
                double vki = v[k, i], vkj = v[k, j];
                v[k, i] = c * vki - s * vkj;
                v[k, j] = s * vki + c * vkj;
            }
        }
    }
}
