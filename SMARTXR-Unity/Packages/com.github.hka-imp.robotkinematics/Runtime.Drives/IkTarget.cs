using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Eine anzufahrende Pose. Feldnamen bewusst wie zuvor, damit die 99
    /// bestehenden Instanzen in Szenen und Prefabs ihre Werte behalten.
    ///
    /// SMARTXR_IK_STUB
    /// </summary>
    public class IkTarget : MonoBehaviour
    {
        /// <summary>
        /// Art der Bewegung zum Ziel. Die Zahlwerte entsprechen der
        /// bisherigen Serialisierung — PointToPoint ist 0, denn genau das
        /// steht als Vorgabe in den vorhandenen Szenen.
        /// </summary>
        public enum InterpolationMode
        {
            PointToPoint = 0,
            Linear = 1
        }

        [Header("Ziel")]
        public IkSolver RobotIK;
        public InterpolationMode InterpolationToTarget = InterpolationMode.PointToPoint;
        public int Solution;
        public bool Reachable;
        public bool TurnCorrection;

        [Tooltip("Branch of the closed-form solution (0 to 7) to drive to, set by a path "
                 + "planner. -1: no choice, the solver takes the nearest posture as before.")]
        public int Branch = -1;

        /// <summary>
        /// Darf die Strecke <i>zu</i> diesem Ziel linear gefahren werden?
        /// Ein Bahnplaner setzt das auf false, wenn sie den Zweig wechselt
        /// oder unterwegs aus ihm herausfaellt; <see cref="IkPath"/> faehrt
        /// dann Punkt-zu-Punkt, auch wenn Linear gewaehlt ist. Nicht
        /// gespeichert: Es gilt nur fuer die aktuelle Lage der Punkte.
        /// </summary>
        [System.NonSerialized] public bool LinearAllowed = true;

        [Header("Bewegung")]
        public float SpeedToTarget = 1f;
        public float LinearSpeedToTarget = 500f;
        public float LinearAcceleration = 100f;
        public float WaitForSeconds;
        public bool FollowInEditMode = true;
        public bool ForceStop;

        [Header("Aufgabe")]
        public bool Pick;
        public bool Place;
        public bool PickAndPlace;

        [Header("Korrektur")]
        public Vector3 PositionCorrection;
        public float PositionFailure;
        public Vector3 PosRH;
        public Vector3 RotRH;

        /// <summary>
        /// Wurde frueher aufgerufen, um nach einer Aenderung im Editor die
        /// Erreichbarkeit neu zu bewerten.
        /// </summary>
        public void TriggerOnValidate()
        {
            // SMARTXR_IK_STUB
            StubNotice.Once(nameof(IkTarget) + "." + nameof(TriggerOnValidate), this);
        }
    }
}
