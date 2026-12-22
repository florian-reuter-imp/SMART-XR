using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SmartXR.Kinematics.Drives
{
    /// <summary>
    /// Bedienfeld fuer einen <see cref="RobotController"/>: jedes Gelenk
    /// einzeln per Schieberegler, Pfeiltasten oder Zahleneingabe, dazu der
    /// Werkzeugpunkt per Rueckwaertstransformation.
    ///
    /// Das Feld folgt standardmaessig dem zuletzt gespawnten Roboter und
    /// baut sich bei jedem Wechsel neu auf — es passt sich also an Roboter
    /// mit beliebig vielen Gelenken an.
    ///
    /// EINRICHTEN
    /// ----------
    /// Auf ein GameObject mit <see cref="UIDocument"/> setzen und dort
    /// PanelSettings eintragen. Fuer XR wie die uebrigen Panels in diesem
    /// Projekt: UIDocument auf eine Weltflaeche rendern und den
    /// UIXRPointerBridge daneben setzen. Eine UXML-Datei braucht es nicht;
    /// das Feld baut sich selbst auf.
    ///
    /// KOORDINATEN
    /// -----------
    /// Werkzeugpunkt-Angaben und -Tipptasten beziehen sich auf den
    /// Roboterfuss in der ueblichen Robotikkonvention: x nach vorn, y nach
    /// links, z nach oben (rechtshaendig, wie in ROS). Mit
    /// „Werkzeugkoordinaten" beziehen sie sich stattdessen auf das Werkzeug.
    ///
    /// WARUM DIESE KLASSE EINE EIGENE ASSEMBLY HAT
    /// -------------------------------------------
    /// Sie ist die einzige Datei des Pakets, die UI Toolkit braucht
    /// (<c>UnityEngine.UIElements</c>). Ein frisch angelegtes Unity-Projekt
    /// hat <c>com.unity.modules.uielements</c> nicht zwingend installiert.
    /// Lag die Klasse in <c>Runtime.Drives</c>, scheiterte dort die gesamte
    /// Ansteuerungsebene an einer Bedienoberflaeche: 418 Zeilen Oberflaeche
    /// nahmen Gelenke, Ziele und Bahnen mit.
    ///
    /// Darum liegt sie in <c>Runtime.Panels</c> hinter dem Define
    /// <c>SMARTXR_UITK</c>, das die asmdef aus dem Vorhandensein des Moduls
    /// setzt. Fehlt UI Toolkit, entfaellt genau diese Assembly und sonst
    /// nichts. Gleiches Muster wie <c>Runtime.Labels</c> fuer ugui und TMP.
    ///
    /// Die Namensraeume bleiben <c>SmartXR.Kinematics.Drives</c>, damit ein
    /// bestehendes <c>using</c> weiter trifft. Assembly und Namensraum sind
    /// in Unity unabhaengig voneinander.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class RobotControlPanel : MonoBehaviour
    {
        [Tooltip("Leer lassen: folgt dem zuletzt gespawnten Roboter.")]
        public RobotController Robot;

        [Tooltip("Bei jedem neu gespawnten Roboter automatisch umschalten.")]
        public bool FollowLatestRobot = true;

        [Header("Gelenke")]
        public float JogDegreesPerSecond = 30f;
        public float JogMillimetersPerSecond = 100f;

        [Header("Werkzeugpunkt")]
        public float TcpStepMillimeters = 10f;
        public float TcpStepDegrees = 5f;

        private const long RepeatDelayMs = 250;
        private const long RepeatIntervalMs = 40;

        private VisualElement _jointList;
        private Label _title, _problem, _tcpReadout, _status, _analysis;
        private Button _btnJoints, _btnTcp;
        private Toggle _toolFrame, _orientation;
        private readonly List<Row> _rows = new List<Row>();
        private bool _warned;

        private sealed class Row
        {
            public int Index;
            public bool Revolute;
            public Slider Slider;
            public FloatField Field;
            public bool Busy;   // gerade in Bedienung — nicht von aussen ueberschreiben
        }

        // ------------------------------------------------------------

        private void OnEnable()
        {
            RobotController.Activated += OnActivated;
            RobotController.Deactivated += OnDeactivated;

            // Das UIDocument ist womoeglich noch nicht so weit; dann holt
            // Update den Aufbau nach.
            if (BuildUi()) BindInitial();
        }

        private void BindInitial()
        {
            if (Robot == null && FollowLatestRobot) Robot = RobotController.Latest;
            Bind(Robot);
        }

        private void OnDisable()
        {
            RobotController.Activated -= OnActivated;
            RobotController.Deactivated -= OnDeactivated;
            if (Robot != null) Robot.Rebuilt -= Refresh;
        }

        private void OnActivated(RobotController rc)
        {
            if (FollowLatestRobot || rc == Robot) Bind(rc);
        }

        private void OnDeactivated(RobotController rc)
        {
            if (rc == Robot) Bind(null);
        }

        private void Bind(RobotController rc)
        {
            if (Robot != null) Robot.Rebuilt -= Refresh;
            Robot = rc;
            if (Robot != null) Robot.Rebuilt += Refresh;
            Refresh();
        }

        // ------------------------------------------------------------
        // Aufbau

        private bool BuildUi()
        {
            var doc = GetComponent<UIDocument>();
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null)
            {
                // Erst nach einer Weile warnen — in den ersten Frames ist das normal.
                if (!_warned && Time.unscaledTime > 1f)
                {
                    Debug.LogWarning("[RobotControlPanel] Das UIDocument liefert keine Oberflaeche. " +
                                     "Sind PanelSettings eingetragen?", this);
                    _warned = true;
                }
                return false;
            }

            root.Clear();
            var panel = new VisualElement();
            panel.style.backgroundColor = new Color(0.09f, 0.11f, 0.14f, 0.94f);
            panel.style.paddingLeft = panel.style.paddingRight = 10;
            panel.style.paddingTop = panel.style.paddingBottom = 8;
            panel.style.flexGrow = 1;
            root.Add(panel);

            _title = Heading("Kein Roboter", 16);
            panel.Add(_title);

            _problem = Text("");
            _problem.style.color = new Color(1f, 0.7f, 0.3f);
            panel.Add(_problem);

            // Betriebsart
            var mode = HRow();
            _btnJoints = new Button(() => Robot?.SetMode(RobotController.Mode.Joints)) { text = "Gelenke" };
            _btnTcp = new Button(() => Robot?.SetMode(RobotController.Mode.Tcp)) { text = "Werkzeugpunkt (IK)" };
            _btnJoints.style.flexGrow = _btnTcp.style.flexGrow = 1;
            mode.Add(_btnJoints);
            mode.Add(_btnTcp);
            panel.Add(mode);

            // Gelenke
            panel.Add(Heading("Gelenke", 13));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.maxHeight = 320;
            scroll.style.flexShrink = 0;
            _jointList = scroll;
            panel.Add(scroll);

            // Werkzeugpunkt
            panel.Add(Heading("Werkzeugpunkt", 13));
            _tcpReadout = Text("–");
            panel.Add(_tcpReadout);

            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            AddJog(grid, "x", new Vector3(1, 0, 0), false);
            AddJog(grid, "y", new Vector3(0, 1, 0), false);
            AddJog(grid, "z", new Vector3(0, 0, 1), false);
            AddJog(grid, "Rx", new Vector3(1, 0, 0), true);
            AddJog(grid, "Ry", new Vector3(0, 1, 0), true);
            AddJog(grid, "Rz", new Vector3(0, 0, 1), true);
            panel.Add(grid);

            var opts = HRow();
            _toolFrame = new Toggle("Werkzeugkoordinaten");
            _orientation = new Toggle("Ausrichtung halten") { value = true };
            _orientation.RegisterValueChangedCallback(e => { if (Robot != null) Robot.ControlOrientation = e.newValue; });
            opts.Add(_toolFrame);
            opts.Add(_orientation);
            panel.Add(opts);

            panel.Add(new Button(() => Robot?.ResetTargetToTcp()) { text = "Ziel auf Werkzeugpunkt setzen" });

            _status = Text("");
            panel.Add(_status);

            // Befund
            var fold = new Foldout { text = "Kinematik", value = false };
            _analysis = Text("");
            _analysis.style.whiteSpace = WhiteSpace.Normal;
            fold.Add(_analysis);
            panel.Add(fold);

            return true;
        }

        private void Refresh()
        {
            if (_jointList == null && !BuildUi()) return;

            _jointList.Clear();
            _rows.Clear();

            if (Robot == null)
            {
                _title.text = "Kein Roboter";
                _problem.text = "Einen Roboter aus dem Katalog waehlen.";
                _analysis.text = "";
                return;
            }

            _title.text = Robot.name;
            _problem.text = Robot.Problem ?? "";
            _orientation.SetValueWithoutNotify(Robot.ControlOrientation);

            for (int i = 0; i < Robot.Joints.Count; i++)
                _jointList.Add(BuildRow(i, Robot.Joints[i]));

            string backend = Robot.ActiveBackend == JointBackend.Drives ? "realvirtual-Drives" : "Articulation Bodies";
            _analysis.text =
                $"Antriebe: {backend}, {Robot.Joints.Count} Gelenke\n" +
                (Robot.HasChain
                    ? $"Kette zum Werkzeugpunkt '{(Robot.Tcp != null ? Robot.Tcp.name : "?")}': {Robot.Chain.Dof} Gelenke\n" +
                      "Rueckwaertstransformation: numerisch auf der erkannten Kette\n\n" +
                      Robot.Analysis
                    : "Keine Kette zum Werkzeugpunkt — nur Gelenksteuerung moeglich.");
        }

        private VisualElement BuildRow(int index, IJointActuator joint)
        {
            bool rev = joint.Kind == JointKind.Revolute;
            float lo = joint.HasLimits ? ToDisplay(joint.Lower, rev) : (rev ? -180f : -1000f);
            float hi = joint.HasLimits ? ToDisplay(joint.Upper, rev) : (rev ? 180f : 1000f);

            var row = new Row { Index = index, Revolute = rev };
            var line = HRow();
            line.style.alignItems = Align.Center;

            var label = Text(joint.Name);
            label.style.width = 110;
            label.style.overflow = Overflow.Hidden;
            line.Add(label);

            float step = (rev ? JogDegreesPerSecond : JogMillimetersPerSecond) * RepeatIntervalMs / 1000f;
            line.Add(RepeatButton("◀", () => Nudge(row, -step)));

            row.Slider = new Slider(lo, hi);
            row.Slider.style.flexGrow = 1;
            row.Slider.style.minWidth = 80;
            row.Slider.RegisterValueChangedCallback(e => Apply(row, e.newValue));
            TrackBusy(row.Slider, row);
            line.Add(row.Slider);

            line.Add(RepeatButton("▶", () => Nudge(row, +step)));

            row.Field = new FloatField();
            row.Field.style.width = 64;
            row.Field.RegisterValueChangedCallback(e => Apply(row, Mathf.Clamp(e.newValue, lo, hi)));
            row.Field.RegisterCallback<FocusInEvent>(_ => row.Busy = true, TrickleDown.TrickleDown);
            row.Field.RegisterCallback<FocusOutEvent>(_ => row.Busy = false, TrickleDown.TrickleDown);
            line.Add(row.Field);

            line.Add(Text(rev ? "°" : "mm"));

            _rows.Add(row);
            return line;
        }

        private void AddJog(VisualElement grid, string label, Vector3 axis, bool rotation)
        {
            var cell = HRow();
            cell.style.alignItems = Align.Center;
            cell.style.width = new Length(33, LengthUnit.Percent);
            var l = Text(label);
            l.style.width = 22;
            cell.Add(l);
            cell.Add(RepeatButton("−", () => JogTcp(axis, -1f, rotation)));
            cell.Add(RepeatButton("+", () => JogTcp(axis, +1f, rotation)));
            grid.Add(cell);
        }

        // ------------------------------------------------------------
        // Bedienung

        private void Apply(Row row, float display)
        {
            if (Robot == null) return;
            if (Robot.ControlMode != RobotController.Mode.Joints) Robot.SetMode(RobotController.Mode.Joints);
            Robot.SetJoint(row.Index, FromDisplay(display, row.Revolute), immediate: true);
            row.Slider.SetValueWithoutNotify(display);
            row.Field.SetValueWithoutNotify(display);
        }

        private void Nudge(Row row, float delta)
        {
            if (Robot == null) return;
            float cur = ToDisplay(Robot.GetJoint(row.Index), row.Revolute);
            Apply(row, Mathf.Clamp(cur + delta, row.Slider.lowValue, row.Slider.highValue));
        }

        /// <summary>
        /// Ein Tippschritt des Werkzeugpunkts entlang einer Achse im
        /// Robotikrahmen (x vorn, y links, z oben).
        /// </summary>
        private void JogTcp(Vector3 axisFlu, float sign, bool rotation)
        {
            if (Robot == null || !Robot.HasChain) return;
            if (Robot.ControlMode != RobotController.Mode.Tcp) Robot.SetMode(RobotController.Mode.Tcp);

            Quaternion frame = _toolFrame.value ? Robot.TcpPose.rotation : Robot.BasePose.rotation;
            Vector3 world = frame * FromFlu(axisFlu);

            if (rotation)
            {
                // Rechtsdrehung im rechtshaendigen Robotikrahmen ist in Unitys
                // linkshaendigem System eine Drehung mit umgekehrtem Vorzeichen.
                Robot.MoveTarget(Vector3.zero, world * (-sign * TcpStepDegrees));
            }
            else
            {
                Robot.MoveTarget(world * (sign * TcpStepMillimeters / 1000f), Vector3.zero);
            }
        }

        // ------------------------------------------------------------
        // Laufend aktualisieren

        private void Update()
        {
            if (_jointList == null)
            {
                if (!BuildUi()) return;
                BindInitial();
            }

            if (Robot == null || _rows.Count == 0) return;

            foreach (var row in _rows)
            {
                if (row.Busy || row.Index >= Robot.Joints.Count) continue;
                float v = ToDisplay(Robot.GetJoint(row.Index), row.Revolute);
                row.Slider.SetValueWithoutNotify(Mathf.Clamp(v, row.Slider.lowValue, row.Slider.highValue));
                row.Field.SetValueWithoutNotify((float)Math.Round(v, 1));
            }

            bool tcp = Robot.ControlMode == RobotController.Mode.Tcp;
            Highlight(_btnJoints, !tcp);
            Highlight(_btnTcp, tcp);

            Pose basis = Robot.BasePose;
            Vector3 local = Quaternion.Inverse(basis.rotation) * (Robot.TcpPose.position - basis.position);
            Vector3 p = ToFlu(local) * 1000f;
            _tcpReadout.text = $"x {p.x,8:0.0}   y {p.y,8:0.0}   z {p.z,8:0.0}   mm   (bezogen auf den Fuss)";

            _status.text = tcp && Robot.HasChain ? "IK: " + Robot.LastIk : "";
            _status.style.color = !tcp || Robot.LastIk.Converged ? new Color(0.6f, 0.9f, 0.6f) : new Color(1f, 0.6f, 0.4f);
        }

        // ------------------------------------------------------------
        // Kleinkram

        private static float ToDisplay(float v, bool revolute) => revolute ? v * Mathf.Rad2Deg : v * 1000f;
        private static float FromDisplay(float v, bool revolute) => revolute ? v * Mathf.Deg2Rad : v / 1000f;

        // Robotikrahmen (x vorn, y links, z oben) <-> Unity (x rechts, y oben, z vorn)
        private static Vector3 FromFlu(Vector3 v) => new Vector3(-v.y, v.z, v.x);
        private static Vector3 ToFlu(Vector3 u) => new Vector3(u.z, -u.x, u.y);

        private static void TrackBusy(VisualElement e, Row row)
        {
            e.RegisterCallback<PointerDownEvent>(_ => row.Busy = true, TrickleDown.TrickleDown);
            e.RegisterCallback<PointerUpEvent>(_ => row.Busy = false, TrickleDown.TrickleDown);
            e.RegisterCallback<PointerCaptureOutEvent>(_ => row.Busy = false, TrickleDown.TrickleDown);
        }

        /// <summary>Taste, die beim Gedrueckthalten wiederholt ausloest.</summary>
        private static Button RepeatButton(string text, Action action)
        {
            var b = new Button { text = text };
            b.clickable = new Clickable(action, RepeatDelayMs, RepeatIntervalMs);
            b.style.width = 28;
            return b;
        }

        private static void Highlight(Button b, bool on)
            => b.style.backgroundColor = on ? new Color(0.2f, 0.45f, 0.75f) : new StyleColor(StyleKeyword.Null);

        private static VisualElement HRow()
        {
            var r = new VisualElement();
            r.style.flexDirection = FlexDirection.Row;
            r.style.marginBottom = 3;
            return r;
        }

        private static Label Heading(string text, int size)
        {
            var l = new Label(text);
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.fontSize = size;
            l.style.color = Color.white;
            l.style.marginTop = 6;
            l.style.marginBottom = 3;
            return l;
        }

        private static Label Text(string text)
        {
            var l = new Label(text);
            l.style.color = new Color(0.88f, 0.9f, 0.93f);
            return l;
        }
    }
}
