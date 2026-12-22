using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SmartXR.BehaviorTrees
{
    /// <summary>
    /// Bedienfeld, in dem ein Ablauf gebaut, gestartet und beobachtet wird —
    /// in der Szene, also auch in VR.
    ///
    /// WARUM IN DER SZENE UND NICHT IM EDITOR
    /// --------------------------------------
    /// Der Ablauf ist Lehrstoff, nicht Entwicklungsarbeit. Wer lernen soll,
    /// wie ein Roboterprogramm aufgebaut ist, muss es selbst
    /// zusammenstellen, starten und dabei sehen, welcher Schritt gerade
    /// laeuft und wo es haengt. Deshalb steht die Oberflaeche dort, wo der
    /// Roboter steht.
    ///
    /// WAS SIE NICHT IST
    /// -----------------
    /// Kein Ersatz fuer Groot2. Sie baut dieselben XML-Dateien, die Groot2
    /// liest, und beschraenkt sich auf das, was im Unterricht gebraucht
    /// wird: Reihenfolge, Notnagel, Wiederholung, Bedingung, Bewegung,
    /// Warten, Signale. Wer mehr braucht, nimmt die Datei und einen
    /// richtigen Editor.
    ///
    /// EINRICHTEN
    /// ----------
    /// Auf ein GameObject mit <see cref="UIDocument"/> setzen und dort
    /// PanelSettings eintragen — wie die uebrigen Bedienfelder in diesem
    /// Projekt. Eine UXML-Datei braucht es nicht.
    ///
    /// Ausfuehrer: Liegt ein ROS-Ausfuehrer in der Szene, nimmt das Feld
    /// ihn. Sonst rechnet es den Ablauf selbst. Umschalten geht jederzeit.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class BtEditorPanel : MonoBehaviour
    {
        [Tooltip("Leer lassen: nimmt den Beispielablauf.")]
        public bool StartWithExample = true;

        [Tooltip("Ziel fuer Bewegungsbausteine, wenn in Unity gerechnet wird. "
                 + "Darf leer sein; dann scheitern nur diese Bausteine.")]
        public MonoBehaviour MotionTarget;

        private static readonly Color Grau = new Color(0.45f, 0.45f, 0.45f);
        private static readonly Color Gelb = new Color(0.95f, 0.75f, 0.15f);
        private static readonly Color Gruen = new Color(0.25f, 0.70f, 0.30f);
        private static readonly Color Rot = new Color(0.85f, 0.25f, 0.20f);

        private readonly LocalBtRunner _local = new LocalBtRunner();
        private IBtBackend _backend;

        /// <summary>
        /// Zustand des gerade gewaehlten Backends, oder null.
        ///
        /// Nur zum Mitlesen -- die Kursanbindung beobachtet damit, ob ein Baum
        /// gelaufen ist. Umgeschaltet wird weiterhin ueber die Tafel.
        /// </summary>
        public BtStatus CurrentStatus => _backend?.Status;
        private BtTree _tree;
        private BtNode _selected;

        private VisualElement _rows, _palette;
        private Label _state, _message, _backendLabel;
        private readonly Dictionary<BtNode, VisualElement> _dots =
            new Dictionary<BtNode, VisualElement>();
        private bool _built;

        private void OnEnable()
        {
            _tree = StartWithExample ? BtCatalog.ExampleTree() : new BtTree();
            _local.Motion = MotionTarget as IBtMotionTarget;
            _backend = _local;
            _local.Load(_tree);
        }

        private void Update()
        {
            if (!_built) Build();
            if (!_built) return;

            // Von selbst auf ROS umschalten, sobald der Stapel da ist.
            IBtBackend bevorzugt = BtBackends.Preferred(_local);
            if (bevorzugt != _backend && _backend.Status.State != BtRunState.Running)
                Switch(bevorzugt);

            foreach (IBtBackend b in BtBackends.All) b?.Update();
            _local.Update();

            Refresh();
        }

        // ------------------------------------------------------------------
        // Aufbau
        // ------------------------------------------------------------------

        private void Build()
        {
            var doc = GetComponent<UIDocument>();
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;

            root.Clear();
            root.style.flexDirection = FlexDirection.Column;
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            var titel = new Label("Ablauf") { style = { unityFontStyleAndWeight = FontStyle.Bold, fontSize = 18 } };
            root.Add(titel);

            // Kopfzeile: Zustand und Ausfuehrer
            var kopf = Zeile();
            _state = new Label("—") { style = { unityFontStyleAndWeight = FontStyle.Bold, minWidth = 130 } };
            _backendLabel = new Label("") { style = { flexGrow = 1, color = Grau } };
            kopf.Add(_state);
            kopf.Add(_backendLabel);
            root.Add(kopf);

            // Schaltflaechen
            var leiste = Zeile();
            leiste.Add(new Button(Senden) { text = "Senden" });
            leiste.Add(new Button(Starten) { text = "Start" });
            leiste.Add(new Button(Stoppen) { text = "Stop" });
            leiste.Add(new Button(Beispiel) { text = "Beispiel" });
            leiste.Add(new Button(Leeren) { text = "Leeren" });
            leiste.Add(new Button(Umschalten) { text = "Ausfuehrer wechseln" });
            root.Add(leiste);

            // Zwei Spalten: links Bausteine, rechts der Ablauf
            var spalten = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };
            root.Add(spalten);

            _palette = new ScrollView { style = { minWidth = 170, maxWidth = 190 } };
            spalten.Add(Rahmen("Bausteine", _palette));

            _rows = new ScrollView { style = { flexGrow = 1 } };
            spalten.Add(Rahmen("Schritte", _rows));

            _message = new Label("") { style = { whiteSpace = WhiteSpace.Normal, color = Grau } };
            root.Add(_message);

            BuildPalette();
            BuildRows();
            _built = true;
        }

        private static VisualElement Zeile()
        {
            return new VisualElement
            {
                style = { flexDirection = FlexDirection.Row, marginTop = 4, marginBottom = 2 }
            };
        }

        private static VisualElement Rahmen(string titel, VisualElement inhalt)
        {
            var box = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column, flexGrow = 1, marginRight = 6,
                    paddingLeft = 4, paddingRight = 4, paddingTop = 2, paddingBottom = 4
                }
            };
            box.Add(new Label(titel) { style = { unityFontStyleAndWeight = FontStyle.Bold } });
            inhalt.style.flexGrow = 1;
            box.Add(inhalt);
            return box;
        }

        private void BuildPalette()
        {
            _palette.Clear();
            foreach (BtNodeDefinition def in BtCatalog.All)
            {
                BtNodeDefinition d = def;
                var b = new Button(() => Insert(d)) { text = d.Label, tooltip = d.Description };
                b.style.marginBottom = 1;
                b.style.unityTextAlign = TextAnchor.MiddleLeft;
                _palette.Add(b);
            }
            _palette.Add(new Label("Angeklickter Schritt bestimmt, wo der naechste landet.")
            {
                style = { whiteSpace = WhiteSpace.Normal, color = Grau, marginTop = 6, fontSize = 10 }
            });
        }

        private void BuildRows()
        {
            _rows.Clear();
            _dots.Clear();
            if (_tree?.Root == null) return;
            _tree.MakeNamesUnique();
            AddRow(_tree.Root, 0);
        }

        private void AddRow(BtNode node, int tiefe)
        {
            var zeile = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row, alignItems = Align.Center,
                    marginLeft = tiefe * 14, marginBottom = 1, paddingLeft = 2
                }
            };
            if (node == _selected)
                zeile.style.backgroundColor = new Color(1f, 1f, 1f, 0.10f);

            var punkt = new VisualElement
            {
                style =
                {
                    width = 10, height = 10, marginRight = 6, borderTopLeftRadius = 5,
                    borderTopRightRadius = 5, borderBottomLeftRadius = 5,
                    borderBottomRightRadius = 5, backgroundColor = Grau
                }
            };
            _dots[node] = punkt;
            zeile.Add(punkt);

            BtNodeDefinition def = BtCatalog.Find(node.Type);
            var name = new Button(() => Select(node))
            {
                text = node.Name,
                tooltip = def?.Description ?? node.Type,
                style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleLeft }
            };
            zeile.Add(name);

            if (def != null)
            {
                foreach (BtParameter p in def.Parameters)
                {
                    BtParameter param = p;
                    node.Attributes.TryGetValue(param.Attribute, out string wert);
                    var feld = new TextField { value = wert ?? "", tooltip = param.Hint };
                    feld.style.minWidth = 70;
                    feld.style.maxWidth = 120;
                    feld.RegisterValueChangedCallback(e =>
                    {
                        node.Attributes[param.Attribute] = e.newValue;
                        Note("Geaendert — mit Senden uebernehmen.");
                    });
                    zeile.Add(new Label(param.Label) { style = { marginLeft = 6, color = Grau, fontSize = 10 } });
                    zeile.Add(feld);
                }
            }

            if (node != _tree.Root)
            {
                zeile.Add(Klein("▲", () => Move(node, -1)));
                zeile.Add(Klein("▼", () => Move(node, +1)));
                zeile.Add(Klein("✕", () => Delete(node)));
            }

            _rows.Add(zeile);
            foreach (BtNode kind in new List<BtNode>(node.Children))
                AddRow(kind, tiefe + 1);
        }

        private static Button Klein(string text, System.Action aktion)
        {
            var b = new Button(aktion) { text = text };
            b.style.width = 24;
            b.style.marginLeft = 2;
            return b;
        }

        // ------------------------------------------------------------------
        // Bearbeiten
        // ------------------------------------------------------------------

        private void Select(BtNode node)
        {
            _selected = node;
            BuildRows();
        }

        /// <summary>
        /// Fuegt einen Baustein ein: in den angeklickten Schritt, wenn der
        /// Kinder aufnehmen kann, sonst daneben. Das ist die Regel, die am
        /// wenigsten ueberrascht.
        /// </summary>
        private void Insert(BtNodeDefinition def)
        {
            if (_tree?.Root == null) return;
            BtNode neu = def.CreateNode();

            BtNode ziel = _selected ?? _tree.Root;
            BtNodeDefinition zielDef = BtCatalog.Find(ziel.Type);
            bool nimmtKinder = zielDef != null && zielDef.TakesChildren
                               && !(zielDef.OneChildOnly && ziel.Children.Count >= 1);

            if (nimmtKinder)
            {
                ziel.Children.Add(neu);
            }
            else
            {
                BtNode eltern = _tree.Root.ParentOf(ziel) ?? _tree.Root;
                int i = eltern.Children.IndexOf(ziel);
                if (i < 0) eltern.Children.Add(neu);
                else eltern.Children.Insert(i + 1, neu);
            }

            _selected = neu;
            BuildRows();
            Note("Eingefuegt: " + def.Label + " — mit Senden uebernehmen.");
        }

        private void Move(BtNode node, int richtung)
        {
            BtNode eltern = _tree.Root.ParentOf(node);
            if (eltern == null) return;
            int i = eltern.Children.IndexOf(node);
            int j = i + richtung;
            if (i < 0 || j < 0 || j >= eltern.Children.Count) return;
            eltern.Children[i] = eltern.Children[j];
            eltern.Children[j] = node;
            BuildRows();
        }

        private void Delete(BtNode node)
        {
            if (_tree.Root.Remove(node))
            {
                if (_selected == node) _selected = null;
                BuildRows();
                Note("Entfernt — mit Senden uebernehmen.");
            }
        }

        private void Beispiel()
        {
            _tree = BtCatalog.ExampleTree();
            _selected = null;
            BuildRows();
            Senden();
        }

        private void Leeren()
        {
            _tree = new BtTree();
            _selected = null;
            BuildRows();
            Note("Leerer Ablauf. Bausteine links anklicken.");
        }

        // ------------------------------------------------------------------
        // Ausfuehren
        // ------------------------------------------------------------------

        private void Senden()
        {
            _backend.Load(_tree);
            Note("Ablauf an " + _backend.Name + " uebergeben.");
        }

        private void Starten()
        {
            _backend.Load(_tree);
            _backend.Start();
        }

        private void Stoppen() => _backend.Stop();

        private void Switch(IBtBackend neu)
        {
            if (neu == null) return;
            _backend.Stop();
            _backend = neu;
            _backend.Load(_tree);
            Note("Ausfuehrer: " + _backend.Name);
        }

        /// <summary>Haendisch zwischen ROS und Unity wechseln.</summary>
        private void Umschalten()
        {
            IBtBackend anderer = _backend == _local ? BtBackends.Preferred(_local) : _local;
            if (anderer == _backend)
            {
                Note("Es gibt gerade nur einen Ausfuehrer: " + _backend.Name);
                return;
            }
            Switch(anderer);
        }

        private void Refresh()
        {
            BtStatus s = _backend.Status;
            _state.text = s.StateText + (s.State == BtRunState.Running ? "  (" + s.Tick + ")" : "");
            _state.style.color = s.State switch
            {
                BtRunState.Running => Gelb,
                BtRunState.Success => Gruen,
                BtRunState.Failure => Rot,
                BtRunState.Error => Rot,
                _ => Grau
            };
            _backendLabel.text = _backend.Name
                                 + (_backend.IsAvailable ? "" : "  — nicht erreichbar");

            foreach (var kv in _dots)
            {
                kv.Value.style.backgroundColor = s.Of(kv.Key) switch
                {
                    BtNodeStatus.Running => Gelb,
                    BtNodeStatus.Success => Gruen,
                    BtNodeStatus.Failure => Rot,
                    _ => Grau
                };
            }

            if (!string.IsNullOrEmpty(s.Message)) _message.text = s.Message;
        }

        private void Note(string text)
        {
            if (_message != null) _message.text = text;
        }
    }
}
