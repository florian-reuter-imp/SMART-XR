using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SmartXR.BehaviorTrees
{
    /// <summary>Wofuer ein Knoten im Baum steht.</summary>
    public enum BtNodeKind
    {
        /// <summary>Arbeitet seine Kinder der Reihe nach ab (Sequence, Fallback).</summary>
        Control,

        /// <summary>Hat genau ein Kind und veraendert dessen Ergebnis (Repeat, Inverter).</summary>
        Decorator,

        /// <summary>Tut etwas und braucht dafuer Zeit.</summary>
        Action,

        /// <summary>Prueft etwas und antwortet sofort.</summary>
        Condition
    }

    /// <summary>Ein Eingabefeld eines Bausteins, so wie die Oberflaeche es anzeigt.</summary>
    public sealed class BtParameter
    {
        public string Attribute;     // so heisst es im XML
        public string Label;         // so steht es in der Oberflaeche
        public string Default = "";
        public string Hint = "";

        public BtParameter(string attribute, string label, string standard = "", string hinweis = "")
        {
            Attribute = attribute;
            Label = label;
            Default = standard;
            Hint = hinweis;
        }
    }

    /// <summary>
    /// Ein Baustein, den die Oberflaeche anbieten kann. Die Liste davon ist
    /// der Katalog; sie muss zu den Knoten passen, die der Server kennt.
    /// </summary>
    public sealed class BtNodeDefinition
    {
        public string Type;          // Registrierungsname, etwa "MoveToJoints"
        public string Label;         // Anzeigename, etwa "Gelenkziel fahren"
        public BtNodeKind Kind;
        public string Description = "";
        public readonly List<BtParameter> Parameters = new List<BtParameter>();

        public BtNodeDefinition(string type, string label, BtNodeKind kind, string beschreibung = "")
        {
            Type = type;
            Label = label;
            Kind = kind;
            Description = beschreibung;
        }

        public BtNodeDefinition With(string attribute, string label, string standard = "",
                                     string hinweis = "")
        {
            Parameters.Add(new BtParameter(attribute, label, standard, hinweis));
            return this;
        }

        public bool TakesChildren => Kind == BtNodeKind.Control || Kind == BtNodeKind.Decorator;
        public bool OneChildOnly => Kind == BtNodeKind.Decorator;

        public BtNode CreateNode()
        {
            var node = new BtNode { Type = Type, Kind = Kind, Name = Label };
            foreach (BtParameter p in Parameters)
                node.Attributes[p.Attribute] = p.Default;
            return node;
        }
    }

    /// <summary>Ein Knoten im gebauten Ablauf.</summary>
    public sealed class BtNode
    {
        public string Type = "Sequence";
        public BtNodeKind Kind = BtNodeKind.Control;

        /// <summary>
        /// Anzeigename. Er landet als <c>name</c> im XML und kommt im Zustand
        /// des Servers zurueck — darueber findet die Oberflaeche heraus,
        /// welche Zeile gerade laeuft. Deshalb wird er eindeutig gemacht.
        /// </summary>
        public string Name = "";

        public readonly Dictionary<string, string> Attributes = new Dictionary<string, string>();
        public readonly List<BtNode> Children = new List<BtNode>();

        public BtNode Add(BtNode kind)
        {
            Children.Add(kind);
            return this;
        }

        /// <summary>Alle Knoten des Teilbaums, Elternteil vor Kindern.</summary>
        public IEnumerable<BtNode> Flatten()
        {
            yield return this;
            foreach (BtNode kind in Children)
                foreach (BtNode tiefer in kind.Flatten())
                    yield return tiefer;
        }

        public bool Remove(BtNode gesucht)
        {
            if (Children.Remove(gesucht)) return true;
            foreach (BtNode kind in Children)
                if (kind.Remove(gesucht)) return true;
            return false;
        }

        public BtNode ParentOf(BtNode gesucht)
        {
            if (Children.Contains(gesucht)) return this;
            foreach (BtNode kind in Children)
            {
                BtNode treffer = kind.ParentOf(gesucht);
                if (treffer != null) return treffer;
            }
            return null;
        }
    }

    /// <summary>
    /// Ein Ablauf mit Wurzel, der sich als XML von BehaviorTree.CPP
    /// schreiben laesst.
    ///
    /// Das XML ist bewusst das Austauschformat und nicht ein eigenes:
    /// Derselbe Ablauf laeuft im Server, laesst sich als Datei ablegen und
    /// in Groot2 oeffnen. Die Oberflaeche hier ist damit austauschbar — und
    /// genau das war der Grund, sie selbst zu bauen statt sich an einen
    /// kommerziellen Editor zu binden.
    /// </summary>
    public sealed class BtTree
    {
        public string Id = "MainTree";
        public BtNode Root = new BtNode { Type = "Sequence", Kind = BtNodeKind.Control, Name = "Flow" };

        /// <summary>
        /// Macht alle Namen eindeutig. Notwendig, weil der Zustand des
        /// Servers ueber den Namen zugeordnet wird und zwei Zeilen "Fahren"
        /// sonst nicht zu unterscheiden waeren.
        /// </summary>
        public void MakeNamesUnique()
        {
            var gesehen = new Dictionary<string, int>();
            foreach (BtNode n in Root.Flatten())
            {
                string basis = string.IsNullOrWhiteSpace(n.Name) ? n.Type : n.Name;
                if (!gesehen.TryGetValue(basis, out int zahl))
                {
                    gesehen[basis] = 1;
                    n.Name = basis;
                }
                else
                {
                    gesehen[basis] = zahl + 1;
                    n.Name = basis + " " + (zahl + 1).ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        /// <summary>
        /// Schreibt den Baum als XML von BehaviorTree.CPP v4.
        ///
        /// Mit <paramref name="nodesModel"/> kommt ein <c>TreeNodesModel</c>
        /// dazu: die Beschreibung der eigenen Knotentypen mit ihren Ports.
        /// Groot2 braucht sie, um eine Datei ohne den Server zu oeffnen;
        /// eingebaute Knoten wie Sequence kennt es selbst.
        /// </summary>
        public string ToXml(bool nodesModel = true)
        {
            MakeNamesUnique();
            var sb = new StringBuilder();
            sb.Append("<root BTCPP_format=\"4\" main_tree_to_execute=\"").Append(Escape(Id))
              .Append("\">\n  <BehaviorTree ID=\"").Append(Escape(Id)).Append("\">\n");
            Write(sb, Root, 4);
            sb.Append("  </BehaviorTree>\n");
            if (nodesModel) WriteNodesModel(sb);
            sb.Append("</root>\n");
            return sb.ToString();
        }

        /// <summary>
        /// Alle eigenen Typen des Katalogs, dazu jeder fremde Typ im Baum.
        /// Die Ports entsprechen denen, die bt_server.cpp anmeldet.
        /// </summary>
        private void WriteNodesModel(StringBuilder sb)
        {
            var geschrieben = new HashSet<string>();
            sb.Append("  <TreeNodesModel>\n");
            foreach (BtNodeDefinition d in BtCatalog.All)
            {
                if (BtCatalog.IsBuiltin(d.Type) || !geschrieben.Add(d.Type)) continue;
                string art = ModelKind(d.Kind);
                sb.Append("    <").Append(art).Append(" ID=\"").Append(Escape(d.Type)).Append('"');
                if (d.Parameters.Count == 0)
                {
                    sb.Append("/>\n");
                    continue;
                }
                sb.Append(">\n");
                foreach (BtParameter p in d.Parameters)
                {
                    sb.Append("      <input_port name=\"").Append(Escape(p.Attribute)).Append("\">")
                      .Append(Escape(string.IsNullOrEmpty(p.Hint) ? p.Label : p.Hint))
                      .Append("</input_port>\n");
                }
                sb.Append("    </").Append(art).Append(">\n");
            }
            foreach (BtNode n in Root.Flatten())
            {
                if (BtCatalog.IsBuiltin(n.Type) || !geschrieben.Add(n.Type)) continue;
                sb.Append("    <").Append(ModelKind(n.Kind)).Append(" ID=\"")
                  .Append(Escape(n.Type)).Append("\"/>\n");
            }
            sb.Append("  </TreeNodesModel>\n");
        }

        private static string ModelKind(BtNodeKind k) => k switch
        {
            BtNodeKind.Control => "Control",
            BtNodeKind.Decorator => "Decorator",
            BtNodeKind.Condition => "Condition",
            _ => "Action"
        };

        /// <summary>
        /// Liest XML von BehaviorTree.CPP v4: den Baum aus
        /// <c>main_tree_to_execute</c>, sonst den ersten. TreeNodesModel und
        /// Kommentare werden uebergangen. Wirft bei unlesbarem XML.
        /// </summary>
        public static BtTree FromXml(string xml)
        {
            var doc = new System.Xml.XmlDocument();
            doc.LoadXml(xml);
            System.Xml.XmlElement wurzel = doc.DocumentElement;
            if (wurzel == null) throw new FormatException("XML without a root element.");

            string haupt = wurzel.GetAttribute("main_tree_to_execute");
            System.Xml.XmlElement baumElement = null;
            foreach (System.Xml.XmlNode k in wurzel.ChildNodes)
            {
                if (!(k is System.Xml.XmlElement e) || e.Name != "BehaviorTree") continue;
                if (baumElement == null || e.GetAttribute("ID") == haupt) baumElement = e;
            }
            if (baumElement == null) throw new FormatException("No <BehaviorTree> in the XML.");

            System.Xml.XmlElement erster = null;
            foreach (System.Xml.XmlNode k in baumElement.ChildNodes)
                if (k is System.Xml.XmlElement e) { erster = e; break; }
            if (erster == null) throw new FormatException("The <BehaviorTree> is empty.");

            var baum = new BtTree { Id = baumElement.GetAttribute("ID") };
            if (string.IsNullOrEmpty(baum.Id)) baum.Id = "MainTree";
            baum.Root = Lesen(erster);
            return baum;
        }

        private static BtNode Lesen(System.Xml.XmlElement e)
        {
            BtNodeDefinition def = BtCatalog.Find(e.Name);
            var n = new BtNode
            {
                Type = e.Name,
                Kind = def != null ? def.Kind : BtNodeKind.Action,
                Name = e.HasAttribute("name") ? e.GetAttribute("name") : e.Name
            };
            foreach (System.Xml.XmlAttribute a in e.Attributes)
                if (a.Name != "name") n.Attributes[a.Name] = a.Value;
            foreach (System.Xml.XmlNode k in e.ChildNodes)
                if (k is System.Xml.XmlElement kind) n.Children.Add(Lesen(kind));
            return n;
        }

        private static void Write(StringBuilder sb, BtNode node, int einzug)
        {
            string raum = new string(' ', einzug);
            sb.Append(raum).Append('<').Append(node.Type);
            if (!string.IsNullOrEmpty(node.Name))
                sb.Append(" name=\"").Append(Escape(node.Name)).Append('"');
            foreach (var kv in node.Attributes)
            {
                if (string.IsNullOrEmpty(kv.Value)) continue;
                sb.Append(' ').Append(kv.Key).Append("=\"").Append(Escape(kv.Value)).Append('"');
            }

            if (node.Children.Count == 0)
            {
                sb.Append("/>\n");
                return;
            }

            sb.Append(">\n");
            foreach (BtNode kind in node.Children)
                Write(sb, kind, einzug + 2);
            sb.Append(raum).Append("</").Append(node.Type).Append(">\n");
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                    .Replace("\"", "&quot;");
        }
    }

    /// <summary>
    /// Welche Bausteine die Oberflaeche anbietet.
    ///
    /// Der Katalog ist offen: Wer eigene Knoten im Server registriert, traegt
    /// sie hier nach, und sie erscheinen in der Liste. Die Grundausstattung
    /// deckt ab, was man fuer einen Fertigungsablauf braucht — Bewegen,
    /// Warten, Sensor abfragen, Stellsignal setzen.
    /// </summary>
    public static class BtCatalog
    {
        private static readonly List<BtNodeDefinition> Eintraege = new List<BtNodeDefinition>();

        static BtCatalog()
        {
            Add(new BtNodeDefinition("Sequence", "Sequence", BtNodeKind.Control,
                "Runs the children top to bottom. Stops at the first failure."));
            Add(new BtNodeDefinition("Fallback", "Fallback", BtNodeKind.Control,
                "Tries the children in turn until one succeeds."));
            Add(new BtNodeDefinition("ReactiveSequence", "Reactive sequence", BtNodeKind.Control,
                "Like Sequence, but starts again at the first child on every tick. "
                + "At most one child may be running."));
            Add(new BtNodeDefinition("ReactiveFallback", "Reactive fallback", BtNodeKind.Control,
                "Like Fallback, but starts again at the first child on every tick. "
                + "At most one child may be running."));
            Add(new BtNodeDefinition("Repeat", "Repeat", BtNodeKind.Decorator,
                "Repeats its child. -1 means forever.")
                .With("num_cycles", "Durchlaeufe", "-1"));
            Add(new BtNodeDefinition("Inverter", "Invert", BtNodeKind.Decorator,
                "Swaps success and failure of the child."));

            Add(new BtNodeDefinition("MoveToJoints", "Move to joints", BtNodeKind.Action,
                "Moves all axes to the given angles. Planning happens in ROS.")
                .With("joints", "Angles (rad)", "0;0;0;0;0", "Separated by semicolons, one per axis"));
            Add(new BtNodeDefinition("MoveToPose", "Move to pose", BtNodeKind.Action,
                "Moves the tool point to a pose. MoveIt does the inverse kinematics.")
                .With("pose", "x;y;z;qx;qy;qz;qw", "0.2;0;0.2;0;0;0;1", "Im Roboterfuss"));
            Add(new BtNodeDefinition("Wait", "Wait", BtNodeKind.Action, "Pauses for a while.")
                .With("seconds", "Sekunden", "1.0"));
            Add(new BtNodeDefinition("WaitForSignal", "Wait for signal", BtNodeKind.Action,
                "Waits until a sensor reports true.")
                .With("signal", "Signal", "teil_da")
                .With("timeout", "Abbruch nach (s)", "0", "0 heisst: endlos warten"));
            Add(new BtNodeDefinition("CheckSignal", "Check signal", BtNodeKind.Condition,
                "Queries a sensor without waiting.")
                .With("signal", "Signal", "teil_da"));
            Add(new BtNodeDefinition("SetSignal", "Set signal", BtNodeKind.Action,
                "Sets an actuator signal, such as a gripper.")
                .With("signal", "Signal", "greifer")
                .With("value", "Wert", "true", "true oder false"));
        }

        public static IReadOnlyList<BtNodeDefinition> All => Eintraege;

        /// <summary>
        /// In BehaviorTree.CPP v4 eingebaut: Groot2 kennt diese Typen ohne
        /// TreeNodesModel, und der Server muss sie nicht anmelden.
        /// </summary>
        public static bool IsBuiltin(string type)
            => type == "Sequence" || type == "Fallback"
               || type == "ReactiveSequence" || type == "ReactiveFallback"
               || type == "Inverter" || type == "Repeat";

        public static void Add(BtNodeDefinition definition)
        {
            Eintraege.RemoveAll(e => e.Type == definition.Type);
            Eintraege.Add(definition);
        }

        public static BtNodeDefinition Find(string type)
        {
            foreach (BtNodeDefinition e in Eintraege)
                if (e.Type == type) return e;
            return null;
        }

        /// <summary>Beispielablauf, damit die Oberflaeche nicht leer startet.</summary>
        public static BtTree ExampleTree()
        {
            var baum = new BtTree();
            baum.Root.Name = "Pick and place";
            baum.Root.Add(Node("WaitForSignal", ("signal", "teil_da"), ("timeout", "60")));
            baum.Root.Add(Node("MoveToJoints", ("joints", "0;-0.4;0.8;0;0")));
            baum.Root.Add(Node("SetSignal", ("signal", "greifer"), ("value", "true")));
            baum.Root.Add(Node("Wait", ("seconds", "0.5")));
            baum.Root.Add(Node("MoveToJoints", ("joints", "1.2;-0.4;0.8;0;0")));
            baum.Root.Add(Node("SetSignal", ("signal", "greifer"), ("value", "false")));
            baum.Root.Add(Node("MoveToJoints", ("joints", "0;0;0;0;0")));
            return baum;
        }

        private static BtNode Node(string type, params (string, string)[] werte)
        {
            BtNodeDefinition def = Find(type);
            BtNode node = def != null
                ? def.CreateNode()
                : new BtNode { Type = type, Kind = BtNodeKind.Action, Name = type };
            foreach ((string k, string v) in werte)
                node.Attributes[k] = v;
            return node;
        }
    }
}
