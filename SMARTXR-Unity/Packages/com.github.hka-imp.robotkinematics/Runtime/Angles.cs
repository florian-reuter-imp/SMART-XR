using System;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Winkelrechnung in <c>double</c>.
    ///
    /// WARUM NICHT MATHF
    /// -----------------
    /// Unitys <c>Mathf.Deg2Rad</c> ist eine <c>float</c>-Konstante, und
    /// <c>Mathf.DeltaAngle</c> rechnet in Grad. Beides passt nicht zu einer
    /// Kinematik, die in Radiant und in <c>double</c> rechnet: Jede
    /// Umrechnung ueber <c>float</c> wirft Stellen weg, und bei einem
    /// Produkt aus sechs Gelenktransformationen summiert sich das.
    ///
    /// Zu wenig fuer eine eigene Datei? Nein -- genau diese drei Funktionen
    /// lagen vorher in <c>KR10Kinematics</c>, und <c>WrapToPi</c> allein
    /// wurde von sieben Dateien benutzt. Sie dort zu holen bedeutete, die
    /// Masse eines KUKA KR 10 mitzuziehen, um einen Winkel zu normieren.
    /// </summary>
    public static class Angles
    {
        /// <summary>Grad nach Radiant.</summary>
        public static double Deg2Rad(double degrees) => degrees * Math.PI / 180.0;

        /// <summary>Radiant nach Grad.</summary>
        public static double Rad2Deg(double radians) => radians * 180.0 / Math.PI;

        /// <summary>
        /// Bringt einen Winkel in das halboffene Intervall (-π, π].
        ///
        /// WOFUER
        /// ------
        /// Zwei Gelenkstellungen, die sich um 2π unterscheiden, sind
        /// dieselbe Stellung -- aber nicht derselbe Zahlenwert. Ohne
        /// Normierung meldet ein Vergleich zwei gleiche Stellungen als
        /// verschieden, und eine Rueckwaertstransformation liefert Winkel,
        /// die kein Roboter fahren darf, obwohl die Stellung erreichbar ist.
        ///
        /// Gerechnet wird mit <see cref="Math.IEEERemainder"/> statt mit
        /// einer Schleife. Die Schleife in der Vorgaengerfassung lief bei
        /// einem Winkel von 10^9 Milliarden Mal -- und bei <c>NaN</c> endlos,
        /// weil jeder Vergleich mit <c>NaN</c> falsch ist und die Schleife
        /// ihn deshalb nie verlaesst.
        /// </summary>
        public static double WrapToPi(double angle)
        {
            if (double.IsNaN(angle) || double.IsInfinity(angle)) return angle;

            // IEEERemainder liefert den Rest zum *naechsten* Vielfachen und
            // landet damit in [-π, π].
            double wrapped = Math.IEEERemainder(angle, 2.0 * Math.PI);

            // Bei genau -π die obere Grenze waehlen, damit das Intervall
            // halboffen ist und -π und π nicht beide vorkommen.
            return wrapped <= -Math.PI ? wrapped + 2.0 * Math.PI : wrapped;
        }

        /// <summary>
        /// Der kuerzeste Weg von <paramref name="from"/> nach
        /// <paramref name="to"/>, in (-π, π]. Wie
        /// <c>Mathf.DeltaAngle</c>, nur in Radiant und in <c>double</c>.
        /// </summary>
        public static double Delta(double from, double to) => WrapToPi(to - from);

        /// <summary>Begrenzt einen Wert auf [min, max].</summary>
        public static double Clamp(double value, double min, double max)
            => value < min ? min : value > max ? max : value;
    }
}
