using System.Collections.Generic;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Stellt die Achsen eines Roboters so, dass sein Werkzeugpunkt eine
    /// vorgegebene Pose erreicht.
    ///
    /// ARBEITSTEILUNG
    /// --------------
    /// Die Rechnung steckt in <see cref="SmartXR.Kinematics"/> und weiss
    /// nichts von Unity-Szenen. Diese Klasse verbindet sie mit der Szene:
    /// Sie liest die Bauart und die Masse aus dem Inspektor, uebersetzt
    /// zwischen Unitys Koordinaten und denen der Rechnung und legt das
    /// Ergebnis auf die Achsantriebe.
    ///
    /// Die Antriebe kommen aus realvirtual, das die Kinematisierung eines
    /// Robotermodells bereits loest. Was dort fehlt, ist die Umkehrung —
    /// also genau das, was hier ergaenzt wird.
    ///
    /// ANDERE BAUART
    /// -------------
    /// Ueber <see cref="Type"/> laesst sich die Bauart umstellen; welche
    /// es gibt und wie man eine ergaenzt, steht in
    /// <see cref="RobotKinematicsCatalog"/>.
    /// </summary>
    public partial class IkSolver : MonoBehaviour
    {
        [Header("Structure")]
        [Tooltip("Determines which computation is used. See RobotKinematicsCatalog.")]
        public RobotType Type = RobotType.Opw6R;

        [Header("Chain")]
        public Transform TCP;
        public Transform Target;

        [Tooltip("The axis drives, in the order axis 1 to 6. "
                 + "realvirtual drives or Articulation Bodies.")]
        // Component statt Drive: Damit kennt der Loeser kein Fremdpaket mehr.
        // Die Szenenverdrahtung bleibt erhalten, weil Unity Komponenten-
        // verweise ohnehin als fileID speichert und nicht ueber den
        // deklarierten Typ.
        public Component[] Axis = new Component[0];

        [Header("Dimensions in metres")]
        public float a1;
        public float a2;
        public float b;
        public float c1;
        public float c2;
        public float c3;
        public float c4;
        public Vector3 ToolOffset;

        [Header("Behaviour")]
        public bool FollowTarget = true;
        public bool MoveInEditMode;
        public bool ElbowInUnityX = true;
        public bool ForceStop;

        [Tooltip("Which of the closed-form solutions is driven to.")]
        public int Solution;

        public Transform HomePosOnStart;

        [Header("Result")]
        public Vector3 TargetPosRightHanded;
        public Vector3 TargetRotRightHanded;

        [Header("Solution path")]
        [Tooltip("On: numeric on the chain read from Axis and TCP, in world coordinates, " +
                 "without calibration. Off: closed-form OPW solution from the dimensions a1..c4.")]
        public bool UseChainSolver = true;

        private IRobotKinematics _kinematics;
        private IkSolution[] _buffer;

        private SerialChain _chain;
        private int[] _chainMap;
        private Transform _chainBasis;
        private List<IJointActuator> _chainActuators;
        private bool _chainFailed;
        private readonly NumericIkSolver _chainSolver = new NumericIkSolver { Restarts = 4 };

        /// <summary>Die Masse in der Form, die die Rechnung erwartet.</summary>
        public OpwParameters Parameters
        {
            get
            {
                var p = OpwParameters.Default;
                p.a1 = a1; p.a2 = a2; p.b = b;
                p.c1 = c1; p.c2 = c2; p.c3 = c3; p.c4 = c4;
                return p;
            }
        }

        /// <summary>
        /// Die Kinematik zur eingestellten Bauart. Wird beim ersten Zugriff
        /// erzeugt; <see cref="InvalidateKinematics"/> erzwingt einen Neubau,
        /// wenn sich die Masse geaendert haben.
        /// </summary>
        public IRobotKinematics Kinematics
            => _kinematics ??= RobotKinematicsCatalog.Create(Type, Parameters);

        public void InvalidateKinematics() => _kinematics = null;

        private void OnValidate()
        {
            InvalidateKinematics();
            InvalidateChain();
        }

        // ----------------------------------------------------------------

        /// <summary>
        /// Loest die Rueckwaertstransformation fuer das uebergebene Ziel und
        /// setzt <see cref="IkTarget.Reachable"/> entsprechend.
        /// </summary>
        public void SolveIK(IkTarget target)
        {
            if (target == null) return;

            // Ein Bahnplaner hat den Zweig festgelegt: dann genau dessen
            // Gelenkwinkel fahren, siehe IkSolver.Branches.cs.
            if (UseChainSolver && target.Branch >= 0 && TryDriveBranch(target)) return;

            if (UseChainSolver && TrySolveOnChain(target)) return;

            var pose = ToRobotFrame(target.transform.position, target.transform.rotation);
            TargetPosRightHanded = pose.position;
            TargetRotRightHanded = pose.rotation.eulerAngles;

            _buffer ??= new IkSolution[Kinematics.SolutionCount];
            int valid = Kinematics.SolveAll(pose, _buffer);

            if (valid == 0)
            {
                target.Reachable = false;
                return;
            }

            int index = Mathf.Clamp(target.Solution, 0, _buffer.Length - 1);
            if (!_buffer[index].Reachable)
            {
                // Die gewuenschte Stellung geht nicht — die erste gueltige nehmen.
                for (int i = 0; i < _buffer.Length; i++)
                    if (_buffer[i].Reachable) { index = i; break; }
            }

            target.Reachable = _buffer[index].Reachable;
            if (target.Reachable)
                ApplyToDrives(_buffer[index].Joints);
        }

        /// <summary>Werkzeugpunkt in Weltkoordinaten.</summary>
        public Vector3 GetTCPPosGlobal()
            => TCP != null ? TCP.position : transform.position;

        /// <summary>Ausrichtung des Werkzeugpunkts in Weltkoordinaten.</summary>
        public Quaternion GetTCPRotGlobal()
            => TCP != null ? TCP.rotation : transform.rotation;

        // ----------------------------------------------------------------

        /// <summary>
        /// Loest auf der Kette, die aus <see cref="Axis"/> und <see cref="TCP"/>
        /// abgelesen wird — in Weltkoordinaten und ohne Einmessung.
        /// Liefert false, wenn sich keine Kette bilden laesst; dann greift
        /// die geschlossene OPW-Loesung.
        /// </summary>
        private bool TrySolveOnChain(IkTarget target)
        {
            if (!EnsureChain()) return false;

            var q = new float[_chain.Dof];
            for (int c = 0; c < q.Length; c++) q[c] = _chainActuators[_chainMap[c]].Position;

            var goal = new Pose(target.transform.position, target.transform.rotation);
            var basis = new Pose(_chainBasis.position, _chainBasis.rotation);
            IkResult r = _chainSolver.Solve(_chain, basis, goal, q, q);

            TargetPosRightHanded = goal.position;
            TargetRotRightHanded = goal.rotation.eulerAngles;
            target.Reachable = r.Converged;
            if (!r.Converged) return true;

            // Punkt-zu-Punkt: jede Achse faehrt mit ihrer Geschwindigkeit hin.
            for (int c = 0; c < q.Length; c++)
                _chainActuators[_chainMap[c]].SetPosition(q[c], immediate: false);
            return true;
        }

        private bool EnsureChain()
        {
            if (_chain != null) return true;
            if (_chainFailed || TCP == null || Axis == null || Axis.Length == 0) return false;

            var actuators = new List<IJointActuator>();
            foreach (var c in Axis)
            {
                var a = RobotChainBuilder.Wrap(c);
                if (a != null) actuators.Add(a);
            }

            if (!RobotChainBuilder.TryBuild(actuators, TCP, out var built, out string problem))
            {
                Debug.LogWarning($"[IkSolver] {name}: no chain from Axis and TCP: {problem} " +
                                 "The closed-form OPW solution applies.", this);
                _chainFailed = true;
                return false;
            }

            _chain = built.Chain;
            _chainMap = built.ChainToActuator;
            _chainBasis = built.Base;
            _chainActuators = actuators;
            return true;
        }

        /// <summary>Verwirft die abgelesene Kette, etwa nachdem Axis oder TCP geaendert wurden.</summary>
        public void InvalidateChain()
        {
            _chain = null;
            _chainFailed = false;
            InvalidateClosedForm();
        }

        /// <summary>
        /// Legt die gerechneten Achswinkel der OPW-Loesung auf die Antriebe.
        /// Faehrt Punkt-zu-Punkt: Jede Achse bewegt sich mit ihrer eigenen
        /// Geschwindigkeit zum Ziel.
        ///
        /// SMARTXR_IK_STUB — gilt nur fuer die OPW-Loesung: Welcher Antrieb
        /// zu welcher Achse gehoert und mit welcher Drehrichtung, ist hier
        /// noch naiv angenommen (Achse 1 auf Axis[0] und so fort). Die
        /// kettenbasierte Loesung (<see cref="UseChainSolver"/>) braucht das
        /// nicht und ist deshalb voreingestellt.
        /// </summary>
        private void ApplyToDrives(float[] joints)
        {
            StubNotice.Once(nameof(IkSolver) + "." + nameof(ApplyToDrives), this);
            if (Axis == null) return;

            int n = Mathf.Min(Axis.Length, joints.Length);
            for (int i = 0; i < n; i++)
            {
                // Die Umrechnung in die Einheiten des Antriebs -- Grad bei
                // realvirtual, Radiant bei Articulation Bodies -- steckt im
                // Adapter. Hier wird in SI gerechnet, wie ueberall sonst.
                RobotChainBuilder.Wrap(Axis[i])?.SetPosition(joints[i], immediate: false);
            }
        }

        /// <summary>
        /// Rechnet eine Pose aus Unitys Szenenkoordinaten in das
        /// rechtshaendige, z-nach-oben orientierte System der Rechnung um —
        /// bezogen auf den Roboterfuss, nicht auf den Weltursprung.
        ///
        /// SMARTXR_IK_STUB — die Achszuordnung zwischen Unity und dem
        /// Robotermodell ist noch nicht eingemessen. Sie laesst sich nur am
        /// konkreten Modell festlegen, nicht aus der Rechnung ableiten.
        /// Diese Methode ist die einzige Stelle, an der das passiert.
        /// </summary>
        private Pose ToRobotFrame(Vector3 worldPos, Quaternion worldRot)
        {
            StubNotice.Once(nameof(IkSolver) + "." + nameof(ToRobotFrame), this);

            Vector3 local = transform.InverseTransformPoint(worldPos);
            Quaternion localRot = Quaternion.Inverse(transform.rotation) * worldRot;

            // Unity ist linkshaendig mit y nach oben, die Rechnung
            // rechtshaendig mit z nach oben.
            return new Pose(new Vector3(local.z, -local.x, local.y), localRot);
        }
    }
}
