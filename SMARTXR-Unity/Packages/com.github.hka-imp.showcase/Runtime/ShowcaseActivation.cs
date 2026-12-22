using System.Collections.Generic;
using SmartXR.Blocks;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Die Aktivierung eines Standes der Schau: wach ist, vor wem der
    /// Betrachter steht.
    ///
    /// Bis zu den Bausteinen war das eine Methode der Schau
    /// (<c>Naechster</c>). Jetzt ist es eine Aktivierung wie jede andere
    /// (<see cref="BlockActivation"/>), auf der Wurzel jedes Standes neben
    /// seinem <see cref="FeatureBlock"/>. Die Regel ist dieselbe geblieben:
    /// Gemessen wird in der Ebene, gewonnen hat der naechste Stand innerhalb
    /// der Reichweite, und ohne Betrachter der erste. Mehrere zugleich gibt es
    /// nicht, darum entscheidet <see cref="Choose"/> fuer die ganze Gruppe.
    ///
    /// Wer die Komponente von einem Stand entfernt, macht ihn "immer an": Er
    /// wacht dann neben dem gewaehlten auf, und die Schau laesst beide laufen.
    /// Der Schutz gegen Streit um geteilte Dinge bleibt, er sitzt im
    /// Vermittler.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public sealed class ShowcaseActivation : BlockActivation
    {
        private bool gewaehlt;

        /// <summary>Der Stand, zu dem die Aktivierung gehoert.</summary>
        public ShowcaseStation Station { get; internal set; }

        public override bool Wanted => enabled && gewaehlt;

        private void Set(bool an)
        {
            if (gewaehlt == an) return;
            gewaehlt = an;
            RaiseChanged();
        }

        /// <summary>
        /// Waehlt aus einer Gruppe den Stand, vor dem der Betrachter steht:
        /// den naechsten in der Ebene, der naeher als
        /// <paramref name="reichweite"/> ist. Ohne Betrachter den ersten. Alle
        /// anderen werden zuerst abgewaehlt, dann der gewaehlte angewaehlt,
        /// damit der alte Stand seine Dinge abgibt, bevor der neue sie will.
        /// </summary>
        /// <returns>Die gewaehlte Aktivierung oder null.</returns>
        public static ShowcaseActivation Choose(IReadOnlyList<ShowcaseActivation> gruppe,
                                                Transform betrachter, float reichweite)
        {
            ShowcaseActivation bester = null;
            if (betrachter == null)
            {
                // Wie bisher: ohne Kamera der erste Stand der Reihe.
                if (gruppe.Count > 0) bester = gruppe[0];
            }
            else
            {
                Vector3 wo = betrachter.position;
                float kleinster = reichweite;
                foreach (ShowcaseActivation a in gruppe)
                {
                    if (a == null || a.Station == null) continue;
                    Vector3 d = a.Station.Root.position - wo;
                    d.y = 0f;
                    float abstand = d.magnitude;
                    if (abstand < kleinster) { kleinster = abstand; bester = a; }
                }
            }

            foreach (ShowcaseActivation a in gruppe)
                if (a != null && a != bester) a.Set(false);
            if (bester != null) bester.Set(true);
            return bester;
        }
    }
}
