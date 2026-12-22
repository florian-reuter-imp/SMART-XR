using SmartXR.Kinematics;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Jacobian
{
    /// <summary>
    /// Stellt das Geschwindigkeitsellipsoid am Werkzeugpunkt dar.
    ///
    /// **Die lange Achse ist die schnelle Richtung** — umgekehrt zum
    /// Nachgiebigkeitsellipsoid des Steifigkeitsmoduls, wo sie die weiche
    /// ist. Warum das kein Widerspruch ist, steht in
    /// <see cref="VelocityEllipsoidShape"/>; es ist der Punkt, an dem
    /// Lernende am ehesten durcheinanderkommen, wenn beide Bilder in
    /// derselben Szene zu sehen sind.
    ///
    /// EINRICHTEN
    /// ----------
    /// Baustein neben ein <see cref="JacobianField"/> setzen und bei
    /// <see cref="Visual"/> ein Objekt eintragen, das skaliert werden darf —
    /// eine Unity-Kugel genuegt. Ohne Objekt zeichnet der Baustein nur die
    /// Hilfslinien im Editor.
    /// </summary>
    [ExecuteAlways]
    public class VelocityEllipsoidView : MonoBehaviour
    {
        [Tooltip("Source of the computation. Empty: looked up on this GameObject.")]
        public JacobianField Field;

        [Tooltip("Object scaled as the ellipsoid, typically a sphere.")]
        public GameObject Visual;

        [Header("Scale")]
        [Tooltip("Reference joint velocity in rad/s. The semi-axes are then "
                 + "velocities in m/s.")]
        public float JointRate = 1f;

        [Tooltip("Metres of display per m/s.")]
        public float Scale = 0.2f;

        [Tooltip("Lower bound of the semi-axes in metres, so that a lost "
                 + "direction does not flatten the ellipsoid into a disc.")]
        public float Floor = 1e-4f;

        [Header("Appearance")]
        [Tooltip("Diameter of the object at scale 1. The Unity sphere has 1.")]
        public float VisualDiameter = 1f;

        [Tooltip("Carry the ellipsoid along at the tool point.")]
        public bool FollowTcp = true;

        [Tooltip("Colour in the well-behaved case.")]
        public Color NormalColor = new Color(0.3f, 0.6f, 1f, 0.35f);

        [Tooltip("Colour when the posture counts as singular.")]
        public Color SingularColor = new Color(1f, 0.4f, 0.1f, 0.5f);

        [Tooltip("Give the display object a material of its own if it has none.")]
        public bool ProvideMaterial = true;

        // Dieselbe Achsenverfolgung wie im Steifigkeitsmodul. Dass beide sie
        // brauchen, war der Grund, sie ins Kinematikpaket zu holen.
        private readonly PrincipalAxisTracker _tracker = new PrincipalAxisTracker();
        private readonly float[] _radii = new float[3];
        private Material _ownMaterial;

        private void OnEnable()
        {
            if (Field == null) Field = GetComponent<JacobianField>();
            _tracker.Reset();
            if (ProvideMaterial) Dress();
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
            JacobianAnalysis a = Field.Latest;
            if (a == null) return;

            _tracker.Update(a.TranslationalDirections);
            for (int k = 0; k < 3; k++)
                _radii[k] = VelocityEllipsoidShape.SemiAxis(
                    a.TranslationalValues[_tracker.Order(k)], JointRate, Scale, Floor);

            Vector3 at = FollowTcp ? Field.TcpPose.position : transform.position;
            Place(at);
            if (_ownMaterial != null)
                VisualMaterial.Tint(_ownMaterial, Field.IsSingular ? SingularColor : NormalColor);
        }

        private void Place(Vector3 at)
        {
            if (Visual == null) return;

            var t = Visual.transform;
            t.position = at;
            t.rotation = _tracker.Rotation();

            Vector3 welt = new Vector3(_radii[0], _radii[1], _radii[2])
                           * (2f / Mathf.Max(VisualDiameter, 1e-6f));
            Vector3 eltern = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(welt.x / eltern.x, welt.y / eltern.y, welt.z / eltern.z);
        }

        private void Dress()
        {
            if (Visual == null) return;
            var r = Visual.GetComponent<Renderer>();
            if (r == null) return;
            if (r.sharedMaterial != null && r.sharedMaterial.shader != null
                && r.sharedMaterial.shader.name != "Hidden/InternalErrorShader")
                return;

            if (_ownMaterial == null) _ownMaterial = VisualMaterial.Translucent(NormalColor);
            if (_ownMaterial != null) r.sharedMaterial = _ownMaterial;
        }

        // ------------------------------------------------------------
        // Hilfslinien, nur im Editor sichtbar.

        private void OnDrawGizmos()
        {
            if (Field?.Latest == null) return;
            Vector3 c = FollowTcp ? Field.TcpPose.position : transform.position;

            Gizmos.color = Field.IsSingular ? SingularColor : NormalColor;
            for (int k = 0; k < 3; k++)
                Gizmos.DrawLine(c, c + _tracker.Axis(k) * _radii[k]);
            Ellipse(c, _tracker.Axis(0) * _radii[0], _tracker.Axis(1) * _radii[1]);
            Ellipse(c, _tracker.Axis(0) * _radii[0], _tracker.Axis(2) * _radii[2]);
            Ellipse(c, _tracker.Axis(1) * _radii[1], _tracker.Axis(2) * _radii[2]);

            // Verlorene Richtungen auffaellig zeigen: Das ist die Aussage, auf
            // die es in einer Singularitaet ankommt.
            Gizmos.color = SingularColor;
            foreach (Vector3 v in Field.Latest.LostTranslation(Field.SingularThreshold))
                Gizmos.DrawLine(c - v * 0.15f, c + v * 0.15f);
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
