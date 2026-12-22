using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Std;
using SmartXR.Ros;

/// <summary>
/// Hoert auf <c>/smartxr/motion_done</c>. Dort melden sich zwei Knoten des
/// ROS-Stapels: der Planer mit <c>false</c>, sobald eine Planung scheitert
/// (unity_planner_node.py, <c>_fail</c>), und der Ausfuehrer mit
/// <c>true</c> oder <c>false</c>, wenn eine Bahn zu Ende gefahren ist
/// (trajectory_executor.py, <c>report</c>).
///
/// WARUM NUR ZAEHLEN UND NICHT DEUTEN
/// ----------------------------------
/// Welcher der beiden Knoten gemeldet hat, steht nicht in der Nachricht:
/// Es ist ein nacktes Bool. Das weiss nur, wer gerade wartet, also der
/// Stand, der geplant oder ausgefuehrt hat. Dieser Empfaenger merkt sich
/// deshalb nur, wie viele Meldungen kamen und was die letzte sagte; der
/// Stand vergleicht die Zahl mit der von vorher.
///
/// WARUM EIN ABONNEMENT UND NICHT EINES JE WECKEN
/// ----------------------------------------------
/// <c>ROSConnection.Subscribe</c> haengt den Rueckruf jedes Mal noch einmal
/// an. Ein Stand, der beim Wecken abonniert, haette nach dem dritten Wecken
/// drei Rueckrufe je Nachricht. Diese Komponente sitzt wie der
/// <see cref="UnityTrajectoryReceiver"/> einmal am Objekt der Verbindung und
/// abonniert einmal in ihrem Leben.
/// </summary>
public class UnityMotionDoneReceiver : MonoBehaviour
{
    public string motionDoneTopic = "/smartxr/motion_done";

    [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
    public ROSConnection Connection;

    [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
    public string Namespace = "";

    /// <summary>Wie viele Meldungen seit dem Start ankamen.</summary>
    public int MessageCount { get; private set; }

    /// <summary>Was die letzte Meldung sagte.</summary>
    public bool LastValue { get; private set; }

    public float LastMessageTime { get; private set; } = float.NegativeInfinity;

    private bool abonniert;
    private RosArmService dienst;

    void Start()
    {
        if (abonniert) return;
        abonniert = true;

        // Das Standardthema kommt vom Dienst der Verbindung: ein Abonnement
        // fuer alle, die es hoeren wollen. Ein eigenes Thema abonniert diese
        // Komponente selbst, einmal im Leben.
        if (motionDoneTopic == RosArmService.MotionDoneTopic)
        {
            dienst = RosArmService.For(Connection, Namespace);
            dienst.MotionDoneReceived += Callback;
        }
        else
        {
            RosEndpoint.Resolve(Connection).Subscribe<BoolMsg>(
                RosEndpoint.Topic(Namespace, motionDoneTopic), m => Callback(m.data));
        }
    }

    void OnDestroy()
    {
        if (dienst != null) dienst.MotionDoneReceived -= Callback;
    }

    void Callback(bool wert)
    {
        LastValue = wert;
        LastMessageTime = Time.realtimeSinceStartup;
        MessageCount++;
        // Fehlschlaege meldet der Dienst schon im Log.
    }
}
