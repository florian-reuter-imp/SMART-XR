using System.Collections.Generic;
using RosMessageTypes.Geometry;
using Unity.Robotics.ROSTCPConnector;
using Unity.Robotics.ROSTCPConnector.ROSGeometry;
using SmartXR.Ros;
using UnityEngine;

/// <summary>
/// Schickt Zielposen aus der Szene an ROS, als <c>PoseArray</c> auf
/// <c>/unity_waypoints</c>. Der Planer im Container nimmt den letzten Punkt
/// der Liste als Ziel.
///
/// <b>Bezugssystem.</b> Unity rechnet linkshändig mit Y nach oben, ROS
/// rechtshändig mit Z nach oben, und der Planer erwartet die Pose im Rahmen
/// <c>base</c> des Roboters. Deshalb wird jeder Punkt erst in den Rahmen von
/// <see cref="robotRoot"/> gebracht und dann mit <c>To&lt;FLU&gt;()</c> des
/// ROS-TCP-Connectors umgerechnet. Ohne diesen Schritt landet das Ziel
/// spiegelverkehrt im Raum.
///
/// <b>Was der Arm kann.</b> Der SO-101 hat fünf Gelenke: Drehung um die
/// Hochachse, drei parallele Nickgelenke und eine Drehung um die
/// Werkzeugachse. Eine vollständige 6D-Pose ist damit nicht erreichbar — die
/// Gierung des Werkzeugs ergibt sich aus der Lage des Ziels. Im Container
/// löst die Rückwärtstransformation deshalb nur auf Position
/// (<c>position_only_ik</c>); die mitgeschickte Ausrichtung ist bislang nur
/// ein Hinweis.
/// </summary>
public class UnityWaypointSender : MonoBehaviour
{
    [Header("ROS")]
    public string topicName = "/unity_waypoints";

    [Tooltip("Wurzel des Roboters in der Szene — der Rahmen 'base' auf ROS-Seite.")]
    public Transform robotRoot;

    [Header("Ziele")]
    [Tooltip("Reihenfolge wie in der Liste; der Planer faehrt alle Punkte der Reihe nach an.")]
    public Transform[] waypointTransforms;

    [Tooltip("Zusätzlich dieses Objekt als letzten Punkt senden, etwa das " +
             "gegriffene Werkzeugziel. Leer lassen, wenn nur die Liste gilt.")]
    public Transform liveTarget;

    [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
    public ROSConnection Connection;

    [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
    public string Namespace = "";

    /// <summary>
    /// Fuer wen gesendet wird. Leer: ohne Besitzer, dann sendet die
    /// Komponente nur, solange niemand den Arm beansprucht hat
    /// (RosArmService). Ein Stand, der den Arm haelt, traegt sich hier ein.
    /// </summary>
    public SmartXR.Blocks.IResourceOwner Owner { get; set; }

    private RosArmService dienst;

    private void Start()
    {
        dienst = RosArmService.For(Connection, Namespace);
        dienst.Announce<PoseArrayMsg>(topicName);

        if (robotRoot == null)
            Debug.LogWarning("[UnityWaypointSender] Ohne robotRoot werden die Posen " +
                             "in Weltkoordinaten verschickt, der Planer erwartet sie " +
                             "aber im Rahmen 'base'.", this);
    }

    /// <summary>Schickt die eingetragenen Punkte an ROS. false: nichts gesendet.</summary>
    public bool SendWaypoints()
    {
        var punkte = new List<Transform>();
        if (waypointTransforms != null) punkte.AddRange(waypointTransforms);
        if (liveTarget != null) punkte.Add(liveTarget);

        PoseArrayMsg msg = BuildMessage(robotRoot, punkte);
        if (msg.poses.Length == 0)
        {
            Debug.LogWarning("[UnityWaypointSender] Keine Zielpunkte eingetragen.", this);
            return false;
        }

        if (dienst == null) dienst = RosArmService.For(Connection, Namespace);
        if (!dienst.Send(Owner, topicName, msg)) return false;
        Debug.Log($"[UnityWaypointSender] {msg.poses.Length} Zielpunkt(e) an {dienst.T(topicName)} geschickt.");
        return true;
    }

    [ContextMenu("Wegpunkte senden")]
    private void SendWaypointsMenu() => SendWaypoints();

    /// <summary>
    /// Die Punkte als <c>PoseArray</c> im Rahmen <c>base</c> des Roboters,
    /// umgerechnet in die ROS-Konvention. Leere Eintraege fallen weg.
    /// </summary>
    public static PoseArrayMsg BuildMessage(Transform robotRoot, IEnumerable<Transform> punkte)
    {
        var poses = new List<PoseMsg>();
        if (punkte != null)
            foreach (Transform t in punkte)
                if (t != null) poses.Add(ToRos(robotRoot, t));
        return new PoseArrayMsg
        {
            header = new RosMessageTypes.Std.HeaderMsg { frame_id = "base" },
            poses = poses.ToArray()
        };
    }

    /// <summary>
    /// Pose im Rahmen des Roboterfußes, umgerechnet in die ROS-Konvention.
    /// </summary>
    private static PoseMsg ToRos(Transform robotRoot, Transform target)
    {
        Vector3 localPosition = target.position;
        Quaternion localRotation = target.rotation;

        if (robotRoot != null)
        {
            localPosition = robotRoot.InverseTransformPoint(target.position);
            localRotation = Quaternion.Inverse(robotRoot.rotation) * target.rotation;
        }

        return new PoseMsg
        {
            position = localPosition.To<FLU>(),
            orientation = localRotation.To<FLU>()
        };
    }
}
