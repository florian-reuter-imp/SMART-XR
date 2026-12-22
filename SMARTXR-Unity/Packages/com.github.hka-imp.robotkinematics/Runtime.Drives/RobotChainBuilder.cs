using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>Wie die Gelenke eines Robotermodells angetrieben werden.</summary>
    public enum JointBackend
    {
        /// <summary>realvirtual-Drives, sonst Articulation Bodies.</summary>
        Auto,

        /// <summary>realvirtual-Drives: kinematisch, mit Geschwindigkeit und Beschleunigung.</summary>
        Drives,

        /// <summary>Articulation Bodies aus dem URDF-Import: physikalisch simuliert.</summary>
        ArticulationBodies
    }

    /// <summary>
    /// Liest aus einem Robotermodell in der Szene die kinematische Kette ab.
    ///
    /// Die Kette wird aus dem *aktuellen* Zustand bestimmt, ohne den Roboter
    /// in die Nullstellung zu fahren: Fuer jedes Gelenk wird seine Bewegung
    /// rechnerisch herausgenommen, was uebrig bleibt, ist die feste
    /// Geometrie. Dadurch funktioniert das auch mitten im Betrieb.
    ///
    /// Welche Gelenke zur Kette gehoeren, entscheidet der Werkzeugpunkt: Es
    /// sind genau die Gelenke auf dem Weg vom Fuss zum Werkzeug. Greiferfinger
    /// und andere Seitenaeste bleiben so draussen — steuerbar sind sie im
    /// Gelenkpanel trotzdem.
    /// </summary>
    /// <summary>
    /// Ein Antriebssystem, das Gelenke stellen kann.
    ///
    /// WARUM ANMELDEN UND NICHT ABFRAGEN
    /// ---------------------------------
    /// Vorher stand in <see cref="RobotChainBuilder"/> zweimal
    /// <c>GetComponentsInChildren&lt;Drive&gt;()</c> -- damit kannte die
    /// Kettenerkennung realvirtual, und die ganze Assembly hing daran. Jetzt
    /// meldet sich jedes Backend selbst an: Das realvirtual-Backend liegt in
    /// einer abschaltbaren Assembly und ist ohne das Paket einfach nicht da.
    /// Dann loest <see cref="JointBackend.Auto"/> auf Articulation Bodies auf,
    /// ohne dass hier etwas davon wissen muss.
    ///
    /// Dasselbe Muster wie bei <c>IKinematicState</c> und
    /// <c>VisualMaterial</c>: Die Schnittstelle steht vor dem Gate, nur die
    /// Umsetzung dahinter.
    /// </summary>
    public interface IJointActuatorBackend
    {
        /// <summary>Welche Art, damit JointBackend.Drives weiter waehlbar bleibt.</summary>
        JointBackend Kind { get; }

        /// <summary>Gibt es unter dieser Wurzel brauchbare Gelenke dieses Backends?</summary>
        bool IsPresent(Transform root);

        /// <summary>Alle brauchbaren Gelenke einsammeln, in Hierarchiereihenfolge.</summary>
        void Collect(Transform root, List<IJointActuator> into);

        /// <summary>Eine einzelne Komponente einpacken, oder null.</summary>
        IJointActuator Wrap(Component component);
    }

    public static class RobotChainBuilder
    {
        private static readonly List<IJointActuatorBackend> Backends =
            new List<IJointActuatorBackend> { new ArticulationBackend() };

        /// <summary>
        /// Meldet ein Antriebssystem an. Mehrfachaufrufe mit demselben Typ
        /// sind harmlos -- in Unity laufen Anmeldungen je nach Domaenenneuladen
        /// mehrfach.
        /// </summary>
        public static void Register(IJointActuatorBackend backend)
        {
            if (backend == null) return;
            foreach (var b in Backends)
                if (b.GetType() == backend.GetType()) return;
            Backends.Add(backend);
        }

        /// <summary>Packt eine Komponente in ein Gelenk ein, oder null.</summary>
        public static IJointActuator Wrap(Component component)
        {
            if (component == null) return null;
            foreach (var b in Backends)
            {
                var a = b.Wrap(component);
                if (a != null) return a;
            }
            return null;
        }

        /// <summary>Namen, unter denen Robotermodelle ihren Werkzeugpunkt ueblicherweise fuehren.</summary>
        private static readonly string[] TcpNames =
        {
            "tcp", "tool0", "tool_0", "flange", "ee_link", "end_effector", "endeffector",
            "eef", "eef_link", "tool_link", "link_ee", "hand", "gripper_base", "tool"
        };

        /// <summary>
        /// Loest <see cref="JointBackend.Auto"/> fuer ein konkretes Modell auf.
        ///
        /// Gefragt werden die angemeldeten Backends, und zwar in
        /// Anmeldereihenfolge mit einer Ausnahme: Articulation Bodies sind das
        /// Rueckfallsystem und kommen zuletzt. Liegen in einem Modell beide
        /// vor -- etwa nach einem URDF-Import, auf den jemand Drives gesetzt
        /// hat --, gewinnen die Drives, weil sie ruhiger laufen.
        /// </summary>
        public static JointBackend Resolve(Transform root, JointBackend wanted)
        {
            if (wanted != JointBackend.Auto) return wanted;

            foreach (var b in Backends)
                if (b.Kind != JointBackend.ArticulationBodies && b.IsPresent(root))
                    return b.Kind;

            return JointBackend.ArticulationBodies;
        }

        /// <summary>Alle beweglichen Gelenke, in Hierarchiereihenfolge (Eltern vor Kindern).</summary>
        public static List<IJointActuator> FindActuators(Transform root, JointBackend backend)
        {
            var list = new List<IJointActuator>();
            if (backend == JointBackend.Auto) backend = Resolve(root, backend);

            foreach (var b in Backends)
            {
                if (b.Kind != backend) continue;
                b.Collect(root, list);
                return list;
            }

            // Das gewuenschte Backend ist nicht angemeldet -- bei Drives ohne
            // realvirtual der Normalfall. Leise leer zurueckgeben waere hier
            // falsch: Der Aufrufer sucht sonst den Fehler in der Hierarchie.
            Debug.LogWarning($"[RobotChainBuilder] Backend {backend} is not registered. "
                             + "For Drives that usually means: realvirtual Starter is missing "
                             + "from the project. Registered are: "
                             + string.Join(", ", Backends.Select(x => x.Kind.ToString())));
            return list;
        }

        /// <summary>
        /// Articulation Bodies, das Rueckfallsystem. Braucht kein Fremdpaket
        /// und ist deshalb fest angemeldet.
        /// </summary>
        private sealed class ArticulationBackend : IJointActuatorBackend
        {
            public JointBackend Kind => JointBackend.ArticulationBodies;

            public bool IsPresent(Transform root)
                => root.GetComponentsInChildren<ArticulationBody>(true)
                       .Any(ArticulationJointActuator.IsJoint);

            public void Collect(Transform root, List<IJointActuator> into)
            {
                foreach (var b in root.GetComponentsInChildren<ArticulationBody>(true))
                    if (ArticulationJointActuator.IsJoint(b))
                        into.Add(new ArticulationJointActuator(b));
            }

            public IJointActuator Wrap(Component component)
                => component is ArticulationBody b && ArticulationJointActuator.IsJoint(b)
                    ? new ArticulationJointActuator(b) : null;
        }

        /// <summary>
        /// Sucht den Werkzeugpunkt: zuerst nach ueblichen Namen, sonst das
        /// tiefste Glied hinter dem Gelenk mit den meisten Vorgaengern.
        /// </summary>
        public static Transform FindTcp(Transform root, IList<IJointActuator> actuators)
        {
            var jointSet = new HashSet<Transform>(actuators.Select(a => a.Transform));

            // 1. Nach Namen — von allen Treffern der mit den meisten Gelenken davor.
            Transform named = null;
            int namedDepth = -1;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (!TcpNames.Any(k => n == k || n.EndsWith("_" + k) || n.EndsWith("/" + k))) continue;
                int depth = CountJointAncestors(t, root, jointSet);
                if (depth > namedDepth) { named = t; namedDepth = depth; }
            }
            if (named != null && namedDepth > 0) return named;

            // 2. Das Gelenk am Ende der laengsten Kette ...
            if (actuators.Count == 0) return root;
            var tip = actuators
                .OrderByDescending(a => CountJointAncestors(a.Transform, root, jointSet))
                .First().Transform;

            // ... und darunter das tiefste Glied, das kein weiteres Gelenk mehr hat.
            Transform best = tip;
            int bestDepth = 0;
            foreach (var t in tip.GetComponentsInChildren<Transform>(true))
            {
                if (t == tip || HasJointBetween(t, tip, jointSet)) continue;
                int d = Depth(t, tip);
                if (d > bestDepth) { best = t; bestDepth = d; }
            }
            return best;
        }

        /// <summary>Ergebnis von <see cref="TryBuild"/>.</summary>
        public sealed class Result
        {
            public SerialChain Chain;

            /// <summary>Zu jedem Kettengelenk der Index in der uebergebenen Gelenkliste.</summary>
            public int[] ChainToActuator;

            /// <summary>Der Rahmen, auf den sich die Kette bezieht: Elternobjekt des ersten Gelenks.</summary>
            public Transform Base;
        }

        /// <summary>
        /// Baut die Kette vom Fuss bis zum Werkzeugpunkt.
        /// </summary>
        /// <param name="problem">Grund, falls es nicht klappt — lesbar fuer Anwender.</param>
        public static bool TryBuild(IList<IJointActuator> actuators, Transform tcp,
                                    out Result result, out string problem)
        {
            result = null;
            problem = null;

            if (tcp == null) { problem = "Kein Werkzeugpunkt gefunden."; return false; }

            // Gelenke auf dem Weg vom Werkzeug zum Fuss.
            var indexOf = new Dictionary<Transform, int>();
            for (int i = 0; i < actuators.Count; i++) indexOf[actuators[i].Transform] = i;

            var path = new List<int>();
            for (Transform t = tcp; t != null; t = t.parent)
                if (indexOf.TryGetValue(t, out int idx)) path.Add(idx);
            path.Reverse();

            if (path.Count == 0)
            {
                problem = $"No movable joint lies between base and tool point '{tcp.name}'.";
                return false;
            }

            Transform basis = actuators[path[0]].Transform.parent;
            if (basis == null)
            {
                problem = "The first joint has no parent object the chain could refer to.";
                return false;
            }

            var joints = new ChainJoint[path.Count];
            Pose previous = new Pose(basis.position, basis.rotation);
            Pose last = previous;

            for (int c = 0; c < path.Count; c++)
            {
                IJointActuator a = actuators[path[c]];
                Vector3 axis = a.AxisInOwnFrame.normalized;
                float q = a.Position;
                Pose now = new Pose(a.Transform.position, a.Transform.rotation);

                // Die Bewegung dieses Gelenks herausrechnen: Das ist die Lage
                // in seiner Nullstellung, bei unveraenderten Vorgaengern.
                Pose rest = a.Kind == JointKind.Revolute
                    ? new Pose(now.position, now.rotation * Quaternion.AngleAxis(-q * Mathf.Rad2Deg, axis))
                    : new Pose(now.position - now.rotation * (axis * q), now.rotation);

                Pose origin = SerialChain.Relative(previous, rest);

                joints[c] = new ChainJoint
                {
                    Name = a.Name,
                    Kind = a.Kind,
                    OriginPosition = origin.position,
                    OriginRotation = origin.rotation,
                    Axis = axis,
                    Lower = a.HasLimits ? a.Lower : 0f,
                    Upper = a.HasLimits ? a.Upper : 0f
                };

                previous = now;
                last = now;
            }

            Pose tool = SerialChain.Relative(last, new Pose(tcp.position, tcp.rotation));

            result = new Result
            {
                Chain = new SerialChain
                {
                    Joints = joints,
                    TcpPosition = tool.position,
                    TcpRotation = tool.rotation
                },
                ChainToActuator = path.ToArray(),
                Base = basis
            };
            return true;
        }

        private static int CountJointAncestors(Transform t, Transform root, HashSet<Transform> joints)
        {
            int n = 0;
            for (Transform p = t; p != null && p != root.parent; p = p.parent)
                if (joints.Contains(p)) n++;
            return n;
        }

        private static bool HasJointBetween(Transform t, Transform upTo, HashSet<Transform> joints)
        {
            for (Transform p = t; p != null && p != upTo; p = p.parent)
                if (joints.Contains(p)) return true;
            return false;
        }

        private static int Depth(Transform t, Transform upTo)
        {
            int d = 0;
            for (Transform p = t; p != null && p != upTo; p = p.parent) d++;
            return d;
        }
    }
}
