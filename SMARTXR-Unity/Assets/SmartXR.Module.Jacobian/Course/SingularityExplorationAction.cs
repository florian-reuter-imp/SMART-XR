using System.Collections.Generic;
using SmartXR.Kinematics;
using TeachingContentSystem.Runtime.SceneActions;
using UnityEngine;

namespace SmartXR.Jacobian.Tcs
{
    /// <summary>
    /// Die Uebung zum Kapitel „Singularitaeten": eine aufsuchen und sehen,
    /// was passiert.
    ///
    /// Gezaehlt wird, welche der drei Arten schon vorgekommen ist. Erledigt
    /// ist die Uebung nach der ersten; <see cref="RequireAllKinds"/> schaltet
    /// auf „alle drei" um, wenn die Zelle das hergibt. Vorgabe ist eine,
    /// denn die Schultersingularitaet ist nicht in jedem Aufbau erreichbar —
    /// eine Uebung, die man nicht abschliessen kann, ist schlimmer als eine
    /// kurze.
    ///
    /// EINRICHTEN
    /// ----------
    /// Komponente neben das <see cref="JacobianField"/> haengen.
    /// <see cref="SceneActionHandler.ActionName"/> steht auf
    /// <c>singularity_exploration</c>.
    /// </summary>
    public class SingularityExplorationAction : SceneActionHandler
    {
        [Tooltip("Source of the computation. Empty: looked up on this GameObject.")]
        public JacobianField Field;

        [Tooltip("Only done once all three kinds have occurred. Only "
                 + "enable if the setup allows them.")]
        public bool RequireAllKinds;

        private readonly HashSet<SingularityKind> gesehen = new HashSet<SingularityKind>();

        /// <summary>Text fuer eine Anzeige in der Szene, oder null.</summary>
        public string Hint { get; private set; }

        /// <summary>Welche Arten schon vorkamen.</summary>
        public IEnumerable<SingularityKind> Seen => gesehen;

        protected override void Begin(string parametersJson)
        {
            if (Field == null) Field = GetComponent<JacobianField>();
            gesehen.Clear();
            Hint = Field == null
                ? "No JacobianField found, the exercise is skipped."
                : "Move the robot into a stretched posture.";
            if (Field == null)
                Debug.LogWarning($"[{nameof(SingularityExplorationAction)}] No "
                                 + "JacobianField found.", this);
        }

        private void Update()
        {
            if (Field?.Latest == null || IsComplete) return;

            var art = Field.Diagnosis?.Kind ?? SingularityKind.None;
            if (art != SingularityKind.None && art != SingularityKind.Unknown)
                gesehen.Add(art);

            Hint = Zeile();

            bool fertig = RequireAllKinds
                ? gesehen.Count >= 3
                : gesehen.Count >= 1;
            if (fertig) Complete();
        }

        private string Zeile()
        {
            var a = Field.Latest;
            string stand = gesehen.Count == 0
                ? "No singularity reached yet."
                : "Seen: " + string.Join(", ", gesehen);

            string fehlt = "";
            if (RequireAllKinds && gesehen.Count < 3)
            {
                var alle = new[] { SingularityKind.Wrist, SingularityKind.Elbow,
                                   SingularityKind.Shoulder };
                var offen = new List<string>();
                foreach (var k in alle) if (!gesehen.Contains(k)) offen.Add(Tipp(k));
                fehlt = "\nStill open: " + string.Join("; ", offen);
            }

            string jetzt = Field.Diagnosis != null && Field.Diagnosis.Kind != SingularityKind.None
                ? "\n" + Field.Diagnosis.Reason
                : "";

            return $"sigma_min {a.SmallestSingularValue:0.0000}\n{stand}{fehlt}{jetzt}";
        }

        private static string Tipp(SingularityKind k)
        {
            switch (k)
            {
                case SingularityKind.Wrist: return "wrist (q5 to zero)";
                case SingularityKind.Elbow: return "elbow (stretch the arm)";
                case SingularityKind.Shoulder: return "shoulder (tool over the base)";
                default: return k.ToString();
            }
        }

        public override void End() => Hint = null;
    }
}
