using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Das Posenbild an jedem Zielpunkt der Bahnplanung.
    ///
    /// Befund aus der Brille: Eine Kugel zeigt nicht, wie das Werkzeug dort
    /// steht, und so stellt man aus Versehen schiefe Posen ein. Das Bild
    /// sitzt im Rahmen des Ziels, und Ziel = Werkzeugpunkt: So wie es hier
    /// steht, steht das Werkzeug, wenn der Roboter den Punkt erreicht.
    ///
    /// WARUM KEIN EIGENER GREIFER MEHR
    /// -------------------------------
    /// Bis zum 24.11. baute diese Klasse einen eigenen Greifer, und der
    /// Ziehgriff, die IK-Zielkugel und der Flansch sahen je anders aus.
    /// Befund aus der Brille: *"das sollten wir fuer IK, pfadpunkte und alles
    /// andere einheitlich machen"*. Jetzt baut <see cref="PoseGlyph"/> das
    /// Bild, hier nur kleiner als der Griff und mit hellblauer Kugel, damit
    /// man Punkt und Griff auseinanderhaelt. Etikett, Nummer und die
    /// LIN/PTP-Farben der Strecken kommen weiter von WaypointLabels und
    /// PathBranchPlanner.
    ///
    /// Die Kugel hat keinen Collider: Gegriffen wird weiter ueber die
    /// Collider des Prefabs.
    /// </summary>
    public sealed class TargetGripperShape : MonoBehaviour
    {
        /// <summary>
        /// Anfahrachse im <b>realen</b> Rahmen des Werkzeugpunkts, falls sie
        /// sich nicht aus dem Modell ablesen laesst.
        /// </summary>
        public static readonly Vector3 DefaultApproach = PoseGlyph.DefaultApproach;

        /// <summary>Balkenlaenge des Bildes an einem Bahnpunkt, in Metern.</summary>
        public const float Size = 0.045f;

        /// <summary>Hellblau wie der Zielpunkt des Prefabs.</summary>
        public static readonly Color BallColor = new Color(0.36f, 0.78f, 1f);

        /// <summary>
        /// Die Anfahrachse des Roboters im realen Rahmen seines
        /// Werkzeugpunkts. Gelesen hat sie der <see cref="RobotController"/>
        /// beim Erkennen der Kette, damit Griff, Flansch und Bahnpunkte
        /// dieselbe Richtung zeigen.
        /// </summary>
        public static Vector3 ApproachAxis(RobotController rc)
            => rc != null ? rc.ApproachReal : DefaultApproach;

        /// <summary>
        /// Baut das Bild an das Ziel, genau einmal. Ein zweiter Aufruf
        /// liefert das vorhandene zurueck.
        /// </summary>
        /// <param name="ziel">Wurzel des Zielpunkts, ihre Lage ist die Werkzeuglage.</param>
        /// <param name="anfahrt">Anfahrachse im realen Rahmen des Werkzeugpunkts.</param>
        public static TargetGripperShape AttachTo(GameObject ziel, Vector3 anfahrt)
        {
            if (ziel == null) return null;

            TargetGripperShape vorhanden = ziel.GetComponentInChildren<TargetGripperShape>(true);
            if (vorhanden != null) return vorhanden;

            // Kugel und Zylinder des Prefabs verdecken das Bild: ausblenden.
            // Ihre Collider bleiben, der Punkt ist weiter greifbar.
            foreach (MeshRenderer r in ziel.GetComponentsInChildren<MeshRenderer>(true))
                r.enabled = false;

            PoseGlyph bild = PoseGlyph.Create(ziel.transform, PoseGlyph.GlyphStyle.Solid, Size,
                                              anfahrt, grabCollider: false, ballColor: BallColor,
                                              name: "Greifer");
            return bild.gameObject.AddComponent<TargetGripperShape>();
        }
    }
}
