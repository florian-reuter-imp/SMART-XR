using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.Safety.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel Sicherheitszonen.
    ///
    /// WANN SIE ALS ERLEDIGT GILT
    /// --------------------------
    /// Wenn beide Zonen einmal besetzt waren <b>und</b> der Uebergang von
    /// Halt nach Langsam erlebt wurde -- also der Moment, in dem die
    /// Haltezone frei ist und der Roboter trotzdem stehen bleibt.
    ///
    /// Warum genau dieser Moment? Weil er die einzige Stelle ist, an der das
    /// Verhalten der Erwartung widerspricht. „Zone betreten, Roboter wird
    /// langsamer" bestaetigt, was man schon dachte. „Zone verlassen, Roboter
    /// bleibt stehen" nicht -- und was der Erwartung widerspricht, bleibt
    /// haengen.
    ///
    /// Die Reihenfolge ist dabei nicht vorgeschrieben. Wer zuerst in die
    /// Haltezone geht und dann in die Langsamzone, erfuellt beides in einem
    /// Schritt. Das ist kein Schummeln, sondern der kuerzeste Weg zur
    /// Beobachtung.
    /// </summary>
    public class SafetyZoneExplorationAction : SceneActionHandler
    {
        [Tooltip("The controller. Empty: looked up on this GameObject and then "
                 + "on the parents.")]
        public SafetyZoneController Controller;

        private bool _sahLangsam;
        private bool _sahHalt;
        private bool _sahVerriegelung;

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        protected override void Begin(string parametersJson)
        {
            if (Controller == null)
                Controller = GetComponent<SafetyZoneController>()
                             ?? GetComponentInParent<SafetyZoneController>();

            _sahLangsam = false;
            _sahHalt = false;
            _sahVerriegelung = false;

            if (Controller == null)
            {
                Hint = "No SafetyZoneController found, the exercise is skipped.";
                Debug.LogWarning($"[{nameof(SafetyZoneExplorationAction)}] {Hint}", this);
                return;
            }

            Hint = Controller.GovernedJoints > 0
                ? "Start the path and step into the slow zone. Note that it "
                  + "still finishes a running point-to-point move."
                : "Start the path and step into the slow zone.";
        }

        private void Update()
        {
            if (Controller == null || IsComplete) return;

            if (Controller.SlowContacts > 0) _sahLangsam = true;
            if (Controller.StopContacts > 0) _sahHalt = true;

            // Die Verriegelung: Haltestufe, obwohl keine Haltezone besetzt
            // ist. Genau der Moment, der der Erwartung widerspricht.
            bool verriegelt = Controller.Level == SafetyLevel.Stop
                              && Controller.StopContacts == 0;

            if (verriegelt && !_sahVerriegelung)
            {
                _sahVerriegelung = true;
                Hint = "There it is: the stop zone is clear, and it still stays "
                       + "put. Whoever steps from stop to slow is still in the way.";
            }

            if (_sahLangsam && _sahHalt && _sahVerriegelung)
            {
                Complete();
                return;
            }

            if (!_sahVerriegelung) Hint = NextStepHint();
        }

        /// <summary>
        /// Sagt, was als Naechstes zu tun ist. Keine Fortschrittsanzeige in
        /// Zahlen: Bei drei Bedingungen liest sich „2 von 3" wie eine
        /// Pruefung, ein Satz wie eine Anleitung.
        /// </summary>
        private string NextStepHint()
        {
            if (!_sahLangsam) return "Step into the slow zone.";
            if (!_sahHalt) return "Good. Now into the stop zone; it should stop.";

            return "Now back from the stop zone into the slow zone without "
                   + "leaving both. Does it start moving again?";
        }

        public override void End() => Hint = null;
    }
}
