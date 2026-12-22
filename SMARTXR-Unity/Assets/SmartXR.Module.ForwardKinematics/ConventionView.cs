using SmartXR.Kinematics;
using SmartXR.Kinematics.Labels;
using SmartXR.Kinematics.Visuals;
using TMPro;
using UnityEngine;

namespace SmartXR.ForwardKinematics
{
    /// <summary>
    /// Stellt die beiden Beschreibungen desselben Roboters nebeneinander:
    /// die Kette, wie das Modell sie mitbringt, und das abgeleitete
    /// geschlossene Modell.
    ///
    /// DIE FRAGE, UM DIE ES GEHT
    /// -------------------------
    /// „URDF gegen DH" wird meist so erzaehlt: Zwei Konventionen legen
    /// Koordinatensysteme verschieden fest, also sehen die Rahmen anders
    /// aus. Das stimmt, erklaert aber nicht, warum es jemanden stoeren
    /// sollte.
    ///
    /// Der Punkt ist dieser: Beide beschreiben denselben Arm, also
    /// <b>muessen</b> sie dieselbe Flanschpose liefern. Tun sie es nicht,
    /// ist eine der beiden falsch -- und man sieht es nicht an den Rahmen,
    /// sondern nur, wenn man beide rechnet und vergleicht.
    ///
    /// Und wenn sie es tun, unterscheiden sie sich um genau zwei feste
    /// Transformationen: eine am Fuss (<see cref="OpwDerivation.Base"/>) und
    /// eine am Werkzeug (<see cref="OpwDerivation.Tool"/>). Nicht um etwas
    /// Geheimnisvolles je Gelenk. Das ist der Satz, den dieses Modul
    /// zeigbar macht.
    ///
    /// WAS HIER ANDERS IST ALS IM VORGAENGER
    /// -------------------------------------
    /// Der alte <c>URDFvsDHVisualizer</c> verglich die DH-Rahmen einer fest
    /// eingetragenen KR10-Tabelle mit Transforms, die jemand von Hand ins
    /// Feld <c>joints</c> gezogen hatte. Waren die nicht gezogen, zeichnete
    /// er denselben Rahmen zweimal -- „ehrlich", wie der Kommentar dort
    /// sagte, aber eben auch ohne Aussage.
    ///
    /// Jetzt kommt die zweite Beschreibung aus
    /// <see cref="KinematicModelChooser"/>, also abgeleitet und
    /// <b>nachgerechnet</b>: Die Ableitung meldet selbst, um wie viel sie
    /// die Kette verfehlt.
    /// </summary>
    public class ConventionView : MonoBehaviour
    {
        [Tooltip("Draws the frames. Empty: looked up on this GameObject.")]
        public FrameDrawer Drawer;

        [Tooltip("Shows the deviation as a matrix. Empty with CreatePanel on: "
                 + "created here.")]
        public MatrixDisplayPanel Panel;

        /// <summary>
        /// Die Tafel mit inv(URDF) · DH anlegen, wenn keine zugewiesen ist.
        ///
        /// WARUM ERST IM ERSTEN BILD UND NICHT IN AWAKE
        /// --------------------------------------------
        /// Befund aus der Brille vom 24.11.: *"die matrix an stand 13, die
        /// einfach nur zeigt, dass urdf und dh passen, ist als nutzer nicht
        /// interessant"*. Der Stand schaltet sie deshalb ab. Awake laeuft
        /// aber schon in <c>AddComponent</c>, bevor der Aufrufer ein Feld
        /// setzen kann; angelegt wird darum erst im ersten LateUpdate.
        /// </summary>
        [Tooltip("Create a board if none is assigned.")]
        public bool CreatePanel = true;

        [Tooltip("Where the self-created board is placed.")]
        public Vector3 PanelOffset = new Vector3(-0.45f, 0.5f, 0f);

        [Header("Appearance")]
        public float AxisLength = 0.12f;

        // WARUM DER STAND 13 HIER 0 SETZT: Auseinandergezogen sahen die beiden
        // Flanschkreuze in der Brille wie eine Abweichung aus (Befund vom
        // 24.11.). Aufeinander ist die Aussage: gleicher Flansch.
        [Tooltip("Pull the two flange frames this far apart so they can be told apart "
                 + "in the headset. 0 draws them on top of each other.")]
        public float PairOffset = 0.03f;

        [Tooltip("The computing component. Empty: looked up on this GameObject "
                 + "and then on the parents.")]
        public ForwardKinematicsField Field;

        /// <summary>
        /// Auch die Rahmen <b>je Gelenk</b> vergleichen, nicht nur den
        /// Flansch.
        ///
        /// WARUM DAS DAZUGEHOERT
        /// ---------------------
        /// Weil der Flanschvergleich die halbe Lehre ist. Er zeigt, dass
        /// beide Beschreibungen am Ende dasselbe sagen -- und genau deshalb
        /// zeigt er unterwegs nichts: Die Abweichung ist null, die beiden
        /// Kreuze liegen uebereinander, und wer nicht weiss, was er sehen
        /// soll, sieht ein Kreuz.
        ///
        /// Die andere Haelfte steckt dazwischen. Ein URDF legt seine
        /// Gelenkrahmen dorthin, wo der Konstrukteur sie gebraucht hat: in
        /// den Flansch, in die Mitte eines Gusses, irgendwohin. Eine
        /// geschlossene Beschreibung setzt sie nach Regeln. Am selben
        /// Gelenk liegen sie deshalb oft zehn Zentimeter und neunzig Grad
        /// auseinander -- und <b>trotzdem</b> trifft das Werkzeug denselben
        /// Punkt.
        ///
        /// Erst beides zusammen ist der Satz: unterwegs verschieden, am Ende
        /// gleich.
        /// </summary>
        [Header("Joint frames")]
        public bool CompareJointFrames = true;

        /// <summary>
        /// Die Rahmen der URDF-Kette zeichnen (volle Farben). Befund aus der
        /// Brille: *"frames einzeln ein/ausblendbar alle urdf, alle dh"*.
        /// </summary>
        [Tooltip("Draw the frames of the URDF chain (full colours).")]
        public bool ShowChainFrames = true;

        /// <summary>Die Rahmen des abgeleiteten DH-Modells zeichnen (blasse Farben).</summary>
        [Tooltip("Draw the frames of the derived DH model (pale colours).")]
        public bool ShowModelFrames = true;

        /// <summary>Welches Gelenk hervorgehoben und beschriftet wird, von 0.</summary>
        public int SelectedJoint;

        [Tooltip("Axis length of the other joint frames.")]
        public float JointAxisLength = 0.09f;

        [Tooltip("Axis length of the highlighted joint frame.")]
        public float SelectedJointAxisLength = 0.17f;

        /// <summary>
        /// Je Ansatz ein Skelett, also eine Linie durch die Gelenkpunkte.
        ///
        /// WOZU, WENN DIE RAHMEN SCHON DA SIND
        /// -----------------------------------
        /// Weil zwoelf Dreibeine im Raum keinen Arm ergeben. Befund aus der
        /// Brille: *"hier gerne Skelette je ansatz in verschiedenen
        /// farben"*. Erst die Verbindung zeigt, dass es <b>zwei
        /// Beschreibungen desselben Arms</b> sind und nicht ein Haufen
        /// Koordinatensysteme.
        ///
        /// Gezeichnet wird aus denselben Weltposen, die
        /// <see cref="DrawJointFrames"/> ohnehin rechnet. Es kommt also kein
        /// zweiter Rechenweg dazu, der eigene Fehler haben koennte.
        /// </summary>
        public bool DrawSkeletons = true;

        /// <summary>Die Farbe der gelesenen Kette. Volle Farbe, wie ihre Rahmen.</summary>
        public Color ChainColor = new Color(0.35f, 0.75f, 1f, 0.95f);

        /// <summary>Die Farbe des abgeleiteten Modells. Blass, wie seine Rahmen.</summary>
        public Color ModelColor = new Color(1f, 0.7f, 0.45f, 0.8f);

        /// <summary>Dicke der Skelettlinien in Metern.</summary>
        public float SkeletonWidth = 0.012f;

        /// <summary>
        /// Hilfsrahmen am gewaehlten Gelenk: derselbe Rahmen ohne
        /// Gelenkwinkel, blass, dazu ein Bogen bis zum echten Rahmen. Zeigt,
        /// dass erst der feste Anteil kommt und der Winkel obendrauf.
        /// </summary>
        [Header("Helper frames")]
        public bool ShowHelperFrames;

        [Tooltip("Arc radius as a share of the highlighted axis length.")]
        public float ArcRadiusShare = 0.75f;

        private LineRenderer _kettenLinie;
        private LineRenderer _modellLinie;
        private LineRenderer _kettenBogen;
        private LineRenderer _modellBogen;
        private TextMeshPro _kettenBogenText;
        private TextMeshPro _modellBogenText;
        private Camera _kamera;

        /// <summary>
        /// Das rechnende Bauteil, bei Bedarf gesucht. Eine Referenz statt
        /// <c>RequireComponent</c>, damit jede Ansicht dieses Moduls auf
        /// ihrem eigenen Kindobjekt mit eigenem Zeichner sitzen kann --
        /// sonst loescht das <c>HideAll</c> der einen die Kreuze der
        /// anderen. Siehe <see cref="FrameView"/>.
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
        private KinematicModelChoice _choice;
        private SerialChain _analyzed;

        /// <summary>Was die Modellwahl entschieden hat, in Worten.</summary>
        public string Verdict { get; private set; } = "Not checked yet.";

        /// <summary>
        /// Abstand der beiden Flanschposen in Metern. Null heisst: Die
        /// beiden Beschreibungen stimmen ueberein.
        /// </summary>
        public float FlangeDistance { get; private set; }

        /// <summary>Winkelabstand der beiden Flanschposen in Grad.</summary>
        public float FlangeAngle { get; private set; }

        /// <summary>
        /// Abstand der beiden Rahmen am hervorgehobenen Gelenk, in Metern.
        /// </summary>
        public float SelectedJointDistance { get; private set; }

        /// <summary>
        /// Winkelabstand der beiden Rahmen am hervorgehobenen Gelenk, in Grad.
        /// </summary>
        public float SelectedJointAngle { get; private set; }

        /// <summary>
        /// Der groesste Rahmenabstand ueber alle Gelenke, in Metern. Die Zahl,
        /// die den Satz tragt: So weit liegen die Beschreibungen unterwegs
        /// auseinander, waehrend der Flansch auf null stimmt.
        /// </summary>
        public float MaxJointDistance { get; private set; }

        /// <summary>Wie viele Gelenke verglichen werden koennen.</summary>
        public int ComparableJoints => _dh != null ? _dh.Dof : 0;

        /// <summary>
        /// Die Kette des abgeleiteten Modells, aus seinen Kennwerten gebaut.
        ///
        /// Das geschlossene Modell selbst rechnet nur den Flansch -- es ist
        /// eine Formel und keine Kette. Fuer die Rahmen je Gelenk braucht es
        /// deshalb die Kette, die zu denselben Kennwerten gehoert.
        /// </summary>
        private SerialChain _modelChain;

        /// <summary>
        /// Die DH-Tabelle (modifiziert, Craig) zu dieser Modellkette, im
        /// <b>realen</b> rechtshaendigen Rahmen (<see cref="RealFrame"/>),
        /// bezogen auf den Fuss der URDF-Kette. Aus ihr werden die
        /// gestrichelten Rahmen gerechnet, damit Tabelle und Bild dieselben
        /// Zahlen zeigen.
        /// </summary>
        private DhModel _dh;

        /// <summary>Die DH-Rahmen 1..n in Unity-Weltkoordinaten, je Bild neu.</summary>
        private Pose[] _modelFrames = new Pose[0];

        /// <summary>Dieselben Rahmen real, im Fussrahmen der URDF-Kette.</summary>
        private Pose[] _dhReal = new Pose[0];

        /// <summary>Die gelesene Kette (URDF-Seite) in Unity-Rechnung, oder null.</summary>
        public SerialChain Chain => _analyzed;

        /// <summary>Die abgeleitete DH-Tabelle (real), oder null.</summary>
        public DhModel Dh => _dh;

        /// <summary>Aktuelle Gelenkwerte, Radiant bzw. Meter, oder null.</summary>
        public float[] JointValues => Get() != null && Get().IsReady ? Get().JointValues : null;

        /// <summary>
        /// Rahmen DH 0 im Fussrahmen der URDF-Kette, real: die feste
        /// Transformation am Fuss.
        /// </summary>
        public Pose DhBaseInChain => _dh == null ? Pose.identity : _dh.Base;

        /// <summary>
        /// Wahr, wenn ein geschlossenes Modell abgeleitet wurde. Sonst gibt
        /// es nichts zu vergleichen -- der numerische Loeser rechnet auf
        /// derselben Kette und kommt per Bauart aufs selbe Ergebnis.
        /// </summary>
        public bool HasModel => _choice != null && _choice.Closed;

        private void Awake()
        {
            if (Drawer == null) Drawer = GetComponent<FrameDrawer>();
        }

        private bool _tafelGeprueft;

        private void LateUpdate()
        {
            if (!_tafelGeprueft)
            {
                _tafelGeprueft = true;
                if (Panel == null && CreatePanel)
                    Panel = PanelFactory.Create(transform, "Deviation board", PanelOffset);
            }

            if (Drawer == null || Get() == null || !Get().IsReady)
            {
                if (Drawer != null) Drawer.HideAll();
                SkeletonsVisible(false);
                HelpersVisible(false);
                return;
            }

            EnsureChoice();

            if (!HasModel)
            {
                Drawer.HideAll();
                SkeletonsVisible(false);
                HelpersVisible(false);
                return;
            }

            // Einmal je Bild, vor allem anderen: Flansch, Gelenkrahmen und
            // Skelett der DH-Seite kommen alle aus dieser Rechnung.
            if (_dh != null) DhRahmenRechnen();

            DrawPair();
            if (CompareJointFrames) DrawJointFrames();
            if (CompareJointFrames && ShowHelperFrames) DrawHelperFrames();
            else HideHelperFrames();
            if (DrawSkeletons) DrawSkeletonPair();
            UpdatePanel();
        }

        /// <summary>
        /// Leitet das Modell ab -- einmal je Kette, nicht je Bild. Die
        /// Ableitung probiert Kennwerte und rechnet sie gegen, das kostet
        /// deutlich mehr als eine Vorwaertstransformation.
        /// </summary>
        private void EnsureChoice()
        {
            SerialChain chain = (Get().Source as IKinematicState)?.Chain;
            if (chain == null) return;
            if (ReferenceEquals(chain, _analyzed) && _choice != null) return;

            _analyzed = chain;
            _choice = KinematicModelChooser.Choose(chain);

            Verdict = _choice.Verdict;

            _modelChain = null;
            _dh = null;
            _modelFrames = new Pose[0];
            _dhReal = new Pose[0];

            if (_choice.Closed && _choice.Derivation != null)
            {
                Verdict += $"\nBase offset by {_choice.Derivation.Base.position.magnitude * 1000f:F1} mm, "
                           + $"tool by {_choice.Derivation.Tool.position.magnitude * 1000f:F1} mm.";

                // Die Kette zu denselben Kennwerten, einmal je Ableitung,
                // und daraus die DH-Tabelle.
                if (_choice.Derivation.Usable)
                {
                    _modelChain = OpwChain.Build(_choice.Derivation.Parameters);
                    _dh = DhFromChain.Derive(RealModelChain(), RealFrame.PoseToReal(_choice.Tool));
                    _modelFrames = new Pose[_dh != null ? _dh.Dof : 0];
                    _dhReal = new Pose[_modelFrames.Length];

                    if (_dh != null && _dh.CheckDistance > 0.001f)
                        Debug.LogWarning($"[Conventions] DH table misses the model by "
                                         + $"{_dh.CheckDistance * 1000f:F2} mm, "
                                         + $"{_dh.CheckAngle:F2} degrees.", this);
                }
            }
        }

        /// <summary>
        /// Zeichnet den Flansch zweimal: aus der URDF-Kette und aus der
        /// DH-Tabelle samt ihrer festen Werkzeugtransformation.
        ///
        /// BEFUND VOM 24.11.: "URDF UND DH FLANGE WEICHEN AB"
        /// --------------------------------------------------
        /// Kein Rechenfehler. Das Protokoll sagte schon vorher 0,000 mm und
        /// 0,000 Grad, und der Test <c>ConventionViewTests</c> belegt es an
        /// mehreren Stellungen. Zwei Dinge im Bild sahen aus wie eine
        /// Abweichung:
        ///   1. Beide Flanschkreuze waren mit Absicht um je
        ///      <see cref="PairOffset"/> zur Seite gezogen, zusammen 8 cm.
        ///   2. Der letzte DH-Rahmen ist nicht der Flansch. Er sitzt im
        ///      Handgelenk, z auf Achse 6 im Drehsinn, also beim KR 10 zum
        ///      Arm hin, und liegt 80 mm und 90 Grad und mehr neben dem
        ///      URDF-Flansch (tool0, z aus dem Flansch heraus). Dazwischen
        ///      steht die feste Werkzeugtransformation
        ///      (<see cref="DhModel.Tool"/>); am Fuss entsprechend
        ///      <see cref="DhModel.Base"/>.
        /// Jetzt liegen beide Flanschkreuze aufeinander (Vorgabe
        /// <see cref="PairOffset"/> = 0 im Stand), und der DH-Flansch kommt
        /// aus der Tabelle selbst: DH 0 · Zeilen · Werkzeug. So zeigt das
        /// Bild dieselbe Rechnung wie die Tabelle, nicht die OPW-Formel.
        /// </summary>
        private void DrawPair()
        {
            Pose ausKette = Get().FlangePose;
            Pose ausModell = DhFlange();

            FlangeDistance = Vector3.Distance(ausKette.position, ausModell.position);
            FlangeAngle = Quaternion.Angle(ausKette.rotation, ausModell.rotation);

            // Nur auseinanderziehen, wenn jemand es will: Bei 0 liegen sie
            // aufeinander, und genau das ist die Aussage am Flansch.
            Vector3 side = ausKette.rotation * Vector3.right * PairOffset;

            // Liegen beide aufeinander, eine Beschriftung statt zweier, die
            // sich ueberdecken.
            bool beide = ShowChainFrames && ShowModelFrames;
            string kettenText = beide ? $"Flange: URDF = DH {ComparableJoints} · tool" : "URDF flange";
            string modellText = beide && PairOffset <= 0f ? "" : "DH flange";

            // Alle Dreibeine zeigen die realen Achsen (RealFrame.TriadInUnity):
            // rot = x, gruen = y, blau = z wie im URDF bzw. in der DH-Tabelle.
            if (ShowChainFrames)
                Drawer.DrawFrame("Kette", Dreibein(new Pose(ausKette.position - side, ausKette.rotation)),
                                 AxisLength, 1f, pastel: false, indexLabel: kettenText);
            else Drawer.HideFrame("Kette");
            if (ShowModelFrames)
                Drawer.DrawFrame("Modell", Dreibein(new Pose(ausModell.position + side, ausModell.rotation)),
                                 AxisLength * 1.15f, 0.85f, pastel: true, indexLabel: modellText, dashed: true);
            else Drawer.HideFrame("Modell");

            // Fuss und Werkzeug der Ableitung: die beiden festen
            // Transformationen, um die sich die Konventionen unterscheiden.
            // Sie sind die Antwort, nicht nur Beiwerk. Gezeichnet wird
            // Rahmen DH 0 der Tabelle.
            Pose fuss = DhFrame0();
            if (ShowModelFrames)
                Drawer.DrawFrame("Modellfuss", Dreibein(fuss),
                                 AxisLength * 0.8f, 0.7f, pastel: true, indexLabel: "DH 0", dashed: true);
            else Drawer.HideFrame("Modellfuss");
        }

        /// <summary>
        /// Zeichenmatrix eines Rahmens: Spalten sind die Unity-Bilder der
        /// realen Achsen x, y, z. Ein rechtshaendiges Dreibein in Unitys
        /// linkshaendiger Welt, mit Absicht: Man soll die realen Rahmen
        /// sehen, wie in RViz oder im Lehrbuch.
        /// </summary>
        private static Matrix4x4 Dreibein(Pose unityWelt) => RealFrame.TriadInUnity(unityWelt);

        /// <summary>Fuss des abgeleiteten Modells in der Welt (Unity).</summary>
        private Pose ModelBase() => SerialChain.Compose(Get().BasePose,
            _choice.Base.position, _choice.Base.rotation);

        /// <summary>Eine reale Pose im Fussrahmen der URDF-Kette als Unity-Weltpose.</summary>
        private Pose RealToWorld(Pose real)
        {
            Pose lokal = RealFrame.PoseToUnity(real);
            return SerialChain.Compose(Get().BasePose, lokal.position, lokal.rotation);
        }

        /// <summary>Rahmen DH 0 in der Welt (Unity); ohne Tabelle der Modellfuss.</summary>
        private Pose DhFrame0() => _dh != null ? RealToWorld(_dh.Base) : ModelBase();

        /// <summary>
        /// Die Modellkette real und mit ihrem Fuss vorn angesetzt, also im
        /// Fussrahmen der URDF-Kette. Daraus leitet DhFromChain die Tabelle
        /// ab; Rahmen 0 bekommt so sein x moeglichst nah am x des URDF-Fusses
        /// (REP-103: vorn).
        /// </summary>
        private SerialChain RealModelChain()
        {
            SerialChain real = RealFrame.ChainToReal(_modelChain);
            if (real == null || real.Dof == 0) return real;

            Pose fuss = RealFrame.PoseToReal(_choice.Base);
            ChainJoint erstes = real.Joints[0];
            Pose ursprung = SerialChain.Compose(fuss, erstes.OriginPosition, erstes.OriginRotation);
            erstes.OriginPosition = ursprung.position;
            erstes.OriginRotation = ursprung.rotation;
            real.Joints[0] = erstes;
            return real;
        }

        /// <summary>Rechnet die DH-Rahmen fuer die aktuellen Gelenkwerte, real und in der Welt.</summary>
        private void DhRahmenRechnen()
        {
            Pose flansch = _dh.Frames(Get().JointValues, Pose.identity, _dhReal);
            _dhFlansch = RealToWorld(flansch);
            for (int i = 0; i < _dhReal.Length && i < _modelFrames.Length; i++)
                _modelFrames[i] = RealToWorld(_dhReal[i]);
        }

        /// <summary>Der Flansch aus der DH-Tabelle in der Welt (Unity), je Bild neu.</summary>
        private Pose _dhFlansch;

        /// <summary>
        /// Der Flansch, wie die DH-Beschreibung ihn rechnet:
        /// <c>DH 0 · T(1) ... T(n) · Werkzeug</c>, in der Welt. Ohne Tabelle
        /// der Flansch des geschlossenen Modells.
        /// </summary>
        private Pose DhFlange() => _dh != null ? _dhFlansch : ModelFlange();

        /// <summary>
        /// Die Flanschpose der DH-Beschreibung fuer die aktuellen
        /// Gelenkwerte, in der Welt. Fuer Pruefungen; rechnet selbst.
        /// </summary>
        public Pose DhFlangePose
        {
            get
            {
                if (Get() == null || !Get().IsReady || !HasModel) return Pose.identity;
                if (_dh != null) DhRahmenRechnen();
                return DhFlange();
            }
        }

        /// <summary>
        /// Rechnet einmal alles, was ein Bild braucht, ohne zu zeichnen.
        /// Fuer Pruefungen im Editor, wo kein LateUpdate laeuft.
        /// </summary>
        public void Measure()
        {
            if (Get() == null) return;
            Get().Recompute();
            if (!Get().IsReady) return;
            EnsureChoice();
            if (!HasModel) return;
            if (_dh != null) DhRahmenRechnen();
            Pose ausKette = Get().FlangePose;
            Pose ausModell = DhFlange();
            FlangeDistance = Vector3.Distance(ausKette.position, ausModell.position);
            FlangeAngle = Quaternion.Angle(ausKette.rotation, ausModell.rotation);
        }

        /// <summary>
        /// Zeichnet je Gelenk zwei Rahmen: den der Kette und den
        /// DH-Rahmen aus der abgeleiteten Tabelle.
        ///
        /// WARUM DER FUSS DES MODELLS DAZUGEHOERT
        /// --------------------------------------
        /// <c>OpwChain.Build</c> baut die Kette immer <b>z-oben</b>, so wie
        /// die geschlossene Beschreibung sie meint. Der Fussrahmen der
        /// gelesenen Kette liegt in der Regel anders. Ohne
        /// <c>_choice.Base</c> davor stehen alle Modellrahmen verdreht, und
        /// das sieht aus wie eine falsche Ableitung, obwohl nur der Fuss
        /// fehlt.
        ///
        /// Die Rahmen kommen aus <see cref="DhModel.Frames"/>, also aus
        /// genau den Zahlen der Tabelle: z auf der Gelenkachse, x auf dem
        /// gemeinsamen Lot zur naechsten Achse.
        /// </summary>
        private void DrawJointFrames()
        {
            if (_dh == null) return;

            Pose[] ausKette = Get().Frames;
            int n = Mathf.Min(ausKette.Length, _modelFrames.Length);
            if (n == 0) return;

            SelectedJoint = n == 0 ? 0 : ((SelectedJoint % n) + n) % n;
            MaxJointDistance = 0f;

            for (int i = 0; i < n; i++)
            {
                float abstand = Vector3.Distance(ausKette[i].position,
                                                 _modelFrames[i].position);
                if (abstand > MaxJointDistance) MaxJointDistance = abstand;

                bool dieses = i == SelectedJoint;
                float laenge = dieses ? SelectedJointAxisLength : JointAxisLength;

                if (dieses)
                {
                    SelectedJointDistance = abstand;
                    SelectedJointAngle = Quaternion.Angle(ausKette[i].rotation,
                                                          _modelFrames[i].rotation);
                }

                // Eigene Schluessel: "Kette" und "Modell" gehoeren dem
                // Flanschvergleich, und ein doppelt benutzter Schluessel
                // bewegte beide Kreuze an dieselbe Stelle.
                // Jeder Rahmen traegt seine Nummer, nicht nur der gewaehlte:
                // *"alle frames nach joints/bedeutung nummerieren"*. Die
                // Nummer ist die des Gelenks, dessen Rahmen es ist.
                // Das gewaehlte Gelenk traegt seine Beschriftung rot, und
                // die DH-Rahmen sind gestrichelt, die URDF-Rahmen
                // durchgezogen: *"text rot hervorheben ... frames weiterhin
                // rgb, ggf eines gestrichelt das andere durchgezogen"*.
                Color beschriftung = dieses ? new Color(1f, 0.3f, 0.3f) : Color.white;
                if (ShowChainFrames)
                    Drawer.DrawFrame($"KG{i}", Dreibein(ausKette[i]),
                        laenge, 1f, pastel: false, indexLabel: $"URDF {i + 1}",
                        labelColor: beschriftung);
                else Drawer.HideFrame($"KG{i}");

                if (ShowModelFrames)
                    Drawer.DrawFrame($"MG{i}", Dreibein(_modelFrames[i]),
                        laenge, 0.85f, pastel: true, indexLabel: $"DH {i + 1}",
                        dashed: true, labelColor: beschriftung);
                else Drawer.HideFrame($"MG{i}");
            }
        }

        /// <summary>
        /// Zieht je Ansatz eine Linie vom Fuss ueber alle Gelenkpunkte zum
        /// Flansch.
        ///
        /// Beide Linien benutzen genau die Weltposen, die
        /// <see cref="DrawJointFrames"/> gerechnet hat. Liegt die Ableitung
        /// richtig, liegen die Linien uebereinander, und man sieht einen Arm
        /// in Mischfarbe; liegt sie falsch, laufen sie sichtbar auseinander.
        /// Das ist dieselbe Aussage wie die Zahlen auf der Tafel, nur
        /// raeumlich.
        /// </summary>
        private void DrawSkeletonPair()
        {
            if (_dh == null) return;

            Pose[] ausKette = Get().Frames;
            int n = Mathf.Min(ausKette.Length, _modelFrames.Length);
            if (n == 0) { SkeletonsVisible(false); return; }

            // Die DH-Rahmen rechnet LateUpdate vorab (DhRahmenRechnen). Der
            // letzte Abschnitt der DH-Linie, vom Rahmen n zum Flansch, ist
            // die feste Werkzeugtransformation.
            Pose modellFuss = DhFrame0();

            Linie(ref _kettenLinie, "Skeleton URDF", ChainColor,
                  Get().BasePose, ausKette, n, Get().FlangePose);
            Linie(ref _modellLinie, "Skeleton DH", ModelColor,
                  modellFuss, _modelFrames, n, DhFlange());
            SkeletonsVisible(true);
        }

        /// <summary>
        /// Legt eine Linie an oder zieht sie nach: Fuss, Gelenkpunkte,
        /// Flansch.
        /// </summary>
        private void Linie(ref LineRenderer linie, string name, Color farbe,
                           Pose fuss, Pose[] gelenke, int anzahl, Pose flansch)
        {
            if (linie == null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                linie = go.AddComponent<LineRenderer>();
                linie.useWorldSpace = true;
                linie.sharedMaterial = VisualMaterial.Overlay(farbe);
                linie.startColor = Color.white;
                linie.endColor = Color.white;
                linie.numCapVertices = 2;
            }

            linie.startWidth = SkeletonWidth;
            linie.endWidth = SkeletonWidth;
            linie.positionCount = anzahl + 2;
            linie.SetPosition(0, fuss.position);
            for (int i = 0; i < anzahl; i++)
                linie.SetPosition(i + 1, gelenke[i].position);
            linie.SetPosition(anzahl + 1, flansch.position);
        }

        private void SkeletonsVisible(bool an)
        {
            if (_kettenLinie != null) _kettenLinie.enabled = an;
            if (_modellLinie != null) _modellLinie.enabled = an;
        }

        /// <summary>
        /// Hilfsrahmen am gewaehlten Gelenk: derselbe Rahmen, als stuende
        /// das Gelenk auf null, und ein Bogen um die Gelenkachse bis zum
        /// echten Rahmen.
        ///
        /// URDF: Rahmen = Vorgaenger * Ursprung(xyz, rpy) * Rot(Achse, q).
        /// Der Hilfsrahmen ist Vorgaenger * Ursprung, der Bogen ist q.
        /// DH: Rahmen = Vorgaenger * Rx(alpha) Tx(a) Rz(theta) Tz(d). Der
        /// Hilfsrahmen hat theta = 0, der Bogen ist das ganze theta, also
        /// fester Versatz plus Gelenkwert.
        ///
        /// DREHSINN
        /// --------
        /// Die Winkel auf den Beschriftungen sind die realen
        /// (rechtshaendigen): q wie im URDF bzw. im Gelenkzustand, theta wie
        /// in der Tabelle. Positiv heisst Rechte-Hand-Regel um die reale
        /// Achse; der Bogen laeuft dann von rot (x) Richtung gruen (y).
        /// Gezeichnet wird in Unity-Rechnung: Um die Unity-Gelenkachse der
        /// Kette ist es +q, um das Unity-Bild der realen z-Achse -theta
        /// (Spiegelung, siehe RealFrame).
        /// </summary>
        private void DrawHelperFrames()
        {
            int k = SelectedJoint;
            Pose[] ausKette = Get().Frames;
            float[] q = Get().JointValues;
            float radius = SelectedJointAxisLength * ArcRadiusShare;

            // --- URDF ---
            SerialChain kette = _analyzed;
            if (ShowChainFrames && kette != null && k >= 0 && k < kette.Dof && k < ausKette.Length)
            {
                ChainJoint j = kette.Joints[k];
                Pose vorher = k == 0 ? Get().BasePose : ausKette[k - 1];
                Pose ruhe = SerialChain.Compose(vorher, j.OriginPosition, j.OriginRotation);

                Drawer.DrawFrame("KH", Dreibein(ruhe),
                                 SelectedJointAxisLength, 0.45f, pastel: true,
                                 indexLabel: $"URDF {k + 1}, q = 0");

                if (j.Kind == JointKind.Revolute)
                {
                    // Unity-Rechnung: Rahmen = ruhe * AngleAxis(q, Achse), also +q.
                    Vector3 achse = (ruhe.rotation * j.Axis).normalized;
                    Vector3 von = SenkrechteAchse(ruhe.rotation, achse);
                    float grad = q[k] * Mathf.Rad2Deg;
                    Bogen(ref _kettenBogen, ref _kettenBogenText, "Arc URDF", ChainColor,
                          ruhe.position, achse, von, grad, radius,
                          $"q {k + 1} = {grad:F0}°");
                }
                else
                {
                    BogenAus(_kettenBogen, _kettenBogenText);
                }
            }
            else
            {
                Drawer.HideFrame("KH");
                BogenAus(_kettenBogen, _kettenBogenText);
            }

            // --- DH ---
            if (ShowModelFrames && _dh != null && k >= 0 && k < _dh.Dof
                && k < _modelFrames.Length && k < _dhReal.Length)
            {
                DhRow r = _dh.Rows[k];
                Pose vorherReal = k == 0 ? _dh.Base : _dhReal[k - 1];
                Pose hilfe = RealToWorld(_dh.Helper(vorherReal, k));

                Drawer.DrawFrame("MH", Dreibein(hilfe),
                                 SelectedJointAxisLength, 0.4f, pastel: true,
                                 indexLabel: $"DH {k + 1}, theta = 0", dashed: true);

                if (!r.Prismatic)
                {
                    // Unity-Bilder der realen Achsen z und x (Spalten des Dreibeins).
                    Vector3 achse = hilfe.rotation * Vector3.up;
                    Vector3 von = hilfe.rotation * Vector3.forward;
                    float versatz = r.ThetaOffset * Mathf.Rad2Deg;
                    float gelenk = q[k] * Mathf.Rad2Deg;
                    float theta = versatz + gelenk;
                    string text = Mathf.Abs(versatz) < 0.05f
                        ? $"theta {k + 1} = {theta:F0}°"
                        : $"theta {k + 1} = {versatz:F0}° + {gelenk:F0}° = {theta:F0}°";
                    // Real +theta um z ist in Unity-Rechnung -theta um das Bild von z.
                    Bogen(ref _modellBogen, ref _modellBogenText, "Arc DH", ModelColor,
                          hilfe.position, achse, von, -theta, radius * 1.15f, text);
                }
                else
                {
                    BogenAus(_modellBogen, _modellBogenText);
                }
            }
            else
            {
                Drawer.HideFrame("MH");
                BogenAus(_modellBogen, _modellBogenText);
            }
        }

        private void HideHelperFrames()
        {
            if (Drawer != null)
            {
                Drawer.HideFrame("KH");
                Drawer.HideFrame("MH");
            }
            HelpersVisible(false);
        }

        /// <summary>Nur Boegen und ihre Beschriftung; die Rahmen gehoeren dem Zeichner.</summary>
        private void HelpersVisible(bool an)
        {
            if (an) return;
            BogenAus(_kettenBogen, _kettenBogenText);
            BogenAus(_modellBogen, _modellBogenText);
        }

        private static void BogenAus(LineRenderer linie, TextMeshPro text)
        {
            if (linie != null) linie.enabled = false;
            if (text != null) text.gameObject.SetActive(false);
        }

        /// <summary>
        /// Die reale Rahmenachse (x, y, z in dieser Reihenfolge), die am
        /// weitesten quer zur Gelenkachse steht, auf die Ebene senkrecht dazu
        /// gelegt. Von ihr aus laeuft der Bogen.
        /// </summary>
        private static Vector3 SenkrechteAchse(Quaternion rahmen, Vector3 achse)
        {
            // Unity-Bilder der realen Achsen x, y, z (wie RealFrame.TriadInUnity).
            Vector3[] kandidaten =
            {
                rahmen * Vector3.forward, rahmen * Vector3.left, rahmen * Vector3.up
            };
            Vector3 beste = kandidaten[0];
            float kleinste = float.MaxValue;
            foreach (Vector3 v in kandidaten)
            {
                float d = Mathf.Abs(Vector3.Dot(v, achse));
                if (d < kleinste) { kleinste = d; beste = v; }
            }
            return Vector3.ProjectOnPlane(beste, achse).normalized;
        }

        /// <summary>
        /// Zeichnet einen Bogen um <paramref name="achse"/> durch
        /// <paramref name="mitte"/>, von <paramref name="von"/> aus ueber
        /// <paramref name="grad"/> Grad, und beschriftet ihn in der Mitte.
        /// </summary>
        private void Bogen(ref LineRenderer linie, ref TextMeshPro text, string name, Color farbe,
                           Vector3 mitte, Vector3 achse, Vector3 von, float grad, float radius,
                           string beschriftung)
        {
            if (linie == null)
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                linie = go.AddComponent<LineRenderer>();
                linie.useWorldSpace = true;
                linie.sharedMaterial = VisualMaterial.Overlay(farbe);
                linie.startColor = Color.white;
                linie.endColor = Color.white;
                linie.numCapVertices = 2;
                linie.startWidth = SkeletonWidth * 0.6f;
                linie.endWidth = SkeletonWidth * 0.6f;
            }

            int punkte = Mathf.Clamp(Mathf.CeilToInt(Mathf.Abs(grad) / 4f) + 1, 2, 120);
            linie.positionCount = punkte;
            for (int i = 0; i < punkte; i++)
            {
                float w = grad * i / (punkte - 1);
                linie.SetPosition(i, mitte + Quaternion.AngleAxis(w, achse) * von * radius);
            }
            linie.enabled = true;

            if (text == null)
            {
                var go = new GameObject(name + " label");
                go.transform.SetParent(transform, false);
                text = go.AddComponent<TextMeshPro>();
                text.fontSize = Drawer != null ? Drawer.LabelSize : 0.45f;
                text.alignment = TextAlignmentOptions.Center;

                // Obenauf wie die Rahmenbeschriftung, sonst verschwindet sie im
                // Arm; folgt wie diese der globalen Einstellung "Rahmen im
                // Vordergrund" (VisualMaterial.FramesInFront).
                Material oben = VisualMaterial.TextOverlay(text.fontSharedMaterial);
                if (oben != null) text.fontSharedMaterial = oben;
            }

            text.gameObject.SetActive(true);
            text.text = beschriftung;
            text.color = farbe;
            text.transform.position = mitte
                + Quaternion.AngleAxis(grad * 0.5f, achse) * von * (radius * 1.35f);

            if (_kamera == null) _kamera = Camera.main;
            if (_kamera != null)
                text.transform.rotation = Quaternion.LookRotation(
                    text.transform.position - _kamera.transform.position);
        }

        /// <summary>
        /// Das naechste Gelenk hervorheben. Fuer einen Knopf.
        /// </summary>
        public void NextJoint()
        {
            if (ComparableJoints == 0) return;
            SelectedJoint = (SelectedJoint + 1) % ComparableJoints;
        }

        /// <summary>
        /// Die Flanschpose, wie das abgeleitete Modell sie rechnet:
        /// <c>Base · Modellfuss · Modell(q) · Werkzeug</c>.
        /// </summary>
        private Pose ModelFlange()
        {
            IRobotKinematics modell = TransformedKinematics.Wrap(
                _choice.Kinematics, _choice.Base, _choice.Tool);

            Pose imFussrahmen = modell.Forward(Get().JointValues);
            return SerialChain.Compose(Get().BasePose,
                                       imFussrahmen.position, imFussrahmen.rotation);
        }

        private void UpdatePanel()
        {
            if (Panel == null) return;

            // Die Abweichung als Matrix: inv(Kette) · Modell. Steht hier die
            // Einheitsmatrix, stimmen die beiden Beschreibungen ueberein --
            // und das ist der Normalfall, den man einmal gesehen haben muss,
            // um eine Abweichung zu erkennen.
            // Real angezeigt: eine Abweichung steht dann in den Achsen des
            // URDF-Flanschs und nicht in Unitys.
            Pose relativ = RealFrame.PoseToReal(
                SerialChain.Relative(Get().FlangePose, DhFlange()));

            Panel.SetHeader($"inv(URDF) · DH     {FlangeDistance * 1000f:F2} mm, "
                            + $"{FlangeAngle:F2}°");
            Panel.SetMatrix(Rigid4.ToMatrix4x4(Rigid4.FromPose(relativ)));
        }

        /// <summary>
        /// Zwingt zu einer neuen Ableitung. Nach einem Roboterwechsel
        /// aufrufen.
        /// </summary>
        public void Forget()
        {
            _analyzed = null;
            _choice = null;
            _dh = null;
            _modelChain = null;
            _dhReal = new Pose[0];
            Verdict = "Not checked yet.";
        }
    }
}
