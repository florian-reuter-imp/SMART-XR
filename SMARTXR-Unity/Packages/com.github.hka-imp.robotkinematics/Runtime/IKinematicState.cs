using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Woher die Nachgiebigkeitsrechnung ihren Roboter bezieht.
    ///
    /// Absichtlich so klein: Fuer die Nachgiebigkeit braucht es nur die
    /// Kette, die aktuellen Gelenkwerte und die Lage des Kettenfusses.
    /// Woher die kommen — aus realvirtual-Antrieben, aus Articulation Bodies
    /// des URDF-Imports, aus Schiebereglern in einer Lehrszene oder aus
    /// Messwerten eines echten Roboters — ist der Rechnung gleichgueltig.
    ///
    /// Genau das macht die Module uebertragbar. Die vorige Fassung griff
    /// direkt auf den realvirtual-gebundenen Antriebsteil zu und war damit
    /// an ein kommerzielles Paket gekettet, obwohl die Mathematik davon
    /// nichts braucht.
    ///
    /// WARUM IM PAKET UND NICHT IM MODUL
    /// ---------------------------------
    /// Diese Schnittstelle lag zuerst im Modul Steifigkeit, weil sie dort
    /// gebraucht wurde. Beim zweiten Modul -- Jacobi und Singularitaeten --
    /// fiel auf, dass es dieselbe Frage stellt: woher kommt die lebende
    /// Kette? Haette das zweite Modul vom ersten abhaengen muessen, waeren
    /// zwei unabhaengige Features aneinandergekettet, nur weil eines
    /// zufaellig zuerst fertig war.
    ///
    /// Der Vertrag „hier ist eine Kette samt aktueller Gelenkwerte" gehoert
    /// also dorthin, wo die Kette selbst definiert ist: ins Kinematikpaket.
    /// Es ist Stufe 0 -- reine Rechnung, kein XR, keine Eingabe -- und
    /// darauf darf jedes Modul bauen.
    /// </summary>
    public interface IKinematicState
    {
        /// <summary>Die serielle Kette des Roboters.</summary>
        SerialChain Chain { get; }

        /// <summary>
        /// Aktuelle Gelenkwerte in Kettenreihenfolge, Radiant bei
        /// Drehgelenken, Meter bei Schubgelenken.
        /// </summary>
        float[] JointValues { get; }

        /// <summary>Lage des Kettenfusses in der Welt.</summary>
        Pose Base { get; }

        /// <summary>False, solange die Kette noch nicht gelesen werden konnte.</summary>
        bool IsReady { get; }
    }
}
