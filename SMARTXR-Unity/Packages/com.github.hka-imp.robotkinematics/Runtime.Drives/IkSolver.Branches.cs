using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Erreichbarkeit ohne Nebenwirkung und die acht Zweige der
    /// geschlossenen Loesung.
    ///
    /// WARUM ES DAS BRAUCHT
    /// --------------------
    /// <see cref="SolveIK"/> rechnet auf der Kette numerisch, und zwar ab der
    /// <b>aktuellen</b> Stellung, und legt das Ergebnis sofort auf die
    /// Antriebe. Als Pruefung "ist dieser Punkt erreichbar?" taugt das nicht:
    /// Die Antwort haengt davon ab, wo der Roboter gerade steht, und die
    /// Frage allein setzt ihn schon in Bewegung. Genau so pruefte der
    /// Punktsetzer vor dem Bahnstart jeden Punkt, und der Roboter lief
    /// dabei auf den letzten zu.
    ///
    /// <see cref="CheckReachable"/> fragt nur. Hat die Kette die Bauart
    /// eines Sechsachsers mit ortho-paralleler Basis und spaerischem
    /// Handgelenk (der KR 10 hat sie), entscheidet die geschlossene Loesung:
    /// alle acht Zweige, jeder gegen die Gelenkgrenzen geprueft, unabhaengig
    /// von der aktuellen Stellung. Sonst rechnet der numerische Loeser auf
    /// einer Kopie der Gelenkwinkel.
    ///
    /// WOHER DIE KENNWERTE KOMMEN
    /// --------------------------
    /// Aus der Kette selbst, ueber <see cref="OpwFromChain"/>, einmal je
    /// Kette. Dieselbe Ableitung benutzt die Schau fuer ihren KR 10. Nur
    /// wenn ihre Gegenrechnung aufgeht, gilt die geschlossene Loesung; sonst
    /// bleibt es beim numerischen Weg, der langsamer, aber nie falsch ist.
    /// </summary>
    public partial class IkSolver
    {
        private OpwDerivation _opw;
        private OpwRobot _opwRobot;
        private bool _opwTried;
        private readonly IkSolution[] _branchBuffer = new IkSolution[OpwBranches.Count];
        private float[] _lower, _upper;
        private bool[] _revolute;

        private void InvalidateClosedForm()
        {
            _opw = null;
            _opwRobot = null;
            _opwTried = false;
        }

        /// <summary>
        /// Gibt es fuer diese Kette die geschlossene Loesung mit acht Zweigen?
        /// Leitet die Kennwerte beim ersten Aufruf ab.
        /// </summary>
        public bool HasClosedForm => EnsureClosedForm();

        /// <summary>Die abgeleiteten Kennwerte, oder null ohne geschlossene Loesung.</summary>
        public OpwDerivation ClosedFormDerivation => EnsureClosedForm() ? _opw : null;

        private bool EnsureClosedForm()
        {
            if (_opwRobot != null) return true;
            if (_opwTried) return false;
            if (!EnsureChain()) return false;
            _opwTried = true;

            if (_chain.Dof != 6) return false;

            OpwDerivation d = OpwFromChain.Derive(_chain);
            if (d == null || !d.Usable) return false;

            _opw = d;
            _opwRobot = new OpwRobot(d.Parameters);

            _lower = new float[6];
            _upper = new float[6];
            _revolute = new bool[6];
            for (int i = 0; i < 6; i++)
            {
                ChainJoint j = _chain.Joints[i];
                _lower[i] = j.Lower;
                _upper[i] = j.Upper;
                _revolute[i] = j.Kind == JointKind.Revolute;
            }
            return true;
        }

        /// <summary>Die aktuellen Gelenkwinkel in der Reihenfolge der Kette, oder null.</summary>
        public float[] CurrentJoints()
        {
            if (!EnsureChain()) return null;
            var q = new float[_chain.Dof];
            for (int c = 0; c < q.Length; c++) q[c] = _chainActuators[_chainMap[c]].Position;
            return q;
        }

        /// <summary>
        /// Rechnet alle acht Zweige fuer eine Werkzeugpose in Weltkoordinaten.
        /// <paramref name="joints"/> bekommt je Zweig die Gelenkwinkel
        /// (Kettenreihenfolge, in die Grenzen gelegt und auf die Umdrehung,
        /// die <paramref name="reference"/> am naechsten liegt) oder null, wenn
        /// der Zweig nicht erreicht oder nicht in den Grenzen liegt.
        ///
        /// Faehrt nichts an. Liefert die Zahl der erreichbaren Zweige, oder
        /// -1 ohne geschlossene Loesung.
        /// </summary>
        public int SolveBranches(Pose worldGoal, float[][] joints, float[] reference = null)
        {
            if (joints == null) return -1;
            for (int i = 0; i < joints.Length; i++) joints[i] = null;
            if (!EnsureClosedForm()) return -1;

            Pose modell = WorldToModel(worldGoal);
            _opwRobot.SolveAll(modell, _branchBuffer);

            int n = 0;
            for (int i = 0; i < _branchBuffer.Length && i < joints.Length; i++)
            {
                IkSolution s = _branchBuffer[i];
                if (!s.Reachable || s.Joints == null) continue;
                var q = (float[])s.Joints.Clone();
                if (!OpwBranches.FitToLimits(q, _lower, _upper, _revolute, reference)) continue;
                joints[i] = q;
                n++;
            }
            return n;
        }

        /// <summary>
        /// Rechnet eine Pose in Weltkoordinaten in den Rahmen des Modells:
        ///     Pose in der Kette = Base * Modell(q) * Tool
        /// also Modell = Base^-1 * (Fuss^-1 * Welt) * Tool^-1.
        /// </summary>
        private Pose WorldToModel(Pose world)
        {
            var fuss = new Pose(_chainBasis.position, _chainBasis.rotation);
            Pose imFuss = SerialChain.Relative(fuss, world);
            Pose x = SerialChain.Relative(_opw.Base, imFuss);
            Quaternion rot = x.rotation * Quaternion.Inverse(_opw.Tool.rotation);
            return new Pose(x.position - rot * _opw.Tool.position, rot);
        }

        /// <summary>
        /// In welchem Zweig steht der Roboter gerade? -1, wenn es keine
        /// geschlossene Loesung gibt oder die Stellung keinem Zweig sauber
        /// zuzuordnen ist (etwa genau in einer Singularitaet).
        /// </summary>
        public int CurrentBranch()
        {
            float[] q = CurrentJoints();
            if (q == null || !EnsureClosedForm()) return -1;

            var welt = _chain.Forward(q, new Pose(_chainBasis.position, _chainBasis.rotation));
            var zweige = new float[OpwBranches.Count][];
            if (SolveBranches(welt, zweige, q) <= 0) return -1;

            int best = OpwBranches.Nearest(zweige, q);
            return best >= 0 && OpwBranches.JointDistance(zweige[best], q) < 0.05f ? best : -1;
        }

        /// <summary>
        /// Prueft, ob das Ziel erreichbar ist, und setzt
        /// <see cref="IkTarget.Reachable"/>. Bewegt den Roboter <b>nicht</b>.
        ///
        /// Mit geschlossener Loesung: erreichbar, wenn mindestens ein Zweig
        /// in den Grenzen liegt. Sonst numerisch auf einer Kopie der
        /// aktuellen Stellung, mit Neustarts ueber den ganzen Bereich, damit
        /// die Antwort moeglichst wenig vom Ausgangspunkt abhaengt.
        /// </summary>
        public bool CheckReachable(IkTarget target)
        {
            if (target == null) return false;
            var goal = new Pose(target.transform.position, target.transform.rotation);
            bool ok = CheckReachable(goal);
            target.Reachable = ok;
            return ok;
        }

        /// <summary>Wie <see cref="CheckReachable(IkTarget)"/>, fuer eine Pose in Weltkoordinaten.</summary>
        public bool CheckReachable(Pose worldGoal)
        {
            if (UseChainSolver)
            {
                var zweige = new float[OpwBranches.Count][];
                int n = SolveBranches(worldGoal, zweige, CurrentJoints());
                if (n >= 0) return n > 0;

                if (EnsureChain())
                {
                    float[] q = CurrentJoints();
                    var basis = new Pose(_chainBasis.position, _chainBasis.rotation);
                    return _chainSolver.Solve(_chain, basis, worldGoal, q, q).Converged;
                }
            }

            // Ohne Kette: die geschlossene Loesung aus den eingetragenen Massen.
            var pose = ToRobotFrame(worldGoal.position, worldGoal.rotation);
            _buffer ??= new IkSolution[Kinematics.SolutionCount];
            return Kinematics.SolveAll(pose, _buffer) > 0;
        }

        /// <summary>Zahl der Gelenke der abgelesenen Kette, 0 ohne Kette.</summary>
        public int ChainDof => EnsureChain() ? _chain.Dof : 0;

        /// <summary>
        /// Rechnet die Gelenkwinkel, mit denen der Werkzeugpunkt das Ziel
        /// erreicht, <b>ohne zu fahren</b>. Fuer <see cref="IkPath"/>, das
        /// Punkt-zu-Punkt seither selbst im Gelenkraum fuehrt (siehe dort).
        ///
        /// Mit hinterlegtem Zweig (<see cref="IkTarget.Branch"/>) und
        /// geschlossener Loesung genau dieser Zweig, sonst numerisch ab der
        /// aktuellen Stellung, wie <see cref="SolveIK"/> es tut. Setzt
        /// <see cref="IkTarget.Reachable"/>. False ohne Kette oder wenn nichts
        /// konvergiert; <paramref name="result"/> ist dann unveraendert.
        /// </summary>
        public bool TrySolveJoints(IkTarget target, float[] result)
        {
            if (target == null || result == null || !UseChainSolver || !EnsureChain()) return false;

            float[] jetzt = CurrentJoints();
            var goal = new Pose(target.transform.position, target.transform.rotation);

            if (target.Branch >= 0 && EnsureClosedForm())
            {
                var zweige = new float[OpwBranches.Count][];
                SolveBranches(goal, zweige, jetzt);
                if (OpwBranches.IsReachable(zweige, target.Branch))
                {
                    System.Array.Copy(zweige[target.Branch], result,
                                      Mathf.Min(result.Length, zweige[target.Branch].Length));
                    target.Reachable = true;
                    return true;
                }
            }

            var q = (float[])jetzt.Clone();
            var basis = new Pose(_chainBasis.position, _chainBasis.rotation);
            IkResult r = _chainSolver.Solve(_chain, basis, goal, q, q);
            target.Reachable = r.Converged;
            if (!r.Converged) return false;

            System.Array.Copy(q, result, Mathf.Min(result.Length, q.Length));
            return true;
        }

        /// <summary>
        /// Gibt den Antrieben Gelenkwinkel in Kettenreihenfolge vor
        /// (Punkt-zu-Punkt, jede Achse mit ihrer Geschwindigkeit).
        /// </summary>
        public bool DriveJoints(float[] q)
        {
            if (q == null || !EnsureChain()) return false;
            int n = Mathf.Min(q.Length, _chain.Dof);
            for (int c = 0; c < n; c++)
                _chainActuators[_chainMap[c]].SetPosition(q[c], immediate: false);
            return true;
        }

        /// <summary>
        /// Faehrt den Zweig, den der Bahnplaner im Ziel hinterlegt hat
        /// (<see cref="IkTarget.Branch"/>). False, wenn es keine geschlossene
        /// Loesung gibt oder der Zweig dort nicht besteht; dann rechnet
        /// <see cref="SolveIK"/> wie bisher numerisch.
        /// </summary>
        private bool TryDriveBranch(IkTarget target)
        {
            if (!EnsureClosedForm()) return false;

            var zweige = new float[OpwBranches.Count][];
            var goal = new Pose(target.transform.position, target.transform.rotation);
            SolveBranches(goal, zweige, CurrentJoints());

            if (!OpwBranches.IsReachable(zweige, target.Branch)) return false;

            TargetPosRightHanded = goal.position;
            TargetRotRightHanded = goal.rotation.eulerAngles;
            target.Reachable = true;
            return DriveJoints(zweige[target.Branch]);
        }

        /// <summary>
        /// Bleibt die Gerade von <paramref name="from"/> nach
        /// <paramref name="to"/> im Zweig <paramref name="branch"/>?
        ///
        /// Geprueft an <paramref name="samples"/> Zwischenpunkten (Lage
        /// linear, Drehung spaerisch, wie die lineare Fahrt in
        /// <see cref="IkPath"/>): Jeder muss im Zweig erreichbar sein und in
        /// den Grenzen liegen, und von einem zum naechsten darf keine Achse
        /// mehr als <paramref name="maxStep"/> Radiant springen. Ein Sprung
        /// heisst, dass die Strecke durch eine Singularitaet fuehrt.
        ///
        /// Ohne geschlossene Loesung false.
        /// </summary>
        public bool LinearStaysInBranch(Pose from, Pose to, int branch, float[] startJoints,
                                        int samples = 8, float maxStep = 0.8f)
        {
            if (branch < 0 || !EnsureClosedForm()) return false;

            var zweige = new float[OpwBranches.Count][];
            float[] vorher = startJoints;
            // Bis einschliesslich Endpunkt: Auch der letzte Schritt darf nicht springen.
            for (int k = 1; k <= samples + 1; k++)
            {
                float t = k / (float)(samples + 1);
                var p = new Pose(Vector3.Lerp(from.position, to.position, t),
                                 Quaternion.Slerp(from.rotation, to.rotation, t));
                SolveBranches(p, zweige, vorher);
                float[] q = zweige[branch];
                if (q == null) return false;
                if (vorher != null)
                    for (int i = 0; i < q.Length && i < vorher.Length; i++)
                        if (Mathf.Abs(q[i] - vorher[i]) > maxStep) return false;
                vorher = q;
            }
            return true;
        }
    }
}
