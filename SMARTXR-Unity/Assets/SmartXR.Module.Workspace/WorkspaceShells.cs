using System;
using System.Collections;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Workspace
{
    /// <summary>
    /// Zwei Schalen: die aeussere Grenze des Arbeitsraums und die Grenze des
    /// Hohlraums um die Schulter. Reine Rechnung, keine Szene.
    ///
    /// WAS GENAU GERECHNET WIRD
    /// ------------------------
    /// Beide Schalen benutzen dasselbe Richtungsgitter,
    /// <see cref="Meridians"/> x <see cref="Parallels"/> aus
    /// <see cref="ReachabilityEnvelope.GridDirections"/>, aber verschiedene
    /// Mittelpunkte:
    ///
    ///   aussen: Strahlen vom Ursprung des Kettenfusses, je Strahl die
    ///           groesste erreichbare Weite
    ///           (<see cref="ReachabilityEnvelope.OuterRadius"/>, dieselbe
    ///           Suche wie in Sample).
    ///   innen:  Strahlen von <see cref="InnerCenter"/>, der Mitte des
    ///           Hohlraums, je Strahl die kleinste erreichbare Weite. Die
    ///           Funktion gibt der Aufrufer mit, damit Schale und eigene
    ///           Punkte dieselbe Grenze zeigen. 0 heisst keine Grenze.
    ///
    /// Warum zwei Mittelpunkte: Der Hohlraum liegt um die Schulter und nicht
    /// am Fuss. Vom Fuss aus ist die naechste Umgebung erreichbar, eine Suche
    /// von dort fand gar kein Loch.
    ///
    /// "Erreichbar" heisst, was die <see cref="EnvelopeSettings"/> sagen:
    /// Achsgrenzen ueber JointFilter, Ausrichtungen, erreichbar oder
    /// geschickt.
    ///
    /// Beide Schalen sind sternfoermig um ihren Mittelpunkt gedacht. Eine
    /// weitere Tasche sieht diese Darstellung nicht, und
    /// <see cref="Volume"/> zaehlt sie mit.
    ///
    /// DIE INNENSCHALE VON AUSSEN
    /// --------------------------
    /// Mit <c>innerFromOuter</c> in <see cref="Compute"/> gibt es keinen
    /// Hohlraum mit eigener Mitte. Die Innenschale sitzt dann auf denselben
    /// Strahlen vom Ursprung wie die aeussere: je Strahl von der aeusseren
    /// Grenze nach innen, bis der Punkt unerreichbar wird
    /// (<see cref="ReachabilityEnvelope.InnerRadiusFromOuter(IRobotKinematics, Vector3, float, EnvelopeSettings)"/>).
    /// Das braucht der geschickte Arbeitsraum: Nahe am Fuss ist dort nichts
    /// geschickt, ein Hohlraum auf der Achse 1 laesst sich nicht finden, und
    /// ohne Innenschale zaehlte das Volumen den Kern mit.
    /// </summary>
    public sealed class WorkspaceShells
    {
        public int Meridians { get; private set; }
        public int Parallels { get; private set; }
        public Vector3[] Directions { get; private set; }

        /// <summary>Aeussere Weite je Richtung ab dem Ursprung, 0 fuer nicht gefunden.</summary>
        public float[] Outer { get; private set; }

        /// <summary>Weite der Hohlraumgrenze je Richtung ab <see cref="InnerCenter"/>, 0 fuer keine.</summary>
        public float[] Inner { get; private set; }

        /// <summary>Mitte des Hohlraums; bedeutungslos, wenn <see cref="InnerCount"/> 0 ist.</summary>
        public Vector3 InnerCenter { get; private set; }

        /// <summary>
        /// Ob die Innenschale von der aeusseren Grenze aus nach innen gesucht
        /// wurde, auf den Strahlen vom Ursprung (<see cref="InnerCenter"/> ist
        /// dann der Ursprung).
        /// </summary>
        public bool InnerFromOuter { get; private set; }

        /// <summary>Mit welcher Lesart gerechnet wurde.</summary>
        public ReachabilityKind Kind { get; private set; }

        /// <summary>Reine Rechenzeit in Millisekunden.</summary>
        public double ComputeMilliseconds { get; private set; }

        /// <summary>Ueber wie viele Bilder die Rechnung verteilt war.</summary>
        public int Frames { get; private set; }

        public int OuterCount => Zaehlen(Outer);
        public int InnerCount => Zaehlen(Inner);

        private static int Zaehlen(float[] r)
        {
            int n = 0;
            if (r != null) foreach (float w in r) if (w > 0f) n++;
            return n;
        }

        /// <summary>
        /// Rechnet alle Strahlen ueber mehrere Bilder: hoechstens
        /// <paramref name="budgetMs"/> Millisekunden je Bild, dann ein
        /// <c>yield return null</c>. Als Koroutine starten, oder im Test mit
        /// MoveNext bis zum Ende durchlaufen.
        /// </summary>
        /// <param name="innerCenter">Mitte des Hohlraums, null fuer keinen.</param>
        /// <param name="innerBoundary">(Mitte, Richtung, Einstellungen) nach Weite ab der Mitte, 0 fuer keine; null: keine Innenschale.</param>
        /// <param name="progress">Anteil 0..1 nach jedem Bild, darf null sein.</param>
        /// <param name="done">(Ergebnis, null) oder (null, Fehlertext).</param>
        /// <param name="innerFromOuter">Innenschale je Strahl von der aeusseren
        /// Grenze nach innen suchen, statt um <paramref name="innerCenter"/>;
        /// dann werden innerCenter und innerBoundary nicht gelesen.</param>
        public static IEnumerator Compute(
            IRobotKinematics kinematics, EnvelopeSettings settings,
            int meridians, int parallels,
            Vector3? innerCenter,
            Func<Vector3, Vector3, EnvelopeSettings, float> innerBoundary,
            double budgetMs, Action<float> progress,
            Action<WorkspaceShells, string> done,
            bool innerFromOuter = false)
        {
            // Kein yield im catch: erst merken, dann aussteigen.
            string fehler = null;
            Vector3[] dirs = null;
            try
            {
                if (kinematics == null) throw new ArgumentNullException(nameof(kinematics));
                if (settings.CoarseSteps < 2)
                    throw new ArgumentOutOfRangeException(nameof(settings), "At least two coarse steps.");
                if (settings.MaxRadius <= settings.MinRadius)
                    throw new ArgumentOutOfRangeException(nameof(settings), "MaxRadius must be above MinRadius.");
                dirs = ReachabilityEnvelope.GridDirections(meridians, parallels);
            }
            catch (Exception ex) { fehler = ex.Message; }
            if (fehler != null)
            {
                done?.Invoke(null, fehler);
                yield break;
            }

            bool mitInnen = !innerFromOuter && innerCenter.HasValue && innerBoundary != null;
            Vector3 mitte = innerFromOuter ? Vector3.zero : innerCenter ?? Vector3.zero;

            var outer = new float[dirs.Length];
            var inner = new float[dirs.Length];
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            double gesamt = 0.0;
            int bilder = 1;

            for (int i = 0; i < dirs.Length; i++)
            {
                try
                {
                    outer[i] = OuterRadius(kinematics, dirs[i], settings);
                    if (innerFromOuter)
                        inner[i] = outer[i] > 0f
                            ? ReachabilityEnvelope.InnerRadiusFromOuter(kinematics, dirs[i], outer[i], settings)
                            : 0f;
                    else if (mitInnen)
                        inner[i] = Mathf.Max(0f, innerBoundary(mitte, dirs[i], settings));
                }
                catch (Exception ex) { fehler = ex.Message; }
                if (fehler != null) break;

                if (uhr.Elapsed.TotalMilliseconds >= budgetMs && i + 1 < dirs.Length)
                {
                    gesamt += uhr.Elapsed.TotalMilliseconds;
                    progress?.Invoke((i + 1) / (float)dirs.Length);
                    yield return null;
                    bilder++;
                    uhr.Restart();
                }
            }

            if (fehler != null)
            {
                done?.Invoke(null, fehler);
                yield break;
            }

            gesamt += uhr.Elapsed.TotalMilliseconds;
            done?.Invoke(new WorkspaceShells
            {
                Meridians = meridians,
                Parallels = parallels,
                Directions = dirs,
                Outer = outer,
                Inner = inner,
                InnerCenter = mitte,
                InnerFromOuter = innerFromOuter,
                Kind = settings.Kind,
                ComputeMilliseconds = gesamt,
                Frames = bilder
            }, null);
        }

        /// <summary>
        /// Die aeussere Weite in einer Richtung, wie
        /// <see cref="ReachabilityEnvelope.Sample"/> sie findet. 0 heisst
        /// nicht gefunden; MaxRadius heisst: schon der aeusserste Schritt war
        /// erreichbar.
        /// </summary>
        public static float OuterRadius(IRobotKinematics kinematics, Vector3 direction,
                                        EnvelopeSettings settings)
            => ReachabilityEnvelope.OuterRadius(kinematics, direction, settings);

        /// <summary>
        /// Volumen zwischen den Schalen in Kubikmetern: das sternfoermige
        /// Volumen der Aussenschale um den Ursprung minus das des Hohlraums um
        /// seine Mitte. Je Zelle Raumwinkel mal r^3 / 3; die Zellen teilen die
        /// Kugel genau auf, ihre Raumwinkel summieren sich zu 4 pi. Eine
        /// weitere Tasche zaehlt mit, die Zahl ist dann zu gross.
        /// </summary>
        public float Volume()
        {
            double aussen = 0.0, innen = 0.0;
            double dTheta = 2.0 * Math.PI / Meridians;
            for (int row = 0; row < Parallels; row++)
            {
                double band = Math.Cos(Math.PI * row / Parallels)
                              - Math.Cos(Math.PI * (row + 1) / Parallels);
                double raumwinkel = dTheta * band;
                for (int col = 0; col < Meridians; col++)
                {
                    int i = row * Meridians + col;
                    double ra = Outer[i];
                    double ri = Inner[i];
                    if (ra > 0.0) aussen += raumwinkel * ra * ra * ra / 3.0;
                    if (ri > 0.0) innen += raumwinkel * ri * ri * ri / 3.0;
                }
            }
            return (float)Math.Max(0.0, aussen - innen);
        }

        /// <summary>Fuer Tests und eigene Rechnungen: Schalen aus fertigen Weiten.</summary>
        public static WorkspaceShells FromRadii(int meridians, int parallels,
                                                float[] outer, float[] inner,
                                                ReachabilityKind kind = ReachabilityKind.Reachable,
                                                Vector3 innerCenter = default)
        {
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(meridians, parallels);
            if (outer == null || outer.Length != dirs.Length)
                throw new ArgumentException("outer must have meridians * parallels entries.", nameof(outer));
            if (inner == null) inner = new float[dirs.Length];
            if (inner.Length != dirs.Length)
                throw new ArgumentException("inner must have meridians * parallels entries.", nameof(inner));

            return new WorkspaceShells
            {
                Meridians = meridians,
                Parallels = parallels,
                Directions = dirs,
                Outer = outer,
                Inner = inner,
                InnerCenter = innerCenter,
                Kind = kind
            };
        }
    }
}
