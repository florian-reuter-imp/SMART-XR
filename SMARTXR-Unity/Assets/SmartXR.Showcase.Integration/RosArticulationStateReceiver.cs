using System.Collections.Generic;
using RosMessageTypes.Sensor;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using SmartXR.Kinematics.Drives;
using SmartXR.Ros;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Legt die Gelenkzustaende aus ROS auf ein Modell, das aus einem URDF
    /// importiert wurde: Articulation Bodies, kein realvirtual.
    ///
    /// WOZU EIN EIGENER EMPFAENGER
    /// --------------------------
    /// Die ROS-Skripte des Projekts setzen realvirtual-Antriebe voraus. Ein
    /// Modell aus dem URDF-Import hat die nicht, und der Showroom soll ohne
    /// Fremdpaket laufen. Zugeordnet wird ueber den <b>Gelenknamen aus dem
    /// URDF</b> und nicht ueber die Reihenfolge: Reihenfolgen stimmen genau so
    /// lange, bis jemand ein Glied einfuegt.
    ///
    /// WAS ER NICHT TUT
    /// ----------------
    /// Er regelt nicht und er plant nicht. Er zeigt, was drueben gerechnet wird.
    /// Kommt nichts, bleibt der Roboter stehen, und der Stand sagt das.
    /// </summary>
    public sealed class RosArticulationStateReceiver : MonoBehaviour
    {
        public string Topic = "/joint_states";

        [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
        public ROSConnection Connection;

        [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
        public string Namespace = "";

        public int MatchedJointCount { get; private set; }
        public int LastMatchedJointCount { get; private set; }
        public float LastMessageTime { get; private set; } = float.NegativeInfinity;

        private readonly Dictionary<string, ArticulationJointActuator> _joints =
            new Dictionary<string, ArticulationJointActuator>();

        private Transform _robotRoot;

        public void SetRobotRoot(Transform robotRoot)
        {
            _robotRoot = robotRoot;
            BuildJointMap();
        }

        public void ClearRobotRoot()
        {
            _robotRoot = null;
            _joints.Clear();
            MatchedJointCount = 0;
            LastMatchedJointCount = 0;
        }

        private void OnEnable()
        {
            // Ueber den Dienst der Verbindung: ein Abonnement fuer alle, die
            // den Arm zeigen, und Abmelden nimmt keinem anderen das Thema.
            if (Topic == RosArmService.JointStatesTopic)
            {
                _dienst = RosArmService.For(Connection, Namespace);
                _dienst.JointStateReceived += OnJointState;
                return;
            }

            // Eigenes Thema: einmal im Leben abonnieren und nie abmelden
            // (ROSConnection.Unsubscribe naehme allen Zuhoerern das Thema).
            // Abgeschaltet verwirft OnJointState, was kommt.
            if (_eigenesAbo) return;
            _eigenesAbo = true;
            RosEndpoint.Resolve(Connection).Subscribe<JointStateMsg>(
                RosEndpoint.Topic(Namespace, Topic), OnJointState);
        }

        private RosArmService _dienst;
        private bool _eigenesAbo;

        /// <summary>
        /// Abmelden, wenn der Stand schlafen geht: vom Ereignis des Dienstes,
        /// nicht vom Thema. Bis zum 26.11. stand hier ROSConnection.Unsubscribe;
        /// das nahm auch der Bruecke der Verhaltensbaeume /joint_states.
        /// </summary>
        private void OnDisable()
        {
            if (_dienst != null) _dienst.JointStateReceived -= OnJointState;
            _dienst = null;
        }

        private void BuildJointMap()
        {
            _joints.Clear();
            MatchedJointCount = 0;
            if (_robotRoot == null) return;

            foreach (ArticulationBody body in _robotRoot.GetComponentsInChildren<ArticulationBody>(true))
            {
                ArticulationJointActuator.PrepareForPositionControl(body);
                if (!ArticulationJointActuator.IsJoint(body)) continue;

                string gelenkName = UrdfJointNames.Of(body) ?? body.name;
                if (string.IsNullOrEmpty(gelenkName)) continue;

                if (_joints.ContainsKey(gelenkName))
                {
                    Debug.LogWarning($"[ROS Gelenkzustand] Gelenkname '{gelenkName}' "
                                     + "kommt im Unity-Modell mehrfach vor.", body);
                    continue;
                }

                _joints.Add(gelenkName, new ArticulationJointActuator(body));
            }

            MatchedJointCount = _joints.Count;
            if (MatchedJointCount == 0)
                Debug.LogWarning("[ROS Gelenkzustand] Keine beweglichen URDF-Gelenke im Modell gefunden.",
                                 _robotRoot);
        }

        private void OnJointState(JointStateMsg message)
        {
            if (!isActiveAndEnabled) return;
            LastMessageTime = Time.realtimeSinceStartup;
            LastMatchedJointCount = 0;
            if (_robotRoot == null || message.name == null || message.position == null) return;

            int count = Mathf.Min(message.name.Length, message.position.Length);
            for (int i = 0; i < count; i++)
            {
                if (string.IsNullOrEmpty(message.name[i]) ||
                    !_joints.TryGetValue(message.name[i], out ArticulationJointActuator joint))
                    continue;

                joint.SetPosition((float)message.position[i], immediate: true);
                LastMatchedJointCount++;
            }
        }
    }
}
