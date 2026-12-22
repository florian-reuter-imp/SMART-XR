using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Visuals;
using TMPro;
using UnityEngine;

namespace SmartXR.Interaction
{
    /// <summary>
    /// Zeigt beim Ziehen am Griff, was der Roboter daraus wirklich macht.
    ///
    /// Der Griff ist der Wunsch, der Geist ist die Wirklichkeit. Liegen
    /// beide übereinander, geht die Pose. Klafft etwas, sieht man sofort
    /// wieviel — und woran es liegt:
    ///
    /// <list type="bullet">
    ///   <item><b>Grün:</b> erreicht, Punkt und Ausrichtung stimmen.</item>
    ///   <item><b>Gelb:</b> Punkt erreicht, Ausrichtung nicht. Bei einem
    ///   Fünfachser ist das der Normalfall, sobald man quer zur Arbeitsebene
    ///   dreht — ihm fehlt diese Drehung (siehe FiveAxisProjection).</item>
    ///   <item><b>Rot:</b> der Punkt selbst liegt außerhalb der Reichweite.</item>
    /// </list>
    ///
    /// Das ist der Zweck der Vorschau: keine falsche Erwartung aufkommen
    /// lassen. Angezeigt wird nie, was gewünscht war, sondern immer, was
    /// herauskommt.
    ///
    /// Hängt sich an jeden Roboter, der sich anmeldet; keine Szene muss
    /// dafür geändert werden.
    /// </summary>
    [RequireComponent(typeof(RobotController))]
    [DisallowMultipleComponent]
    public class TcpPreview : MonoBehaviour
    {
        [Tooltip("Size of the ghost in metres.")]
        public float size = 0.05f;

        [Tooltip("Deviation from which the display appears: metres.")]
        public float positionThreshold = 0.003f;

        [Tooltip("Deviation from which the display appears: degrees.")]
        public float angleThreshold = 2f;

        public Color reachedColor = new Color(0.3f, 0.9f, 0.4f);
        public Color orientationLostColor = new Color(1f, 0.75f, 0.1f);
        public Color unreachableColor = new Color(0.9f, 0.25f, 0.2f);

        private RobotController robot;
        private Transform ghost;
        private PoseGlyph ghostGlyph;
        private TextMeshPro label;

        private void Awake() => robot = GetComponent<RobotController>();

        // Der Geist haengt neben dem Roboter (transform.parent), nicht unter
        // ihm. Ohne das blieb er stehen, wenn der Roboter ging: Befund aus dem
        // Windows-Build, 26.11., am Stand "Robot library" nach Ziehen am SO-101
        // und Wechsel zum KR 10.
        private void OnDestroy()
        {
            if (ghost != null) Destroy(ghost.gameObject);
            ghost = null;
        }

        private void LateUpdate()
        {
            // Nach dem Loesen des Reglers, damit die gezeigte Pose die ist,
            // die gerade gefahren wurde.
            bool active = robot.IsReady && robot.HasChain &&
                          robot.ControlMode == RobotController.Mode.Tcp &&
                          robot.TcpTarget != null;

            if (!active)
            {
                if (ghost != null) ghost.gameObject.SetActive(false);
                return;
            }

            Ensure();

            Pose reached = robot.ReachedPose;
            float missPosition = robot.LastPositionError;
            float missAngle = Quaternion.Angle(reached.rotation, robot.TcpTarget.rotation);

            bool somethingToSay = missPosition > positionThreshold || missAngle > angleThreshold;
            ghost.gameObject.SetActive(somethingToSay);
            if (!somethingToSay) return;

            ghost.SetPositionAndRotation(reached.position, reached.rotation);

            Color color = missPosition > positionThreshold
                ? unreachableColor
                : (robot.OrientationSacrificed || missAngle > angleThreshold
                    ? orientationLostColor
                    : reachedColor);

            if (ghostGlyph != null)
            {
                ghostGlyph.SetTint(color);

                // Zeigt ein Stand den Flansch schon als Geist (IsFollowed),
                // laege dieser hier deckungsgleich darauf: Die erreichte Pose
                // IST der Flansch. Dann nur die Zeile, kein zweiter Koerper.
                bool doppelt = PoseGlyph.IsFollowed(robot.Tcp);
                if (ghostGlyph.gameObject.activeSelf == doppelt) ghostGlyph.gameObject.SetActive(!doppelt);
            }

            if (label != null)
            {
                label.color = color;
                label.text = Describe(missPosition, missAngle);
                label.transform.position = reached.position + Vector3.up * (size * 2.2f);

                var cam = Camera.main;
                if (cam != null)
                    label.transform.rotation =
                        Quaternion.LookRotation(label.transform.position - cam.transform.position, Vector3.up);
            }
        }

        /// <summary>Ein Satz, der sagt, was der Roboter aus dem Wunsch macht.</summary>
        private string Describe(float missPosition, float missAngle)
        {
            if (missPosition > positionThreshold)
                return $"out of reach\n{missPosition * 1000f:F0} mm off";

            if (robot.IsFiveAxis && robot.DroppedYawDegrees > angleThreshold)
                return $"rotation not possible\nthe arm lacks {robot.DroppedYawDegrees:F0}°";

            return $"orientation adjusted\n{missAngle:F0}° deviation";
        }

        private void Ensure()
        {
            if (ghost != null) return;

            var go = new GameObject($"{name} – Vorschau");
            ghost = go.transform;
            ghost.SetParent(transform.parent, worldPositionStays: true);

            // DER GEIST IST DASSELBE BILD WIE DER GRIFF
            // -----------------------------------------
            // Bis zum 24.11. eine Kugel mit Pfeil laengs Unity-vorn, also
            // laengs realem x und nicht laengs der Anfahrt. Jetzt dasselbe
            // Posenbild wie der Griff, im Stil Ghost und in der Groesse des
            // Griffs: Liegen beide uebereinander, stimmt die Pose; klaffen
            // sie, sieht man, um wieviel und in welcher Achse. Die Farbe
            // (gruen, gelb, rot) traegt der Greifer, das Dreibein bleibt
            // rot, gruen, blau.
            //
            // Materialien aus VisualMaterial (Befunde vom 19. und 23.11.:
            // rosa im Build, solange CreatePrimitive oder Shader.Find selbst
            // das Material stellten).
            ghostGlyph = PoseGlyph.Create(ghost, PoseGlyph.GlyphStyle.Ghost,
                                          robot.TargetMarkerSize, robot.ApproachReal);

            var text = new GameObject("Note");
            text.transform.SetParent(ghost, worldPositionStays: false);
            label = text.AddComponent<TextMeshPro>();
            label.fontSize = 0.1f;
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.sizeDelta = new Vector2(0.4f, 0.12f);
        }

        // ------------------------------------------------------------

        private static bool installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => installed = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (installed) return;
            installed = true;
            RobotController.Activated += Attach;
        }

        private static void Attach(RobotController controller)
        {
            if (controller != null && !controller.ExternallyDriven
                && controller.GetComponent<TcpPreview>() == null)
                controller.gameObject.AddComponent<TcpPreview>();
        }
    }
}
