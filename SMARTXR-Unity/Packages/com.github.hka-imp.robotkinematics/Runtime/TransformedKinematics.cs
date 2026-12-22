using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Legt einen festen Versatz vor und hinter eine Kinematik, sodass sie
    /// im Rahmen der Kette rechnet statt im Rahmen des Modells.
    ///
    /// WOFUER
    /// ------
    /// <see cref="KinematicModelChooser"/> liefert zur geschlossenen Loesung
    /// zwei Posen mit: <see cref="KinematicModelChoice.Base"/> und
    /// <see cref="KinematicModelChoice.Tool"/>. Es gilt
    ///
    ///     Pose in der Kette = Base * Modell(q) * Tool
    ///
    /// Diese Umrechnung von Hand zu machen ist eine Fehlerquelle, und zwar
    /// eine leise: Wer sie vergisst, bekommt Posen, die um den
    /// Werkzeugversatz daneben liegen -- also um wenige Zentimeter. Das
    /// faellt beim Hinsehen nicht auf und verschiebt doch jede Rechnung.
    ///
    /// Ist beides die Einheitslage, aendert diese Klasse nichts. Dann lohnt
    /// sie nicht, und <see cref="Wrap"/> gibt die Kinematik unveraendert
    /// zurueck.
    ///
    /// WAS SIE NICHT TUT
    /// -----------------
    /// Sie dreht nicht zwischen Unitys linkshaendigem System und dem
    /// rechtshaendigen der Rechnung um. Beide Posen liegen im Rahmen der
    /// Kette, und die Kette liegt schon in Unity-Koordinaten.
    /// </summary>
    public sealed class TransformedKinematics : IRobotKinematics
    {
        private readonly IRobotKinematics _inner;
        private readonly Pose _base;
        private readonly Pose _tool;

        public TransformedKinematics(IRobotKinematics inner, Pose basePose, Pose tool)
        {
            _inner = inner ?? throw new System.ArgumentNullException(nameof(inner));
            _base = basePose;
            _tool = tool;
        }

        /// <summary>
        /// Legt den Versatz nur dann um, wenn es etwas umzulegen gibt --
        /// sonst kommt die Kinematik unveraendert zurueck.
        /// </summary>
        public static IRobotKinematics Wrap(IRobotKinematics inner, Pose basePose, Pose tool)
        {
            bool nothingToDo =
                basePose.position.sqrMagnitude < 1e-12f
                && tool.position.sqrMagnitude < 1e-12f
                && Quaternion.Angle(basePose.rotation, Quaternion.identity) < 1e-3f
                && Quaternion.Angle(tool.rotation, Quaternion.identity) < 1e-3f;

            return nothingToDo ? inner : new TransformedKinematics(inner, basePose, tool);
        }

        /// <summary>Die umhuellte Kinematik, fuer Diagnose.</summary>
        public IRobotKinematics Inner => _inner;

        public string TypeName => _inner.TypeName + " (im Kettenrahmen)";
        public int JointCount => _inner.JointCount;
        public int SolutionCount => _inner.SolutionCount;

        public Pose Forward(float[] joints)
        {
            Pose model = _inner.Forward(joints);
            Pose atFoot = SerialChain.Compose(_base, model.position, model.rotation);
            return SerialChain.Compose(atFoot, _tool.position, _tool.rotation);
        }

        public int SolveAll(Pose target, IkSolution[] results)
            => _inner.SolveAll(ToModelFrame(target), results);

        /// <summary>
        /// Rechnet eine Pose aus dem Kettenrahmen in den Modellrahmen -- die
        /// Umkehrung von <see cref="Forward"/> ohne die Gelenke.
        /// </summary>
        public Pose ToModelFrame(Pose inChain)
        {
            // Erst das Werkzeug abziehen: gesucht ist atFoot mit
            // Compose(atFoot, Tool) == inChain.
            Quaternion footRot = inChain.rotation * Quaternion.Inverse(_tool.rotation);
            Vector3 footPos = inChain.position - footRot * _tool.position;

            // Dann die Basis: Relative(Base, atFoot) ist die Pose im
            // Modellrahmen.
            return SerialChain.Relative(_base, new Pose(footPos, footRot));
        }
    }
}
