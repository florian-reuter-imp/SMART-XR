using System;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Workspace
{
    /// <summary>
    /// Blendet die gebackene Huelle ein und aus.
    ///
    /// WAS HIER ZUSAMMENGEFASST WURDE
    /// ------------------------------
    /// Im Projekt lagen zwei Bauteile, die dasselbe taten:
    /// <c>WorkspaceToggle</c> mit einer Selbstsuche und
    /// <c>WorkspaceVisibilityToggle</c> ohne. Zwei Wege, dieselbe Huelle zu
    /// schalten, heissen in einer Szene mit beiden: Niemand weiss, welcher
    /// gerade zustaendig ist.
    ///
    /// Die Selbstsuche ist dabei absichtlich entfallen. Sie suchte den
    /// Roboter ueber „genau ein aktiver IkSolver in der Szene" und war damit
    /// zweifach unzuverlaessig: Bei zwei Robotern griff sie den falschen,
    /// und sie kettete das Modul an die Antriebsschicht, obwohl Ein- und
    /// Ausblenden davon nichts braucht.
    ///
    /// Wer die Huelle nach dem Erzeugen eines Roboters verbinden will, ruft
    /// <see cref="SetTarget"/> -- ausdruecklich und ohne Raten.
    /// </summary>
    [AddComponentMenu("SMART-XR/Arbeitsraumhuelle anzeigen")]
    public class WorkspaceHullView : MonoBehaviour
    {
        [Tooltip("The object with the hull. Empty: this GameObject.")]
        public GameObject Target;

        [Tooltip("Also switch the renderer.")]
        public bool ToggleRenderer = true;

        [Tooltip("Also switch the collider. Off if the hull should stay "
                 + "touchable while invisible.")]
        public bool ToggleCollider = true;

        [Tooltip("Visible at start.")]
        public bool VisibleOnStart = true;

        [Header("Material")]
        [Tooltip("Create a translucent material if the renderer has none. "
                 + "Off if a material of your own is assigned.")]
        public bool ProvideMaterial = true;

        [Tooltip("Colour including opacity in the alpha channel. A hull must "
                 + "be translucent; an opaque one hides exactly the robot "
                 + "whose boundary it is about.")]
        public Color HullColor = new Color(0.2f, 0.6f, 1f, 0.18f);

        /// <summary>Wird nach jedem Umschalten gemeldet, mit dem neuen Zustand.</summary>
        public event Action<bool> VisibilityChanged;

        private MeshRenderer _renderer;
        private MeshCollider _collider;
        private bool _visible;

        /// <summary>Ob die Huelle gerade zu sehen ist.</summary>
        public bool IsVisible => _visible;

        /// <summary>
        /// Wie oft umgeschaltet wurde -- die Kursanbindung fragt das ab, um zu
        /// wissen, ob jemand hingesehen hat.
        /// </summary>
        public int ToggleCount { get; private set; }

        private void Awake()
        {
            Bind();
            Apply(VisibleOnStart);
        }

        /// <summary>
        /// Verbindet die Huelle neu, etwa nachdem ein anderer Roboter
        /// erzeugt wurde.
        /// </summary>
        public void SetTarget(GameObject target)
        {
            Target = target;
            Bind();
            Apply(_visible);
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

        private void Bind()
        {
            GameObject root = Target != null ? Target : gameObject;
            _renderer = root.GetComponentInChildren<MeshRenderer>(true);
            _collider = root.GetComponentInChildren<MeshCollider>(true);

            if (_renderer == null && _collider == null)
            {
                Debug.LogWarning(
                    $"[{nameof(WorkspaceHullView)}] Neither MeshRenderer nor "
                    + $"MeshCollider under {root.name}. There is nothing to switch.",
                    this);
                return;
            }

            if (ProvideMaterial) EnsureMaterial();
        }

        /// <summary>
        /// Besorgt ein durchscheinendes Material, wenn keines zugewiesen ist.
        ///
        /// WARUM NICHT EINFACH EINES MITLIEFERN
        /// ------------------------------------
        /// Ein Material verweist auf einen Shader, und der kommt je nach
        /// Renderpipeline aus einem anderen Paket. Ein mitgeliefertes
        /// URP-Material macht das Modul von URP abhaengig -- im
        /// Built-in-Projekt des Empfaengers waere die Huelle magenta, und er
        /// wuesste nicht warum.
        ///
        /// Die Suche steckt in
        /// <see cref="VisualMaterial"/> im Kinematikpaket. Die Klasse hiess
        /// bis zum 20.10. VisualMaterial -- bis mit dieser Huelle ein
        /// dritter Nutzer ohne Ellipsoid dazukam und mit VectorDrawer ein
        /// vierter, der ein deckendes Material braucht.
        /// </summary>
        private void EnsureMaterial()
        {
            if (_renderer == null) return;

            // Unitys Standardmaterial heisst in jeder Pipeline anders, hat
            // aber nie einen Alphakanal unter 1. Nur ein fehlendes oder ein
            // als Standard erkanntes Material wird ersetzt -- ein eigenes
            // bleibt unangetastet.
            Material current = _renderer.sharedMaterial;
            bool needsOne = current == null
                            || current.name.StartsWith("Default-")
                            || current.name.StartsWith("Lit")
                            || current.name == "Default-Material";

            if (!needsOne) return;

            Material created = VisualMaterial.Translucent(HullColor);
            if (created == null)
            {
                Debug.LogWarning(
                    $"[{nameof(WorkspaceHullView)}] No translucent shader "
                    + "found. Then the project lacks more than this module.", this);
                return;
            }

            created.name = "Workspace hull (created at runtime)";
            _renderer.sharedMaterial = created;
        }

        private void Apply(bool visible)
        {
            _visible = visible;
            if (ToggleRenderer && _renderer != null) _renderer.enabled = visible;
            if (ToggleCollider && _collider != null) _collider.enabled = visible;
            VisibilityChanged?.Invoke(visible);
        }
    }
}
