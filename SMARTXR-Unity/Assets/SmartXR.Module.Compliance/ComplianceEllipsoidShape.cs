using System;
using UnityEngine;

namespace SmartXR.Compliance
{
    /// <summary>
    /// Form des Nachgiebigkeitsellipsoids — die Stelle, an der festgelegt
    /// ist, was lang und was kurz bedeutet.
    ///
    /// WARUM DAS EIN EIGENER TYP IST
    /// -----------------------------
    /// Beim Zeichnen eines Ellipsoids aus einer Matrix gibt es vier
    /// vertretbare Festlegungen, und zwei davon bedeuten das Gegenteil der
    /// anderen zwei. Wer sie verwechselt, zeigt Lernenden die steife
    /// Richtung und nennt sie weich. Deshalb steht die Festlegung hier,
    /// einzeln, ohne Unity-Abhaengigkeit und mit Tests.
    ///
    /// DIE VIER MOEGLICHKEITEN
    /// -----------------------
    /// Mit der Nachgiebigkeit C (m/N) und der Steifigkeit K = C⁻¹ (N/m),
    /// beide symmetrisch und positiv definit, Hauptwerte c_i und k_i = 1/c_i:
    ///
    ///   (1) Bild der Kraftkugel unter C:   {δ = C·f, |f| = F₀}
    ///       Halbachsen ∝ c_i          →  LANG = WEICH
    ///       Umschreibung: δᵀ C⁻² δ = F₀²
    ///
    ///   (2) Niveaumenge von K im Weg:      δᵀ K δ = const
    ///       Halbachsen ∝ √c_i         →  LANG = WEICH
    ///
    ///   (3) Niveaumenge von C in der Kraft: fᵀ C f = const
    ///       Halbachsen ∝ 1/√c_i       →  lang = steif
    ///
    ///   (4) Bild der Wegkugel unter K:     {f = K·δ, |δ| = 1}
    ///       Halbachsen ∝ k_i          →  lang = steif
    ///
    /// Der Denkfehler, der dabei am haeufigsten passiert: „Wir zeichnen die
    /// Steifigkeitsmatrix, also ist die lange Achse die steife." Das ist
    /// falsch. Eine **Niveaumenge** einer quadratischen Form ist dort gross,
    /// wo die Form klein ist. Fall (2) zeichnet K und hat die lange Achse in
    /// der weichen Richtung — beides stimmt gleichzeitig.
    ///
    /// UNSERE FESTLEGUNG
    /// -----------------
    /// Wir benutzen (1) und (2), also **immer: lange Achse = weiche
    /// Richtung**. Beide Lesarten unterscheiden sich nur darin, wie stark
    /// sie Unterschiede zeigen:
    ///
    ///   <see cref="Reading.Deflection"/>  Halbachse = c_i · F₀ · Ueberhoehung.
    ///       Das Ellipsoid ist die Menge aller Auslenkungen unter einer Kraft
    ///       vom Betrag F₀ in beliebiger Richtung. Direkt ablesbar: „bei
    ///       100 N weicht er hier 0,3 mm aus."
    ///
    ///   <see cref="Reading.Energy"/>      Halbachse = √c_i · Massstab.
    ///       Niveaumenge gleicher Formaenderungsenergie, die in der Literatur
    ///       uebliche Form. Zeigt Unterschiede schwaecher: Ein Verhaeltnis
    ///       von 100 zwischen weichster und steifster Richtung erscheint als
    ///       Verhaeltnis 10.
    ///
    /// Genau das ist der Grund, beide anzubieten: Die erste Lesart ist
    /// physikalisch greifbar, die zweite vergleichbar mit Lehrbuechern.
    /// </summary>
    public static class ComplianceEllipsoidShape
    {
        public enum Reading
        {
            /// <summary>Halbachse ∝ Nachgiebigkeit. Menge der Auslenkungen unter gleicher Kraft.</summary>
            Deflection,

            /// <summary>Halbachse ∝ Wurzel der Nachgiebigkeit. Menge gleicher Formaenderungsenergie.</summary>
            Energy
        }

        /// <summary>
        /// Halbachse zu einer Hauptnachgiebigkeit.
        /// </summary>
        /// <param name="compliance">Hauptnachgiebigkeit in m/N.</param>
        /// <param name="reading">Welche der beiden Lesarten.</param>
        /// <param name="referenceForce">Lesart Auslenkung: Betrag der Bezugskraft in N.</param>
        /// <param name="magnification">Lesart Auslenkung: Ueberhoehung. Echte
        /// Auslenkungen liegen im Zehntelmillimeterbereich und waeren sonst
        /// unsichtbar.</param>
        /// <param name="scale">Lesart Energie: Massstab in Metern.</param>
        /// <param name="floor">Untergrenze in Metern, damit eine starre
        /// Richtung nicht auf null zusammenfaellt und das Ellipsoid zur
        /// Scheibe wird.</param>
        public static float SemiAxis(double compliance, Reading reading,
                                     float referenceForce = 100f,
                                     float magnification = 1000f,
                                     float scale = 1f,
                                     float floor = 1e-4f)
        {
            double c = Math.Max(compliance, 0.0);
            double r = reading == Reading.Deflection
                ? c * referenceForce * magnification
                : Math.Sqrt(c) * scale;
            return Mathf.Max((float)r, floor);
        }

        /// <summary>
        /// Alle drei Halbachsen. Die Reihenfolge entspricht der der
        /// Hauptnachgiebigkeiten, und die kommen absteigend — der erste
        /// Eintrag ist also die weichste Richtung und damit die laengste
        /// Halbachse.
        /// </summary>
        public static float[] SemiAxes(double[] compliances, Reading reading,
                                       float referenceForce = 100f,
                                       float magnification = 1000f,
                                       float scale = 1f,
                                       float floor = 1e-4f)
        {
            if (compliances == null) throw new ArgumentNullException(nameof(compliances));
            var a = new float[compliances.Length];
            for (int i = 0; i < compliances.Length; i++)
                a[i] = SemiAxis(compliances[i], reading, referenceForce, magnification, scale, floor);
            return a;
        }

        /// <summary>
        /// Wie stark die Darstellung die Anisotropie zeigt.
        ///
        /// Das physikalische Verhaeltnis von weichster zu steifster Richtung
        /// ist c_max/c_min. Die Lesart Auslenkung zeigt genau das; die Lesart
        /// Energie zeigt die Wurzel daraus. Diese Zahl sagt, was man im Bild
        /// sieht — nuetzlich, wenn jemand fragt, warum dasselbe Ellipsoid
        /// einmal dramatisch und einmal harmlos aussieht.
        /// </summary>
        public static double ShownAnisotropy(double[] compliances, Reading reading)
        {
            if (compliances == null || compliances.Length < 2) return 1.0;
            double max = compliances[0], min = compliances[0];
            foreach (double c in compliances)
            {
                if (c > max) max = c;
                if (c < min) min = c;
            }
            if (min <= 1e-300) return double.PositiveInfinity;
            double verhaeltnis = max / min;
            return reading == Reading.Deflection ? verhaeltnis : Math.Sqrt(verhaeltnis);
        }

        /// <summary>
        /// Prueft die Umschreibung der Lesart Energie: Ein Punkt auf dem
        /// Ellipsoid hat immer dieselbe Formaenderungsenergie, also
        /// δᵀ K δ = const. Hier als Zahl zurueckgegeben, damit ein Test das
        /// festhalten kann.
        ///
        /// Fuer eine Halbachse √c_i · s in Hauptrichtung i ergibt sich
        /// (√c_i · s)² · (1/c_i) = s² — unabhaengig von i. Kommt dabei etwas
        /// anderes heraus, ist die Festlegung verrutscht.
        /// </summary>
        public static double EnergyFormValue(double compliance, float scale)
        {
            if (compliance <= 1e-300) return double.PositiveInfinity;
            double halbachse = Math.Sqrt(compliance) * scale;
            return halbachse * halbachse / compliance;
        }
    }
}
