using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Sucht mehrere Gelenkstellungen zu derselben Werkzeugpose — die
    /// „Zweige" der Rueckwaertstransformation.
    ///
    /// Fuer Roboter mit ortho-paralleler Basis und spaerischem Handgelenk
    /// liefert <see cref="OpwRobot"/> die acht Zweige geschlossen. Diese
    /// Klasse ist fuer alle anderen Ketten: Sie startet den numerischen
    /// Loeser mehrfach von bewusst gespiegelten Startwerten und entdoppelt die
    /// Ergebnisse.
    ///
    /// Die Spiegelungen folgen den bekannten Mehrdeutigkeiten eines
    /// Gelenkarms:
    /// <list type="bullet">
    ///   <item>Schulter umgeschlagen — erstes Gelenk um 180 Grad gedreht,</item>
    ///   <item>Ellbogen oben statt unten — Vorzeichen der Armgelenke,</item>
    ///   <item>Handgelenk umgeschlagen — viertes und sechstes Gelenk um
    ///         180 Grad, fuenftes gespiegelt.</item>
    /// </list>
    ///
    /// Vollstaendigkeit ist damit nicht garantiert: Ein numerischer Loeser
    /// findet, was in der Naehe seines Startwerts liegt. Die Zweige, die ein
    /// Industrieroboter in der Praxis anfaehrt, sind aber genau die oben
    /// genannten — deshalb sind sie als Startwerte gesetzt und nicht geraten.
    /// </summary>
    public sealed class BranchIkSolver
    {
        public NumericIkSolver Solver = new NumericIkSolver();

        /// <summary>Hoechstzahl der zurueckgegebenen Zweige.</summary>
        public int MaxBranches = 8;

        /// <summary>
        /// Ab welchem Winkelabstand (Radiant, groesste Einzelabweichung) zwei
        /// Loesungen als verschiedene Zweige gelten.
        /// </summary>
        public float DistinctAngle = 0.05f;

        /// <summary>Wie viele Zufallsstarts zusaetzlich, wenn noch Platz ist.</summary>
        public int RandomSeeds = 6;

        private static readonly float[][] Mirrors =
        {
            //                q1    q2    q3    q4    q5    q6   (Faktor, dann Versatz)
            new[] { 1f, 1f, 1f, 1f, 1f, 1f },      // wie gefunden
            new[] { 1f, 1f, 1f, -1f, -1f, -1f },   // Handgelenk umgeschlagen
            new[] { 1f, -1f, -1f, 1f, 1f, 1f },    // Ellbogen umgeschlagen
            new[] { 1f, -1f, -1f, -1f, -1f, -1f },
            new[] { -1f, 1f, 1f, 1f, 1f, 1f },     // Schulter umgeschlagen
            new[] { -1f, 1f, 1f, -1f, -1f, -1f },
            new[] { -1f, -1f, -1f, 1f, 1f, 1f },
            new[] { -1f, -1f, -1f, -1f, -1f, -1f }
        };

        private static readonly float[] Offsets = { Mathf.PI, 0f, 0f, Mathf.PI, 0f, Mathf.PI };

        /// <summary>
        /// Sucht Zweige fuer <paramref name="target"/> und haengt sie an
        /// <paramref name="results"/> an. Der erste Treffer ist der, der
        /// <paramref name="seed"/> am naechsten liegt — fuer eine Bewegung
        /// ohne Umschlagen also der, den man nehmen will.
        /// </summary>
        public int Solve(SerialChain chain, Pose basis, Pose target, float[] seed, List<float[]> results)
        {
            if (chain == null || chain.Dof == 0 || results == null) return 0;

            int n = chain.Dof;
            int found = 0;
            var candidate = new float[n];
            var start = new float[n];

            // 1) Von der aktuellen Stellung aus — der naheliegende Zweig.
            if (TryFrom(chain, basis, target, Copy(seed, start, n), candidate, results)) found++;

            // 2) Die bekannten Umschlaege.
            for (int m = 1; m < Mirrors.Length && results.Count < MaxBranches; m++)
            {
                Mirror(seed, start, n, Mirrors[m]);
                if (TryFrom(chain, basis, target, start, candidate, results)) found++;
            }

            // 3) Zufallsstarts, solange noch Zweige fehlen. Fester Startwert,
            //    damit dieselbe Lage immer dieselben Zweige ergibt.
            var rng = new System.Random(12345);
            for (int r = 0; r < RandomSeeds && results.Count < MaxBranches; r++)
            {
                for (int i = 0; i < n; i++)
                {
                    var j = chain.Joints[i];
                    start[i] = j.HasLimits
                        ? Mathf.Lerp(j.Lower, j.Upper, (float)rng.NextDouble())
                        : (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.PI;
                }
                if (TryFrom(chain, basis, target, start, candidate, results)) found++;
            }

            return found;
        }

        // ------------------------------------------------------------

        private bool TryFrom(SerialChain chain, Pose basis, Pose target,
                             float[] start, float[] candidate, List<float[]> results)
        {
            var result = Solver.Solve(chain, basis, target, start, candidate);
            if (!result.Converged) return false;

            chain.ClampToLimits(candidate);

            for (int k = 0; k < results.Count; k++)
                if (!IsDistinct(results[k], candidate, chain.Dof))
                    return false;

            var keep = new float[chain.Dof];
            System.Array.Copy(candidate, keep, chain.Dof);
            results.Add(keep);
            return true;
        }

        private bool IsDistinct(float[] a, float[] b, int n)
        {
            for (int i = 0; i < n; i++)
                if (Mathf.Abs(Mathf.DeltaAngle(a[i] * Mathf.Rad2Deg, b[i] * Mathf.Rad2Deg))
                    > DistinctAngle * Mathf.Rad2Deg)
                    return true;
            return false;
        }

        private static float[] Copy(float[] from, float[] to, int n)
        {
            for (int i = 0; i < n; i++)
                to[i] = from != null && i < from.Length ? from[i] : 0f;
            return to;
        }

        /// <summary>Startwert spiegeln: Vorzeichen drehen, dann um 180 Grad versetzen.</summary>
        private static void Mirror(float[] seed, float[] start, int n, float[] signs)
        {
            for (int i = 0; i < n; i++)
            {
                float q = seed != null && i < seed.Length ? seed[i] : 0f;
                float s = i < signs.Length ? signs[i] : 1f;
                float offset = s < 0f && i < Offsets.Length ? Offsets[i] : 0f;
                start[i] = OpwRobot.WrapPi(q * s + offset);
            }
        }
    }
}
