using System.Collections.Generic;
using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel Vorwaertstransformation: die Rahmen
    /// durchschalten und sehen, wie das Produkt waechst.
    ///
    /// WANN SIE ALS ERLEDIGT GILT
    /// --------------------------
    /// Wenn mindestens drei <b>verschiedene</b> Rahmen hervorgehoben waren
    /// <b>und</b> danach wieder „alle" gewaehlt wurde.
    ///
    /// Warum nicht einfach „einmal durchgeschaltet"? Weil man dann einmal
    /// auf die Taste drueckt und fertig ist, ohne hingesehen zu haben. Drei
    /// verschiedene Rahmen heisst: Der Lernende hat die Kopfzeile dreimal
    /// anders gelesen -- und genau darin steht der Lehrinhalt, naemlich dass
    /// mit jedem Gelenk ein Faktor dazukommt.
    ///
    /// Und das Zuruecksetzen auf „alle" ist nicht Schikane: Erst im
    /// Gesamtbild sieht man, dass die Kreuze eine Kette bilden. Wer in einer
    /// Hervorhebung stehen bleibt, hat die Einzelteile gesehen und nicht den
    /// Zusammenhang.
    /// </summary>
    public class FrameExplorationAction : SceneActionHandler
    {
        [Tooltip("The frame display. Empty: looked up on this GameObject.")]
        public FrameView View;

        [Tooltip("This many different frames must have been highlighted.")]
        [Range(1, 8)] public int RequiredDistinct = 3;

        private readonly HashSet<int> _seen = new HashSet<int>();
        private bool _enough;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        /// <summary>Wie viele verschiedene Rahmen bisher hervorgehoben waren.</summary>
        public int Seen => _seen.Count;

        protected override void Begin(string parametersJson)
        {
            if (View == null) View = GetComponent<FrameView>();

            _seen.Clear();
            _enough = false;

            if (View == null)
            {
                Hint = "No FrameView found, the exercise is skipped.";
                Debug.LogWarning($"[{nameof(FrameExplorationAction)}] No FrameView "
                                 + "found.", this);
                return;
            }

            Hint = "Step through the highlighted coordinate system.";
        }

        private void Update()
        {
            if (View == null || IsComplete) return;

            int current = View.Highlighted;

            // „alle" ist kein Rahmen und zaehlt nicht mit -- sonst waere die
            // Uebung mit zweimal Durchschalten erledigt.
            if (current > 0) _seen.Add(current);

            if (!_enough && _seen.Count >= RequiredDistinct)
            {
                _enough = true;
                Hint = "Good. Now back to 'all'; only in the whole picture "
                       + "can you see that the frames form a chain.";
                return;
            }

            if (_enough && current == 0)
            {
                Hint = "And that is the chain: each frame sits in the frame of its "
                       + "predecessor, and the pose at the end is the product of all "
                       + "factors.";
                Complete();
                return;
            }

            if (!_enough)
            {
                Hint = $"{_seen.Count} of {RequiredDistinct} frames viewed. "
                       + "Watch the header of the board: with each joint another "
                       + "factor is added.";
            }
        }

        public override void End() => Hint = null;
    }
}
