using System.Collections.Generic;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Interaction
{
    /// <summary>
    /// Weist einem Baustein seinen Roboter ausdruecklich zu: Solange der
    /// Baustein aktiv ist, steuert der Joystick (<see cref="RobotJog"/>)
    /// diesen Roboter und nicht den, der zuletzt irgendwo angemeldet wurde
    /// (<see cref="RobotController.Latest"/>).
    ///
    /// WARUM
    /// -----
    /// Befund G12: Wer welchen Roboter steuert, entschied bisher die
    /// Reihenfolge der Anmeldung. In der Schau mit mehreren Robotern auf dem
    /// Ring traf der Joystick so manchmal einen Roboter an einem anderen
    /// Stand. Ohne aktiven Baustein mit Roboter bleibt alles wie vorher.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Block robot")]
    public sealed class BlockRobot : BlockContent
    {
        [Tooltip("The robot this block controls while it is active.")]
        public RobotController Robot;

        private static readonly List<BlockRobot> aktiv = new List<BlockRobot>();

        /// <summary>
        /// Der Roboter des zuletzt aktivierten Bausteins, der einen hat, oder
        /// null. Dann gilt <see cref="RobotController.Latest"/>.
        /// </summary>
        public static RobotController Current
        {
            get
            {
                for (int i = aktiv.Count - 1; i >= 0; i--)
                {
                    BlockRobot b = aktiv[i];
                    if (b == null) { aktiv.RemoveAt(i); continue; }
                    if (b.Robot != null) return b.Robot;
                }
                return null;
            }
        }

        /// <summary>Was ein Joystick steuern soll: <see cref="Current"/>, sonst Latest.</summary>
        public static RobotController Target => Current != null ? Current : RobotController.Latest;

        /// <summary>Setzt den Roboter am Baustein unter <paramref name="wurzel"/>, legt die Komponente bei Bedarf an.</summary>
        public static BlockRobot Assign(GameObject wurzel, RobotController robot)
        {
            if (wurzel == null) return null;
            BlockRobot b = wurzel.GetComponent<BlockRobot>();
            if (b == null) b = wurzel.AddComponent<BlockRobot>();
            b.Robot = robot;
            b.Abgleichen();
            return b;
        }

        public override void OnBlockActivated(FeatureBlock block) => Abgleichen();
        public override void OnBlockDeactivated(FeatureBlock block) => aktiv.Remove(this);

        private void OnEnable() => Abgleichen();
        private void OnDisable() => aktiv.Remove(this);

        private void Abgleichen()
        {
            FeatureBlock b = Block;
            bool an = enabled && gameObject.activeInHierarchy && b != null && b.IsActive;
            aktiv.Remove(this);
            if (an) aktiv.Add(this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zuruecksetzen() => aktiv.Clear();
    }
}
