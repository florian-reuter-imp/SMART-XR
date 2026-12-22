using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Std;
using SmartXR.Ros;

public class UnityPlanningTrigger : MonoBehaviour
{
    public string startPlanningTopic = "/unity_start_planning";

    [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
    public ROSConnection Connection;

    [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
    public string Namespace = "";

    /// <summary>
    /// Fuer wen gesendet wird. Leer: ohne Besitzer, dann sendet die
    /// Komponente nur, solange niemand den Arm beansprucht hat (RosArmService).
    /// </summary>
    public SmartXR.Blocks.IResourceOwner Owner { get; set; }

    RosArmService dienst;

    void Start()
    {
        dienst = RosArmService.For(Connection, Namespace);
        dienst.Announce<BoolMsg>(startPlanningTopic);
    }

    /// <summary>Stoesst die Planung an. false: nicht gesendet (Arm belegt).</summary>
    public bool TriggerPlanning()
    {
        if (dienst == null) dienst = RosArmService.For(Connection, Namespace);
        if (!dienst.Send(Owner, startPlanningTopic, new BoolMsg(true))) return false;
        Debug.Log("[UnityPlanningTrigger] Triggering ROS planning.");
        return true;
    }

    [ContextMenu("Trigger Planning")]
    void TriggerPlanningMenu() => TriggerPlanning();
}
