using System;
using System.Collections.Generic;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Bekannte Roboterbauarten, im Editor auswaehlbar.
    ///
    /// Bewusst ein Aufzaehlungstyp und keine Typreferenz: Der Wert wird in
    /// Szenen und Prefabs abgelegt, und eine Zahl uebersteht das Umbenennen
    /// oder Verschieben einer Klasse. Neue Eintraege deshalb immer hinten
    /// anfuegen und bestehende Zahlen nie neu vergeben.
    /// </summary>
    public enum RobotType
    {
        /// <summary>
        /// Sechsachser mit ortho-paralleler Basis und spaerischem
        /// Handgelenk. Deckt die verbreiteten Industriearme ab.
        /// </summary>
        Opw6R = 0,

        // Platz fuer weitere Bauarten. Jede braucht eine eigene Umsetzung
        // von IRobotKinematics und einen Eintrag in RobotKinematicsCatalog.
        // Beispiele, die sich anbieten:
        //   Scara      = 1,
        //   Delta3D    = 2,
        //   Generic6R  = 3,   // versetztes Handgelenk, numerisch geloest
    }

    /// <summary>
    /// Erzeugt zu einer Bauart die passende Kinematik.
    ///
    /// EIGENE BAUART ANSCHLIESSEN
    /// --------------------------
    /// 1. <see cref="IRobotKinematics"/> umsetzen.
    /// 2. Wert in <see cref="RobotType"/> ergaenzen.
    /// 3. Hier in <see cref="Create"/> einen Zweig hinzufuegen.
    /// 4. Rundlauftest schreiben.
    ///
    /// Wer die Bauart zur Laufzeit selbst bestimmen will, ohne den
    /// Aufzaehlungstyp zu erweitern, kann ueber <see cref="Register"/>
    /// eine eigene Erzeugerfunktion hinterlegen.
    /// </summary>
    public static class RobotKinematicsCatalog
    {
        private static readonly Dictionary<RobotType, Func<OpwParameters, IRobotKinematics>> Custom
            = new Dictionary<RobotType, Func<OpwParameters, IRobotKinematics>>();

        /// <summary>
        /// Erzeugt die Kinematik zur angegebenen Bauart.
        /// </summary>
        /// <exception cref="NotSupportedException">
        /// Wenn die Bauart weder eingebaut noch ueber
        /// <see cref="Register"/> hinterlegt ist.
        /// </exception>
        public static IRobotKinematics Create(RobotType type, OpwParameters parameters)
        {
            if (Custom.TryGetValue(type, out var factory))
                return factory(parameters);

            switch (type)
            {
                case RobotType.Opw6R:
                    return new OpwRobot(parameters);
                default:
                    throw new NotSupportedException(
                        $"No kinematics is registered for the structure {type}. " +
                        "See RobotKinematicsCatalog for the necessary steps.");
            }
        }

        /// <summary>
        /// Hinterlegt eine eigene Erzeugerfunktion, auch fuer eine bereits
        /// eingebaute Bauart. Nuetzlich zum Erproben einer anderen Loesung,
        /// ohne den eingebauten Zweig anzufassen.
        /// </summary>
        public static void Register(RobotType type, Func<OpwParameters, IRobotKinematics> factory)
            => Custom[type] = factory ?? throw new ArgumentNullException(nameof(factory));

        /// <summary>Nimmt eine hinterlegte Erzeugerfunktion zurueck.</summary>
        public static void Unregister(RobotType type) => Custom.Remove(type);
    }
}
