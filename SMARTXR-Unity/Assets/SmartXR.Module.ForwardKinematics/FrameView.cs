using SmartXR.Kinematics;
using SmartXR.Kinematics.Labels;
using UnityEngine;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Zeichnet die Koordinatensysteme T0_0 bis T0_n der Kette und zeigt die
    /// Matrix eines davon.
    ///
    /// Rot ist X, gruen ist Y, blau ist Z.
    ///
    /// DER LEHRINHALT
    /// --------------
    /// Dass die Vorwaertstransformation ein <b>Produkt</b> ist. Die
    /// Kopfzeile der Tafel schreibt es hin --
    /// <c>T0_3 = T0_1 · T1_2 · T2_3</c> --, und daneben stehen die Zahlen.
    /// Wer dann ein Gelenk bewegt, sieht beides zugleich: das Kreuz wandert,
    /// und in der Matrix aendern sich genau die Spalten, die zu dieser
    /// Drehung gehoeren.
    ///
    /// DIE MATRIX STEHT IM FUSSRAHMEN, NICHT IN DER WELT
    /// -------------------------------------------------
    /// Das ist kein Detail. Eine Weltmatrix enthaelt auch, wo der Roboter
    /// gerade in der Halle steht -- schiebt man ihn zwei Meter nach links,
    /// aendern sich alle Zahlen, obwohl sich an der Kinematik nichts
    /// geaendert hat. T0_i ist aber die Lage <em>relativ zum Fuss</em>, und
    /// nur die gehoert zur Kinematik.
    ///
    /// Gezeichnet wird dagegen in der Welt -- dort stehen die Kreuze am
    /// Roboter. Zwei Rahmen, ein Bild: der haeufigste Grund, warum
    /// Zahlen und Bild nicht zusammenpassen.
    /// </summary>
    public class FrameView : MonoBehaviour
    {
        [Tooltip("Draws the frames. Empty: looked up on this GameObject.")]
        public FrameDrawer Drawer;

        [Tooltip("Shows the matrix. Empty with CreatePanel on: created here.")]
        public MatrixDisplayPanel Panel;

        [Tooltip("Create a board if none is assigned. Off if the module "
                 + "should run without a matrix display.")]
        public bool CreatePanel = true;

        [Tooltip("Where the self-created board is placed, relative to "
                 + "this GameObject.")]
        public Vector3 PanelOffset = new Vector3(0.45f, 0.5f, 0f);

        [Header("Appearance")]
        [Tooltip("Axis length of the frames in metres.")]
        public float AxisLength = 0.15f;

        [Tooltip("Opacity of the frames that are not highlighted.")]
        [Range(0f, 1f)] public float DimmedAlpha = 0.3f;

        [Tooltip("Also draw the base frame T0_0.")]
        public bool ShowBase = true;

        [Tooltip("The computing component. Empty: looked up on this GameObject "
                 + "and then on the parents.")]
        public ForwardKinematicsField Field;

        private int _highlighted;

        /// <summary>
        /// Das rechnende Bauteil, bei Bedarf gesucht.
        ///
        /// WARUM EINE REFERENZ UND NICHT RequireComponent
        /// ----------------------------------------------
        /// Mit <c>RequireComponent</c> muessten alle Ansichten dieses Moduls
        /// auf demselben GameObject sitzen -- und sich damit einen
        /// <see cref="FrameDrawer"/> teilen. Dessen
        /// <c>HideAll</c> loescht dann die Kreuze der jeweils anderen
        /// Ansicht, und man sucht den Fehler im Zeichner.
        ///
        /// Mit einer Referenz haengt jede Ansicht auf ihrem eigenen
        /// Kindobjekt mit eigenem Zeichner. Dasselbe Muster benutzen die
        /// Module Steifigkeit und Jacobi.
        ///
        /// Gesucht wird auch bei den Eltern: Das rechnende Bauteil gehoert
        /// an die Wurzel des Moduls, die Ansichten darunter. Und gesucht
        /// wird traege statt in <c>Awake</c>, weil das im Editor nicht
        /// laeuft -- ein Prueflauf haette sonst ein leeres Feld.
        /// </summary>
        private ForwardKinematicsField Get()
        {
            if (Field == null)
            {
                Field = GetComponent<ForwardKinematicsField>()
                        ?? GetComponentInParent<ForwardKinematicsField>();
            }
            return Field;
        }

        /// <summary>
        /// Welches Kreuz hervorgehoben ist. 0 heisst: alle gleich hell.
        /// Die Zaehlung ist die der Lehrbuecher -- 1 ist das erste Gelenk.
        /// </summary>
        public int Highlighted => _highlighted;

        /// <summary>Beschriftung des hervorgehobenen Rahmens, fuer eine Anzeige.</summary>
        public string HighlightedLabel =>
            _highlighted == 0 ? "all" : "T0_" + _highlighted;

        private void Awake()
        {
            if (Drawer == null) Drawer = GetComponent<FrameDrawer>();

            if (Panel == null && CreatePanel)
                Panel = PanelFactory.Create(transform, "Matrix board", PanelOffset);
        }

        // ── Bedienung, als schlichte Methoden ───────────────────────────────
        //
        // Absichtlich ohne Eingabebindung: Dieses Bauteil soll ohne
        // SmartXR.Interaction laufen koennen. Wer Tasten und Controller
        // anbinden will, nimmt den Adapter aus Bedienung/.

        /// <summary>Alle Kreuze gleich hell zeigen.</summary>
        public void ShowAll() => _highlighted = 0;

        /// <summary>Hebt T0_i hervor. 0 zeigt alle.</summary>
        public void Select(int i)
        {
            int last = Last;
            _highlighted = last == 0 ? 0 : Mathf.Clamp(i, 0, last);
        }

        /// <summary>Naechstes Kreuz, umlaufend ueber „alle".</summary>
        public void Next()
        {
            int last = Last;
            if (last == 0) return;
            _highlighted = (_highlighted + 1) % (last + 1);
        }

        /// <summary>Voriges Kreuz, umlaufend ueber „alle".</summary>
        public void Previous()
        {
            int last = Last;
            if (last == 0) return;
            _highlighted = (_highlighted + last) % (last + 1);
        }

        /// <summary>
        /// Der hoechste Index, den es gibt. Ohne lesbare Kette 0 -- dann
        /// gibt es nichts durchzuschalten, und die Methoden oben tun
        /// nichts, statt durch eine leere Liste zu laufen.
        /// </summary>
        private int Last => Get() != null && Get().IsReady ? Get().Dof : 0;

        private void LateUpdate()
        {
            // LateUpdate und nicht Update: Das Feld rechnet in Update, und
            // ein Kreuz soll die Stellung dieses Bildes zeigen, nicht die
            // des vorigen.
            if (Drawer == null) return;

            if (Get() == null || !Get().IsReady)
            {
                Drawer.HideAll();
                return;
            }

            int last = Get().Dof;
            if (_highlighted > last) _highlighted = 0;

            int first = ShowBase ? 0 : 1;
            for (int i = first; i <= last; i++)
            {
                float alpha = _highlighted == 0 || _highlighted == i ? 1f : DimmedAlpha;
                Pose pose = Get().FrameAt(i);

                // Reale Rahmen wie an Stand 13 (Entscheidung vom 24.11.):
                // x, y, z wie im URDF, nicht Unitys linkshaendige Achsen.
                Drawer.DrawPose(
                    "T0_" + i, pose,
                    AxisLength, alpha, pastel: false, indexLabel: i.ToString());
            }

            UpdatePanel(last);
        }

        private void UpdatePanel(int last)
        {
            if (Panel == null) return;

            // Bei „alle" die Flanschpose zeigen: Das ist die Frage, die am
            // Ende interessiert, und sie ist das Produkt aller Faktoren.
            int shown = _highlighted == 0 ? last : _highlighted;

            Pose world = Get().FrameAt(shown);
            // Real, damit Spalten und gezeichnete Achsen zusammenpassen.
            Pose inBase = RealFrame.PoseToReal(SerialChain.Relative(Get().BasePose, world));

            Panel.SetHeader(BuildHeader(shown));
            Panel.SetMatrix(Rigid4.ToMatrix4x4(Rigid4.FromPose(inBase)));
        }

        /// <summary>
        /// Schreibt das Produkt hin: <c>T0_3 = T0_1 · T1_2 · T2_3</c>. Bei
        /// i = 0 ist es die Einheitsmatrix, und das zu sagen ist wichtiger,
        /// als es zu verschweigen -- der Fussrahmen ist der Bezug, nicht
        /// „nichts".
        /// </summary>
        public static string BuildHeader(int i)
        {
            if (i <= 0) return "T0_0 = I  (the base frame itself)";

            var sb = new System.Text.StringBuilder("T0_" + i + " = ");
            for (int k = 1; k <= i; k++)
            {
                sb.Append("T").Append(k - 1).Append("_").Append(k);
                if (k < i) sb.Append(" · ");
            }
            return sb.ToString();
        }
    }
}
