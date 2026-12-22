using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace SmartXR.Blocks.Xri
{
    /// <summary>
    /// Der globale Eingabefilter der Bausteine: haengt an jedem
    /// <see cref="XRInteractionManager"/> als Hover- und Select-Filter und
    /// laesst ein Interactable unter einem <see cref="FeatureBlock"/> nur zu,
    /// wenn der Baustein aktiv ist und, falls er eine Hand beansprucht, diese
    /// Hand haelt.
    ///
    /// WARUM AM MANAGER
    /// ----------------
    /// Weil dann kein Interactable angefasst werden muss: auch nicht die, die
    /// andere zur Laufzeit anlegen (der Griff von TcpTargetGrab, die
    /// Wegpunkte des ROS-Standes). XRI prueft die Filter auch fuer bestehende
    /// Auswahl (<c>ClearInteractorSelection</c>): Wird ein Baustein inaktiv
    /// oder verliert er die Hand, laesst die Hand los. Das ist gewollt; wer
    /// uebernimmt, bekommt die Hand frei.
    ///
    /// Interactables ohne Baustein und alles unter
    /// <see cref="BlockInputExempt"/> bleiben unberuehrt.
    /// </summary>
    public sealed class BlockInteractionFilter : IXRHoverFilter, IXRSelectFilter
    {
        /// <summary>Der eine Filter, der an allen Managern haengt.</summary>
        public static readonly BlockInteractionFilter Instance = new BlockInteractionFilter();

        private BlockInteractionFilter() { }

        public bool canProcess => true;

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
            => Allowed(interactor, interactable);

        /// <summary>
        /// Wie <see cref="Allowed"/>, mit einer Ausnahme: Greift eine Hand
        /// (Auswahl gedrueckt) nach einem Interactable, dessen Baustein diese
        /// Hand beansprucht, aber nicht haelt, gilt das als Anfassen
        /// (<see cref="ResourceArbiter.Touch"/>). Unter der Vorgabe
        /// "zuletzt gewinnt" bekommt der Baustein die Hand damit, und der
        /// Griff gelingt; unter einer Prioritaetspolitik nur, wenn sie es
        /// zulaesst.
        /// </summary>
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            if (Allowed(interactor, interactable)) return true;
            if (interactor == null || !interactor.isSelectActive || interactable == null) return false;
            FeatureBlock block = BlockOf(interactable, interactable.transform);
            ResourceKey? hand = HandOf(interactor);
            if (block == null || !block.IsActive || !hand.HasValue || !block.HasNeed(hand.Value)) return false;
            ResourceArbiter.Touch(block.Owner);
            return Allowed(interactor, interactable);
        }

        /// <summary>Die Hand eines Interaktors als Ressource, oder null ohne Hand.</summary>
        public static ResourceKey? HandOf(IXRInteractor interactor)
        {
            if (interactor == null) return null;
            switch (interactor.handedness)
            {
                case InteractorHandedness.Left: return ResourceKey.HandLeft;
                case InteractorHandedness.Right: return ResourceKey.HandRight;
                default: return null;
            }
        }

        /// <summary>Ob dieser Interaktor dieses Interactable gerade benutzen darf.</summary>
        public static bool Allowed(IXRInteractor interactor, IXRInteractable interactable)
        {
            if (interactable == null) return true;
            Transform t = interactable.transform;
            if (t == null) return true;
            FeatureBlock block = BlockOf(interactable, t);
            if (block == null) return true;
            if (t.GetComponentInParent<BlockInputExempt>(true) != null) return true;
            if (!block.isActiveAndEnabled) return true;
            if (!block.IsActive) return false;
            ResourceKey? hand = HandOf(interactor);
            if (hand.HasValue && block.HasNeed(hand.Value)) return block.Holds(hand.Value);
            return true;
        }

        // XRGrabInteractable haengt das Gegriffene in Grab() aus seiner
        // Hierarchie (unparentTransformOnGrab) und erst beim Loslassen zurueck.
        // Waehrend es gehalten wird, liegt es also unter keinem Baustein mehr.
        // Damit der Filter es trotzdem loslassen laesst, merkt er sich den
        // Baustein, unter dem er das Interactable zuletzt gesehen hat.
        private static readonly Dictionary<IXRInteractable, FeatureBlock> zuletzt =
            new Dictionary<IXRInteractable, FeatureBlock>();

        private static FeatureBlock BlockOf(IXRInteractable interactable, Transform t)
        {
            FeatureBlock b = FeatureBlock.Of(t);
            if (b != null)
            {
                zuletzt[interactable] = b;
                return b;
            }
            if (zuletzt.TryGetValue(interactable, out FeatureBlock alt))
            {
                if (alt != null && interactable is IXRSelectInteractable s && s.isSelected) return alt;
                zuletzt.Remove(interactable);
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Einhaengen

        private static readonly HashSet<XRInteractionManager> eingehaengt = new HashSet<XRInteractionManager>();

        /// <summary>
        /// Haengt den Filter an alle Manager der geladenen Szenen, an die er
        /// noch nicht haengt. Laeuft von selbst nach jedem Szenenladen und
        /// danach einmal je Sekunde (ein Rig, das spaeter kommt).
        /// </summary>
        public static int Install()
        {
            eingehaengt.RemoveWhere(m => m == null);
            if (zuletzt.Count > 0)
            {
                var weg = new List<IXRInteractable>();
                foreach (KeyValuePair<IXRInteractable, FeatureBlock> kv in zuletzt)
                    if (kv.Key as Object == null || kv.Value == null) weg.Add(kv.Key);
                foreach (IXRInteractable k in weg) zuletzt.Remove(k);
            }
            int neu = 0;
            foreach (XRInteractionManager m in Object.FindObjectsByType<XRInteractionManager>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!eingehaengt.Add(m)) continue;
                m.hoverFilters.Add(Instance);
                m.selectFilters.Add(Instance);
                neu++;
            }
            return neu;
        }

        /// <summary>Ob der Filter an diesem Manager haengt.</summary>
        public static bool IsInstalled(XRInteractionManager manager) => manager != null && eingehaengt.Contains(manager);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zuruecksetzen()
        {
            eingehaengt.Clear();
            zuletzt.Clear();
            SceneManager.sceneLoaded -= Geladen;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Starten()
        {
            SceneManager.sceneLoaded -= Geladen;
            SceneManager.sceneLoaded += Geladen;
            var go = new GameObject("SMART-XR Block Input Filter") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<BlockFilterHost>();
            Install();
        }

        private static void Geladen(Scene s, LoadSceneMode m) => Install();
    }

    /// <summary>Haengt den Filter einmal je Sekunde an neue Manager.</summary>
    [AddComponentMenu("")]
    internal sealed class BlockFilterHost : MonoBehaviour
    {
        private float naechstes;

        private void Update()
        {
            if (Time.unscaledTime < naechstes) return;
            naechstes = Time.unscaledTime + 1f;
            BlockInteractionFilter.Install();
        }
    }
}
