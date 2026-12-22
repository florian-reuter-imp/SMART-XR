using System.Collections.Generic;
using realvirtual;
using UnityEngine;

namespace SmartXR.Kinematics.Drives.Realvirtual
{
    /// <summary>
    /// Gelenk ueber einen realvirtual-Drive.
    ///
    /// Setzt zusaetzlich <see cref="ISpeedGovernor"/> um, weil ein Drive
    /// <b>eigenstaendig faehrt</b>: Er bekommt ein Ziel und bewegt sich
    /// danach selbst mit seiner eigenen Geschwindigkeit dorthin. Wer ihn
    /// bremsen will, muss ihm also in die Geschwindigkeit fahren -- eine
    /// langsamere Sollwertvorgabe allein genuegt nicht, weil er sein altes
    /// Ziel weiter anfaehrt.
    ///
    /// Bei einem Articulation Body ist das anders, und deshalb setzt
    /// <see cref="ArticulationJointActuator"/> die Schnittstelle bewusst
    /// nicht um. Die Begruendung steht bei
    /// <see cref="ISpeedGovernor"/>.
    /// </summary>
    public sealed class DriveJointActuator : IJointActuator, ISpeedGovernor
    {
        public readonly Drive Drive;

        private float _nominalSpeed = float.NaN;
        private float _factor = 1f;
        private bool _halted;

        public DriveJointActuator(Drive drive) => Drive = drive;

        // ── ISpeedGovernor ──────────────────────────────────────────────────

        /// <inheritdoc/>
        public float SpeedFactor
        {
            get => _factor;
            set
            {
                // Beim ersten Eingriff die eingestellte Geschwindigkeit
                // merken. Danach ist sie der Bezug fuer jeden Faktor --
                // sonst wuerde zweimal 0,5 auf ein Viertel bremsen und der
                // Weg zurueck auf 1 waere verloren.
                if (float.IsNaN(_nominalSpeed))
                    _nominalSpeed = Drive.SpeedOverride > 1e-4f ? Drive.SpeedOverride : 1f;

                _factor = Mathf.Max(0f, value);
                if (!_halted) Drive.SpeedOverride = _nominalSpeed * _factor;
            }
        }

        /// <inheritdoc/>
        public bool IsHalted => _halted;

        /// <inheritdoc/>
        public void Halt()
        {
            if (float.IsNaN(_nominalSpeed))
                _nominalSpeed = Drive.SpeedOverride > 1e-4f ? Drive.SpeedOverride : 1f;

            _halted = true;

            // Das Ziel verwerfen, nicht nur die Geschwindigkeit auf null:
            // Sonst faehrt der Drive nach dem Freigeben zu einem Ziel los,
            // das er sich vor einer Minute gemerkt hat.
            Drive.ForceStop = true;
            Drive.SetPositionAndSpeed(Drive.CurrentPosition, 0f);
            Drive.SpeedOverride = 0f;
        }

        /// <inheritdoc/>
        public void Release()
        {
            if (!_halted) return;

            _halted = false;
            Drive.ForceStop = false;

            // Nur die Geschwindigkeit zuruecknehmen, kein Ziel setzen. Der
            // Drive soll nach dem Freigeben stehen bleiben, bis ihm jemand
            // ausdruecklich sagt, wohin.
            Drive.SpeedOverride = float.IsNaN(_nominalSpeed) ? 1f : _nominalSpeed * _factor;
        }

        /// <summary>Taugt der Drive als Robotergelenk (Drehung oder Linearachse)?</summary>
        public static bool IsJoint(Drive d)
            => d != null && d.Direction != DIRECTION.Virtual &&
               (IsRotation(d.Direction) || IsLinear(d.Direction));

        public string Name => Drive.name;
        public Transform Transform => Drive.transform;
        public Component Source => Drive;
        public JointKind Kind => IsRotation(Drive.Direction) ? JointKind.Revolute : JointKind.Prismatic;

        // Genau wie der Drive selbst rechnet: DirectionToVector, bei
        // ReverseDirection umgekehrt, und zwar im eigenen Rahmen.
        public Vector3 AxisInOwnFrame
            => Drive.DirectionToVector(Drive.Direction) * (Drive.ReverseDirection ? -1f : 1f);

        // realvirtual rechnet in Grad bzw. Millimetern.
        private float Scale => Kind == JointKind.Revolute ? Mathf.Deg2Rad : 0.001f;

        public float Position => Drive.CurrentPosition * Scale;
        public bool HasLimits => Drive.UseLimits && Drive.UpperLimit > Drive.LowerLimit;
        public float Lower => Drive.LowerLimit * Scale;
        public float Upper => Drive.UpperLimit * Scale;

        public void SetPosition(float value, bool immediate)
        {
            float v = value / Scale;
            if (HasLimits) v = Mathf.Clamp(v, Drive.LowerLimit, Drive.UpperLimit);

            if (immediate)
            {
                // Eine laufende Fahrt abbrechen, sonst zieht der Drive im
                // naechsten Physikschritt zum alten Ziel zurueck.
                if (Drive.IsRunning) Drive.Stop();
                Drive.TargetPosition = v;
                Drive.SetPosition(v);
            }
            else
            {
                Drive.DriveTo(v);
            }
        }

        private static bool IsRotation(DIRECTION d)
            => d == DIRECTION.RotationX || d == DIRECTION.RotationY || d == DIRECTION.RotationZ;

        private static bool IsLinear(DIRECTION d)
            => d == DIRECTION.LinearX || d == DIRECTION.LinearY || d == DIRECTION.LinearZ;
    }

    /// <summary>
    /// Meldet realvirtual-Drives als Antriebssystem an.
    ///
    /// WARUM ES DIESE DATEI GIBT
    /// -------------------------
    /// Vorher kannte <c>SmartXR.Kinematics.Drives</c> den Typ <c>Drive</c> an
    /// vier Stellen -- und damit hing die ganze Assembly an realvirtual, also
    /// auch die IK, der Kettenbau und das Gelenkpanel. Ohne das Paket
    /// uebersetzte das Projekt nicht.
    ///
    /// Jetzt steht die Schnittstelle dort und die Umsetzung hier, hinter
    /// <c>defineConstraints: ["SMARTXR_REALVIRTUAL"]</c>. Fehlt das Paket,
    /// wird diese Assembly nicht uebersetzt, nichts meldet sich an, und
    /// <see cref="JointBackend.Auto"/> loest auf Articulation Bodies auf.
    ///
    /// Dasselbe Muster wie bei <c>IKinematicState</c> und
    /// <c>VisualMaterial</c>, siehe docs/Modul-Vertraeglichkeit.md.
    /// </summary>
    public sealed class DriveBackend : IJointActuatorBackend
    {
        public JointBackend Kind => JointBackend.Drives;

        public bool IsPresent(Transform root)
        {
            foreach (var d in root.GetComponentsInChildren<Drive>(true))
                if (DriveJointActuator.IsJoint(d)) return true;
            return false;
        }

        public void Collect(Transform root, List<IJointActuator> into)
        {
            foreach (var d in root.GetComponentsInChildren<Drive>(true))
                if (DriveJointActuator.IsJoint(d)) into.Add(new DriveJointActuator(d));
        }

        public IJointActuator Wrap(Component component)
            => component is Drive d && DriveJointActuator.IsJoint(d)
                ? new DriveJointActuator(d) : null;

        // Anmeldung in beiden Welten: Im Editor laeuft die Kinematik auch
        // ausserhalb des Spielmodus, zur Laufzeit zaehlt der andere Weg.
        // Register() vertraegt Mehrfachaufrufe.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Anmelden() => RobotChainBuilder.Register(new DriveBackend());

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void AnmeldenImEditor() => RobotChainBuilder.Register(new DriveBackend());
#endif
    }
}
