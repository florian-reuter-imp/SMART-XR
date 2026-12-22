using System.Collections.Generic;
using RosMessageTypes.Sensor;
using SmartXR.Input;
using SmartXR.Kinematics.Drives;
using Unity.Robotics.ROSTCPConnector;
using SmartXR.Ros;
using UnityEngine;

/// <summary>
/// Schickt die Gelenkstellung, die in der Szene gerechnet wurde, als Ziel an
/// ROS — auf <c>/unity_joint_goal</c>. MoveIt plant dann nur noch den Weg
/// dorthin.
///
/// <b>Warum nicht einfach die Pose schicken?</b> Weil der SO-101 fünf
/// Gelenke hat. Eine vollständige Pose kann er nicht einnehmen, und wer die
/// Rückwärtstransformation rechnet, muss entscheiden, welcher Teil der
/// Ausrichtung geopfert wird. Diese Entscheidung gehört dorthin, wo man sie
/// sieht: in die Szene, wo die Vorschau zeigt, was herauskommt
/// (<see cref="SmartXR.Kinematics.FiveAxisProjection"/>). ROS bekommt dann
/// kein Rätsel, sondern eine fertige Stellung.
///
/// Ausgelöst im Bedienmodus mit ausgewähltem Roboter: A am Controller oder
/// Eingabe auf dem Ziffernblock.
/// </summary>
public class RobotJointGoalSender : MonoBehaviour
{
    [Tooltip("Thema, auf dem das Gelenkziel veröffentlicht wird.")]
    public string topicName = "/unity_joint_goal";

    [Tooltip("Leer lassen: dann gilt der zuletzt angemeldete Roboter.")]
    public RobotController robot;

    [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
    public ROSConnection Connection;

    [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
    public string Namespace = "";


    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindAnyObjectByType<RobotJointGoalSender>() != null) return;

        var go = new GameObject("SMART-XR Gelenkziel an ROS");
        DontDestroyOnLoad(go);
        go.AddComponent<RobotJointGoalSender>();
    }

    // Hier stand ein Start(), das die ROS-Verbindung sofort aufbaute und
    // einen Publisher anmeldete.
    //
    // WARUM DAS WEG MUSSTE
    // --------------------
    // Die Create()-Methode darueber traegt ein RuntimeInitializeOnLoadMethod
    // und laeuft deshalb bei *jedem* Play-Start in *jeder* Szene, auch in
    // solchen, die mit ROS nichts zu tun haben. Zusammen mit dem eifrigen
    // Start() hiess das: Jeder Druck auf Play oeffnete eine Verbindung nach
    // 127.0.0.1:10000, und laeuft dort kein ROS, versucht es der Connector
    // unablaessig weiter.
    //
    // Gemessen am 21.10. beim Ausprobieren der Schauszene: 83 Fehlversuche
    // und rund 2500 Zeilen Protokoll in einer einzigen Sitzung, jede mit
    // vollem Aufrufpfad. Das macht den Editor zaeh bis zur Unbenutzbarkeit,
    // und es sieht aus, als haenge die Szene.
    //
    // Send() holt die Verbindung ohnehin bei Bedarf. Also wird sie erst
    // aufgebaut, wenn wirklich ein Gelenkziel verschickt werden soll -- und
    // eine Szene ohne ROS bleibt eine Szene ohne ROS.

    private void Update()
    {
        // Pressed statt Action(...).WasPressedThisFrame(): dasselbe, aber
        // ohne dass dieses Modul das Input System kennen muss.
        if (!InputContext.Pressed("Roboter", "ZielSenden")) return;

        Send();
    }

    /// <summary>Die aktuelle Stellung des Roboters als Ziel schicken. false: nichts gesendet.</summary>
    public bool Send()
    {
        var controller = robot != null ? robot : RobotController.Latest;
        JointStateMsg ziel = BuildGoal(controller);
        if (ziel == null)
        {
            Debug.LogWarning("[Gelenkziel] Kein Roboter mit lesbarer Kette ausgewählt.", this);
            return false;
        }

        // Ueber den Dienst der Verbindung: Gesendet wird nur fuer den, der den
        // Arm haelt (Owner), oder ohne Besitzer, solange keiner ihn haelt.
        RosArmService dienst = RosArmService.For(Connection, Namespace);
        if (!dienst.Send(Owner, topicName, ziel)) return false;

        Debug.Log($"[Gelenkziel] {ziel.name.Length} Gelenke an {dienst.T(topicName)}: {string.Join(", ", ziel.name)}");
        return true;
    }

    [ContextMenu("Gelenkziel senden")]
    private void SendMenu() => Send();

    /// <summary>
    /// Fuer wen gesendet wird. Leer: ohne Besitzer, dann geht das Ziel nur
    /// hinaus, solange niemand den Arm beansprucht hat.
    /// </summary>
    public SmartXR.Blocks.IResourceOwner Owner { get; set; }

    /// <summary>Die Stellung des Roboters als Gelenkziel mit URDF-Namen, oder null ohne lesbare Kette.</summary>
    public static JointStateMsg BuildGoal(RobotController controller)
    {
        if (controller == null || !controller.HasChain) return null;

        var names = new List<string>();
        var positions = new List<double>();

        for (int c = 0; c < controller.Chain.Dof; c++)
        {
            IJointActuator joint = controller.Joints[controller.ChainToJoint[c]];

            names.Add(JointName(joint));
            positions.Add(joint.Position);
        }

        return new JointStateMsg
        {
            name = names.ToArray(),
            position = positions.ToArray()
        };
    }

    /// <summary>
    /// ROS kennt die Gelenke unter ihren URDF-Namen, nicht unter den Namen
    /// der Unity-Objekte. Der Importer hinterlässt sie an der
    /// <see cref="UrdfJoint"/>-Komponente; fehlt sie, bleibt der Objektname
    /// als beste Schätzung.
    /// </summary>
    private static string JointName(IJointActuator joint)
    {
        string urdf = joint.Transform != null ? UrdfJointNames.Of(joint.Transform) : null;
        return !string.IsNullOrEmpty(urdf) ? urdf : joint.Name;
    }
}
