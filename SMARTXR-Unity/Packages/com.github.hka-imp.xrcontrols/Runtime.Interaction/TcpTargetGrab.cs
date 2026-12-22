using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Visuals;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace SmartXR.Interaction
{
    /// <summary>
    /// Macht das Werkzeugziel eines Roboters greifbar: zupacken, durch den
    /// Raum ziehen, der Roboter folgt über die IK.
    ///
    /// Das ist der Hauptweg der Bedienung in VR, weil er ohne Tastenkunde
    /// auskommt. Gearbeitet wird mit dem Ziel, das der
    /// <see cref="RobotController"/> ohnehin führt — es bekommt nur einen
    /// Körper und einen Griff. Die Rückwärtstransformation läuft dadurch
    /// weiter dort, wo sie hingehört.
    ///
    /// Ist das Ziel nicht erreichbar, wird die Kugel rot: Der Roboter streckt
    /// sich so weit wie möglich und bleibt am Rand stehen, statt das Ziel
    /// wegzuziehen. So sieht man den Arbeitsraum.
    ///
    /// Die Komponente gehört auf dasselbe Objekt wie der
    /// <see cref="RobotController"/>; der Rest entsteht zur Laufzeit.
    /// </summary>
    [RequireComponent(typeof(RobotController))]
    [DisallowMultipleComponent]
    public class TcpTargetGrab : MonoBehaviour
    {
        [Tooltip("Switch to tool point mode when grabbed.")]
        public bool switchToTcpModeOnGrab = true;

        [Tooltip("Colour while the target is reachable.")]
        public Color reachableColor = new Color(1f, 0.8f, 0.1f);

        [Tooltip("Colour when the robot does not reach the target.")]
        public Color unreachableColor = new Color(0.9f, 0.2f, 0.15f);

        /// <summary>
        /// Ob der Griff gerade gehalten wird. Fuer Staende, die selbst
        /// entscheiden, was der Roboter beim Ziehen tut (Bahnplanung).
        /// </summary>
        public bool IsHeld => grab != null && grab.isSelected;

        /// <summary>
        /// Wer die Erreichbarkeit selbst beurteilt, setzt hier seine Antwort
        /// ein; sonst gilt die des <see cref="RobotController"/> im
        /// Werkzeugpunkt-Modus. Gebraucht, wenn der Stand mit
        /// <see cref="switchToTcpModeOnGrab"/> aus selbst nachfuehrt.
        /// </summary>
        public System.Func<bool> ReachableOverride;

        private RobotController robot;
        private XRGrabInteractable grab;
        private Renderer ballRenderer;
        private RobotController.Mode modeBeforeGrab;

        private void Awake() => robot = GetComponent<RobotController>();

        // ------------------------------------------------------------
        // Jeder Roboter, der sich anmeldet, wird greifbar — ohne dass jemand
        // die Komponente von Hand anhaengt.

        private static bool installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => installed = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (installed) return;
            installed = true;
            RobotController.Activated += MakeGrabbable;
        }

        private static void MakeGrabbable(RobotController controller)
        {
            if (controller != null && !OptedOut(controller)
                && controller.GetComponent<TcpTargetGrab>() == null)
                controller.gameObject.AddComponent<TcpTargetGrab>();
        }

        /// <summary>
        /// Ob ein Roboter keinen Griff bekommen soll. Drei Wege, sich
        /// abzumelden:
        ///
        /// - <see cref="RobotController.ExternallyDriven"/>: Ein Roboter, den
        ///   ROS faehrt, wuerde vom Griff in den Werkzeugpunkt-Modus geschaltet.
        /// - <see cref="NoAutoGrab"/> am Roboter oder darueber.
        /// - Ein <see cref="SmartXR.Blocks.FeatureBlock"/> darueber mit
        ///   <c>AutoGrabRobots = false</c>.
        ///
        /// Ein Baustein, der nicht aktiv ist, sperrt den Griff ohnehin (Collider
        /// aus, Filter am Interaction Manager); die Abmeldung ist fuer
        /// Roboter, die man auch im aktiven Baustein nicht ziehen soll.
        /// </summary>
        public static bool OptedOut(RobotController controller)
        {
            if (controller == null) return true;
            if (controller.ExternallyDriven) return true;
            if (controller.GetComponentInParent<NoAutoGrab>(true) != null) return true;
            SmartXR.Blocks.FeatureBlock block = SmartXR.Blocks.FeatureBlock.Of(controller.transform);
            return block != null && !block.AutoGrabRobots;
        }

        private void OnEnable()
        {
            robot.Rebuilt += Attach;
            Attach();
        }

        private void OnDisable()
        {
            robot.Rebuilt -= Attach;
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnGrabbed);
                grab.selectExited.RemoveListener(OnReleased);
            }
        }

        /// <summary>
        /// Hängt Körper und Griff an das Ziel. Mehrfach aufrufbar: Nach einem
        /// Neuaufbau der Kette kann es ein neues Ziel geben.
        /// </summary>
        private void Attach()
        {
            // Erst nach dem Anhaengen unter einen Baustein gezogen, der keine
            // Griffe will: still bleiben.
            if (OptedOut(robot)) return;
            // Das Ziel entsteht erst beim Wechsel in den TCP-Modus, deshalb
            // hier anstoßen.
            robot.ResetTargetToTcp();

            Transform target = robot.TcpTarget;
            if (target == null) return;

            if (grab != null && grab.transform == target) return;

            var body = target.GetComponent<Rigidbody>();
            if (body == null) body = target.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            grab = target.GetComponent<XRGrabInteractable>();
            if (grab == null) grab = target.gameObject.AddComponent<XRGrabInteractable>();

            // Sofort mitziehen statt werfen: Das Ziel ist ein Bedienelement,
            // kein Gegenstand.
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = true;

            grab.selectEntered.AddListener(OnGrabbed);
            grab.selectExited.AddListener(OnReleased);

            ballRenderer = FindBall(target);

            // Einmal eine eigene Kopie ziehen, falls die Kugel ein geteiltes
            // Material traegt; danach faerbt Update nur noch diese Kopie.
            if (ballRenderer != null) ballRenderer.sharedMaterial = ballRenderer.material;
        }

        private static Renderer FindBall(Transform target)
        {
            foreach (var r in target.GetComponentsInChildren<Renderer>())
                if (r.gameObject.name == "Kugel") return r;
            return null;
        }

        private void OnGrabbed(SelectEnterEventArgs _)
        {
            modeBeforeGrab = robot.ControlMode;
            if (switchToTcpModeOnGrab) robot.ControlMode = RobotController.Mode.Tcp;
        }

        private void OnReleased(SelectExitEventArgs _)
        {
            // Im Werkzeugpunkt-Modus bleiben, wenn wir ihn selbst eingeschaltet
            // haben — sonst springt der Roboter beim Loslassen zurück auf die
            // Gelenkwerte des Panels.
            if (!switchToTcpModeOnGrab) robot.ControlMode = modeBeforeGrab;
        }

        private void Update()
        {
            if (ballRenderer == null) return;

            bool reachable = ReachableOverride != null
                ? ReachableOverride()
                : robot.ControlMode != RobotController.Mode.Tcp || robot.LastIk.Converged;

            // Das Material der Kugel gehoert ihr allein (siehe Attach), also
            // die Farbe direkt daran setzen.
            VisualMaterial.Tint(ballRenderer.sharedMaterial, reachable ? reachableColor : unreachableColor);
        }
    }
}
