using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Die Wurzel eines Bausteins: ein Feature samt Inhalt, Aktivierung und
    /// Anspruechen, das man in eine fremde Szene zieht und das dort laeuft.
    ///
    /// ABLAUF
    /// ------
    /// Die Aktivierung (<see cref="BlockActivation"/> auf demselben Objekt,
    /// fehlt sie: immer an) sagt, ob der Baustein aktiv sein will. Will er,
    /// stellt er seine Ansprueche (<see cref="Needs"/>) beim Vermittler. Sind
    /// alle Pflichtansprueche erteilt, wird er <see cref="BlockState.Active"/>
    /// (fehlt ein optionaler: <see cref="BlockState.Degraded"/>) und ruft
    /// <see cref="IBlockContent.OnBlockActivated"/> an seinem Inhalt. Fehlt
    /// ein Pflichtanspruch, wartet er (<see cref="BlockState.Waiting"/>) und
    /// sagt in <see cref="BusyText"/>, auf wen.
    ///
    /// INAKTIV HEISST WIRKLICH INAKTIV
    /// -------------------------------
    /// Nicht SetActive: Articulation-Hierarchien ueberstehen das nicht (siehe
    /// ShowcaseStation.Zeigen). Stattdessen sperrt der Baustein die Eingabe
    /// unter <see cref="InputRoot"/>: Collider aus (Griffe, Trigger,
    /// Strahlziele), Canvas-Gruppen nicht bedienbar. Ausgenommen sind Collider
    /// an Articulation-Gliedern und an nicht kinematischen Koerpern (sie
    /// gehoeren der Physik), Aktivierungs-Zonen und alles unter
    /// <see cref="BlockInputExempt"/>. Ob der Inhalt sichtbar bleibt,
    /// entscheidet der Inhalt. XR-Interactables sperrt zusaetzlich der
    /// globale Filter (Assembly SmartXR.Blocks.Xri).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Blocks/Feature block")]
    public sealed class FeatureBlock : MonoBehaviour, IResourceOwner
    {
        [Tooltip("Unique in the scene. Empty: name and instance id.")]
        [SerializeField] private string blockId = "";

        [Tooltip("Shown in \"in use by X\". Empty: the object name.")]
        [SerializeField] private string displayName = "";

        [Tooltip("What the block needs while active.")]
        public List<ResourceRequest> Needs = new List<ResourceRequest>();

        [Tooltip("While inactive or waiting, switch off colliders and lock canvases under the input root.")]
        public bool LockInputWhenInactive = true;

        [Tooltip("Where input is locked. Empty: this object.")]
        public Transform InputRoot;

        [Tooltip("Robots in this block get a grab handle on their tool point automatically (TcpTargetGrab).")]
        public bool AutoGrabRobots = true;

        [Tooltip("Teaching content chapter for this block, relative to Assets or StreamingAssets. Optional.")]
        public string Chapter = "";

        /// <summary>
        /// In wessen Namen die Ansprueche gestellt werden. null: der Baustein
        /// selbst. Die Schau setzt hier ihren Stand ein, damit ihre Politik
        /// ihn erkennt.
        /// </summary>
        public IResourceOwner ClaimsAs { get; set; }

        public IResourceOwner Owner => ClaimsAs ?? this;

        public BlockState State { get; private set; } = BlockState.Inactive;

        /// <summary>Aktiv oder eingeschraenkt aktiv: Der Inhalt laeuft.</summary>
        public bool IsActive => State == BlockState.Active || State == BlockState.Degraded;

        /// <summary>Ob die Eingabe unter <see cref="InputRoot"/> gerade gesperrt ist.</summary>
        public bool InputLocked => gesperrt;

        /// <summary>Neuer Zustand und der vorige.</summary>
        public event Action<FeatureBlock, BlockState> StateChanged;

        /// <summary>Irgendein Baustein hat seinen Zustand geaendert. Fuer den Eingabefilter.</summary>
        public static event Action<FeatureBlock> AnyStateChanged;

        public string OwnerId => string.IsNullOrEmpty(blockId) ? name + "#" + GetInstanceID() : blockId;

        public string DisplayName
        {
            get => string.IsNullOrEmpty(displayName) ? name : displayName;
            set => displayName = value;
        }

        /// <summary>Der naechste Baustein ueber (oder an) diesem Transform, oder null.</summary>
        public static FeatureBlock Of(Transform t) => t != null ? t.GetComponentInParent<FeatureBlock>(true) : null;

        private static readonly List<FeatureBlock> alle = new List<FeatureBlock>();

        /// <summary>Alle eingeschalteten Bausteine.</summary>
        public static IReadOnlyList<FeatureBlock> All => alle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            alle.Clear();
            AnyStateChanged = null;
        }

        // ------------------------------------------------------------------
        // Aktivierung

        private BlockActivation aktivierung;
        private bool laeuft;
        private bool zerstoert;
        private int suchtakt;

        /// <summary>Die Aktivierung, oder null (dann immer an).</summary>
        public BlockActivation Activation
        {
            get
            {
                if (aktivierung == null || aktivierung.IsRemoved) Verbinden(Suchen());
                return aktivierung;
            }
        }

        /// <summary>Ob der Baustein aktiv sein will.</summary>
        public bool Wanted
        {
            get
            {
                if (!Lebt) return false;
                BlockActivation a = Activation;
                return a == null || a.Wanted;
            }
        }

        private bool Lebt => !zerstoert && (Application.isPlaying ? laeuft : enabled && gameObject.activeInHierarchy);

        private BlockActivation Suchen()
        {
            BlockActivation gefunden = null;
            int zahl = 0;
            foreach (BlockActivation a in GetComponents<BlockActivation>())
            {
                if (a == null || a.IsRemoved) continue;
                zahl++;
                if (gefunden == null) gefunden = a;
            }
            if (zahl > 1)
                Debug.LogWarning($"[FeatureBlock] '{DisplayName}' has {zahl} activations; only "
                                 + $"'{gefunden.GetType().Name}' counts.", this);
            return gefunden;
        }

        private void Verbinden(BlockActivation a)
        {
            if (a == aktivierung) return;
            if (aktivierung != null)
            {
                aktivierung.WantedChanged -= Geaendert;
                aktivierung.Removed -= Entfernt;
            }
            aktivierung = a;
            if (aktivierung != null)
            {
                aktivierung.WantedChanged += Geaendert;
                aktivierung.Removed += Entfernt;
            }
        }

        private void Geaendert(BlockActivation _) => Refresh();

        private void Entfernt(BlockActivation a)
        {
            if (a == aktivierung) Verbinden(null);
            Refresh();
        }

        private void OnEnable()
        {
            laeuft = true;
            if (!alle.Contains(this)) alle.Add(this);
            Verbinden(Suchen());
            Refresh();
        }

        private void OnDisable()
        {
            laeuft = false;
            alle.Remove(this);
            Refresh();
            Entsperren();
        }

        private void OnDestroy()
        {
            zerstoert = true;
            alle.Remove(this);
            Verbinden(null);
            Refresh();
            Entsperren();
        }

        private void Update()
        {
            // Eine spaeter angehaengte Aktivierung bemerken, ohne je Bild zu suchen.
            if ((aktivierung == null || aktivierung.IsRemoved) && ++suchtakt >= 30)
            {
                suchtakt = 0;
                BlockActivation a = Suchen();
                if (a != null) { Verbinden(a); Refresh(); }
            }
        }

        private void LateUpdate()
        {
            if (gesperrt) Sperren();
        }

        // ------------------------------------------------------------------
        // Ansprueche und Zustand

        private readonly Dictionary<ResourceKey, Claim> ansprueche = new Dictionary<ResourceKey, Claim>();
        private bool entscheidet;
        private bool nochmal;

        /// <summary>
        /// Prueft Aktivierung und Ansprueche neu und setzt den Zustand. Laeuft
        /// von selbst bei jeder Aenderung; Tests im Edit Mode rufen es direkt.
        /// </summary>
        public void Refresh()
        {
            if (entscheidet) { nochmal = true; return; }
            entscheidet = true;
            try
            {
                int schutz = 0;
                do
                {
                    nochmal = false;
                    Entscheiden();
                }
                while (nochmal && ++schutz < 20);
            }
            finally
            {
                entscheidet = false;
            }
        }

        private void Entscheiden()
        {
            if (!Wanted)
            {
                // Erst erfaehrt der Inhalt, dass er nicht mehr laeuft, dann
                // gehen die Ressourcen weg.
                Setzen(BlockState.Inactive);
                AllesFreigeben();
                return;
            }

            // Ansprueche, die nicht mehr verlangt sind, freigeben.
            var verlangt = new HashSet<ResourceKey>();
            foreach (ResourceRequest r in Needs) verlangt.Add(r.Key);
            var weg = new List<ResourceKey>();
            foreach (KeyValuePair<ResourceKey, Claim> kv in ansprueche)
                if (!verlangt.Contains(kv.Key)) weg.Add(kv.Key);
            foreach (ResourceKey k in weg) Freigeben(k);

            bool pflicht = true;
            bool alles = true;
            foreach (ResourceRequest r in Needs)
            {
                ResourceKey k = r.Key;
                if (!ansprueche.TryGetValue(k, out Claim c) || c.State == ClaimState.Released)
                {
                    c = ResourceArbiter.Request(Owner, k, r.Priority, r.Amount < 1 ? 1 : r.Amount);
                    if (c.State == ClaimState.Released) continue; // waehrend des Anspruchs freigegeben
                    ansprueche[k] = c;
                    c.Granted += Erteilt;
                    c.Revoked += Entzogen;
                    c.Released += Freigegeben;
                    if (c.IsGranted) Melden(x => x.OnResourceGranted(this, k));
                }
                if (c.IsGranted) continue;
                alles = false;
                if (!r.Optional) pflicht = false;
            }

            Setzen(!pflicht ? BlockState.Waiting : alles ? BlockState.Active : BlockState.Degraded);
        }

        private void Erteilt(Claim c)
        {
            Melden(x => x.OnResourceGranted(this, c.Key));
            Refresh();
        }

        private void Entzogen(Claim c)
        {
            Melden(x => x.OnResourceRevoked(this, c.Key));
            Refresh();
        }

        private void Freigegeben(Claim c)
        {
            // Von aussen freigegeben (etwa ReleaseAll): vergessen und neu entscheiden.
            if (ansprueche.TryGetValue(c.Key, out Claim mein) && mein == c)
            {
                Abmelden(c);
                ansprueche.Remove(c.Key);
            }
            Refresh();
        }

        private void Abmelden(Claim c)
        {
            c.Granted -= Erteilt;
            c.Revoked -= Entzogen;
            c.Released -= Freigegeben;
        }

        private void Freigeben(ResourceKey k)
        {
            if (!ansprueche.TryGetValue(k, out Claim c)) return;
            ansprueche.Remove(k);
            Abmelden(c);
            bool hatte = c.IsGranted;
            c.Release();
            if (hatte) Melden(x => x.OnResourceRevoked(this, k));
        }

        private void AllesFreigeben()
        {
            if (ansprueche.Count == 0) return;
            foreach (ResourceKey k in new List<ResourceKey>(ansprueche.Keys)) Freigeben(k);
        }

        private void Setzen(BlockState neu)
        {
            BlockState alt = State;
            if (neu == alt)
            {
                SperreAnwenden();
                return;
            }
            State = neu;
            bool warAktiv = alt == BlockState.Active || alt == BlockState.Degraded;
            bool istAktiv = IsActive;

            if (istAktiv && !warAktiv)
            {
                SperreAnwenden();
                Melden(x => x.OnBlockActivated(this));
            }
            else if (!istAktiv && warAktiv)
            {
                Melden(x => x.OnBlockDeactivated(this));
                SperreAnwenden();
            }
            else SperreAnwenden();

            try { StateChanged?.Invoke(this, alt); }
            catch (Exception ex) { Debug.LogException(ex, this); }
            try { AnyStateChanged?.Invoke(this); }
            catch (Exception ex) { Debug.LogException(ex, this); }
        }

        private readonly List<IBlockContent> inhalt = new List<IBlockContent>();

        private void Melden(Action<IBlockContent> was)
        {
            if (this == null) return;
            inhalt.Clear();
            GetComponentsInChildren(true, inhalt);
            foreach (IBlockContent c in inhalt.ToArray())
            {
                if (c is Component k && (k == null || Of(k.transform) != this)) continue;
                try { was(c); }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }
        }

        /// <summary>Haengt einen Anspruch an und entscheidet neu.</summary>
        public void AddNeed(ResourceRequest r)
        {
            for (int i = 0; i < Needs.Count; i++)
                if (Needs[i].Key == r.Key) { Needs[i] = r; Refresh(); return; }
            Needs.Add(r);
            Refresh();
        }

        /// <summary>Nimmt einen Anspruch weg und gibt ihn frei.</summary>
        public void RemoveNeed(ResourceKey key)
        {
            Needs.RemoveAll(r => r.Key == key);
            Refresh();
        }

        /// <summary>Ob der Baustein diese Ressource gerade haelt.</summary>
        public bool Holds(ResourceKey key)
            => ansprueche.TryGetValue(key, out Claim c) && c.IsGranted;

        /// <summary>Ob unter den Anspruechen dieser Schluessel steht.</summary>
        public bool HasNeed(ResourceKey key)
        {
            foreach (ResourceRequest r in Needs) if (r.Key == key) return true;
            return false;
        }

        /// <summary>Knopf "Take over": jeden wartenden Anspruch ueber alle Halter stellen.</summary>
        public void TakeOver()
        {
            foreach (ResourceRequest r in Needs)
                if (ansprueche.TryGetValue(r.Key, out Claim c) && c.IsWaiting)
                    ResourceArbiter.TakeOver(Owner, r.Key, r.Amount < 1 ? 1 : r.Amount);
            Refresh();
        }

        /// <summary>"Hand in use by X", oder leer, wenn nichts wartet.</summary>
        public string BusyText
        {
            get
            {
                foreach (ResourceRequest r in Needs)
                {
                    if (!ansprueche.TryGetValue(r.Key, out Claim c) || !c.IsWaiting) continue;
                    IResourceOwner wer = ResourceArbiter.OwnerOf(r.Key);
                    string was = Label(r.Key);
                    return wer != null ? $"{was} in use by {wer.DisplayName}" : $"Waiting for {was}";
                }
                return "";
            }
        }

        /// <summary>Lesbarer Name einer Ressource.</summary>
        public static string Label(ResourceKey k)
        {
            switch (k.Kind)
            {
                case "ros.arm": return "ROS arm";
                case "input.hand": return string.IsNullOrEmpty(k.Qualifier) ? "Hand" : char.ToUpperInvariant(k.Qualifier[0]) + k.Qualifier.Substring(1) + " hand";
                case "render.layers": return "Composition layers";
                case "setting": return "Setting " + k.Qualifier;
                default: return k.ToString();
            }
        }

        // ------------------------------------------------------------------
        // Eingabesperre

        private bool gesperrt;
        private int gezaehlt = -1;
        private readonly List<Collider> aus = new List<Collider>();
        private readonly List<CanvasGroup> gruppen = new List<CanvasGroup>();
        private readonly List<bool> gruppenBedienbar = new List<bool>();
        private readonly List<bool> gruppenStrahl = new List<bool>();
        private readonly List<Collider> colliderPuffer = new List<Collider>();
        private readonly List<Canvas> canvasPuffer = new List<Canvas>();

        private Transform Wurzel => InputRoot != null ? InputRoot : transform;

        private bool SollGesperrt => LockInputWhenInactive && Lebt && !IsActive;

        private void SperreAnwenden()
        {
            if (SollGesperrt) Sperren();
            else Entsperren();
        }

        private void Sperren()
        {
            Transform w = Wurzel;
            if (w == null) return;
            int zahl = w.hierarchyCount;
            if (gesperrt && zahl == gezaehlt) return;
            gesperrt = true;
            gezaehlt = zahl;

            w.GetComponentsInChildren(true, colliderPuffer);
            foreach (Collider c in colliderPuffer)
            {
                if (c == null || !c.enabled || aus.Contains(c)) continue;
                if (!Gehoert(c.transform)) continue;
                if (c.attachedArticulationBody != null) continue;
                Rigidbody rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic) continue;
                if (c.GetComponent<BlockActivation>() != null) continue;
                c.enabled = false;
                aus.Add(c);
            }

            w.GetComponentsInChildren(true, canvasPuffer);
            foreach (Canvas cv in canvasPuffer)
            {
                if (cv == null || !Gehoert(cv.transform)) continue;
                CanvasGroup g = cv.GetComponent<CanvasGroup>();
                if (g == null) g = cv.gameObject.AddComponent<CanvasGroup>();
                if (gruppen.Contains(g)) continue;
                gruppen.Add(g);
                gruppenBedienbar.Add(g.interactable);
                gruppenStrahl.Add(g.blocksRaycasts);
                g.interactable = false;
                g.blocksRaycasts = false;
            }

            // Ausgenommenes unter einer gesperrten Canvas bekommt eine eigene
            // Gruppe, die die Sperre darueber nicht erbt.
            foreach (BlockInputExempt e in w.GetComponentsInChildren<BlockInputExempt>(true))
            {
                if (e.GetComponentInParent<Canvas>(true) == null) continue;
                CanvasGroup g = e.GetComponent<CanvasGroup>();
                if (g == null) g = e.gameObject.AddComponent<CanvasGroup>();
                g.ignoreParentGroups = true;
            }
        }

        // Gehoert zu diesem Baustein und nicht zu einem verschachtelten, und
        // liegt nicht unter einer Ausnahme.
        private bool Gehoert(Transform t)
            => Of(t) == this && t.GetComponentInParent<BlockInputExempt>(true) == null;

        private void Entsperren()
        {
            if (!gesperrt) return;
            gesperrt = false;
            gezaehlt = -1;
            foreach (Collider c in aus)
                if (c != null) c.enabled = true;
            aus.Clear();
            for (int i = 0; i < gruppen.Count; i++)
            {
                if (gruppen[i] == null) continue;
                gruppen[i].interactable = gruppenBedienbar[i];
                gruppen[i].blocksRaycasts = gruppenStrahl[i];
            }
            gruppen.Clear();
            gruppenBedienbar.Clear();
            gruppenStrahl.Clear();
        }
    }
}
