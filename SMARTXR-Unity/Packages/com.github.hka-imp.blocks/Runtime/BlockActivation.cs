using System;
using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Sagt, ob ein Baustein aktiv sein <b>will</b>. Ob er die geteilten
    /// Dinge benutzen <b>darf</b>, entscheidet der Vermittler; die beiden
    /// Fragen sind getrennt (Bausteine-Konzept C.1).
    ///
    /// Genau eine je Baustein, auf demselben Objekt wie der
    /// <see cref="FeatureBlock"/>. Fehlt sie, gilt "immer an". Wer sie
    /// loescht, verliert nur die Aktivierung, nicht den Konfliktschutz: Der
    /// sitzt im Vermittler.
    /// </summary>
    public abstract class BlockActivation : MonoBehaviour
    {
        /// <summary>Ob der Baustein jetzt aktiv sein will.</summary>
        public abstract bool Wanted { get; }

        /// <summary>Gerufen, wenn sich <see cref="Wanted"/> geaendert haben kann.</summary>
        public event Action<BlockActivation> WantedChanged;

        /// <summary>Gerufen, wenn die Aktivierung zerstoert wird. Der Baustein gilt danach als "immer an".</summary>
        public event Action<BlockActivation> Removed;

        protected void RaiseChanged()
        {
            if (WantedChanged == null) return;
            try { WantedChanged(this); }
            catch (Exception ex) { Debug.LogException(ex); }
        }

        protected virtual void OnEnable() => RaiseChanged();

        protected virtual void OnDisable() => RaiseChanged();

        /// <summary>Wird gerade zerstoert. Der Baustein sucht dann nicht mehr nach ihr.</summary>
        public bool IsRemoved { get; private set; }

        protected virtual void OnDestroy()
        {
            IsRemoved = true;
            Action<BlockActivation> r = Removed;
            Removed = null;
            WantedChanged = null;
            r?.Invoke(this);
        }
    }

    /// <summary>
    /// Wer der Betrachter ist, fuer Aktivierungen nach Abstand oder Zone.
    /// Vorgabe: die Hauptkamera. Eine Schau oder ein Rig kann einen eigenen
    /// Lieferanten setzen (die Schau setzt <c>ShowcaseRig.Viewer</c>).
    /// </summary>
    public static class BlockViewer
    {
        /// <summary>Liefert den Betrachter. null: die Hauptkamera.</summary>
        public static Func<Transform> Provider;

        /// <summary>Der Betrachter, oder null, wenn es keinen gibt.</summary>
        public static Transform Current
        {
            get
            {
                if (Provider != null)
                {
                    Transform t = Provider();
                    if (t != null) return t;
                }
                Camera c = Camera.main;
                return c != null ? c.transform : null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Provider = null;
    }
}
