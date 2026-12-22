using System;
using UnityEngine;

namespace SmartXR.Jacobian
{
    /// <summary>
    /// Form des Geschwindigkeitsellipsoids — und die Stelle, an der festgelegt
    /// ist, was lang und was kurz bedeutet.
    ///
    /// **Die lange Achse ist die schnelle Richtung.**
    ///
    /// ACHTUNG: UMGEKEHRT ZUM STEIFIGKEITSMODUL
    /// ----------------------------------------
    /// Im Modul Steifigkeit ist die lange Achse die **weiche** Richtung. Hier
    /// ist sie die **schnelle**. Das ist kein Widerspruch, sondern eine andere
    /// Frage:
    ///
    ///   Geschwindigkeit  J ordnet Gelenkgeschwindigkeiten Werkzeugge-
    ///                    schwindigkeiten zu. Das Bild der Einheitskugel im
    ///                    Gelenkraum ist die Menge erreichbarer
    ///                    Geschwindigkeiten. Halbachsen ∝ σ_i.
    ///                    Gross = **kann schnell**.
    ///
    ///   Nachgiebigkeit   C ordnet Kraeften Auslenkungen zu. Das Bild der
    ///                    Kraftkugel ist die Menge der Auslenkungen.
    ///                    Halbachsen ∝ c_i. Gross = **gibt nach**.
    ///
    /// Beide sind Bilder einer Einheitskugel, aber unter verschiedenen
    /// Abbildungen, und beide Male bedeutet gross „viel davon“ — nur ist das
    /// einmal Geschwindigkeit und einmal Weg unter Last.
    ///
    /// UND SIE WIDERSPRECHEN SICH NICHT
    /// --------------------------------
    /// Das klingt gegenlaeufig, ist es aber nicht. Bei gleicher Steifigkeit k
    /// in allen Gelenken gilt exakt
    ///
    ///     C_v = J_v · diag(1/k) · J_vᵀ = (1/k) · J_v · J_vᵀ
    ///
    /// also fuer die Hauptwerte c_i = σ_i² / k, bei **denselben**
    /// Hauptrichtungen. Die weichste Richtung ist die schnellste.
    ///
    /// Physikalisch leuchtet das ein: Wo ein Gelenkwinkel viel Werkzeugweg
    /// macht, macht eine Kraft am Werkzeug auch viel Gelenkmoment — Hebel
    /// wirkt in beide Richtungen. Die beiden Bilder messen dieselbe
    /// Hebelwirkung in verschiedenen Einheiten; nur die Potenz unterscheidet
    /// sie. Festgehalten ist das in
    /// Tests/VelocityEllipsoidShapeTests.BeiGleicherGelenksteifigkeitIstDieWeichsteRichtungDieSchnellste.
    ///
    /// Gegenlaeufig ist etwas anderes, naemlich Geschwindigkeit gegen
    /// **Kraft**: Wo der Roboter leicht schnell wird, kann er schlecht
    /// druecken. Das Kraftellipsoid ist das inverse des
    /// Geschwindigkeitsellipsoids. Genau dort wird es oft verwechselt — und
    /// ein Bild fuer beides gibt es nicht.
    ///
    /// EINHEITEN
    /// ---------
    /// Gezeichnet werden nur die drei Singulaerwerte des **Verschiebungs**-
    /// teils; die sind alle in m/rad und damit untereinander vergleichbar.
    /// Den Drehteil mit hineinzurechnen waere genau die Einheitenfalle, die
    /// <see cref="SmartXR.Kinematics.JacobianAnalysis"/> beschreibt.
    /// </summary>
    public static class VelocityEllipsoidShape
    {
        /// <summary>
        /// Halbachse zu einem Singulaerwert des Verschiebungsteils.
        /// </summary>
        /// <param name="singularValue">Singulaerwert in m/rad.</param>
        /// <param name="jointRate">Bezugs-Gelenkgeschwindigkeit in rad/s. Die
        /// Halbachse ist dann eine Geschwindigkeit in m/s.</param>
        /// <param name="scale">Massstab: Meter Darstellung je m/s.</param>
        /// <param name="floor">Untergrenze in Metern, damit eine verlorene
        /// Richtung das Ellipsoid nicht zur Scheibe macht und die Darstellung
        /// zusammenbricht.</param>
        public static float SemiAxis(double singularValue, float jointRate = 1f,
                                     float scale = 0.2f, float floor = 1e-4f)
        {
            double s = Math.Max(singularValue, 0.0) * jointRate * scale;
            return Mathf.Max((float)s, floor);
        }

        /// <summary>
        /// Alle Halbachsen. Die Reihenfolge entspricht den Singulaerwerten,
        /// und die kommen absteigend — der erste Eintrag ist also die
        /// schnellste Richtung und damit die laengste Halbachse.
        /// </summary>
        public static float[] SemiAxes(double[] singularValues, float jointRate = 1f,
                                       float scale = 0.2f, float floor = 1e-4f)
        {
            if (singularValues == null) throw new ArgumentNullException(nameof(singularValues));
            var a = new float[singularValues.Length];
            for (int i = 0; i < singularValues.Length; i++)
                a[i] = SemiAxis(singularValues[i], jointRate, scale, floor);
            return a;
        }

        /// <summary>
        /// Wie flach das Ellipsoid ist: Verhaeltnis von laengster zu
        /// kuerzester Halbachse, also die Konditionszahl des
        /// Verschiebungsteils. Unendlich heisst, dass eine Richtung ganz
        /// verloren ist.
        ///
        /// Diese Zahl ist einheitenrein — anders als die der gemischten
        /// Matrix. Das ist der Grund, warum hier nur der Verschiebungsteil
        /// gezeichnet wird.
        /// </summary>
        public static double Flatness(double[] singularValues)
        {
            if (singularValues == null || singularValues.Length < 2) return 1.0;
            double gross = singularValues[0];
            double klein = singularValues[singularValues.Length - 1];
            for (int i = 0; i < singularValues.Length; i++)
            {
                if (singularValues[i] > gross) gross = singularValues[i];
                if (singularValues[i] < klein) klein = singularValues[i];
            }
            return klein <= 1e-300 ? double.PositiveInfinity : gross / klein;
        }

        /// <summary>
        /// Volumen des gezeichneten Ellipsoids in m³ — also 4π/3 mal dem
        /// Produkt der Halbachsen.
        ///
        /// Mit <paramref name="scale"/> = 1 und <paramref name="jointRate"/>
        /// = 1 ist das bis auf den Faktor die Manipulierbarkeit des
        /// Verschiebungsteils. Hier als Zahl zurueckgegeben, damit ein Test
        /// festhalten kann, dass Bild und Kennzahl dasselbe meinen.
        /// </summary>
        public static double Volume(double[] singularValues, float jointRate = 1f,
                                    float scale = 0.2f)
        {
            if (singularValues == null) return 0.0;
            double p = 1.0;
            foreach (double s in singularValues) p *= Math.Max(s, 0.0) * jointRate * scale;
            return 4.0 / 3.0 * Math.PI * p;
        }
    }
}
