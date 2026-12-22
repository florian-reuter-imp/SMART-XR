using UnityEngine;
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Trajectory;
using SmartXR.Ros;

public class UnityTrajectoryReceiver : MonoBehaviour
{
    public string trajectoryTopic = "/unity_planned_trajectory";

    [Tooltip("Empty: the scene's default connection (ROSConnection.GetOrCreateInstance).")]
    public ROSConnection Connection;

    [Tooltip("Prefix for all topics, e.g. /so101_b. Empty: none.")]
    public string Namespace = "";

    ROSConnection ros;

    // Store the last received trajectory
    public JointTrajectoryMsg latestTrajectory;
    public float LastMessageTime { get; private set; } = float.NegativeInfinity;

    RosArmService dienst;

    void Start()
    {
        // Das Standardthema kommt vom Dienst der Verbindung (ein Abonnement
        // fuer alle); ein eigenes Thema abonniert diese Komponente selbst.
        if (trajectoryTopic == RosArmService.PlannedTrajectoryTopic)
        {
            dienst = RosArmService.For(Connection, Namespace);
            dienst.TrajectoryReceived += TrajectoryCallback;
        }
        else
        {
            ros = RosEndpoint.Resolve(Connection);
            ros.Subscribe<JointTrajectoryMsg>(RosEndpoint.Topic(Namespace, trajectoryTopic), TrajectoryCallback);
        }
    }

    void OnDestroy()
    {
        if (dienst != null) dienst.TrajectoryReceived -= TrajectoryCallback;
    }

    void TrajectoryCallback(JointTrajectoryMsg msg)
    {
        if (this == null) return;
        latestTrajectory = msg;
        LastMessageTime = Time.realtimeSinceStartup;
        Debug.Log($"[UnityTrajectoryReceiver] Received trajectory with {msg.points.Length} points.");
    }
}
