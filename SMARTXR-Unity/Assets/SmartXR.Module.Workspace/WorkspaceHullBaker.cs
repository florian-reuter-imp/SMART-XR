using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Workspace
{
    /// <summary>
    /// Backt die Arbeitsraumhuelle eines Roboters in ein Netz.
    ///
    /// WARUM GEBACKEN UND NICHT GERECHNET
    /// ----------------------------------
    /// Eine Huelle in den Vorgabemassen kostet rund 40 000 Aufrufe der
    /// Rueckwaertstransformation. Im Editor sind das Sekunden, pro Bild ist
    /// es undenkbar. Also einmal rechnen, als Netz ablegen, zur Laufzeit nur
    /// noch ein- und ausblenden -- das macht
    /// <see cref="WorkspaceHullView"/>.
    ///
    /// ARBEITSTEILUNG
    /// --------------
    /// Die Rechnung steckt in
    /// <see cref="ReachabilityEnvelope"/> im Kinematikpaket und weiss nichts
    /// von Unity-Szenen. Diese Klasse verbindet sie mit der Szene: Sie liest
    /// die Kette aus <see cref="IKinematicState"/>, waehlt das Rechenverfahren,
    /// setzt die Vorgaben zusammen und legt das Ergebnis als Netz ab.
    ///
    /// IN WELCHEM RAHMEN DIE HUELLE LIEGT
    /// ---------------------------------
    /// Im Rahmen des Kettenfusses. Damit sie am richtigen Ort erscheint,
    /// setzt <see cref="Bake"/> dieses GameObject auf
    /// <see cref="IKinematicState.Base"/> -- es sei denn,
    /// <see cref="AlignToBase"/> steht aus, weil es schon unter dem
    /// Roboterfuss haengt.
    /// </summary>
    [AddComponentMenu("SMART-XR/Arbeitsraumhuelle backen")]
    public class WorkspaceHullBaker : MonoBehaviour
    {
        [Tooltip("Must implement SmartXR.Kinematics.IKinematicState, the same "
                 + "source as in the modules Compliance and Jacobian.")]
        public MonoBehaviour Source;

        [Tooltip("Where the mesh is put. Empty: the MeshFilter on this GameObject.")]
        public MeshFilter Target;

        [Tooltip("Place this GameObject at the chain base when baking. Off "
                 + "if it already hangs there.")]
        public bool AlignToBase = true;

        [Header("Grid")]
        [Tooltip("Columns around the vertical axis.")]
        [Range(3, 256)] public int Meridians = 48;

        [Tooltip("Rows from pole to pole.")]
        [Range(2, 128)] public int Parallels = 24;

        [Tooltip("Caps at the poles. Their extent is averaged from the "
                 + "neighbouring row, i.e. estimated.")]
        public bool ClosePoles = true;

        [Header("Search range in metres")]
        public float MinRadius = 0.10f;
        public float MaxRadius = 1.20f;

        [Tooltip("Uniform coarse steps. If the whole reachable stretch "
                 + "lies between two steps, it is missed.")]
        [Range(2, 200)] public int CoarseSteps = 25;

        [Tooltip("Bisections afterwards. Each halves the remaining error.")]
        [Range(0, 30)] public int Refinements = 10;

        [Header("Tool orientation")]
        public ReachabilityKind Kind = ReachabilityKind.Reachable;

        [Tooltip("Half opening angle of the cone of tested orientations. "
                 + "0 means: only a single orientation; then both readings of "
                 + "reachability coincide.")]
        [Range(0f, 180f)] public float ConeHalfAngleDeg;

        [Tooltip("Target direction of the tool in the chain frame.")]
        public Vector3 ToolAim = Vector3.forward;

        [Range(1, 8)] public int ConeLayers = 3;
        [Range(1, 64)] public int ConeRimSteps = 12;
        [Range(1, 24)] public int ConeRollSteps = 4;

        [Header("Axis limits in degrees")]
        [Tooltip("Per axis a pair of lower and upper limit. Empty means: "
                 + "no limits, and then the hull has not just a different "
                 + "size but a different shape. Without limits the arm "
                 + "folds through and reaches the centre as well.")]
        public Vector2[] JointLimitsDeg;

        /// <summary>Das letzte gebackene Netz, oder null.</summary>
        public Mesh Result { get; private set; }

        /// <summary>Eingeschlossenes Volumen in Kubikmetern.</summary>
        public float Volume { get; private set; }

        /// <summary>
        /// Was beim letzten Backen herauskam, in Worten -- auch wenn es
        /// schiefging. Der Editor zeigt das an.
        /// </summary>
        public string Report { get; private set; } = "Not baked yet.";

        /// <summary>Die letzten Abtastwerte, fuer eine andere Darstellung.</summary>
        public EnvelopeSample[] Samples { get; private set; }

        /// <summary>
        /// Schaetzt, wie viele Rueckwaertstransformationen ein Backen kostet
        /// -- damit man vorher sieht, worauf man sich einlaesst.
        /// </summary>
        public long EstimatedSolveCount
        {
            get
            {
                long orientations = ConeHalfAngleDeg <= 0f
                    ? 1
                    : (1 + System.Math.Max(0, ConeLayers - 1) * (long)ConeRimSteps)
                      * ConeRollSteps;
                return (long)Meridians * Parallels * (CoarseSteps + Refinements) * orientations;
            }
        }

        /// <summary>
        /// Rechnet die Huelle und legt sie als Netz ab. Laeuft im Editor wie
        /// zur Laufzeit; im Editor speichert
        /// <c>WorkspaceHullBakerEditor</c> sie zusaetzlich als Datei.
        /// </summary>
        public void Bake()
        {
            Result = null;
            Samples = null;
            Volume = 0f;

            var state = Source as IKinematicState;
            if (state == null)
            {
                Report = Source == null
                    ? "No source assigned. Source needs an implementation of "
                      + "IKinematicState."
                    : $"{Source.GetType().Name} does not implement IKinematicState.";
                Debug.LogWarning($"[{nameof(WorkspaceHullBaker)}] {Report}", this);
                return;
            }

            if (!state.IsReady || state.Chain == null || state.Chain.Dof == 0)
            {
                Report = "The chain is not readable yet. In the Editor it often helps "
                         + "to run the scene once.";
                Debug.LogWarning($"[{nameof(WorkspaceHullBaker)}] {Report}", this);
                return;
            }

            KinematicModelChoice choice = KinematicModelChooser.Choose(state.Chain);
            if (choice.Kinematics == null)
            {
                Report = "No computation method found: " + choice.Verdict;
                Debug.LogWarning($"[{nameof(WorkspaceHullBaker)}] {Report}", this);
                return;
            }

            IRobotKinematics kinematics = TransformedKinematics.Wrap(
                choice.Kinematics, choice.Base, choice.Tool);

            EnvelopeSettings settings = BuildSettings(choice.Kinematics.JointCount);

            // Voll ausgeschrieben: Ein using auf System.Diagnostics
            // macht Debug zweideutig, weil es dort auch eine Klasse
            // dieses Namens gibt.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EnvelopeSample[] samples;
            try
            {
                samples = ReachabilityEnvelope.Sample(kinematics, settings);
            }
            catch (System.ArgumentException e)
            {
                Report = "The settings do not fit: " + e.Message;
                Debug.LogWarning($"[{nameof(WorkspaceHullBaker)}] {Report}", this);
                return;
            }
            clock.Stop();

            Samples = samples;
            Result = WorkspaceHullMesh.Build(samples, Meridians, Parallels, ClosePoles);
            Volume = WorkspaceHullMesh.EnclosedVolume(Result);

            MeshFilter filter = Target != null ? Target : GetComponent<MeshFilter>();
            if (filter != null)
            {
                filter.sharedMesh = Result;

                // Den Collider mitversorgen, wenn einer daneben haengt. Ohne
                // das bleibt er leer, und die Huelle laesst sich nicht
                // antasten -- ein Fehler, der nur auffaellt, wenn jemand sie
                // anzeigen will.
                var collider = filter.GetComponent<MeshCollider>();
                if (collider != null) collider.sharedMesh = Result;
            }

            if (AlignToBase)
            {
                transform.SetPositionAndRotation(state.Base.position, state.Base.rotation);
            }

            Report = BuildReport(choice, settings, samples, clock.ElapsedMilliseconds,
                                 filter == null);
        }

        private EnvelopeSettings BuildSettings(int jointCount)
        {
            var settings = new EnvelopeSettings
            {
                Meridians = Meridians,
                Parallels = Parallels,
                MinRadius = MinRadius,
                MaxRadius = MaxRadius,
                CoarseSteps = CoarseSteps,
                Refinements = Refinements,
                Kind = Kind,
                Orientations = ConeHalfAngleDeg <= 0f
                    ? null
                    : ReachabilityEnvelope.ConeOrientations(
                        ToolAim, ConeHalfAngleDeg, ConeLayers, ConeRimSteps, ConeRollSteps),
                JointFilter = BuildJointFilter(jointCount)
            };

            return settings;
        }

        /// <summary>
        /// Baut die Zusatzbedingung aus den eingetragenen Achsgrenzen. Leer
        /// heisst null, nicht "alles erlaubt mit Aufwand".
        /// </summary>
        private System.Func<float[], bool> BuildJointFilter(int jointCount)
        {
            if (JointLimitsDeg == null || JointLimitsDeg.Length == 0) return null;

            // Kopie, damit ein spaeteres Bearbeiten im Inspektor eine
            // laufende Rechnung nicht unter den Fuessen verschiebt.
            var limits = new Vector2[JointLimitsDeg.Length];
            System.Array.Copy(JointLimitsDeg, limits, limits.Length);

            if (limits.Length < jointCount)
            {
                Debug.LogWarning(
                    $"[{nameof(WorkspaceHullBaker)}] {limits.Length} Achsgrenzen fuer "
                    + $"{jointCount} Achsen. Die uebrigen bleiben unbeschraenkt.", this);
            }

            return q =>
            {
                int n = Mathf.Min(q.Length, limits.Length);
                for (int i = 0; i < n; i++)
                {
                    float deg = q[i] * Mathf.Rad2Deg;
                    if (deg < limits[i].x - 1e-3f) return false;
                    if (deg > limits[i].y + 1e-3f) return false;
                }
                return true;
            };
        }

        private string BuildReport(
            KinematicModelChoice choice, EnvelopeSettings settings,
            EnvelopeSample[] samples, long milliseconds, bool noFilter)
        {
            int found = 0, clamped = 0;
            float max = 0f;
            foreach (EnvelopeSample s in samples)
            {
                if (!s.Found) continue;
                found++;
                max = Mathf.Max(max, s.Radius);
                if (s.Radius >= MaxRadius - 1e-5f) clamped++;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{choice.Verdict}");
            sb.AppendLine($"{found} of {samples.Length} directions reachable, "
                          + $"largest extent {max:F3} m.");
            sb.AppendLine($"Volume {Volume:F3} m³, "
                          + $"{Result.triangles.Length / 3} triangles, {milliseconds} ms.");

            if (!choice.Closed)
            {
                sb.AppendLine(
                    "WARNING: solved numerically. Then there is only one posture "
                    + "per pose instead of eight, and a solver failure looks "
                    + "like unreachability. The hull therefore tends to be too "
                    + "small and may have holes.");
            }

            if (clamped > 0)
            {
                sb.AppendLine(
                    $"NOTE: {clamped} directions end exactly at MaxRadius "
                    + $"({MaxRadius:F2} m). There the robot reaches further than "
                    + "was searched; choose a larger MaxRadius.");
            }

            if (settings.JointFilter == null)
            {
                sb.AppendLine(
                    "NOTE: no axis limits entered. Without them the arm folds "
                    + "through and reaches the centre as well; the hull is then too "
                    + "large and does not have the shape from the data sheet.");
            }

            if (Kind == ReachabilityKind.Dexterous && settings.Orientations == null)
            {
                sb.AppendLine(
                    "NOTE: 'dexterous' without a cone is the same as "
                    + "'reachable'. The difference only arises with "
                    + "several orientations; set ConeHalfAngleDeg above 0.");
            }

            if (noFilter)
            {
                sb.AppendLine(
                    "NOTE: no MeshFilter found, the mesh is only available in "
                    + "Result.");
            }

            return sb.ToString().TrimEnd();
        }
    }
}
