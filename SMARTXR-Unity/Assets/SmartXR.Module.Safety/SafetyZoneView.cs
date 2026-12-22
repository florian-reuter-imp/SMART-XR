using System.Collections.Generic;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Safety
{
    /// <summary>
    /// Faerbt die Sicherheitszonen und hebt die hervor, die gerade besetzt
    /// sind.
    ///
    /// WARUM ZONEN UEBERHAUPT SICHTBAR SIND
    /// ------------------------------------
    /// In der Wirklichkeit sind sie es nicht. Ein Laserscanner zieht eine
    /// Grenze, die man nicht sieht -- und genau das ist der Grund, warum
    /// Menschen in Zellen ueberrascht werden.
    ///
    /// In einer Lehrszene ist die umgekehrte Entscheidung richtig: erst
    /// zeigen, damit man den Zusammenhang zwischen Grenze und Verhalten
    /// lernt, und dann ausblenden, um zu erleben, wie es ohne ist. Deshalb
    /// laesst sich die Anzeige umschalten und ist nicht einfach an.
    ///
    /// KEIN MATERIAL MITGELIEFERT
    /// --------------------------
    /// Die Farben entstehen zur Laufzeit ueber
    /// <see cref="VisualMaterial"/>, das den Shader passend zur Pipeline
    /// sucht. Ein mitgeliefertes URP-Material waere im Built-in-Projekt des
    /// Empfaengers magenta.
    /// </summary>
    [AddComponentMenu("SMART-XR/Sicherheitszonen anzeigen")]
    public class SafetyZoneView : MonoBehaviour
    {
        [Tooltip("The controller. Empty: looked up on this GameObject and then "
                 + "on the parents.")]
        public SafetyZoneController Controller;

        [Header("Colours")]
        public Color SlowColor = new Color(1f, 0.85f, 0.1f, 0.16f);
        public Color StopColor = new Color(1f, 0.25f, 0.15f, 0.16f);

        [Tooltip("The opacity is raised by this much while the zone is "
                 + "occupied. Without it you cannot see which zone is active.")]
        [Range(0f, 1f)] public float ActiveBoost = 0.25f;

        [Tooltip("Visible at start.")]
        public bool VisibleOnStart = true;

        private readonly List<SafetyZoneTrigger> _zones = new List<SafetyZoneTrigger>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material> _owned = new List<Material>();
        private bool _visible;

        /// <summary>Ob die Zonen zu sehen sind.</summary>
        public bool IsVisible => _visible;

        /// <summary>Wie oft umgeschaltet wurde -- die Uebung fragt das ab.</summary>
        public int ToggleCount { get; private set; }

        private void Awake()
        {
            if (Controller == null)
                Controller = GetComponent<SafetyZoneController>()
                             ?? GetComponentInParent<SafetyZoneController>();

            Collect();
            Apply(VisibleOnStart);
        }

        private void OnDestroy()
        {
            // Zur Laufzeit angelegte Materialien gehoeren mit weg; Unity
            // sammelt sie nicht selbst ein.
            foreach (Material m in _owned)
                if (m != null) Destroy(m);
            _owned.Clear();
        }

        /// <summary>Sucht die Zonen neu, etwa nach einem Szenenumbau.</summary>
        public void Collect()
        {
            _zones.Clear();
            _renderers.Clear();

            Transform wurzel = Controller != null ? Controller.transform : transform;

            foreach (SafetyZoneTrigger z in wurzel.GetComponentsInChildren<SafetyZoneTrigger>(true))
            {
                _zones.Add(z);

                Renderer r = z.GetComponent<Renderer>();
                if (r != null && NeedsMaterial(r))
                {
                    Material m = VisualMaterial.Translucent(BaseColor(z.Kind));
                    if (m != null)
                    {
                        m.name = "Safety zone (created at runtime)";
                        r.sharedMaterial = m;
                        _owned.Add(m);
                    }
                }

                _renderers.Add(r);
            }
        }

        public void Toggle()
        {
            ToggleCount++;
            Apply(!_visible);
        }

        public void SetVisible(bool visible)
        {
            if (visible == _visible) return;
            ToggleCount++;
            Apply(visible);
        }

        private void LateUpdate()
        {
            if (!_visible) return;

            for (int i = 0; i < _zones.Count; i++)
            {
                SafetyZoneTrigger z = _zones[i];
                Renderer r = i < _renderers.Count ? _renderers[i] : null;
                if (z == null || r == null || r.sharedMaterial == null) continue;

                Color c = BaseColor(z.Kind);
                if (z.Occupants > 0) c.a = Mathf.Clamp01(c.a + ActiveBoost);

                VisualMaterial.Tint(r.sharedMaterial, c);
            }
        }

        private Color BaseColor(SafetyZoneKind kind)
            => kind == SafetyZoneKind.Stop ? StopColor : SlowColor;

        private void Apply(bool visible)
        {
            _visible = visible;
            foreach (Renderer r in _renderers)
                if (r != null) r.enabled = visible;
        }

        /// <summary>
        /// Ob der Renderer ein eigenes Material braucht. Ein bereits
        /// zugewiesenes, nicht als Standard erkennbares Material bleibt
        /// unangetastet -- wer seine Zonen selbst gestaltet hat, soll das
        /// behalten.
        /// </summary>
        private static bool NeedsMaterial(Renderer r)
        {
            Material m = r.sharedMaterial;
            return m == null
                   || m.name.StartsWith("Default-")
                   || m.name.StartsWith("Lit");
        }
    }
}
