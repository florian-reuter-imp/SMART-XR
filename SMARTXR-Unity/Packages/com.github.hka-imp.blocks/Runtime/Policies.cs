namespace SmartXR.Blocks
{
    /// <summary>
    /// Wie entschieden wird, wer eine Ressource bekommt.
    ///
    /// Beide Fragen werden je Anspruch gestellt. Eine Politik muss
    /// <b>antisymmetrisch</b> verdraengen: Wenn A B verdraengen darf, darf B
    /// A nicht. Sonst nimmt der entzogene Anspruch die Ressource im naechsten
    /// Durchgang zurueck, und beide wechseln sich endlos ab.
    /// </summary>
    public interface IArbiterPolicy
    {
        /// <summary>Darf <paramref name="candidate"/> <paramref name="current"/> die Ressource entziehen?</summary>
        bool MayPreempt(Claim candidate, Claim current);

        /// <summary>
        /// Darf dieser Anspruch ueberhaupt erteilt sein? Ein erteilter, fuer den
        /// das nicht mehr gilt, wird entzogen.
        /// </summary>
        bool MayGrant(Claim candidate);
    }

    /// <summary>
    /// Vorgabe: Der juengste Anspruch gewinnt. Ein neuer Anspruch oder ein
    /// <see cref="ResourceArbiter.Touch"/> entzieht dem alten; gibt der neue
    /// frei, bekommt der alte die Ressource zurueck. Entspricht dem Stapel der
    /// Eingabekarten (InputContext).
    /// </summary>
    public sealed class LastClaimWins : IArbiterPolicy
    {
        public bool MayPreempt(Claim candidate, Claim current) => candidate.Sequence > current.Sequence;
        public bool MayGrant(Claim candidate) => true;
    }

    /// <summary>
    /// Hoehere Prioritaet verdraengt niedrigere; bei gleicher gewinnt der
    /// juengste. Fuer Lehrerkonsole oder Notaus.
    /// </summary>
    public sealed class PriorityPolicy : IArbiterPolicy
    {
        public bool MayPreempt(Claim candidate, Claim current)
            => candidate.Priority != current.Priority
                ? candidate.Priority > current.Priority
                : candidate.Sequence > current.Sequence;

        public bool MayGrant(Claim candidate) => true;
    }
}
