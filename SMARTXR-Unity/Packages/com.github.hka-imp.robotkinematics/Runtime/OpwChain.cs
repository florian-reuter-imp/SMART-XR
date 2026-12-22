using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Baut aus OPW-Kennwerten die gleichwertige allgemeine Kette.
    ///
    /// Wozu? <see cref="OpwRobot"/> rechnet geschlossen und schnell, kennt
    /// aber nur Pose und Gelenkwinkel. Alles, was die Geometrie dazwischen
    /// braucht, arbeitet auf <see cref="SerialChain"/>: die Jacobi-Matrix und
    /// damit Nachgiebigkeit und Manipulierbarkeit, die Koordinatensysteme der
    /// einzelnen Gelenke, die Bauartpruefung in <see cref="ChainAnalysis"/>.
    /// Mit dieser Umrechnung steht beides fuer denselben Roboter zur
    /// Verfuegung, ohne die Geometrie zweimal zu pflegen.
    ///
    /// Zweiter Zweck: Gegenrechnung. Eine hier gebaute Kette muss dieselbe
    /// Vorwaertstransformation liefern wie <see cref="OpwRobot"/>. Das ist
    /// ein Test der beiden Rechenwege gegeneinander statt gegen sich selbst.
    ///
    /// AUFBAU
    /// ------
    /// Die Kette bildet genau die Folge nach, die hinter
    ///     R = Rz(q1) * Ry(q2+q3) * Rz(q4) * Ry(q5) * Rz(q6)
    /// steht. In der Ruhelage zeigt der Oberarm nach +z, und zwar so:
    ///
    ///   Gelenk 1  Ursprung (0, 0, 0),        Achse z
    ///   Gelenk 2  Ursprung (a1, b, c1),      Achse y
    ///   Gelenk 3  Ursprung (0, 0, c2),       Achse y
    ///   Gelenk 4  Ursprung (a2, 0, c3),      Achse z   (Handgelenkmittelpunkt)
    ///   Gelenk 5  Ursprung (0, 0, 0),        Achse y
    ///   Gelenk 6  Ursprung (0, 0, 0),        Achse z
    ///   Werkzeug  (0, 0, c4)
    ///
    /// Jeder Ursprung ist dabei im Rahmen des vorigen Gelenks *nach* dessen
    /// Bewegung angegeben — deshalb stehen hier reine Verschiebungen.
    ///
    /// VORZEICHEN UND NULLPUNKTE
    /// -------------------------
    /// <see cref="OpwParameters.signCorrections"/> und
    /// <see cref="OpwParameters.offsets"/> werden mit uebernommen: Das
    /// Vorzeichen kehrt die Achsrichtung um, der Nullpunktversatz wird als
    /// feste Vordrehung in den Ursprung des Gelenks gelegt. Weil sich
    /// Drehungen um dieselbe Achse vertauschen lassen, ist das gleichwertig
    /// zu der Umrechnung, die <see cref="OpwRobot"/> intern vornimmt.
    /// </summary>
    public static class OpwChain
    {
        public static SerialChain Build(OpwParameters p)
        {
            var chain = new SerialChain
            {
                Joints = new[]
                {
                    Joint("Achse 1", 0, p, Vector3.zero,                       Vector3.forward),
                    Joint("Achse 2", 1, p, new Vector3(p.a1, p.b, p.c1),       Vector3.up),
                    Joint("Achse 3", 2, p, new Vector3(0f, 0f, p.c2),          Vector3.up),
                    Joint("Achse 4", 3, p, new Vector3(p.a2, 0f, p.c3),        Vector3.forward),
                    Joint("Achse 5", 4, p, Vector3.zero,                       Vector3.up),
                    Joint("Achse 6", 5, p, Vector3.zero,                       Vector3.forward),
                },
                TcpPosition = new Vector3(0f, 0f, p.c4),
                TcpRotation = Quaternion.identity,
            };
            return chain;
        }

        private static ChainJoint Joint(string name, int index, OpwParameters p,
                                        Vector3 origin, Vector3 axis)
        {
            float sign = p.signCorrections != null && index < p.signCorrections.Length
                         && p.signCorrections[index] != 0f
                         ? p.signCorrections[index] : 1f;
            float offset = p.offsets != null && index < p.offsets.Length ? p.offsets[index] : 0f;

            // Der Nullpunktversatz als feste Vordrehung um dieselbe Achse:
            // Ursprung * R(offset) * R(q * sign) = Ursprung * R(offset + q * sign),
            // und genau das rechnet OpwParameters.ToInternal aus.
            return new ChainJoint
            {
                Name = name,
                Kind = JointKind.Revolute,
                OriginPosition = origin,
                OriginRotation = Quaternion.AngleAxis(offset * Mathf.Rad2Deg, axis),
                Axis = axis * sign,
            };
        }
    }
}
