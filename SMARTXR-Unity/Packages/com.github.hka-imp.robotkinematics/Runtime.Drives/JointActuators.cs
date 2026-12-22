using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Ein bewegliches Gelenk eines Robotermodells, unabhaengig davon, wie
    /// es in Unity angetrieben wird.
    ///
    /// Werte immer in SI-Einheiten: Radiant fuer Drehgelenke, Meter fuer
    /// Schubgelenke. Die Umrechnung in die Einheiten des jeweiligen Antriebs
    /// (Grad und Millimeter bei realvirtual, Grad und Meter bei Articulation
    /// Bodies) steckt allein in den Umsetzungen.
    /// </summary>
    public interface IJointActuator
    {
        string Name { get; }
        Transform Transform { get; }
        JointKind Kind { get; }

        /// <summary>
        /// Die Komponente, die dieses Gelenk antreibt -- ein realvirtual-Drive
        /// oder ein ArticulationBody.
        ///
        /// Dafuer da, dass man eine Gelenkliste wieder in ein serialisierbares
        /// Feld schreiben kann (IkSolver.Axis ist ein Component[]). Zum
        /// Rechnen braucht sie niemand: Dafuer gibt es die Eigenschaften
        /// darueber, und die sind backendneutral.
        /// </summary>
        Component Source { get; }

        /// <summary>Bewegungsachse im eigenen Rahmen des Gelenks, Einheitsvektor.</summary>
        Vector3 AxisInOwnFrame { get; }

        /// <summary>Aktuelle Gelenkstellung.</summary>
        float Position { get; }

        bool HasLimits { get; }
        float Lower { get; }
        float Upper { get; }

        /// <summary>
        /// Stellt das Gelenk. <paramref name="immediate"/> setzt sofort (fuer
        /// Schieberegler und das Nachfuehren der IK); sonst faehrt der Antrieb
        /// mit seiner eingestellten Geschwindigkeit hin.
        /// </summary>
        void SetPosition(float value, bool immediate);
    }


    /// <summary>
    /// Gelenk ueber einen Articulation Body, wie ihn der URDF-Importer
    /// anlegt. Physikalisch simuliert: Das Gelenk folgt seinem Antrieb mit
    /// dessen Steifigkeit und Daempfung.
    ///
    /// SETZT <see cref="ISpeedGovernor"/> ABSICHTLICH NICHT UM
    /// -------------------------------------------------------
    /// Ein Articulation Body faehrt nicht eigenstaendig. Er folgt dem
    /// Sollwert, den ihm jemand je Bild vorgibt -- also faellt
    /// „langsamer werden" mit „den Sollwert langsamer vorgeben" zusammen,
    /// und dafuer gibt es <see cref="IkPath.SpeedOverride"/>, unseren
    /// eigenen und backendneutralen Griff.
    ///
    /// Hier etwas umzusetzen, das eine Geschwindigkeitsbegrenzung
    /// <i>nachahmt</i>, waere verlockend und falsch: Es wuerde ein zweites
    /// Mal bremsen, wenn die Bahn schon bremst, und vorgeben, etwas zu
    /// begrenzen, was ohnehin nur einem Sollwert folgt.
    ///
    /// Ein Sicherheitsbauteil muss deshalb <b>beide</b> Wege gehen: die Bahn
    /// bremsen (wirkt immer) und zusaetzlich die Gelenke, die es koennen
    /// (wirkt bei eigenstaendigen Antrieben wie realvirtual-Drives).
    /// <see cref="SpeedGovernors.Count"/> sagt, wie viele das sind -- und
    /// null ist hier der richtige Wert, nicht ein Fehler.
    /// </summary>
    public sealed class ArticulationJointActuator : IJointActuator
    {
        public readonly ArticulationBody Body;
        private float _last;

        public static void PrepareForPositionControl(ArticulationBody body)
        {
            if (body == null) return;

            body.enabled = true;
            body.useGravity = false;
            if (!IsJoint(body)) return;

            var drive = body.xDrive;
            if (drive.stiffness < 1e4f) drive.stiffness = 1e5f;
            if (drive.damping < 1e2f) drive.damping = 1e3f;
            if (drive.forceLimit <= 0f) drive.forceLimit = float.MaxValue;
            body.xDrive = drive;
        }

        public ArticulationJointActuator(ArticulationBody body)
        {
            Body = body;
            _last = Read();
        }

        public static bool IsJoint(ArticulationBody b)
            => b != null && (b.jointType == ArticulationJointType.RevoluteJoint ||
                             b.jointType == ArticulationJointType.PrismaticJoint);

        public string Name => Body.name;
        public Transform Transform => Body.transform;
        public Component Source => Body;
        public JointKind Kind => Body.jointType == ArticulationJointType.RevoluteJoint
            ? JointKind.Revolute : JointKind.Prismatic;

        // Die Gelenkachse eines Articulation Body ist die x-Achse seines Ankers.
        public Vector3 AxisInOwnFrame => (Body.anchorRotation * Vector3.right).normalized;

        public float Position => Body.enabled ? Read() : _last;

        public bool HasLimits => Kind == JointKind.Revolute
            ? Body.twistLock == ArticulationDofLock.LimitedMotion && Body.xDrive.upperLimit > Body.xDrive.lowerLimit
            : Body.linearLockX == ArticulationDofLock.LimitedMotion && Body.xDrive.upperLimit > Body.xDrive.lowerLimit;

        // Grenzen im Antrieb: Grad bei Drehgelenken, Meter bei Schubgelenken.
        public float Lower => Body.xDrive.lowerLimit * (Kind == JointKind.Revolute ? Mathf.Deg2Rad : 1f);
        public float Upper => Body.xDrive.upperLimit * (Kind == JointKind.Revolute ? Mathf.Deg2Rad : 1f);

        public void SetPosition(float value, bool immediate)
        {
            float v = HasLimits ? Mathf.Clamp(value, Lower, Upper) : value;
            _last = v;

            var drive = Body.xDrive;
            drive.target = Kind == JointKind.Revolute ? v * Mathf.Rad2Deg : v;
            Body.xDrive = drive;

            if (immediate && Body.enabled)
            {
                // Direkt setzen statt hinregeln — sonst hinkt das Gelenk
                // beim Nachfuehren der IK sichtbar hinterher.
                Body.jointPosition = new ArticulationReducedSpace(v);
                Body.jointVelocity = new ArticulationReducedSpace(0f);
            }
        }

        private float Read()
            => Body.jointPosition.dofCount > 0 ? Body.jointPosition[0] : 0f;
    }
}
