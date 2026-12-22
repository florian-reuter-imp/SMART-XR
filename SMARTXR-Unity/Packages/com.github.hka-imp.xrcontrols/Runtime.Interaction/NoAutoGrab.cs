using UnityEngine;

namespace SmartXR.Interaction
{
    /// <summary>
    /// Am Roboter oder darueber: Dieser Roboter bekommt keinen automatischen
    /// Griff am Werkzeugpunkt (<see cref="TcpTargetGrab"/>). Fuer Roboter, die
    /// man zeigen, aber nicht ziehen soll, ohne gleich
    /// <see cref="SmartXR.Kinematics.Drives.RobotController.ExternallyDriven"/>
    /// zu setzen (das schaltet auch den Werkzeugpunkt-Modus und die Vorschau ab).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Interaction/No automatic grab handle")]
    public sealed class NoAutoGrab : MonoBehaviour
    {
    }
}
