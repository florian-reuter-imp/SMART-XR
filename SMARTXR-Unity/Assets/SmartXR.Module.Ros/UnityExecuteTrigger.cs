using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Std;
using SmartXR.Ros;

public class UnityExecuteTrigger : MonoBehaviour
{
    public string executeTopic = "/unity_execute_trajectory";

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
        dienst.Announce<BoolMsg>(executeTopic);
    }

    /// <summary>Laesst die zuletzt geplante Bahn fahren. false: nicht gesendet (Arm belegt).</summary>
    public bool ExecuteTrajectory()
    {
        if (dienst == null) dienst = RosArmService.For(Connection, Namespace);
        if (!dienst.Send(Owner, executeTopic, new BoolMsg(true))) return false;
        Debug.Log("[UnityExecuteTrigger] Sending execute command.");
        return true;
    }

    // ContextMenu statt NaughtyAttributes [Button]: Dieselbe Bequemlichkeit
    // (von Hand ausloesen, ohne Play-Modus), aber in Unity eingebaut.
    //
    // NaughtyAttributes kam ueber realvirtuals ThirdParty-Ordner ins
    // Projekt. Ohne realvirtual gibt es die Bibliothek nicht, und dieses
    // Attribut war am 29.10. der einzige Uebersetzungsfehler im
    // Testprojekt. Eine Abhaengigkeit fuer einen Knopf im Inspektor ist
    // keine gute Abhaengigkeit.
    [ContextMenu("Bahn ausfuehren")]
    void ExecuteTrajectoryMenu() => ExecuteTrajectory();
}
