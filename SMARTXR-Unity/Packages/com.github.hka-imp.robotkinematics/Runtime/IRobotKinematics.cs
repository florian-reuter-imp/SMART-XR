using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Vor- und Rueckwaertstransformation einer Roboterbauart.
    ///
    /// Jede Bauart hat ihre eigene Geometrie und damit ihre eigene
    /// geschlossene Loesung. Diese Schnittstelle trennt die Bauart von
    /// allem, was sie benutzt: Wer einen Roboter ansteuert, arbeitet nur
    /// gegen <see cref="IRobotKinematics"/> und muss nicht wissen, ob
    /// dahinter ein Sechsachser, ein SCARA oder ein Delta steckt.
    ///
    /// EIGENE BAUART ERGAENZEN
    /// ----------------------
    /// 1. Klasse anlegen, die diese Schnittstelle umsetzt.
    /// 2. <see cref="SolutionCount"/> auf die Zahl der geschlossenen
    ///    Loesungen setzen — beim Sechsachser mit spaerischem Handgelenk
    ///    sind es acht (Schulter, Ellbogen und Handgelenk je zweifach),
    ///    beim SCARA zwei, beim Delta eine.
    /// 3. In <see cref="RobotKinematicsCatalog"/> eintragen, damit die
    ///    Bauart im Editor auswaehlbar wird.
    /// 4. Rundlauftest ergaenzen: Vorwaerts, dann rueckwaerts, muss
    ///    wieder dieselbe Pose ergeben. Siehe SmartXR.Kinematics.Tests.
    ///
    /// EINHEITEN UND KOORDINATEN
    /// -------------------------
    /// Achswinkel in Radiant, Laengen in Metern. Posen sind rechtshaendig
    /// und beziehen sich auf den Roboterfuss; die Umrechnung in Unitys
    /// linkshaendiges System passiert erst in der Ansteuerungsschicht,
    /// nicht hier.
    /// </summary>
    public interface IRobotKinematics
    {
        /// <summary>Sprechender Name der Bauart, etwa "6R ortho-parallel, spaerisches Handgelenk".</summary>
        string TypeName { get; }

        /// <summary>Anzahl der angetriebenen Achsen.</summary>
        int JointCount { get; }

        /// <summary>
        /// Anzahl der geschlossenen Loesungen, die <see cref="SolveAll"/>
        /// hoechstens liefert. Nicht jede davon ist immer gueltig.
        /// </summary>
        int SolutionCount { get; }

        /// <summary>
        /// Vorwaertstransformation: Aus Achswinkeln wird die Pose des
        /// Flansches.
        /// </summary>
        Pose Forward(float[] joints);

        /// <summary>
        /// Rueckwaertstransformation: Aus einer Flanschpose werden alle
        /// geschlossenen Loesungen. <paramref name="results"/> muss
        /// mindestens <see cref="SolutionCount"/> Eintraege fassen.
        /// Liefert die Zahl der gueltigen Loesungen zurueck; ungueltige
        /// Eintraege sind mit <see cref="IkSolution.Reachable"/> = false
        /// gekennzeichnet.
        /// </summary>
        int SolveAll(Pose target, IkSolution[] results);
    }
}
