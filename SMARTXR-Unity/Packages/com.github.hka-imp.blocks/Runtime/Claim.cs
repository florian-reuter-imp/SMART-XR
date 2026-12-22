using System;

namespace SmartXR.Blocks
{
    /// <summary>Wo ein Anspruch gerade steht.</summary>
    public enum ClaimState
    {
        /// <summary>Gestellt, noch nicht erteilt (belegt, oder die Uebergabe laeuft).</summary>
        Pending,
        /// <summary>Erteilt: Der Besitzer darf die Ressource benutzen.</summary>
        Granted,
        /// <summary>Entzogen. Der Anspruch bleibt stehen und wird wieder erteilt, sobald die Ressource frei wird.</summary>
        Revoked,
        /// <summary>Freigegeben. Endgueltig.</summary>
        Released,
    }

    /// <summary>
    /// Ein Anspruch eines Besitzers auf eine Ressource. Entsteht ueber
    /// <see cref="ResourceArbiter.Request"/>; je Besitzer und Schluessel gibt
    /// es hoechstens einen.
    /// </summary>
    public sealed class Claim
    {
        internal Claim(ResourceKey key, IResourceOwner owner, int priority, int amount, long sequence)
        {
            Key = key;
            Owner = owner;
            Priority = priority;
            Amount = amount < 1 ? 1 : amount;
            Sequence = sequence;
            State = ClaimState.Pending;
        }

        public ResourceKey Key { get; }
        public IResourceOwner Owner { get; }

        /// <summary>Hoeher verdraengt niedriger, wenn die Politik Prioritaeten kennt.</summary>
        public int Priority { get; internal set; }

        /// <summary>Wie viel von einer zaehlbaren Ressource; sonst 1.</summary>
        public int Amount { get; internal set; }

        public ClaimState State { get; internal set; }

        /// <summary>
        /// Reihenfolge des Anspruchs: groesser ist juenger. Ein erneuter
        /// <see cref="ResourceArbiter.Request"/> oder
        /// <see cref="ResourceArbiter.Touch"/> macht ihn wieder zum juengsten.
        /// </summary>
        public long Sequence { get; internal set; }

        public bool IsGranted => State == ClaimState.Granted;

        /// <summary>Gestellt oder entzogen, aber nicht freigegeben: Er wartet auf die Ressource.</summary>
        public bool IsWaiting => State == ClaimState.Pending || State == ClaimState.Revoked;

        public event Action<Claim> Granted;
        public event Action<Claim> Revoked;
        public event Action<Claim> Released;

        /// <summary>Gibt den Anspruch endgueltig frei.</summary>
        public void Release() => ResourceArbiter.Release(this);

        internal void RaiseGranted() => Raise(Granted);
        internal void RaiseRevoked() => Raise(Revoked);
        internal void RaiseReleased() => Raise(Released);

        private void Raise(Action<Claim> e)
        {
            if (e == null) return;
            try { e(this); }
            catch (Exception ex) { UnityEngine.Debug.LogException(ex); }
        }

        public override string ToString()
            => $"{Owner?.DisplayName ?? "?"} on {Key} ({State}, prio {Priority}, x{Amount})";
    }
}
