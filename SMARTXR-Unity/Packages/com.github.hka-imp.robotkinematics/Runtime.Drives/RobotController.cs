using System;
using System.Collections;
using System.Collections.Generic;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Macht ein beliebiges Robotermodell steuerbar — Gelenk fuer Gelenk
    /// oder ueber den Werkzeugpunkt per Rueckwaertstransformation.
    ///
    /// Beim Start erkennt der Controller selbststaendig:
    ///   - die Antriebe (realvirtual-Drives oder Articulation Bodies),
    ///   - den Werkzeugpunkt,
    ///   - die kinematische Kette vom Fuss zum Werkzeug,
    ///   - die Bauart (<see cref="ChainAnalysis"/>).
    ///
    /// Die Rueckwaertstransformation rechnet direkt auf der erkannten Kette
    /// in Weltkoordinaten. Deshalb ist nichts einzumessen: keine
    /// Achsvertauschung zwischen Unity und Robotermodell, keine Drehrichtungen,
    /// keine Nullpunkte. Das funktioniert fuer jeden Seriellroboter.
    ///
    /// Der Roboterkatalog haengt diesen Controller automatisch an jeden
    /// gespawnten Roboter. Er laesst sich aber genauso von Hand auf ein
    /// beliebiges Modell setzen.
    /// </summary>
    [DisallowMultipleComponent]
    public class RobotController : MonoBehaviour, IKinematicState
    {
        public enum Mode
        {
            /// <summary>Jedes Gelenk einzeln stellen.</summary>
            Joints,

            /// <summary>Der Werkzeugpunkt folgt einem Ziel, die Gelenke rechnet die IK.</summary>
            Tcp
        }

        [Header("Drives")]
        [Tooltip("Auto takes realvirtual drives if present, otherwise Articulation Bodies.")]
        public JointBackend Backend = JointBackend.Auto;

        [Header("Control")]
        public Mode ControlMode = Mode.Joints;

        [Tooltip("Tool point. Leave empty for automatic detection.")]
        public Transform Tcp;

        [Tooltip("Target the tool point follows in TCP mode. Created when needed.")]
        public Transform TcpTarget;

        [Tooltip("Off: only the position of the tool point is controlled, the orientation is free.")]
        public bool ControlOrientation = true;

        [Tooltip("Size of the target marker in metres.")]
        public float TargetMarkerSize = 0.06f;

        /// <summary>
        /// Die Gelenkwerte kommen von aussen, etwa aus /joint_states eines
        /// ROS-Stapels. Dann rechnet dieser Controller nur die Kette (fuer
        /// Vorwaertsrechnung und Gelenkziel), stellt aber nie selbst Gelenke:
        /// kein Werkzeugpunkt-Modus, kein automatischer Griff (TcpTargetGrab),
        /// keine Vorschau, und er wird nicht <see cref="Latest"/>.
        ///
        /// WARUM (Befund aus dem Windows-Build, 26.11.)
        /// --------------------------------------------
        /// Am Stand "ROS interface" plante und fuhr der Container jede Bahn,
        /// das Modell in der Szene blieb aber stehen. Jeder Controller bekam
        /// automatisch einen Griff; wer ihn einmal anfasste, schaltete den
        /// Werkzeugpunkt-Modus ein, und LateUpdate schrieb danach in jedem
        /// Bild die IK-Loesung ueber die Werte aus ROS. Vor dem ersten
        /// <see cref="Rebuild"/> setzen.
        /// </summary>
        [Tooltip("Joint values come from outside (e.g. ROS). No tool point mode, no grab handle.")]
        public bool ExternallyDriven;

        /// <summary>Ein Controller hat seine Kette erkannt und ist bereit.</summary>
        public static event Action<RobotController> Activated;

        /// <summary>Ein Controller wurde entfernt.</summary>
        public static event Action<RobotController> Deactivated;

        /// <summary>Der zuletzt bereit gewordene Controller — praktisch fuer Panels.</summary>
        public static RobotController Latest { get; private set; }

        /// <summary>Die Erkennung wurde (erneut) ausgefuehrt.</summary>
        public event Action Rebuilt;

        public IReadOnlyList<IJointActuator> Joints => _joints;
        public JointBackend ActiveBackend { get; private set; }
        public SerialChain Chain { get; private set; }

        /// <summary>Zu jedem Kettengelenk der Index in <see cref="Joints"/>.</summary>
        public int[] ChainToJoint { get; private set; } = new int[0];

        public ChainAnalysis Analysis { get; private set; }
        public IkResult LastIk { get; private set; }

        /// <summary>
        /// Bauform eines Fuenfachsers, falls erkannt. Dann fehlt dem Arm eine
        /// Drehung, und die Rechnung laeuft ueber <see cref="FiveAxisIk"/>.
        /// </summary>
        public bool IsFiveAxis { get; private set; }

        /// <summary>
        /// Welcher Anteil der gewuenschten Ausrichtung bauartbedingt
        /// wegfaellt, in Grad. Nur bei Fuenfachsern ungleich null.
        /// </summary>
        public float DroppedYawDegrees { get; private set; }

        /// <summary>Die Ausrichtung musste zugunsten der Position weichen.</summary>
        public bool OrientationSacrificed { get; private set; }

        /// <summary>Die Pose, die der Werkzeugpunkt zuletzt wirklich erreicht hat.</summary>
        public Pose ReachedPose { get; private set; }

        /// <summary>Abstand dieser Pose zum Ziel, in Metern.</summary>
        public float LastPositionError { get; private set; }

        /// <summary>Warum keine Kette erkannt wurde — leer, wenn alles geklappt hat.</summary>
        public string Problem { get; private set; }

        public bool IsReady { get; private set; }
        public bool HasChain => Chain != null && Chain.Dof > 0;

        private readonly List<IJointActuator> _joints = new List<IJointActuator>();
        private readonly NumericIkSolver _solver = new NumericIkSolver
        {
            // Beim Nachfuehren zaehlt Stetigkeit mehr als Vollstaendigkeit.
            MaxIterations = 40,
            LocalRestarts = 2,
            Restarts = 0
        };
        private Transform _basis;
        private float[] _q = new float[0], _qOut = new float[0];
        private bool _ownsTarget;

        private FiveAxisStructure _fiveAxis;
        private readonly FiveAxisIk _fiveAxisIk = new FiveAxisIk
        {
            Solver = new NumericIkSolver { MaxIterations = 60, LocalRestarts = 2, Restarts = 0 }
        };

        // ------------------------------------------------------------

        private IEnumerator Start()
        {
            // Einen Frame warten: Frisch hinzugefuegte Drives initialisieren
            // sich erst in ihrem eigenen Start, und vorher stimmt ihre
            // Ruhelage nicht.
            yield return null;
            if (!IsReady) Rebuild();
        }

        private void OnDestroy()
        {
            if (_ownsTarget && TcpTarget != null) Destroy(TcpTarget.gameObject);
            if (Latest == this) Latest = null;
            if (IsReady) Deactivated?.Invoke(this);
        }

        /// <summary>
        /// Erkennt Antriebe, Werkzeugpunkt, Kette und Bauart neu. Noetig,
        /// wenn sich das Modell geaendert hat.
        /// </summary>
        public void Rebuild()
        {
            _joints.Clear();
            Problem = null;
            Chain = null;
            Analysis = null;
            ChainToJoint = new int[0];

            ActiveBackend = RobotChainBuilder.Resolve(transform, Backend);
            if (ActiveBackend == JointBackend.ArticulationBodies)
                PrepareArticulations();

            _joints.AddRange(RobotChainBuilder.FindActuators(transform, ActiveBackend));
            if (_joints.Count == 0)
            {
                Problem = ActiveBackend == JointBackend.Drives
                    ? "Keine realvirtual-Drives gefunden."
                    : "Keine beweglichen Articulation Bodies gefunden.";
                Finish();
                return;
            }

            if (Tcp == null) Tcp = RobotChainBuilder.FindTcp(transform, _joints);

            if (RobotChainBuilder.TryBuild(_joints, Tcp, out var built, out string problem))
            {
                Chain = built.Chain;
                ChainToJoint = built.ChainToActuator;
                _basis = built.Base;
                Analysis = ChainAnalysis.Analyze(Chain);
                _q = new float[Chain.Dof];
                _qOut = new float[Chain.Dof];

                // Fuenf Gelenke heisst: eine Drehung fehlt. Dann rechnet
                // FiveAxisIk, das die Position vorzieht und sagt, was es
                // aufgeben musste.
                IsFiveAxis = FiveAxisProjection.TryAnalyze(Chain, BasePose, out _fiveAxis, out string fiveAxisProblem);
                if (Chain.Dof == 5 && !IsFiveAxis)
                    Debug.Log($"[RobotController] {name} has five joints but not the expected " +
                              $"structure: {fiveAxisProblem} Solving numerically.", this);
            }
            else
            {
                Problem = problem;
            }

            if (transform.lossyScale != Vector3.one &&
                (transform.lossyScale - Vector3.one).sqrMagnitude > 1e-6f)
            {
                Debug.LogWarning($"[RobotController] {name} is scaled ({transform.lossyScale}). " +
                                 "Lengths in metres then do not match the model.", this);
            }

            Finish();
        }

        private void Finish()
        {
            // Die Anfahrrichtung vor dem Melden lesen: Wer sich bei Activated
            // anmeldet (TcpTargetGrab, Staende), baut damit seinen Griff.
            // Ein schon gebauter Griff wird nachgezogen.
            AnfahrtLesen();
            if (_marker != null) _marker.SetApproach(ApproachReal);

            IsReady = _joints.Count > 0;
            if (IsReady)
            {
                if (!ExternallyDriven) Latest = this;
                Activated?.Invoke(this);
            }
            Rebuilt?.Invoke();
        }

        /// <summary>
        /// Articulation Bodies fuer die Steuerung vorbereiten: ohne
        /// Schwerkraft, mit einem Antrieb, der steif genug ist, um dem
        /// Sollwert sichtbar zu folgen.
        /// </summary>
        private void PrepareArticulations()
        {
            foreach (var ab in GetComponentsInChildren<ArticulationBody>(true))
                ArticulationJointActuator.PrepareForPositionControl(ab);
        }

        // ------------------------------------------------------------
        // Gelenke

        public float GetJoint(int index) => _joints[index].Position;

        public void SetJoint(int index, float value, bool immediate = true)
        {
            if (index < 0 || index >= _joints.Count) return;
            _joints[index].SetPosition(value, immediate);
        }

        /// <summary>Gelenkwerte der Kette, in Kettenreihenfolge.</summary>
        public float[] GetChainJoints()
        {
            var q = new float[ChainToJoint.Length];
            for (int c = 0; c < q.Length; c++) q[c] = _joints[ChainToJoint[c]].Position;
            return q;
        }

        // ------------------------------------------------------------
        // IKinematicState

        /// <summary>
        /// Der Puffer hinter <c>IKinematicState.JointValues</c>. Einmal
        /// angelegt und wiederverwendet, weil die Darstellungsmodule ihn in
        /// jedem Bild abfragen: <c>GetChainJoints</c> legt bei jedem Aufruf
        /// ein neues Feld an, und sechzig Felder je Sekunde je Modul sind
        /// Muell, den niemand braucht.
        /// </summary>
        private float[] _zustand = new float[0];

        /// <summary>
        /// Gelenkwerte in Kettenreihenfolge, ohne neues Feld.
        ///
        /// WARUM DIESE UMSETZUNG HIER STEHT
        /// --------------------------------
        /// Weil vier Module sie brauchen und keines sie haben kann.
        /// <c>IKinematicState</c> ist der Vertrag „hier ist eine lebende
        /// Kette": vier Mitglieder, keine Abhaengigkeit, und die Module
        /// Steifigkeit, Jacobi, Arbeitsraum und Vorwaertstransformation
        /// bauen darauf. Umgesetzt hat ihn bisher niemand im Paket.
        ///
        /// Die Folge stand in jeder Einbauanleitung: „Eine Umsetzung von
        /// IKinematicState bereitstellen und bei Source eintragen." Jedes
        /// Projekt musste also denselben Adapter schreiben, um ein Modul zu
        /// benutzen, obwohl der Controller alles dafuer schon hat: Kette,
        /// Gelenkwerte, Fussrahmen, Bereitschaft.
        ///
        /// Ausdruecklich umgesetzt und nicht als oeffentliche Eigenschaft,
        /// damit die Flaeche des Controllers sich nicht aendert:
        /// <see cref="GetChainJoints"/> bleibt, was es war, und wer den
        /// Vertrag will, fragt ueber den Vertrag.
        /// </summary>
        float[] IKinematicState.JointValues
        {
            get
            {
                int n = ChainToJoint.Length;
                if (!IsReady || n == 0 || _joints.Count == 0)
                    return System.Array.Empty<float>();

                if (_zustand.Length != n) _zustand = new float[n];
                for (int c = 0; c < n; c++)
                    _zustand[c] = _joints[ChainToJoint[c]].Position;
                return _zustand;
            }
        }

        /// <summary>
        /// Der Fussrahmen, auf den sich die Kette bezieht.
        ///
        /// Derselbe Wert wie <see cref="BasePose"/>. Zwei Namen fuer
        /// dasselbe sind einer zu viel, aber der Vertrag heisst
        /// <c>Base</c> und die gewachsene Eigenschaft <c>BasePose</c>:
        /// Umbenennen waere ein Bruch fuer jeden, der sie benutzt. Beim
        /// Uebertragen der Bezeichner nach Englisch fallen beide zusammen.
        /// </summary>
        Pose IKinematicState.Base => BasePose;

        // ------------------------------------------------------------
        // Werkzeugpunkt

        public Pose TcpPose => Tcp != null ? new Pose(Tcp.position, Tcp.rotation) : new Pose(transform.position, transform.rotation);

        /// <summary>Der Rahmen, auf den sich die Kette bezieht, in Weltkoordinaten.</summary>
        public Pose BasePose => _basis != null
            ? new Pose(_basis.position, _basis.rotation)
            : new Pose(transform.position, transform.rotation);

        public void SetMode(Mode mode)
        {
            if (ExternallyDriven && mode == Mode.Tcp) return;
            ControlMode = mode;
            if (mode == Mode.Tcp) ResetTargetToTcp();
        }

        /// <summary>Setzt das Ziel auf die aktuelle Pose des Werkzeugpunkts.</summary>
        public void ResetTargetToTcp()
        {
            EnsureTarget();
            Pose p = TcpPose;
            TcpTarget.SetPositionAndRotation(p.position, p.rotation);
        }

        /// <summary>
        /// Verschiebt und verdreht das Ziel. <paramref name="translation"/> in
        /// Metern, <paramref name="rotationDegrees"/> als Drehvektor in Grad,
        /// beides in Weltkoordinaten.
        /// </summary>
        public void MoveTarget(Vector3 translation, Vector3 rotationDegrees)
        {
            EnsureTarget();
            TcpTarget.position += translation;
            float angle = rotationDegrees.magnitude;
            if (angle > 1e-6f)
                TcpTarget.rotation = Quaternion.AngleAxis(angle, rotationDegrees / angle) * TcpTarget.rotation;
        }

        /// <summary>
        /// Faehrt den Werkzeugpunkt einmalig auf die Pose, ohne in den
        /// TCP-Modus zu wechseln.
        /// </summary>
        public IkResult MoveTcpTo(Pose worldTarget, bool immediate = true)
            => SolveAndApply(worldTarget, immediate);

        private void LateUpdate()
        {
            if (ControlMode != Mode.Tcp || !HasChain || TcpTarget == null || ExternallyDriven) return;
            SolveAndApply(new Pose(TcpTarget.position, TcpTarget.rotation), immediate: true);
        }

        private IkResult SolveAndApply(Pose target, bool immediate)
        {
            if (!HasChain) return default;

            for (int c = 0; c < _q.Length; c++) _q[c] = _joints[ChainToJoint[c]].Position;

            if (IsFiveAxis && ControlOrientation)
            {
                // Der Werkzeugachse folgt die Z-Achse des Werkzeugrahmens.
                var five = _fiveAxisIk.Solve(Chain, _fiveAxis, BasePose, target, _q);
                System.Array.Copy(five.Joints, _qOut, _qOut.Length);

                DroppedYawDegrees = five.DroppedYawDegrees;
                OrientationSacrificed = five.OrientationSacrificed;
                ReachedPose = five.Reached;
                LastPositionError = five.PositionError;
                LastIk = new IkResult
                {
                    Converged = five.PositionReached,
                    PositionError = five.PositionError,
                    RotationError = five.OrientationErrorDegrees * Mathf.Deg2Rad
                };

                for (int c = 0; c < _qOut.Length; c++)
                    _joints[ChainToJoint[c]].SetPosition(_qOut[c], immediate);

                return LastIk;
            }

            // Weniger als sechs Freiheitsgrade koennen keine volle Pose halten.
            _solver.PositionOnly = !ControlOrientation || Chain.Dof < 6;

            LastIk = _solver.Solve(Chain, BasePose, target, _q, _qOut);
            DroppedYawDegrees = 0f;
            OrientationSacrificed = false;

            // Auch eine nur angenaeherte Loesung anwenden: Der Roboter streckt
            // sich dann so weit wie moeglich zum Ziel, statt stehen zu bleiben.
            for (int c = 0; c < _qOut.Length; c++)
                _joints[ChainToJoint[c]].SetPosition(_qOut[c], immediate);

            ReachedPose = Chain.Forward(_qOut, BasePose);
            LastPositionError = Vector3.Distance(ReachedPose.position, target.position);

            return LastIk;
        }

        private void EnsureTarget()
        {
            if (TcpTarget != null) return;

            var go = new GameObject($"{name} – TCP-Ziel");
            go.transform.SetParent(transform.parent, worldPositionStays: false);
            TcpTarget = go.transform;
            _ownsTarget = true;
            BuildMarker(go.transform, TargetMarkerSize);
        }

        /// <summary>
        /// Der Griff am Werkzeugziel: rot x, gruen y, blau z, eine Kugel und
        /// ein kleiner Greifer.
        ///
        /// WARUM DIE REALEN ACHSEN
        /// -----------------------
        /// Befund aus der Brille vom 24.11.: *"das drag tool ist noch
        /// linkshaendig"*. Bis dahin lag rot auf Unity-x, gruen auf y, blau
        /// auf z, und daneben zeigten die Staende reale Rahmen. Jetzt traegt
        /// das Kreuz die realen Achsen (<see cref="RealFrame.XInUnity"/> usw.),
        /// dieselben wie <see cref="RealFrame.TriadInUnity"/> und
        /// <c>FrameDrawer.DrawPose</c>. Gerechnet wird unveraendert mit der
        /// Unity-Drehung des Ziels; nur das Bild aendert sich, also faehrt
        /// der Roboter genau den Rahmen an, den man sieht und dreht.
        ///
        /// WARUM JETZT EIN POSENBILD
        /// -------------------------
        /// Befund aus der Brille vom 24.11.: Der Griff soll die sechs
        /// Freiheitsgrade des Flanschs auf einen Blick zeigen, und zwar
        /// genauso wie das Ziel am IK-Stand und die Bahnpunkte. Darum baut
        /// hier <see cref="PoseGlyph"/>: dasselbe Dreibein wie bisher, dazu
        /// ein kleiner Greifer in Anfahrrichtung (<see cref="ApproachReal"/>).
        /// Die Kugel heisst weiter "Kugel" und traegt als einziges Teil
        /// einen Collider, gleich gross wie vorher; Greifen und das
        /// Rotfaerben in <c>TcpTargetGrab</c> bleiben also, wie sie waren.
        /// Die Materialien kommen aus <see cref="VisualMaterial"/> (Befund
        /// vom 23.11.: rosa Griff im URP-Player).
        /// </summary>
        private void BuildMarker(Transform parent, float size)
        {
            _marker = PoseGlyph.Create(parent, PoseGlyph.GlyphStyle.Solid, size,
                                       ApproachReal, grabCollider: true);
        }

        private PoseGlyph _marker;

        /// <summary>Das Bild des Werkzeugziels, sobald es eines gibt.</summary>
        public PoseGlyph TargetGlyph => _marker;

        /// <summary>
        /// Anfahrrichtung im realen Rahmen des Werkzeugpunkts: vom Handgelenk
        /// zum Werkzeugpunkt, beim Erkennen der Kette gelesen. Beim KR 10,
        /// dessen Werkzeugpunkt der Flansch ist, ist das reales +x; bei einem
        /// tool0 nach REP 199 ist es +z, und das ist auch die Vorgabe, wenn
        /// sich nichts ablesen laesst.
        /// </summary>
        public Vector3 ApproachReal { get; private set; } = PoseGlyph.DefaultApproach;

        /// <summary>
        /// Liest <see cref="ApproachReal"/> aus dem Modell: das zweite Gelenk
        /// vom Werkzeugpunkt aus nach oben ist die Handwurzel. Uebernommen aus
        /// dem Greifer der Bahnpunkte, damit Griff, Geist und Bahnpunkte
        /// dieselbe Richtung zeigen.
        /// </summary>
        private void AnfahrtLesen()
        {
            ApproachReal = PoseGlyph.DefaultApproach;
            if (Tcp == null || _joints.Count == 0) return;

            var gelenke = new HashSet<Transform>();
            foreach (IJointActuator j in _joints)
                if (j != null && j.Transform != null) gelenke.Add(j.Transform);

            Transform handwurzel = null;
            int gezaehlt = 0;
            for (Transform t = Tcp; t != null; t = t.parent)
            {
                if (!gelenke.Contains(t)) continue;
                gezaehlt++;
                if (gezaehlt == 2) { handwurzel = t; break; }
            }
            if (handwurzel == null) return;

            ApproachReal = PoseGlyph.ApproachFrom(TcpPose, handwurzel.position);
        }
    }
}
