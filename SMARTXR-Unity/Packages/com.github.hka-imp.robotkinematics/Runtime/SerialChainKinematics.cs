using UnityEngine;

namespace SmartXR.Kinematics
{
    /// <summary>
    /// Stellt eine <see cref="SerialChain"/> ueber den gemeinsamen Vertrag
    /// <see cref="IRobotKinematics"/> bereit — die Kinematik fuer Roboter,
    /// fuer die es keine geschlossene Loesung gibt oder deren Masse nicht
    /// bekannt sind.
    ///
    /// Posen liegen im Rahmen des Kettenfusses. Es gibt genau eine Loesung
    /// je Aufruf, gesucht ab der zuletzt gefundenen Stellung; dadurch
    /// bleiben aufeinanderfolgende Loesungen nah beieinander.
    /// </summary>
    public sealed class SerialChainKinematics : IRobotKinematics
    {
        public SerialChain Chain { get; }
        public NumericIkSolver Solver { get; }

        private readonly float[] _seed;

        public SerialChainKinematics(SerialChain chain, NumericIkSolver solver = null)
        {
            Chain = chain;
            Solver = solver ?? new NumericIkSolver { Restarts = 8 };
            _seed = new float[chain.Dof];
        }

        public string TypeName => $"Serielle Kette mit {Chain.Dof} Gelenken, numerisch geloest";
        public int JointCount => Chain.Dof;
        public int SolutionCount => 1;

        public Pose Forward(float[] joints) => Chain.Forward(joints, Pose.identity);

        public int SolveAll(Pose target, IkSolution[] results)
        {
            if (results == null || results.Length == 0) return 0;

            var q = new float[Chain.Dof];
            IkResult r = Solver.Solve(Chain, Pose.identity, target, _seed, q);

            results[0] = new IkSolution
            {
                Reachable = r.Converged,
                Joints = q,
                Note = r.Converged ? null : r.ToString()
            };
            for (int i = 1; i < results.Length; i++)
                results[i] = IkSolution.Unreachable(Chain.Dof, "numerische Loesung liefert nur eine Stellung");

            if (r.Converged) System.Array.Copy(q, _seed, q.Length);
            return r.Converged ? 1 : 0;
        }

        /// <summary>Setzt den Startwert der naechsten Suche, etwa auf die aktuelle Stellung.</summary>
        public void SetSeed(float[] q) => System.Array.Copy(q, _seed, Mathf.Min(q.Length, _seed.Length));
    }
}
