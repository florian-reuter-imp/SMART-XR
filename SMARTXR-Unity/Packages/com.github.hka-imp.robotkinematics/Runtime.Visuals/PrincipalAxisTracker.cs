using UnityEngine;

namespace SmartXR.Kinematics.Visuals
{
    /// <summary>
    /// Haelt die Hauptachsen eines Ellipsoids ueber die Zeit stabil.
    ///
    /// DAS PROBLEM
    /// -----------
    /// Eine Eigenwert- oder Singulaerwertzerlegung liefert ihre Achsen **nach
    /// Groesse sortiert**. Kreuzen sich zwei Werte waehrend einer Bewegung —
    /// und das passiert laufend —, tauschen die zugehoerigen Achsen ihre
    /// Plaetze in der Liste. Zeichnet man stur Achse 0 als erste, springt das
    /// Bild um 90 Grad, obwohl sich physikalisch nichts geaendert hat.
    ///
    /// Dasselbe mit dem Vorzeichen: Ein Eigenvektor ist nur bis aufs
    /// Vorzeichen bestimmt. Kippt es, klappt das Ellipsoid durch.
    ///
    /// Beides sind keine Rechenfehler, sondern Eigenschaften der Zerlegung.
    /// Im Unterricht lohnt es sich, den Sprung einmal zu zeigen — im Betrieb
    /// will man ihn nicht.
    ///
    /// WIE
    /// ---
    /// Jede neue Achse wird der bisher aehnlichsten zugeordnet (alle sechs
    /// Zuordnungen durchprobiert, die mit der groessten Summe der Betraege
    /// der Skalarprodukte gewinnt), das Vorzeichen angeglichen und die Basis
    /// am Ende wieder rechtshaendig gemacht — sonst wird aus der Drehung eine
    /// Spiegelung.
    ///
    /// Benutzt von den Darstellungen im Steifigkeits- und im Jacobi-Modul.
    /// Dass beide dasselbe brauchen, war der Grund, es hierher zu holen.
    /// </summary>
    public sealed class PrincipalAxisTracker
    {
        private static readonly int[][] Permutations =
        {
            new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 },
            new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 }
        };

        private readonly Vector3[] _axes = new Vector3[3];
        private bool _hasPrevious;

        /// <summary>Die verfolgten Achsen, in stabiler Reihenfolge.</summary>
        public Vector3 Axis(int index) => _axes[index];

        /// <summary>
        /// Zuordnung der verfolgten Reihenfolge auf die Eingabereihenfolge.
        /// <c>Order(0)</c> sagt, welcher Eingabeeintrag jetzt an Stelle 0
        /// steht — gebraucht, um die passende Halbachse zu nehmen.
        /// </summary>
        public int Order(int index) => _order[index];

        private int[] _order = { 0, 1, 2 };

        /// <summary>Vergisst die Vorgeschichte. Nach einem Roboterwechsel aufrufen.</summary>
        public void Reset()
        {
            _hasPrevious = false;
            _order = new[] { 0, 1, 2 };
        }

        /// <summary>
        /// Nimmt neue Hauptrichtungen auf und ordnet sie den bisherigen zu.
        /// </summary>
        /// <param name="directions">Mindestens drei Richtungen, wie die
        /// Zerlegung sie liefert.</param>
        public void Update(Vector3[] directions)
        {
            if (directions == null || directions.Length < 3) return;

            int[] perm = { 0, 1, 2 };
            if (_hasPrevious)
            {
                float best = -1f;
                foreach (var p in Permutations)
                {
                    float s = 0f;
                    for (int k = 0; k < 3; k++)
                        s += Mathf.Abs(Vector3.Dot(directions[p[k]], _axes[k]));
                    if (s > best) { best = s; perm = p; }
                }
            }

            for (int k = 0; k < 3; k++)
            {
                Vector3 a = directions[perm[k]];
                if (_hasPrevious && Vector3.Dot(a, _axes[k]) < 0f) a = -a;
                _axes[k] = a;
            }

            // Nach Tausch und Vorzeichenwechsel wieder rechtshaendig machen.
            if (Vector3.Dot(Vector3.Cross(_axes[0], _axes[1]), _axes[2]) < 0f)
                _axes[2] = -_axes[2];

            _order = perm;
            _hasPrevious = true;
        }

        /// <summary>
        /// Drehung, die ein Objekt so legt, dass seine lokalen Achsen x, y, z
        /// auf die verfolgten Achsen 0, 1, 2 fallen.
        /// </summary>
        public Quaternion Rotation() => Quaternion.LookRotation(_axes[2], _axes[1]);
    }
}
