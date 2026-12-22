using System;
using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Kennwerte eines Sechsachsers mit ortho-paralleler Basis und
    /// spaerischem Handgelenk (kurz OPW).
    ///
    /// HERKUNFT
    /// --------
    /// Die Parametrisierung stammt aus:
    ///   M. Brandstoetter, A. Angerer, M. Hofbaur,
    ///   "An Analytical Solution of the Inverse Kinematics Problem of
    ///    Industrial Serial Manipulators with an Ortho-parallel Basis and
    ///    a Spherical Wrist", Proceedings of the Austrian Robotics
    ///    Workshop 2014, S. 7-11.
    /// Die Veroeffentlichung ist frei zugaenglich. Eine Umsetzung unter
    /// Apache-2.0 gibt es als ros-industrial/opw_kinematics; dieser Code
    /// ist davon unabhaengig und folgt der Herleitung aus dem Papier.
    ///
    /// GELTUNGSBEREICH
    /// ---------------
    /// Erfasst die verbreiteten Sechsachser, bei denen sich die letzten
    /// drei Achsen in einem Punkt schneiden: KUKA, ABB, Fanuc, Motoman,
    /// Staeubli und vergleichbare. Nicht erfasst sind Bauarten mit
    /// versetztem Handgelenk, SCARA, Delta oder redundante Arme mit
    /// sieben Achsen — die brauchen eine eigene <see cref="IRobotKinematics"/>.
    ///
    /// BEDEUTUNG DER MASSE (alle in Metern)
    /// ------------------------------------
    ///   c1  Hoehe vom Fuss bis zur Achse 2
    ///   a1  waagerechter Versatz von Achse 1 zu Achse 2
    ///   b   seitlicher Versatz der Armebene (bei den meisten Robotern 0)
    ///   c2  Laenge des Oberarms, Achse 2 bis Achse 3
    ///   a2  Versatz zwischen Achse 3 und Achse 5, meist klein und oft negativ
    ///   c3  Laenge des Unterarms, Achse 3 bis Handgelenkmittelpunkt
    ///   c4  Abstand vom Handgelenkmittelpunkt zum Flansch
    /// </summary>
    [Serializable]
    public struct OpwParameters
    {
        public float a1;
        public float a2;
        public float b;
        public float c1;
        public float c2;
        public float c3;
        public float c4;

        /// <summary>
        /// Drehrichtung je Achse, +1 oder -1. Gleicht aus, dass Hersteller
        /// die positive Drehrichtung unterschiedlich festlegen.
        /// </summary>
        public float[] signCorrections;

        /// <summary>
        /// Nullpunktversatz je Achse in Radiant. Gleicht aus, dass die
        /// Nullstellung des Herstellers nicht der rechnerischen entspricht.
        /// </summary>
        public float[] offsets;

        /// <summary>Kennwerte ohne Korrekturen — Drehrichtung +1, Versatz 0.</summary>
        public static OpwParameters Default => new OpwParameters
        {
            signCorrections = new float[] { 1f, 1f, 1f, 1f, 1f, 1f },
            offsets = new float[6]
        };

        /// <summary>
        /// Rechnet einen Achswinkel aus Herstellersicht in die interne
        /// Zaehlweise um.
        /// </summary>
        public float ToInternal(int joint, float external)
            => external * Sign(joint) + Offset(joint);

        /// <summary>Kehrwert zu <see cref="ToInternal"/>.</summary>
        public float ToExternal(int joint, float @internal)
            => (@internal - Offset(joint)) / Sign(joint);

        private float Sign(int j)
            => signCorrections != null && j < signCorrections.Length && signCorrections[j] != 0f
               ? signCorrections[j] : 1f;

        private float Offset(int j)
            => offsets != null && j < offsets.Length ? offsets[j] : 0f;

        /// <summary>
        /// Grobe Plausibilitaetspruefung: Ohne Armlaengen ist der Datensatz
        /// nicht brauchbar.
        /// </summary>
        public bool IsPlausible => Mathf.Abs(c2) > 1e-6f && Mathf.Abs(c3) > 1e-6f;
    }
}
