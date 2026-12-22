using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SmartXR.Blocks
{
    /// <summary>
    /// Der zentrale Vermittler fuer geteilte Ressourcen: Anspruch, Erteilung,
    /// Entzug, Freigabe.
    ///
    /// WOZU
    /// ----
    /// Zwei Bausteine in einer Szene streiten sonst still um dasselbe: um
    /// einen ROS-Arm, um eine Hand, um die Ebenen des Compositors. Hier stellt
    /// jeder seinen Anspruch, eine austauschbare Politik
    /// (<see cref="Policy"/>) entscheidet, und wer warten muss, weiss, auf
    /// wen (<see cref="OwnerOf"/>). "Belegt von X" wird sichtbar statt eines
    /// stillen Konflikts.
    ///
    /// ABLAUF
    /// ------
    /// Je Schluessel eine Kapazitaet (Vorgabe 1, also exklusiv). Ein
    /// wartender Anspruch bekommt die Ressource, wenn genug frei ist, oder
    /// wenn die Politik ihm erlaubt, erteilte zu verdraengen. Entzogene
    /// Ansprueche bleiben stehen und kommen wieder an die Reihe, sobald die
    /// Ressource frei wird. Ist fuer den Schluessel eine
    /// <see cref="IResourceHandover"/> angemeldet, laeuft zwischen Entzug und
    /// Erteilung deren Release und Acquire, jeweils hoechstens bis zur
    /// Zeitgrenze.
    ///
    /// SELBST ANGELEGT
    /// ---------------
    /// Die Klasse ist eine statische Fassade. Der Host, der die Zeitgrenzen
    /// prueft (<see cref="ArbiterHost"/>), entsteht beim ersten Anspruch, und
    /// alles wird in <c>SubsystemRegistration</c> zurueckgesetzt, wie die
    /// uebrigen statischen Klassen des Projekts: Auch ohne Domain Reload
    /// beginnt jeder Play-Start leer.
    ///
    /// Prozesslokal: Ein zweites Geraet am selben ROS-Container sieht diesen
    /// Vermittler nicht. Mehrbenutzerbetrieb ist ausdruecklich nicht Ziel.
    /// </summary>
    public static class ResourceArbiter
    {
        private sealed class Entry
        {
            public ResourceKey Key;
            public int Capacity = 1;
            public readonly List<Claim> Claims = new List<Claim>();
            public IResourceHandover Handover;
            public Transition Running;
            public readonly List<IResourceOwner> ReleaseQueue = new List<IResourceOwner>();
            public IResourceOwner LastOwner;
        }

        private sealed class Transition
        {
            public Entry Entry;
            public bool Acquire;
            public Claim Claim;            // nur Acquire
            public int Outstanding;        // nur Release
            public float Deadline;
            public bool Done;
        }

        private static readonly Dictionary<ResourceKey, Entry> Entries = new Dictionary<ResourceKey, Entry>();
        private static readonly List<ResourceKey> Dirty = new List<ResourceKey>();
        private static long sequence;
        private static IArbiterPolicy policy;
        private static ArbiterHost host;
        private static bool evaluating;

        /// <summary>Uhr fuer die Zeitgrenzen, in Sekunden. Fuer Tests austauschbar.</summary>
        public static Func<float> Clock = DefaultClock;

        private static float DefaultClock() => Time.realtimeSinceStartup;

        /// <summary>
        /// Wer gerade entscheidet. Vorgabe <see cref="LastClaimWins"/>. Ein
        /// Wechsel prueft alle Ressourcen neu.
        /// </summary>
        public static IArbiterPolicy Policy
        {
            get => policy ?? (policy = new LastClaimWins());
            set
            {
                policy = value ?? new LastClaimWins();
                Reevaluate();
            }
        }

        /// <summary>
        /// Der erste Halter eines Schluessels hat gewechselt: (Schluessel,
        /// alter, neuer). Auch Wechsel auf und von null werden gemeldet.
        /// </summary>
        public static event Action<ResourceKey, IResourceOwner, IResourceOwner> OwnerChanged;

        /// <summary>Ob der Host schon angelegt ist.</summary>
        public static bool HasHost => host != null;

        // ------------------------------------------------------------------
        // Ansprueche

        /// <summary>
        /// Stellt einen Anspruch oder frischt einen bestehenden auf. Je
        /// Besitzer und Schluessel gibt es hoechstens einen; ein zweiter Aufruf
        /// macht ihn zum juengsten und uebernimmt Prioritaet und Menge.
        /// </summary>
        public static Claim Request(IResourceOwner owner, ResourceKey key, int priority = 0, int amount = 1)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            EnsureHost();
            Entry e = Get(key);

            Claim c = Find(e, owner);
            if (c == null)
            {
                c = new Claim(key, owner, priority, amount, ++sequence);
                e.Claims.Add(c);
                if (c.Amount > e.Capacity)
                    Debug.LogWarning($"[ResourceArbiter] {owner.DisplayName} asks for {c.Amount} of {key}, "
                                     + $"capacity is {e.Capacity}. The claim waits.");
            }
            else
            {
                c.Priority = priority;
                c.Amount = amount < 1 ? 1 : amount;
                c.Sequence = ++sequence;
            }

            MarkDirty(key);
            Flush();
            return c;
        }

        /// <summary>
        /// Uebernehmen: Anspruch mit einer Prioritaet ueber allen Haltern.
        /// Fuer den Knopf "Take over" neben "in use by X".
        /// </summary>
        public static Claim TakeOver(IResourceOwner owner, ResourceKey key, int amount = 1)
        {
            int prio = 0;
            if (Entries.TryGetValue(key, out Entry e))
                foreach (Claim c in e.Claims)
                    if (c.Owner != owner && (c.IsGranted || c == e.Running?.Claim))
                        prio = Math.Max(prio, c.Priority + 1);
            return Request(owner, key, prio, amount);
        }

        /// <summary>Gibt einen Anspruch endgueltig frei.</summary>
        public static void Release(Claim claim)
        {
            if (claim == null || claim.State == ClaimState.Released) return;
            if (!Entries.TryGetValue(claim.Key, out Entry e)) { claim.State = ClaimState.Released; return; }

            bool warErteilt = claim.IsGranted;
            claim.State = ClaimState.Released;
            e.Claims.Remove(claim);
            // Lief fuer diesen Anspruch gerade Acquire, ist sie hinfaellig.
            if (e.Running != null && e.Running.Acquire && e.Running.Claim == claim)
            {
                e.Running.Done = true;
                e.Running = null;
            }
            claim.RaiseReleased();
            if (warErteilt) BeginRelease(e, claim.Owner);
            NotifyOwner(e);
            MarkDirty(e.Key);
            Flush();
        }

        /// <summary>Gibt alle Ansprueche eines Besitzers frei, auf allen Schluesseln.</summary>
        public static void ReleaseAll(IResourceOwner owner)
        {
            if (owner == null) return;
            var liste = new List<Claim>();
            foreach (Entry e in Entries.Values)
                foreach (Claim c in e.Claims)
                    if (c.Owner == owner) liste.Add(c);
            foreach (Claim c in liste) Release(c);
        }

        /// <summary>
        /// "Zuletzt angefasst": Alle wartenden Ansprueche des Besitzers werden
        /// die juengsten. Unter <see cref="LastClaimWins"/> gewinnen sie damit.
        /// </summary>
        public static void Touch(IResourceOwner owner)
        {
            if (owner == null) return;
            foreach (Entry e in Entries.Values)
                foreach (Claim c in e.Claims)
                    if (c.Owner == owner && c.IsWaiting)
                    {
                        c.Sequence = ++sequence;
                        MarkDirty(e.Key);
                    }
            Flush();
        }

        // ------------------------------------------------------------------
        // Abfragen

        /// <summary>Der erste Halter (der aelteste erteilte Anspruch), oder null.</summary>
        public static IResourceOwner OwnerOf(ResourceKey key)
        {
            if (!Entries.TryGetValue(key, out Entry e)) return null;
            Claim best = null;
            foreach (Claim c in e.Claims)
                if (c.IsGranted && (best == null || c.Sequence < best.Sequence)) best = c;
            return best?.Owner;
        }

        /// <summary>Alle Halter eines Schluessels.</summary>
        public static IReadOnlyList<IResourceOwner> Holders(ResourceKey key)
        {
            var liste = new List<IResourceOwner>();
            if (Entries.TryGetValue(key, out Entry e))
                foreach (Claim c in e.Claims)
                    if (c.IsGranted) liste.Add(c.Owner);
            return liste;
        }

        public static bool Holds(IResourceOwner owner, ResourceKey key)
        {
            if (owner == null || !Entries.TryGetValue(key, out Entry e)) return false;
            foreach (Claim c in e.Claims)
                if (c.Owner == owner) return c.IsGranted;
            return false;
        }

        /// <summary>Der Anspruch dieses Besitzers auf diesen Schluessel, oder null.</summary>
        public static Claim ClaimOf(IResourceOwner owner, ResourceKey key)
            => owner != null && Entries.TryGetValue(key, out Entry e) ? Find(e, owner) : null;

        /// <summary>Ob fuer diesen Schluessel gerade eine Uebergabe laeuft.</summary>
        public static bool IsHandingOver(ResourceKey key)
            => Entries.TryGetValue(key, out Entry e) && (e.Running != null || e.ReleaseQueue.Count > 0);

        /// <summary>Wem die laufende Uebergabe die Ressource bringt, oder null.</summary>
        public static IResourceOwner Incoming(ResourceKey key)
            => Entries.TryGetValue(key, out Entry e) && e.Running != null && e.Running.Acquire
                ? e.Running.Claim.Owner : null;

        public static int Capacity(ResourceKey key) => Entries.TryGetValue(key, out Entry e) ? e.Capacity : 1;

        public static void SetCapacity(ResourceKey key, int n)
        {
            Get(key).Capacity = Math.Max(0, n);
            MarkDirty(key);
            Flush();
        }

        // ------------------------------------------------------------------
        // Uebergabe

        /// <summary>Meldet die Uebergabe fuer einen Schluessel an. Eine vorige wird ersetzt.</summary>
        public static void RegisterHandover(ResourceKey key, IResourceHandover handover)
        {
            Get(key).Handover = handover;
        }

        /// <summary>
        /// Meldet sie ab, wenn sie noch die angemeldete ist. Eine laufende
        /// Uebergabe dieser Gegenstelle gilt dann als beendet.
        /// </summary>
        public static void UnregisterHandover(ResourceKey key, IResourceHandover handover)
        {
            if (!Entries.TryGetValue(key, out Entry e) || e.Handover != handover) return;
            e.Handover = null;
            if (e.Running != null) Finish(e.Running);
            MarkDirty(key);
            Flush();
        }

        /// <summary>Prueft alle Ressourcen neu, etwa nachdem sich die Lage einer Politik geaendert hat.</summary>
        public static void Reevaluate()
        {
            foreach (ResourceKey k in Entries.Keys) MarkDirty(k);
            Flush();
        }

        /// <summary>Prueft die Zeitgrenzen. Ruft der Host je Bild; Tests rufen es selbst.</summary>
        public static void Tick()
        {
            float jetzt = Clock();
            var abgelaufen = new List<Transition>();
            foreach (Entry e in Entries.Values)
                if (e.Running != null && jetzt >= e.Running.Deadline) abgelaufen.Add(e.Running);
            foreach (Transition t in abgelaufen)
            {
                Debug.LogWarning($"[ResourceArbiter] {(t.Acquire ? "Acquire" : "Release")} of {t.Entry.Key} "
                                 + "timed out; continuing.");
                Finish(t);
            }
        }

        /// <summary>Wer was haelt, als Text. Fuer Inspektor und Protokoll.</summary>
        public static string Describe()
        {
            var sb = new StringBuilder();
            foreach (Entry e in Entries.Values)
            {
                sb.Append(e.Key).Append(" [").Append(e.Capacity).Append("]");
                if (e.Running != null) sb.Append(e.Running.Acquire ? " acquiring" : " releasing");
                sb.Append(": ");
                foreach (Claim c in e.Claims)
                    sb.Append(c.Owner.DisplayName).Append('=').Append(c.State).Append(' ');
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>
        /// Alles zuruecksetzen: Ansprueche, Kapazitaeten, Uebergaben, Politik,
        /// Uhr, Ereignisse, Host. Laeuft von selbst bei jedem Play-Start.
        /// </summary>
        public static void Reset()
        {
            Entries.Clear();
            Dirty.Clear();
            sequence = 0;
            policy = null;
            evaluating = false;
            Clock = DefaultClock;
            OwnerChanged = null;
            if (host != null)
            {
                GameObject go = host.gameObject;
                if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }
            host = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Reset();

        // ------------------------------------------------------------------
        // Innen

        private static void EnsureHost()
        {
            if (host != null) return;
            var go = new GameObject("SMART-XR Resource Arbiter");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(go);
            }
            else
            {
                // Im Edit Mode (Tests, Editorwerkzeuge): nicht in die Szene speichern.
                go.hideFlags = HideFlags.HideAndDontSave;
            }
            host = go.AddComponent<ArbiterHost>();
        }

        private static Entry Get(ResourceKey key)
        {
            if (!Entries.TryGetValue(key, out Entry e))
            {
                e = new Entry { Key = key };
                Entries.Add(key, e);
            }
            return e;
        }

        private static Claim Find(Entry e, IResourceOwner owner)
        {
            foreach (Claim c in e.Claims)
                if (c.Owner == owner) return c;
            return null;
        }

        private static void MarkDirty(ResourceKey key)
        {
            if (!Dirty.Contains(key)) Dirty.Add(key);
        }

        // Ereignisse koennen neue Ansprueche stellen. Statt rekursiv zu
        // entscheiden, merkt sich der Vermittler die betroffenen Schluessel
        // und arbeitet sie hier der Reihe nach ab.
        private static void Flush()
        {
            if (evaluating) return;
            evaluating = true;
            try
            {
                int schutz = 0;
                while (Dirty.Count > 0)
                {
                    if (++schutz > 1000)
                    {
                        Debug.LogError("[ResourceArbiter] Gave up after 1000 rounds; a policy probably "
                                       + "lets two claims preempt each other.");
                        Dirty.Clear();
                        break;
                    }
                    ResourceKey k = Dirty[0];
                    Dirty.RemoveAt(0);
                    if (Entries.TryGetValue(k, out Entry e)) Evaluate(e);
                }
            }
            finally
            {
                evaluating = false;
            }
        }

        private static int SumGranted(Entry e)
        {
            int n = 0;
            foreach (Claim c in e.Claims)
                if (c.IsGranted) n += c.Amount;
            return n;
        }

        private static void Evaluate(Entry e)
        {
            if (e.Running != null) return;
            PumpReleases(e);
            if (e.Running != null) return;

            IArbiterPolicy p = Policy;

            // 1. Halter, die die Politik nicht mehr zulaesst, verlieren.
            var verlierer = new List<Claim>();
            foreach (Claim c in e.Claims)
                if (c.IsGranted && !p.MayGrant(c)) verlierer.Add(c);
            if (verlierer.Count > 0)
            {
                Revoke(e, verlierer);
                return;
            }

            // 2. Wartende nach Rang: hoechste Prioritaet, dann juengster.
            var wartend = new List<Claim>();
            foreach (Claim c in e.Claims)
                if (c.IsWaiting && c.Amount <= e.Capacity && p.MayGrant(c)) wartend.Add(c);
            wartend.Sort((a, b) => a.Priority != b.Priority
                ? b.Priority.CompareTo(a.Priority)
                : b.Sequence.CompareTo(a.Sequence));

            foreach (Claim kandidat in wartend)
            {
                int frei = e.Capacity - SumGranted(e);
                if (frei >= kandidat.Amount)
                {
                    BeginAcquire(e, kandidat);
                    return;
                }

                // Verdraengen, die schwaechsten Halter zuerst.
                var halter = new List<Claim>();
                foreach (Claim c in e.Claims)
                    if (c.IsGranted) halter.Add(c);
                halter.Sort((a, b) => a.Priority != b.Priority
                    ? a.Priority.CompareTo(b.Priority)
                    : a.Sequence.CompareTo(b.Sequence));

                var opfer = new List<Claim>();
                int gewonnen = frei;
                foreach (Claim h in halter)
                {
                    if (!p.MayPreempt(kandidat, h)) continue;
                    opfer.Add(h);
                    gewonnen += h.Amount;
                    if (gewonnen >= kandidat.Amount) break;
                }
                if (gewonnen >= kandidat.Amount)
                {
                    Revoke(e, opfer);
                    return;
                }
            }
        }

        private static void Revoke(Entry e, List<Claim> opfer)
        {
            foreach (Claim c in opfer)
            {
                c.State = ClaimState.Revoked;
                c.RaiseRevoked();
                BeginRelease(e, c.Owner);
            }
            NotifyOwner(e);
            // Danach weiter entscheiden: Ohne Uebergabe ist die Ressource
            // jetzt frei, mit Uebergabe wartet Evaluate auf deren Ende.
            MarkDirty(e.Key);
        }

        private static void BeginRelease(Entry e, IResourceOwner from)
        {
            if (e.Handover == null) return;
            e.ReleaseQueue.Add(from);
            PumpReleases(e);
        }

        private static void PumpReleases(Entry e)
        {
            if (e.Running != null || e.ReleaseQueue.Count == 0 || e.Handover == null)
            {
                if (e.Handover == null) e.ReleaseQueue.Clear();
                return;
            }

            var t = new Transition
            {
                Entry = e,
                Acquire = false,
                Outstanding = e.ReleaseQueue.Count,
                Deadline = Clock() + Math.Max(0f, e.Handover.TimeoutSeconds),
            };
            var owners = new List<IResourceOwner>(e.ReleaseQueue);
            e.ReleaseQueue.Clear();
            e.Running = t;

            IResourceHandover h = e.Handover;
            foreach (IResourceOwner o in owners)
            {
                bool gerufen = false;
                void Fertig()
                {
                    if (gerufen || t.Done) return;
                    gerufen = true;
                    if (--t.Outstanding <= 0) Finish(t);
                }
                try { h.Release(o, Fertig); }
                catch (Exception ex) { Debug.LogException(ex); Fertig(); }
            }
        }

        private static void BeginAcquire(Entry e, Claim c)
        {
            if (e.Handover == null)
            {
                Grant(e, c);
                return;
            }

            var t = new Transition
            {
                Entry = e,
                Acquire = true,
                Claim = c,
                Deadline = Clock() + Math.Max(0f, e.Handover.TimeoutSeconds),
            };
            e.Running = t;
            try { e.Handover.Acquire(c.Owner, () => Finish(t)); }
            catch (Exception ex) { Debug.LogException(ex); Finish(t); }
        }

        private static void Finish(Transition t)
        {
            if (t.Done) return;
            t.Done = true;
            Entry e = t.Entry;
            if (e.Running == t) e.Running = null;

            if (t.Acquire && t.Claim.IsWaiting && e.Claims.Contains(t.Claim)
                && Policy.MayGrant(t.Claim)
                && e.Capacity - SumGranted(e) >= t.Claim.Amount)
                Grant(e, t.Claim);

            MarkDirty(e.Key);
            Flush();
        }

        private static void Grant(Entry e, Claim c)
        {
            c.State = ClaimState.Granted;
            c.RaiseGranted();
            NotifyOwner(e);
            MarkDirty(e.Key);
        }

        private static void NotifyOwner(Entry e)
        {
            IResourceOwner jetzt = OwnerOf(e.Key);
            if (jetzt == e.LastOwner) return;
            IResourceOwner vorher = e.LastOwner;
            e.LastOwner = jetzt;
            if (OwnerChanged == null) return;
            try { OwnerChanged(e.Key, vorher, jetzt); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
    }
}
