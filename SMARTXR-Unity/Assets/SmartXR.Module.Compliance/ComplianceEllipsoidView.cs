using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Compliance
{
    /// <summary>
    /// Stellt die Nachgiebigkeit am Werkzeugpunkt als Ellipsoid dar.
    ///
    /// **Die lange Achse ist die weiche Richtung.** Dort weicht das Werkzeug
    /// unter Last am weitesten aus. Welche Festlegungen dahinterstehen und
    /// welche anderen moeglich gewesen waeren, steht in
    /// <see cref="ComplianceEllipsoidShape"/> — und im Kurskapitel dieses
    /// Moduls, denn fuer Lernende ist das die eigentliche Huerde.
    ///
    /// Nicht zu verwechseln mit dem Geschwindigkeitsellipsoid im Jacobi-Modul:
    /// Dort ist die lange Achse die **schnelle** Richtung. Zwei verschiedene
    /// Fragen, und wer beide Bilder in einer Szene zeigt, muss den Unterschied
    /// ansprechen.
    ///
    /// EINRICHTEN
    /// ----------
    /// Baustein neben ein <see cref="ComplianceField"/> setzen und bei
    /// <see cref="Visual"/> ein Objekt eintragen, das skaliert werden darf —
    /// eine Unity-Kugel genuegt. Ohne Objekt zeichnet der Baustein nur die
    /// Hilfslinien im Editor.
    /// </summary>
    [ExecuteAlways]
    public class ComplianceEllipsoidView : MonoBehaviour
    {
        [Tooltip("Source of the computation. Empty: looked up on this GameObject.")]
        public ComplianceField Field;

        [Tooltip("Object scaled as the ellipsoid, typically a sphere.")]
        public GameObject Visual;

        [Tooltip("Optional: second object for the twist under torque.")]
        public GameObject RotationalVisual;

        [Header("Reading")]
        public ComplianceEllipsoidShape.Reading Reading = ComplianceEllipsoidShape.Reading.Deflection;

        [Tooltip("Reading deflection: magnitude of the reference force in N.")]
        public float ReferenceForce = 100f;

        [Tooltip("Reading deflection: exaggeration. Real deflections are "
                 + "in the tenth-of-a-millimetre range.")]
        public float Magnification = 1000f;

        [Tooltip("Reading energy: scale of the semi-axes in metres.")]
        public float Scale = 1f;

        [Header("Appearance")]
        [Tooltip("Diameter of the object at scale 1. The Unity sphere has 1.")]
        public float VisualDiameter = 1f;

        [Tooltip("Carry the ellipsoid along at the tool point.")]
        public bool FollowTcp = true;

        [Tooltip("Lower bound of the semi-axes in metres, so that a rigid "
                 + "direction does not flatten the ellipsoid into a disc.")]
        public float Floor = 1e-4f;

        [Tooltip("Colour of the ellipsoid including opacity. Applied to a "
                 + "runtime-created material if the object has none.")]
        public Color TranslationalColor = new Color(0.2f, 0.9f, 0.4f, 0.35f);

        [Tooltip("Colour of the deflection under the probe force.")]
        public Color ProbeColor = Color.red;

        [Tooltip("Give the display object a material of its own if it has "
                 + "none. Off if the look comes from the scene.")]
        public bool ProvideMaterial = true;

        // Achsenverfolgung und Materialsuche liegen im Kinematikpaket, in der
        // Assembly SmartXR.Kinematics.Visuals: Das Jacobi-Modul braucht beides
        // genauso, und ein Modul darf nicht von einem anderen Modul abhaengen.
        private readonly PrincipalAxisTracker _trans = new PrincipalAxisTracker();
        private readonly PrincipalAxisTracker _rot = new PrincipalAxisTracker();
        private readonly float[] _radii = new float[3];
        private readonly float[] _rotRadii = new float[3];
        private Material _ownMaterial;

        private void OnEnable()
        {
            if (Field == null) Field = GetComponent<ComplianceField>();
            _trans.Reset();
            _rot.Reset();
            if (ProvideMaterial) Dress(Visual);
        }

        private void OnDisable()
        {
            if (_ownMaterial == null) return;
            if (Application.isPlaying) Destroy(_ownMaterial);
            else DestroyImmediate(_ownMaterial);
            _ownMaterial = null;
        }

        private void Update()
        {
            if (Field == null) { OnEnable(); if (Field == null) return; }
            var r = Field.Latest;
            if (r == null) return;

            Verfolgen(_trans, r.TranslationalAxes, r.TranslationalValues, _radii);
            Verfolgen(_rot, r.RotationalAxes, r.RotationalValues, _rotRadii);

            Vector3 at = FollowTcp ? Field.TcpPose.position : transform.position;
            Place(Visual, at, _trans, _radii);
            Place(RotationalVisual, at, _rot, _rotRadii);
        }

        private void Verfolgen(PrincipalAxisTracker tracker, Vector3[] axes,
                               double[] values, float[] radii)
        {
            tracker.Update(axes);
            for (int k = 0; k < 3; k++)
                radii[k] = ComplianceEllipsoidShape.SemiAxis(
                    values[tracker.Order(k)], Reading, ReferenceForce,
                    Magnification, Scale, Floor);
        }

        private void Place(GameObject go, Vector3 at, PrincipalAxisTracker tracker, float[] radii)
        {
            if (go == null) return;

            var t = go.transform;
            t.position = at;
            t.rotation = tracker.Rotation();

            // Skaliert wird in Weltgroesse: Durchmesser = 2 x Halbachse,
            // bereinigt um die Elternskalierung.
            Vector3 welt = new Vector3(radii[0], radii[1], radii[2])
                           * (2f / Mathf.Max(VisualDiameter, 1e-6f));
            Vector3 eltern = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(welt.x / eltern.x, welt.y / eltern.y, welt.z / eltern.z);
        }

        /// <summary>
        /// Gibt dem Darstellungsobjekt ein durchscheinendes Material, wenn es
        /// noch keines hat. Mitgeliefert wird keines: Ein Material haengt an
        /// einem Shader und damit an einer Renderpipeline, und das Modul soll
        /// in jeder laufen. Siehe <see cref="VisualMaterial"/>.
        /// </summary>
        private void Dress(GameObject go)
        {
            if (go == null) return;
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            if (r.sharedMaterial != null && r.sharedMaterial.shader != null
                && r.sharedMaterial.shader.name != "Hidden/InternalErrorShader")
            {
                VisualMaterial.Tint(r.sharedMaterial, TranslationalColor);
                return;
            }

            if (_ownMaterial == null) _ownMaterial = VisualMaterial.Translucent(TranslationalColor);
            if (_ownMaterial != null) r.sharedMaterial = _ownMaterial;
        }

        // ------------------------------------------------------------
        // Hilfslinien, nur im Editor sichtbar.

        private void OnDrawGizmos()
        {
            if (Field?.Latest == null) return;
            Vector3 c = FollowTcp ? Field.TcpPose.position : transform.position;

            Gizmos.color = TranslationalColor;
            for (int k = 0; k < 3; k++)
                Gizmos.DrawLine(c, c + _trans.Axis(k) * _radii[k]);
            Ellipse(c, _trans.Axis(0) * _radii[0], _trans.Axis(1) * _radii[1]);
            Ellipse(c, _trans.Axis(0) * _radii[0], _trans.Axis(2) * _radii[2]);
            Ellipse(c, _trans.Axis(1) * _radii[1], _trans.Axis(2) * _radii[2]);

            // Auslenkung unter der Probekraft, gleich ueberhoeht.
            Gizmos.color = ProbeColor;
            Gizmos.DrawLine(c, c + Field.ProbeDeflection * Magnification);
        }

        private static void Ellipse(Vector3 c, Vector3 u, Vector3 v)
        {
            const int n = 48;
            Vector3 prev = c + u;
            for (int i = 1; i <= n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                Vector3 p = c + u * Mathf.Cos(t) + v * Mathf.Sin(t);
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }
    }
}
