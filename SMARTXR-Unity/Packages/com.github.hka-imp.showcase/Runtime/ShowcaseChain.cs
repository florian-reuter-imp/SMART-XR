using SmartXR.Kinematics;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Zeichnet eine <see cref="SerialChain"/> als Kugeln und Staebe.
    ///
    /// WARUM NICHT EIN ROBOTERMODELL
    /// -----------------------------
    /// Weil diese Szene die <b>Pakete</b> vorfuehren soll und nicht die
    /// Roboterbibliothek. Ein Modell brauchte Prefabs, Materialien und eine
    /// Zuordnung von Gelenken zu Transforms: lauter Dinge, die hier nichts
    /// beweisen. Kugeln und Staebe entstehen unmittelbar aus
    /// <c>chain.Frames(...)</c> und zeigen damit genau das, was die
    /// Bibliothek wirklich liefert.
    ///
    /// Nebeneffekt, der die Sache ehrlich macht: Ist die Kette falsch
    /// gerechnet, sieht man es hier sofort. Ein Modell wuerde es kaschieren,
    /// weil es ohnehin nach Roboter aussieht.
    ///
    /// GRAD HINEIN, BOGENMASS INNEN
    /// ----------------------------
    /// <see cref="Set"/> nimmt <b>Grad</b>. Das ist eine bewusste
    /// Entscheidung dieser Schau, keine der Bibliothek: <see cref="OpwRobot"/>
    /// liefert seine Loesungen in Grad, <see cref="SerialChain"/> dagegen
    /// erwartet Bogenmass (<c>Move</c> rechnet mit <c>Rad2Deg</c> hoch). Wer
    /// beides mischt, bekommt eine Kette, die sich um den Faktor 57 verdreht,
    /// ohne dass irgendetwas eine Fehlermeldung gibt.
    ///
    /// Die Umrechnung steht deshalb an genau einer Stelle, und wer das
    /// Bogenmass fuer Jacobi-Matrix oder Singularitaetspruefung braucht,
    /// nimmt <see cref="QRadians"/> statt selbst zu rechnen.
    /// </summary>
    public sealed class ShowcaseChain
    {
        /// <summary>
        /// Die Drehung, mit der eine Z-oben-Kette in Unitys Y-oben landet.
        /// Der Ausgangswert von <see cref="RobotFrame"/>.
        /// </summary>
        internal static readonly Quaternion RobotToUnity = Quaternion.Euler(-90f, 0f, 0f);

        /// <summary>
        /// Wo der <b>Rechenfuss</b> des Roboters im Rahmen des Standes sitzt.
        ///
        /// WARUM DAS NICHT MEHR EINE FESTE DREHUNG IST
        /// -------------------------------------------
        /// Bis zum 09.11. stand hier fest <c>Euler(-90, 0, 0)</c>, also „eine
        /// Z-oben-Kette nach Unitys Y-oben drehen". Das war richtig, solange
        /// die Schau ihren Roboter selbst aus sieben Zahlen baute.
        ///
        /// Sobald ein <b>Modell</b> die Wahrheit ist, stimmt es nicht mehr:
        /// Ein aus URDF importierter Roboter hat seinen eigenen Fussrahmen,
        /// und der ist keine saubere Vierteldrehung. Gemessen am KR 10 lagen
        /// Skelett und Modell deshalb 1,4 m auseinander, und eine Tabelle mit
        /// Vorzeichen und Nullpunkten je Achse machte es schlimmer, nicht
        /// besser: Zwei Ketten in zwei Rahmen bekommt man mit sechs Zahlen
        /// nicht zur Deckung.
        ///
        /// <see cref="OpwFromChain"/> liefert diesen Rahmen als
        /// <c>Base</c> mit, und zwar so, dass gilt
        ///     Pose in der Kette = Base * Modell(q) * Tool.
        /// <see cref="FeatureShowcase"/> setzt ihn beim Start, einmal fuer
        /// alle Staende.
        ///
        /// WARUM STATISCH
        /// --------------
        /// Weil die Schau <b>einen</b> Roboter zeigt. Ein Parameter an jedem
        /// der neun Staende waere neunmal die Gelegenheit, ihn verschieden zu
        /// setzen -- derselbe Fehler, den der Konstruktor unten schon einmal
        /// beschreibt.
        /// </summary>
        public static Pose RobotFrame =
            new Pose(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));

        /// <summary>
        /// Der Rahmen, in dem der <b>Loeser</b> rechnet, und der ist ein
        /// anderer als der des Skeletts.
        ///
        /// NACHGEMESSEN AM 09.11., WEIL ICH ES FALSCH ERWARTET HATTE
        /// ---------------------------------------------------------
        /// Beide aus derselben Ableitung zu speisen war naheliegend und
        /// falsch. Gemessen gegen die Kette des Modells, sechs
        /// Zufallsstellungen:
        ///
        ///   <c>OpwChain.Build(abgeleitet).Frames(q, Identitaet)</c>
        ///       -> 0,0 mm. Das Skelett braucht <b>keinen</b> Rahmen.
        ///   <c>OpwRobot(abgeleitet).Forward(q)</c> roh
        ///       -> 1855,7 mm.
        ///   dasselbe mit <c>Base</c>
        ///       -> 0,0 mm. Der Loeser braucht ihn <b>doch</b>.
        ///
        /// Der Grund steht in <see cref="OpwFromChain"/>: <c>Base</c> gilt
        /// fuer die geschlossene Loesung (<c>Base * Modell(q) * Tool</c>),
        /// waehrend <c>OpwChain.Build</c> die Kette so aufbaut, dass sie der
        /// eingelesenen schon gleicht.
        /// </summary>
        public static Pose SolverBase =
            new Pose(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));

        /// <summary>
        /// Die Lage des Werkzeugpunkts im Flanschrahmen des Modells, aus
        /// derselben Ableitung. Identitaet, solange die Schau selbst rechnet.
        /// </summary>
        public static Pose ToolFrame = Pose.identity;

        /// <summary>Setzt alle Rahmen auf den Ausgangszustand zurueck.</summary>
        public static void ResetFrames()
        {
            RobotFrame = new Pose(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            SolverBase = new Pose(Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            ToolFrame = Pose.identity;
        }

        /// <summary>
        /// Eine Pose aus dem Rechenrahmen des Roboters in den des Standes,
        /// also <c>RobotFrame * pose * ToolFrame</c>.
        /// </summary>
        internal static Pose RobotPoseToUnity(Pose pose)
        {
            Pose mitWerkzeug = SerialChain.Compose(pose, ToolFrame.position,
                                                   ToolFrame.rotation);
            return SerialChain.Compose(SolverBase, mitWerkzeug.position,
                                       mitWerkzeug.rotation);
        }

        /// <summary>Kehrweg zu <see cref="RobotPoseToUnity"/>.</summary>
        internal static Pose UnityPoseToRobot(Pose pose)
        {
            Pose ohneRahmen = SerialChain.Relative(SolverBase, pose);
            Quaternion wZurueck = Quaternion.Inverse(ToolFrame.rotation);
            return new Pose(
                ohneRahmen.position + ohneRahmen.rotation * wZurueck
                                      * (-ToolFrame.position),
                ohneRahmen.rotation * wZurueck);
        }

        private readonly Transform eltern;

        /// <summary>
        /// Ein eigener Rahmen nur fuer diese Kette, oder null fuer den
        /// gemeinsamen aus <see cref="RobotFrame"/>.
        ///
        /// Gebraucht wird das seit dem 10.11.: Der Fuenfachserstand zeigt
        /// einen <b>anderen</b> Roboter als die uebrigen, und dessen
        /// Fussrahmen ist ein anderer. Ein gemeinsamer statischer Rahmen
        /// reicht, solange alle Staende denselben Roboter zeigen, und genau
        /// das gilt nicht mehr.
        /// </summary>
        private readonly Pose? eigenerRahmen;

        private readonly Transform wurzel;
        private readonly Transform[] knoten;   // Basis, Gelenke, Werkzeug
        private readonly Transform[] staebe;
        private readonly Pose[] gelenkRahmen;  // genau Dof Stueck
        private readonly Vector3[] punkte;     // Dof + 2 Stueck
        private readonly float[] qBogen;

        public SerialChain Chain { get; }

        /// <summary>
        /// Die Weltlage des Roboterfusses, <b>jedes Mal neu gelesen</b>.
        ///
        /// In der ersten Fassung war das eine Eigenschaft, die der
        /// Konstruktor einmal fuellte. Das ging gut, solange ein Stand sich
        /// nie bewegte. Es ist aber eine Falle, die niemand bemerkt: Wird ein
        /// Stand nachtraeglich verschoben oder gedreht -- und genau das tut
        /// der Ring -- zeichnet die Kette weiter an der alten Stelle, ohne
        /// dass etwas einen Fehler meldet.
        ///
        /// Die Drehung <see cref="RobotToUnity"/> gehoert dazu, weil
        /// OPWChain mit Z nach oben rechnet und Unitys Welt Y nach oben hat.
        /// Gedreht wird an der Grenze zur Anschauung, nicht in der Mathematik.
        /// </summary>
        public Pose Base
        {
            get
            {
                Pose rahmen = eigenerRahmen ?? RobotFrame;
                return SerialChain.Compose(
                    new Pose(eltern.position, eltern.rotation),
                    rahmen.position, rahmen.rotation);
            }
        }

        /// <summary>
        /// Der Fuss des <b>Modells</b> (URDF-Fuss) in der Welt: der Rahmen
        /// des Standes selbst. <see cref="Base"/> ist dagegen der Fuss der
        /// OPW-Kette, und der ist beim KR 10 um <see cref="RobotFrame"/>
        /// verdreht.
        ///
        /// WOZU
        /// ----
        /// Fuer die realen Rahmen wie an Stand 13 (Entscheidung vom 24.11.).
        /// Gezeichnet mit <c>FrameDrawer.DrawPose</c> ist das genau der
        /// <c>base_link</c> aus dem URDF: x vorn, z oben.
        /// </summary>
        public Pose ModelBase => new Pose(eltern.position, eltern.rotation);

        /// <summary>
        /// Der Werkzeugpunkt des <b>Modells</b> (beim KR 10 tool0) in der
        /// Welt: <see cref="Tcp"/> mit <see cref="ToolFrame"/> dahinter. Mit
        /// eigenem Rahmen (anderer Roboter) gilt ToolFrame nicht, dann der
        /// Flansch der Kette selbst.
        /// </summary>
        public Pose ModelTcp => WithTool(Tcp);

        /// <summary>
        /// Haengt die feste Werkzeugtransformation an eine Flanschpose der
        /// OPW-Kette. Fuer Ziele, die in deren Flanschrahmen gerechnet sind.
        /// </summary>
        public Pose WithTool(Pose flansch) => eigenerRahmen.HasValue
            ? flansch
            : SerialChain.Compose(flansch, ToolFrame.position, ToolFrame.rotation);

        /// <summary>
        /// Das reale, rechtshaendige Dreibein an Gelenk
        /// <paramref name="i"/>, z auf der realen Gelenkachse
        /// (<see cref="RealFrame.JointTriadInUnity"/>).
        /// </summary>
        public Matrix4x4 JointTriad(int i)
        {
            ChainJoint j = Chain.Joints[i];
            return RealFrame.JointTriadInUnity(gelenkRahmen[i], j.Axis, j.Kind);
        }

        /// <summary>Die Gelenkrahmen nach der jeweiligen Bewegung, Dof Stueck.</summary>
        public Pose[] JointFrame => gelenkRahmen;

        /// <summary>Die zuletzt gesetzten Gelenkwerte in Bogenmass.</summary>
        public float[] QRadians => qBogen;

        /// <summary>Der zuletzt gezeichnete Werkzeugpunkt.</summary>
        public Pose Tcp { get; private set; }

        /// <summary>
        /// Die Basis wird aus <paramref name="eltern"/> genommen und nicht
        /// uebergeben. Das ist Absicht.
        ///
        /// In der ersten Fassung stand hier ein Parameter, und alle zehn
        /// Staende uebergaben <c>Pose.identity</c>. Gezeichnet wird aber in
        /// Weltkoordinaten -- also standen alle zehn Roboter uebereinander im
        /// Weltursprung, auf Bodenhoehe, waehrend die Staende bei x = 0, 5,
        /// 10 ... und y = 1,35 lagen. Auf dem Bildschirm faellt das nicht
        /// auf, weil man die Szene von oben sieht; in der Brille steht man
        /// davor und sieht eine leere Buehne.
        ///
        /// Ein Parameter, den jeder Aufrufer falsch setzen kann und der nur
        /// einen richtigen Wert hat, ist kein Parameter.
        ///
        /// DIE ARBEITSTEILUNG
        /// ------------------
        /// Die Loeser rechnen im <b>lokalen Roboterrahmen</b>: OpwRobot kennt
        /// ohnehin keinen anderen, und die Gelenkwinkel sind davon unberuehrt,
        /// wo der Fuss steht. Gezeichnet wird mit der <b>Weltbasis</b>, weil
        /// FrameDrawer und VectorDrawer Weltkoordinaten erwarten.
        /// </summary>
        public ShowcaseChain(Transform eltern, SerialChain chain,
                             Color farbe, float dicke = 0.035f, float alpha = 1f,
                             Pose? rahmen = null)
        {
            Chain = chain;
            this.eltern = eltern;
            eigenerRahmen = rahmen;

            wurzel = new GameObject("Kette").transform;
            wurzel.SetParent(eltern, false);

            gelenkRahmen = new Pose[chain.Dof];
            qBogen = new float[chain.Dof];
            punkte = new Vector3[chain.Dof + 2];
            knoten = new Transform[chain.Dof + 2];
            staebe = new Transform[chain.Dof + 1];

            Material material = alpha >= 1f
                ? VisualMaterial.Unlit(farbe)
                : VisualMaterial.Translucent(new Color(farbe.r, farbe.g, farbe.b, alpha));

            for (int i = 0; i < knoten.Length; i++)
            {
                bool werkzeug = i == knoten.Length - 1;
                knoten[i] = Primitiv(werkzeug ? PrimitiveType.Cube : PrimitiveType.Sphere,
                                     werkzeug ? "Werkzeug" : (i == 0 ? "Fuss" : $"Gelenk{i - 1}"),
                                     material, Vector3.one * dicke * (werkzeug ? 1.3f : 1.6f));
            }
            for (int i = 0; i < staebe.Length; i++)
                staebe[i] = Primitiv(PrimitiveType.Cylinder, $"Stab{i}", material,
                                     new Vector3(dicke, 1f, dicke));
        }

        private Transform Primitiv(PrimitiveType art, string name, Material material,
                                   Vector3 groesse)
        {
            GameObject go = GameObject.CreatePrimitive(art);
            go.name = name;
            // Keine Kollision: Diese Koerper sind Anschauung. An ihnen soll
            // nichts haengenbleiben und nichts abprallen.
            Object.Destroy(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetParent(wurzel, false);
            go.transform.localScale = groesse;
            return go.transform;
        }

        /// <summary>Stellt die Kette auf die Gelenkwerte in <b>Grad</b>.</summary>
        public void Set(float[] qGrad)
        {
            int n = Chain.Dof;
            for (int i = 0; i < n; i++)
                qBogen[i] = (i < qGrad.Length ? qGrad[i] : 0f) * Mathf.Deg2Rad;

            Zeichnen();
        }

        /// <summary>Stellt die Kette auf Gelenkwerte in <b>Bogenmass</b>.</summary>
        public void SetRadians(float[] q)
        {
            for (int i = 0; i < qBogen.Length; i++)
                qBogen[i] = i < q.Length ? q[i] : 0f;

            Zeichnen();
        }

        private void Zeichnen()
        {
            int n = Chain.Dof;
            Pose basis = Base;
            Tcp = Chain.Frames(qBogen, basis, gelenkRahmen);

            punkte[0] = basis.position;
            for (int i = 0; i < n; i++) punkte[i + 1] = gelenkRahmen[i].position;
            punkte[n + 1] = Tcp.position;

            knoten[0].SetPositionAndRotation(basis.position, basis.rotation);
            for (int i = 0; i < n; i++)
                knoten[i + 1].SetPositionAndRotation(gelenkRahmen[i].position,
                                                     gelenkRahmen[i].rotation);
            knoten[n + 1].SetPositionAndRotation(Tcp.position, Tcp.rotation);

            for (int i = 0; i < staebe.Length; i++)
                Stab(staebe[i], punkte[i], punkte[i + 1]);
        }

        /// <summary>Spannt einen Zylinder zwischen zwei Punkte.</summary>
        private static void Stab(Transform t, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float laenge = d.magnitude;
            if (laenge < 1e-5f)
            {
                t.gameObject.SetActive(false);
                return;
            }
            t.gameObject.SetActive(true);
            t.position = a + d * 0.5f;
            // FromToRotation statt LookRotation: Letzteres entartet, wenn die
            // Richtung senkrecht steht, und genau das ist bei einer ersten
            // Achse der Normalfall.
            t.rotation = Quaternion.FromToRotation(Vector3.up, d / laenge);
            Vector3 s = t.localScale;
            t.localScale = new Vector3(s.x, laenge * 0.5f, s.z);
        }

        /// <summary>
        /// Zeigt oder verbirgt das Skelett.
        ///
        /// Hier darf <c>SetActive</c> stehen: Ein Skelett ist eine Handvoll
        /// Kugeln und Zylinder ohne Physik. Die Falle, die
        /// <c>ShowcaseModel.Visible</c> umgeht, hat es nicht.
        /// </summary>
        public void Visible(bool an) => wurzel.gameObject.SetActive(an);

        private readonly System.Collections.Generic.Dictionary<Color, Material> farbMaterial =
            new System.Collections.Generic.Dictionary<Color, Material>();

        /// <summary>
        /// Faerbt das Skelett abschnittsweise, etwa um Armachsen und
        /// Handachsen zu unterscheiden.
        ///
        /// Gelenk i (Kugel) und der Stab, der von ihm zum naechsten Punkt
        /// fuehrt, bekommen <paramref name="jeGelenk"/>[i]; das Werkzeug
        /// traegt die Farbe des letzten Gelenks, Fuss und erster Stab die
        /// des ersten. Fehlende Eintraege bleiben, wie sie sind. Die
        /// Deckkraft kommt aus der Farbe: unter 1 durchscheinend.
        /// </summary>
        public void Paint(Color[] jeGelenk)
        {
            if (jeGelenk == null || jeGelenk.Length == 0) return;
            int n = Chain.Dof;

            // Ein Material je Farbe, nicht je Aufruf: Wer zwischen zwei
            // Faerbungen hin- und herschaltet, legt sonst jedes Mal neue an.
            void Setzen(Transform t, Color c)
            {
                if (t == null) return;
                if (!farbMaterial.TryGetValue(c, out Material m))
                {
                    m = c.a >= 1f ? VisualMaterial.Unlit(c) : VisualMaterial.Translucent(c);
                    farbMaterial[c] = m;
                }
                t.GetComponent<MeshRenderer>().sharedMaterial = m;
            }

            Setzen(knoten[0], jeGelenk[0]);
            Setzen(staebe[0], jeGelenk[0]);
            for (int i = 0; i < n && i < jeGelenk.Length; i++)
            {
                Setzen(knoten[i + 1], jeGelenk[i]);
                Setzen(staebe[i + 1], jeGelenk[i]);
            }
            if (n <= jeGelenk.Length) Setzen(knoten[n + 1], jeGelenk[n - 1]);
        }
    }
}
