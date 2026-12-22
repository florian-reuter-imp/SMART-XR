using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SmartXR.BehaviorTrees
{
    /// <summary>
    /// Fuehrt einen Ablauf in Unity aus, ohne ROS.
    ///
    /// Warum ueberhaupt? Weil ein Lehrsystem nicht an einem Docker-Stapel
    /// haengen soll. Wer nur zeigen will, wie ein Verhaltensbaum arbeitet,
    /// braucht keinen Roboter dafuer. Und wenn einer da ist, uebernimmt ihn
    /// ein <see cref="IBtMotionTarget"/>.
    ///
    /// DIESELBEN REGELN WIE BehaviorTree.CPP v4
    /// ----------------------------------------
    /// Jeder Knoten heisst im XML so, wie er sich verhaelt, und verhaelt sich
    /// wie der gleichnamige Knoten in BehaviorTree.CPP v4. Nachgebildet sind
    /// die Regeln aus sequence_node.cpp, fallback_node.cpp,
    /// reactive_sequence.cpp, reactive_fallback.cpp, inverter_node.cpp,
    /// repeat_node.cpp, action_node.cpp (StatefulActionNode) und
    /// control_node.cpp (haltChild, resetChildren):
    ///
    ///   Sequence, Fallback: merken sich das laufende Kind und ticken
    ///     fertige Kinder nicht erneut. Am Ende werden alle Kinder auf Idle
    ///     gesetzt.
    ///   ReactiveSequence, ReactiveFallback: beginnen jeden Tick beim ersten
    ///     Kind. Laeuft ein Kind, werden alle anderen angehalten; nur eines
    ///     darf laufen, sonst Fehler.
    ///   Zustandsbehaftete Aktionen (Wait, WaitForSignal, MoveToJoints,
    ///     MoveToPose): onStart beim ersten Tick, danach onRunning; ein
    ///     fertiger, nicht zurueckgesetzter Knoten liefert sein Ergebnis
    ///     erneut. Anhalten ruft onHalted.
    ///   Nach einem fertigen Tick wird die Wurzel auf Idle gesetzt
    ///     (Tree::tickRoot).
    ///
    /// Nicht nachgebildet: das Wecksignal, mit dem BehaviorTree.CPP einen
    /// Repeat mit sofort fertigem Kind im selben tickOnce weiterlaufen
    /// laesst. Hier ist das ein Durchlauf je Tick.
    /// </summary>
    public sealed class LocalBtRunner : IBtBackend
    {
        public string Name => "in Unity";
        public bool IsAvailable => true;
        public BtStatus Status { get; } = new BtStatus();

        /// <summary>Optional. Ohne dieses Ziel scheitern Bewegungsknoten.</summary>
        public IBtMotionTarget Motion;

        /// <summary>
        /// Uhr in Sekunden fuer Wait und WaitForSignal. Leer heisst
        /// <c>Time.time</c>. Die Schau setzt ihre anhaltbare Standzeit ein,
        /// die Tests eine feste.
        /// </summary>
        public Func<float> Clock;

        private BtTree _tree;
        private bool _running;
        private readonly Dictionary<BtNode, Zustand> _z = new Dictionary<BtNode, Zustand>();

        private sealed class Zustand
        {
            public BtNodeStatus S;
            public int Index;            // Sequence, Fallback: aktuelles Kind
            public int Laufend = -1;     // Reactive*: das laufende Kind
            public int Zaehler;          // Repeat
            public float Seit;           // Wait, WaitForSignal
            public float Dauer;          // Wait: Sekunden, WaitForSignal: Abbruch
            public string Signal;        // WaitForSignal
        }

        /// <summary>Was dieser Laeufer kennt; alles andere lehnt Load ab.</summary>
        public static readonly string[] SupportedTypes =
        {
            "Sequence", "Fallback", "ReactiveSequence", "ReactiveFallback",
            "Inverter", "Repeat",
            "MoveToJoints", "MoveToPose", "Wait", "WaitForSignal", "CheckSignal", "SetSignal"
        };

        private sealed class LogikFehler : Exception
        {
            public LogikFehler(string text) : base(text) { }
        }

        private float Jetzt => Clock != null ? Clock() : Time.time;

        // ------------------------------------------------------------------
        // IBtBackend
        // ------------------------------------------------------------------

        public void Load(BtTree tree)
        {
            if (_tree != null) Anhalten(_tree.Root);
            _tree = tree;
            _tree?.MakeNamesUnique();
            _running = false;
            Leeren();
            Status.State = _tree == null ? BtRunState.NoTree : BtRunState.Idle;

            // Wie createTreeFromText: Was nicht gebaut werden kann, kommt
            // gar nicht erst zum Laufen.
            string problem = _tree != null ? Pruefen(_tree.Root) : null;
            if (problem != null)
            {
                Status.State = BtRunState.Error;
                Status.Message = problem;
            }
        }

        public void Start()
        {
            if (_tree == null || Status.State == BtRunState.Error) return;
            Anhalten(_tree.Root);
            Leeren();
            _running = true;
            Status.State = BtRunState.Running;
        }

        public void Stop()
        {
            _running = false;
            if (_tree != null) Anhalten(_tree.Root);
            if (Status.State == BtRunState.Running) Status.State = BtRunState.Idle;
        }

        /// <summary>Ein Tick, wie Tree::tickOnce.</summary>
        public void Update()
        {
            if (!_running || _tree == null) return;
            Status.Tick++;

            BtNodeStatus ergebnis;
            try
            {
                ergebnis = Exec(_tree.Root);
            }
            catch (LogikFehler e)
            {
                _running = false;
                Status.State = BtRunState.Error;
                Status.Message = e.Message;
                Anhalten(_tree.Root);
                return;
            }

            if (ergebnis == BtNodeStatus.Success || ergebnis == BtNodeStatus.Failure)
            {
                _running = false;
                Setze(_tree.Root, BtNodeStatus.Idle);   // root->resetStatus()
                Status.State = ergebnis == BtNodeStatus.Success
                    ? BtRunState.Success : BtRunState.Failure;
            }
        }

        // ------------------------------------------------------------------
        // Grundgeruest: executeTick, haltNode, haltChild, resetChildren
        // ------------------------------------------------------------------

        private void Leeren()
        {
            _z.Clear();
            Status.Nodes.Clear();
            Status.LastResults.Clear();
            Status.Tick = 0;
            Status.Message = "";
            if (_tree?.Root == null) return;
            foreach (BtNode n in _tree.Root.Flatten()) Setze(n, BtNodeStatus.Idle);
        }

        private Zustand Z(BtNode n)
        {
            if (!_z.TryGetValue(n, out Zustand z))
            {
                z = new Zustand();
                _z[n] = z;
            }
            return z;
        }

        private BtNodeStatus StatusVon(BtNode n) => Z(n).S;

        private void Setze(BtNode n, BtNodeStatus s)
        {
            Z(n).S = s;
            if (n.Name != null) Status.Nodes[n.Name] = s;
        }

        private BtNodeStatus Exec(BtNode n)
        {
            BtNodeStatus s = Tick(n);
            Setze(n, s);
            if ((s == BtNodeStatus.Success || s == BtNodeStatus.Failure) && n.Name != null)
                Status.LastResults[n.Name] = s;
            return s;
        }

        /// <summary>haltNode: halt() des Knotens, danach resetStatus().</summary>
        private void Anhalten(BtNode n)
        {
            Zustand z = Z(n);
            switch (n.Type)
            {
                case "Sequence":
                case "Fallback":
                case "ReactiveSequence":
                case "ReactiveFallback":
                    z.Index = 0;
                    KinderZuruecksetzen(n);
                    break;
                case "Inverter":
                case "Repeat":
                    z.Zaehler = 0;
                    KinderZuruecksetzen(n);
                    break;
                case "MoveToJoints":
                case "MoveToPose":
                    if (z.S == BtNodeStatus.Running) Motion?.Halt();
                    break;
            }
            Setze(n, BtNodeStatus.Idle);
        }

        /// <summary>haltChild: laufend anhalten, in jedem Fall auf Idle.</summary>
        private void KindAnhalten(BtNode kind)
        {
            if (StatusVon(kind) == BtNodeStatus.Running) Anhalten(kind);
            Setze(kind, BtNodeStatus.Idle);
        }

        private void KinderZuruecksetzen(BtNode n)
        {
            foreach (BtNode k in n.Children) KindAnhalten(k);
        }

        private static string Pruefen(BtNode n)
        {
            if (Array.IndexOf(SupportedTypes, n.Type) < 0)
                return "Unknown node type: " + n.Type;
            bool steuer = n.Type == "Sequence" || n.Type == "Fallback"
                          || n.Type == "ReactiveSequence" || n.Type == "ReactiveFallback";
            bool deko = n.Type == "Inverter" || n.Type == "Repeat";
            if (steuer && n.Children.Count == 0)
                return n.Name + ": a " + n.Type + " needs at least one child.";
            if (deko && n.Children.Count != 1)
                return n.Name + ": a " + n.Type + " needs exactly one child.";
            if (!steuer && !deko && n.Children.Count > 0)
                return n.Name + ": a " + n.Type + " cannot have children.";
            foreach (BtNode k in n.Children)
            {
                string p = Pruefen(k);
                if (p != null) return p;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Die Knoten
        // ------------------------------------------------------------------

        private BtNodeStatus Tick(BtNode n)
        {
            switch (n.Type)
            {
                case "Sequence": return Sequence(n);
                case "Fallback": return Fallback(n);
                case "ReactiveSequence": return Reaktiv(n, sequenz: true);
                case "ReactiveFallback": return Reaktiv(n, sequenz: false);
                case "Inverter": return Inverter(n);
                case "Repeat": return Repeat(n);

                case "CheckSignal":
                {
                    string signal = Text(n, "signal");
                    if (signal.Length == 0) return BtNodeStatus.Failure;
                    return BtSignals.Get(signal) ? BtNodeStatus.Success : BtNodeStatus.Failure;
                }

                case "SetSignal":
                {
                    string signal = Text(n, "signal");
                    if (signal.Length == 0) return BtNodeStatus.Failure;
                    BtSignals.Set(signal, Wahr(Text(n, "value"), true));
                    return BtNodeStatus.Success;
                }

                default:
                    return Zustandsbehaftet(n);
            }
        }

        // sequence_node.cpp
        private BtNodeStatus Sequence(BtNode n)
        {
            Zustand z = Z(n);
            Setze(n, BtNodeStatus.Running);
            while (z.Index < n.Children.Count)
            {
                BtNodeStatus s = Exec(n.Children[z.Index]);
                if (s == BtNodeStatus.Running) return BtNodeStatus.Running;
                if (s == BtNodeStatus.Failure)
                {
                    KinderZuruecksetzen(n);
                    z.Index = 0;
                    return BtNodeStatus.Failure;
                }
                z.Index++;
            }
            KinderZuruecksetzen(n);
            z.Index = 0;
            return BtNodeStatus.Success;
        }

        // fallback_node.cpp
        private BtNodeStatus Fallback(BtNode n)
        {
            Zustand z = Z(n);
            Setze(n, BtNodeStatus.Running);
            while (z.Index < n.Children.Count)
            {
                BtNodeStatus s = Exec(n.Children[z.Index]);
                if (s == BtNodeStatus.Running) return BtNodeStatus.Running;
                if (s == BtNodeStatus.Success)
                {
                    KinderZuruecksetzen(n);
                    z.Index = 0;
                    return BtNodeStatus.Success;
                }
                z.Index++;
            }
            KinderZuruecksetzen(n);
            z.Index = 0;
            return BtNodeStatus.Failure;
        }

        // reactive_sequence.cpp und reactive_fallback.cpp
        private BtNodeStatus Reaktiv(BtNode n, bool sequenz)
        {
            Zustand z = Z(n);
            if (z.S == BtNodeStatus.Idle) z.Laufend = -1;
            Setze(n, BtNodeStatus.Running);

            // Bei der Sequenz geht es nach Erfolg weiter, beim Fallback nach Misserfolg.
            BtNodeStatus weiter = sequenz ? BtNodeStatus.Success : BtNodeStatus.Failure;

            for (int i = 0; i < n.Children.Count; i++)
            {
                BtNodeStatus s = Exec(n.Children[i]);
                if (s == BtNodeStatus.Running)
                {
                    for (int j = 0; j < n.Children.Count; j++)
                        if (j != i) KindAnhalten(n.Children[j]);
                    if (z.Laufend == -1) z.Laufend = i;
                    else if (z.Laufend != i)
                        throw new LogikFehler(n.Name + ": a " + n.Type
                                              + " allows only one running child.");
                    return BtNodeStatus.Running;
                }
                if (s != weiter)
                {
                    KinderZuruecksetzen(n);
                    return s;
                }
            }
            KinderZuruecksetzen(n);
            return weiter;
        }

        // inverter_node.cpp
        private BtNodeStatus Inverter(BtNode n)
        {
            Setze(n, BtNodeStatus.Running);
            BtNodeStatus s = Exec(n.Children[0]);
            if (s == BtNodeStatus.Running) return s;
            KinderZuruecksetzen(n);
            return s == BtNodeStatus.Success ? BtNodeStatus.Failure : BtNodeStatus.Success;
        }

        // repeat_node.cpp, ohne Wecksignal
        private BtNodeStatus Repeat(BtNode n)
        {
            Zustand z = Z(n);
            int ziel = (int)Zahl(n, "num_cycles", -1f);
            bool schleife = z.Zaehler < ziel || ziel == -1;
            Setze(n, BtNodeStatus.Running);

            while (schleife)
            {
                BtNode kind = n.Children[0];
                BtNodeStatus vorher = StatusVon(kind);
                BtNodeStatus s = Exec(kind);
                if (s == BtNodeStatus.Running) return BtNodeStatus.Running;
                if (s == BtNodeStatus.Failure)
                {
                    z.Zaehler = 0;
                    KinderZuruecksetzen(n);
                    return BtNodeStatus.Failure;
                }

                z.Zaehler++;
                schleife = z.Zaehler < ziel || ziel == -1;
                KinderZuruecksetzen(n);
                // BehaviorTree.CPP gibt hier die Kontrolle ab und weckt sich
                // selbst; hier geht es im naechsten Tick weiter.
                if (vorher == BtNodeStatus.Idle && schleife) return BtNodeStatus.Running;
            }
            z.Zaehler = 0;
            return BtNodeStatus.Success;
        }

        // action_node.cpp: StatefulActionNode::tick
        private BtNodeStatus Zustandsbehaftet(BtNode n)
        {
            BtNodeStatus vorher = StatusVon(n);
            if (vorher == BtNodeStatus.Idle) return BeimStart(n);
            if (vorher == BtNodeStatus.Running) return BeimLaufen(n);
            return vorher;
        }

        private BtNodeStatus BeimStart(BtNode n)
        {
            Zustand z = Z(n);
            switch (n.Type)
            {
                case "Wait":
                    z.Dauer = Zahl(n, "seconds", 1f);
                    z.Seit = Jetzt;
                    return BtNodeStatus.Running;

                case "WaitForSignal":
                    z.Signal = Text(n, "signal");
                    z.Dauer = Zahl(n, "timeout", 0f);
                    z.Seit = Jetzt;
                    return BtNodeStatus.Running;

                case "MoveToJoints":
                case "MoveToPose":
                    return BewegungBeginnen(n);
            }
            return BtNodeStatus.Failure;
        }

        private BtNodeStatus BeimLaufen(BtNode n)
        {
            Zustand z = Z(n);
            switch (n.Type)
            {
                case "Wait":
                    return Jetzt - z.Seit >= z.Dauer ? BtNodeStatus.Success : BtNodeStatus.Running;

                case "WaitForSignal":
                    if (BtSignals.Get(z.Signal)) return BtNodeStatus.Success;
                    if (z.Dauer > 0f && Jetzt - z.Seit > z.Dauer) return BtNodeStatus.Failure;
                    return BtNodeStatus.Running;

                case "MoveToJoints":
                case "MoveToPose":
                {
                    BtNodeStatus s = Motion?.Poll() ?? BtNodeStatus.Failure;
                    if (s == BtNodeStatus.Idle)
                    {
                        Status.Message = n.Name + ": the motion target reports no motion.";
                        return BtNodeStatus.Failure;
                    }
                    return s;
                }
            }
            return BtNodeStatus.Failure;
        }

        private BtNodeStatus BewegungBeginnen(BtNode n)
        {
            if (Motion == null)
            {
                Status.Message = "No motion target in the scene: motion nodes need one.";
                return BtNodeStatus.Failure;
            }

            bool ok;
            string problem;
            if (n.Type == "MoveToJoints")
            {
                ok = Motion.BeginJoints(Zahlen(Text(n, "joints")), out problem);
            }
            else
            {
                float[] p = Zahlen(Text(n, "pose"));
                if (p.Length != 7)
                {
                    Status.Message = n.Name + ": a pose needs seven values.";
                    return BtNodeStatus.Failure;
                }
                ok = Motion.BeginPose(new Vector3(p[0], p[1], p[2]),
                                      new Quaternion(p[3], p[4], p[5], p[6]), out problem);
            }

            if (!ok)
            {
                Status.Message = n.Name + ": " + problem;
                return BtNodeStatus.Failure;
            }
            return BtNodeStatus.Running;
        }

        // ------------------------------------------------------------------

        private static string Text(BtNode node, string attribut)
            => node.Attributes.TryGetValue(attribut, out string s) ? s ?? "" : "";

        private static float Zahl(BtNode node, string attribut, float standard)
            => float.TryParse(Text(node, attribut), NumberStyles.Float,
                              CultureInfo.InvariantCulture, out float w) ? w : standard;

        /// <summary>Wie convertFromString&lt;bool&gt;: true, false, 1, 0.</summary>
        private static bool Wahr(string text, bool standard)
        {
            string t = text.Trim().ToLowerInvariant();
            if (t == "true" || t == "1") return true;
            if (t == "false" || t == "0") return false;
            return standard;
        }

        internal static float[] Zahlen(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<float>();
            string[] teile = text.Split(';');
            var werte = new List<float>(teile.Length);
            foreach (string t in teile)
            {
                if (string.IsNullOrWhiteSpace(t)) continue;
                if (float.TryParse(t.Trim(), NumberStyles.Float,
                                   CultureInfo.InvariantCulture, out float w))
                    werte.Add(w);
            }
            return werte.ToArray();
        }
    }
}
