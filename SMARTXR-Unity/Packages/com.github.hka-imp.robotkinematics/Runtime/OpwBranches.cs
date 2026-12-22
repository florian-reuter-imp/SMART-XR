using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Die acht Zweige der geschlossenen Loesung aus <see cref="OpwRobot"/>:
    /// Namen, Auswahl und die Frage, ob zwei Bahnpunkte im selben Zweig
    /// liegen.
    ///
    /// DIE NUMMERIERUNG STEHT IM LOESER
    /// --------------------------------
    /// <see cref="OpwRobot.SolveAll"/> baut vier Armstellungen (Achse 1 nach
    /// vorne oder nach hinten greifend, mal Ellbogen oben oder unten) und
    /// schreibt zu jeder zwei Handgelenkstellungen, normal und
    /// durchgeschlagen. Der Index ist <c>Armstellung * 2 + Handgelenk</c>,
    /// die Armstellungen in der Reihenfolge vorne/oben, hinten/oben,
    /// vorne/unten, hinten/unten. Dieselbe Lesart benutzt die Schau auf dem
    /// Stand "Inverse kinematics".
    ///
    /// Alles hier ist reine Rechnung ohne Szene, damit es sich im EditMode
    /// pruefen laesst. Gelenkwinkel stehen in Radiant und in der Reihenfolge
    /// der Kette; ein Eintrag <c>null</c> heisst "dieser Zweig erreicht den
    /// Punkt nicht".
    /// </summary>
    public static class OpwBranches
    {
        /// <summary>So viele Zweige liefert die geschlossene Loesung.</summary>
        public const int Count = 8;

        /// <summary>Achse 1 um 180 Grad gedreht, der Arm greift ueber den Ruecken.</summary>
        public static bool ShoulderBack(int branch) => ((branch / 2) % 2) == 1;

        public static bool ElbowDown(int branch) => branch / 2 >= 2;

        public static bool WristFlipped(int branch) => (branch % 2) == 1;

        /// <summary>Lesbarer Name, etwa "shoulder front / elbow up / wrist not flipped".</summary>
        public static string Name(int branch)
        {
            if (branch < 0 || branch >= Count) return "no branch";
            return (ShoulderBack(branch) ? "shoulder back" : "shoulder front")
                   + (ElbowDown(branch) ? " / elbow down" : " / elbow up")
                   + (WristFlipped(branch) ? " / wrist flipped" : " / wrist not flipped");
        }

        /// <summary>Kurzform fuer ein Schild: "branch 3".</summary>
        public static string Id(int branch)
            => branch < 0 || branch >= Count ? "no branch" : $"branch {branch + 1}";

        /// <summary>Zwei Zeilen fuer das Schild am Bahnpunkt.</summary>
        public static string Label(int selected, int reachable)
        {
            if (reachable <= 0 || selected < 0) return "not reachable, 0 of 8 branches";
            return $"{Id(selected)}: {Name(selected)}\n{reachable} of {Count} branches";
        }

        public static int CountReachable(float[][] branches)
        {
            if (branches == null) return 0;
            int n = 0;
            for (int i = 0; i < branches.Length; i++)
                if (branches[i] != null) n++;
            return n;
        }

        public static bool IsReachable(float[][] branches, int branch)
            => branches != null && branch >= 0 && branch < branches.Length && branches[branch] != null;

        /// <summary>
        /// Gelenkweg zwischen zwei Stellungen: der groesste Einzelweg, dazu
        /// ein Hundertstel der Summe als Gleichstandsbrecher.
        ///
        /// Der groesste Einzelweg zaehlt, weil eine Punkt-zu-Punkt-Fahrt so
        /// lange dauert wie ihre langsamste Achse. Gerechnet wird ohne
        /// Umfalten: A4 und A6 duerfen ueber 180 Grad hinaus, und 350 Grad
        /// zurueck sind eben nicht 10 Grad.
        /// </summary>
        public static float JointDistance(float[] a, float[] b)
        {
            if (a == null || b == null) return float.PositiveInfinity;
            int n = Mathf.Min(a.Length, b.Length);
            float max = 0f, sum = 0f;
            for (int i = 0; i < n; i++)
            {
                float d = Mathf.Abs(a[i] - b[i]);
                sum += d;
                if (d > max) max = d;
            }
            return max + 0.01f * sum;
        }

        /// <summary>Der erreichbare Zweig, der <paramref name="reference"/> am naechsten liegt, oder -1.</summary>
        public static int Nearest(float[][] branches, float[] reference)
        {
            if (branches == null) return -1;
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < branches.Length; i++)
            {
                if (branches[i] == null) continue;
                if (reference == null) return i;
                float d = JointDistance(branches[i], reference);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// Der Zweig, den ein Bahnpunkt bekommt, wenn niemand einen gewaehlt
        /// hat.
        ///
        /// Erste Wahl ist derselbe Zweig wie beim Vorgaenger: Dann bleibt die
        /// Strecke in einer Stellung, und sie laesst sich linear fahren. Gibt
        /// es ihn hier nicht, gewinnt der Zweig mit dem kuerzesten Gelenkweg
        /// von <paramref name="previousJoints"/> aus. Beim ersten Punkt ist
        /// der "Vorgaenger" die aktuelle Stellung des Roboters; dann ist
        /// <paramref name="previousBranch"/> der Zweig, in dem er gerade
        /// steht, oder -1.
        /// </summary>
        public static int SelectDefault(float[][] branches, int previousBranch, float[] previousJoints)
        {
            if (IsReachable(branches, previousBranch)) return previousBranch;
            return Nearest(branches, previousJoints);
        }

        /// <summary>Der naechste erreichbare Zweig nach <paramref name="current"/>, im Kreis; -1 ohne einen.</summary>
        public static int NextReachable(float[][] branches, int current)
        {
            if (branches == null || branches.Length == 0) return -1;
            int n = branches.Length;
            int start = current < 0 ? n - 1 : current;
            for (int k = 1; k <= n; k++)
            {
                int i = (start + k) % n;
                if (branches[i] != null) return i;
            }
            return -1;
        }

        /// <summary>Wie eine Strecke zwischen zwei Bahnpunkten gefahren werden kann.</summary>
        public enum Segment
        {
            /// <summary>Ein Ende ist unerreichbar oder ohne Zweig, etwa ohne geschlossene Loesung.</summary>
            Unknown,

            /// <summary>Beide Enden im selben Zweig, die Zwischenpunkte auch: Linear geht.</summary>
            LinPossible,

            /// <summary>Zweigwechsel oder ein Zwischenpunkt faellt heraus: nur Punkt-zu-Punkt.</summary>
            PtpOnly
        }

        /// <summary>
        /// Teilt eine Strecke ein.
        ///
        /// Ein Zweigwechsel heisst Umkonfigurieren: Schulter, Ellbogen oder
        /// Handgelenk schlagen um, und dabei kann der Werkzeugpunkt nicht auf
        /// der Geraden bleiben. Dasselbe gilt, wenn der Zweig zwar an beiden
        /// Enden besteht, aber unterwegs aus dem Arbeitsraum oder den
        /// Gelenkgrenzen faellt (<paramref name="samplesStayInBranch"/>).
        /// </summary>
        public static Segment Classify(int fromBranch, int toBranch, bool samplesStayInBranch)
        {
            if (fromBranch < 0 || toBranch < 0) return Segment.Unknown;
            if (fromBranch != toBranch) return Segment.PtpOnly;
            return samplesStayInBranch ? Segment.LinPossible : Segment.PtpOnly;
        }

        public static string Describe(Segment s)
        {
            switch (s)
            {
                case Segment.LinPossible: return "LIN possible";
                case Segment.PtpOnly: return "PTP only";
                default: return "branch unknown";
            }
        }

        /// <summary>
        /// Legt eine Stellung in die Gelenkgrenzen, indem Drehgelenke um
        /// ganze Umdrehungen versetzt werden. Unter den passenden Lagen
        /// gewinnt die, die <paramref name="reference"/> am naechsten liegt
        /// (ohne Bezug die erste). False, wenn ein Gelenk in keiner Lage
        /// passt; <paramref name="q"/> ist dann unbestimmt.
        ///
        /// Die geschlossene Loesung liefert Winkel in (-pi, pi], die Grenzen
        /// eines KR 10 reichen an A4 und A6 aber bis 350 Grad. Ohne diesen
        /// Schritt fiele eine fahrbare Stellung durch, oder der Roboter
        /// drehte eine Achse fast ganz herum, statt 20 Grad zu fahren.
        /// </summary>
        /// <param name="lower">Untere Grenzen; null oder lower &gt;= upper heisst ohne Grenze.</param>
        /// <param name="revolute">Je Gelenk, ob es dreht; null heisst alle.</param>
        public static bool FitToLimits(float[] q, float[] lower, float[] upper,
                                       bool[] revolute, float[] reference,
                                       float slack = 0.0017f)
        {
            if (q == null) return false;
            for (int i = 0; i < q.Length; i++)
            {
                bool dreht = revolute == null || i >= revolute.Length || revolute[i];
                bool begrenzt = lower != null && upper != null
                                && i < lower.Length && i < upper.Length && upper[i] > lower[i];

                if (!dreht)
                {
                    if (begrenzt && (q[i] < lower[i] - slack || q[i] > upper[i] + slack)) return false;
                    continue;
                }

                float best = float.NaN;
                float bestDistance = float.PositiveInfinity;
                for (int k = -2; k <= 2; k++)
                {
                    float v = q[i] + k * 2f * Mathf.PI;
                    if (begrenzt && (v < lower[i] - slack || v > upper[i] + slack)) continue;
                    float d = reference != null && i < reference.Length
                        ? Mathf.Abs(v - reference[i])
                        : Mathf.Abs(k);
                    if (d < bestDistance) { bestDistance = d; best = v; }
                }
                if (float.IsNaN(best)) return false;
                q[i] = best;
            }
            return true;
        }
    }
}
