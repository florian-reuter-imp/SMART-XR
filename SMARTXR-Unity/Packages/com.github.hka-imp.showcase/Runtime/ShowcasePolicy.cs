using System;
using SmartXR.Blocks;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Die Politik der Schau beim Vermittler (<see cref="ResourceArbiter"/>):
    /// <b>Der wache Stand bekommt alles.</b>
    ///
    /// Ein Stand dieser Schau, der schlaeft, bekommt nichts erteilt und
    /// verliert, was er noch haelt; das verhindert, dass ein schlafender Stand
    /// etwas behaelt oder sich im Hintergrund holt (der Baum von Stand 14,
    /// der im Container weiterfuhr). Der wache Stand verdraengt jeden anderen
    /// Besitzer gleicher Prioritaet. Ansprueche, die nicht von einem Stand
    /// kommen, gehen wie unter <see cref="LastClaimWins"/>. Eine hoehere
    /// Prioritaet (Knopf "Take over", <see cref="ResourceArbiter.TakeOver"/>)
    /// schlaegt alles.
    ///
    /// Gesetzt von <see cref="FeatureShowcase"/> beim Start, beim Zerstoeren
    /// kommt die vorige zurueck.
    /// </summary>
    public sealed class ShowcasePolicy : IArbiterPolicy
    {
        private readonly Func<ShowcaseStation, bool> gehoertDazu;

        /// <param name="gehoertDazu">Ob ein Stand zu dieser Schau gehoert. Staende anderer Schauen zaehlen wie fremde Besitzer.</param>
        public ShowcasePolicy(Func<ShowcaseStation, bool> gehoertDazu)
        {
            this.gehoertDazu = gehoertDazu ?? (_ => true);
        }

        private bool Stand(Claim c, out ShowcaseStation s)
        {
            s = c.Owner as ShowcaseStation;
            return s != null && gehoertDazu(s);
        }

        public bool MayGrant(Claim candidate)
            => !Stand(candidate, out ShowcaseStation s) || s.IsAwake;

        public bool MayPreempt(Claim candidate, Claim current)
        {
            if (candidate.Priority != current.Priority) return candidate.Priority > current.Priority;
            bool neuWach = Stand(candidate, out ShowcaseStation a) && a.IsAwake;
            bool altWach = Stand(current, out ShowcaseStation b) && b.IsAwake;
            if (neuWach != altWach) return neuWach;
            return candidate.Sequence > current.Sequence;
        }
    }
}
