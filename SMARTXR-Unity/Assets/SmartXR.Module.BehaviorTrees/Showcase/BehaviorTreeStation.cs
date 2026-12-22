using System.IO;
using SmartXR.Blocks;
using SmartXR.Kinematics.Visuals;
using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.UI;

namespace SmartXR.BehaviorTrees.Showcase
{
    /// <summary>
    /// Der Stand "Behavior trees", gebaut aus der Laufzeit dieses Moduls.
    ///
    /// Gleiches Muster wie <c>ConventionStation</c> im Modul
    /// ForwardKinematics: Das Modul kennt die Schau, die Schau kennt kein
    /// Modul. Angemeldet wird ueber <see cref="FeatureShowcase.Extend"/>,
    /// und ohne das Paket <c>showcase</c> verschwindet diese Assembly ueber
    /// <c>SMARTXR_SHOWCASE</c>.
    ///
    /// ZWEI AUSFUEHRER, EIN BAUM
    /// -------------------------
    /// Derselbe Baum laeuft wahlweise im <see cref="LocalBtRunner"/> (in
    /// Unity, faehrt das SO-101-Modell des Standes) oder im ROS-Stapel mit
    /// BehaviorTree.CPP (smartxr_bt_server, faehrt ueber MoveIt den SO-101
    /// im Container). Die Tafel liest in beiden Faellen den
    /// <see cref="BtStatus"/> des aktiven <see cref="IBtBackend"/>.
    ///
    /// EIN ARM FUER BEIDE
    /// ------------------
    /// Entscheidung nach dem Test vom 26.11.: Bis dahin stand hier ein KR 10,
    /// der im ROS-Betrieb stillstand, waehrend der SO-101 im Container fuhr;
    /// die Tafel musste erklaeren, dass man den bewegten Arm hier gar nicht
    /// sieht. Jetzt steht der SO-101 auf dem Stand. In Unity faehrt ihn der
    /// lokale Laeufer, im ROS-Betrieb zeigt er /joint_states des Containers
    /// (ueber <see cref="IBtJointStateSource"/> der Bruecke). Beide Laeufe
    /// fahren dieselben fuenf Gelenkwerte.
    ///
    /// Die ROS-Bruecke ist optional wie im Modul: Diese Assembly kennt sie
    /// nicht. Gefunden wird sie ueber <see cref="BtBackends"/>, und fehlt sie
    /// dort, wird <c>RosBtBackend</c> ueber seinen Namen angelegt, sofern die
    /// Assembly SmartXR.BehaviorTrees.Ros uebersetzt wurde.
    /// </summary>
    public static class BehaviorTreeStation
    {
        public const string Title = "Behavior trees";

        private const string Modellname = "SO101Articulation";

        private const string RosTyp =
            "SmartXR.BehaviorTrees.Ros.RosBtBackend, SmartXR.BehaviorTrees.Ros";

        /// <summary>Signal der Bedingung: liegt an der Abholstelle ein Teil?</summary>
        public const string SignalTeil = "part_at_pick";

        /// <summary>Signal des Greifers.</summary>
        public const string SignalGreifer = "gripper_closed";

        // SO-101, in Unity wie im Container: Bogenmass, Gelenke "1" bis "5"
        // wie arm_joints in bt.launch.py; innerhalb der Grenzen aus
        // so101_base.xacro. Das Modell des Standes setzt die Werte unveraendert
        // auf seine Gelenke, wie der Empfaenger am Stand "ROS interface" die
        // aus /joint_states; also fahren beide Laeufe dieselbe Bewegung.
        private const string So101Abholen = "0.6;0.3;0.3;0.8;0";
        private const string So101Ersatz = "1.2;0.2;0.4;0.8;0";
        private const string So101Ablegen = "-0.6;0.3;0.3;0.8;0";
        private static readonly float[] Ruhe = { 0f, 0f, 0f, 0f, 0f };

        /// <summary>
        /// Die Namen der Armgelenke in ROS, in der Reihenfolge der Kette des
        /// Modells (Fuss zur Hand). Gelenk "6" ist der Greifer und gehoert
        /// nicht zur Kette.
        /// </summary>
        public static readonly string[] So101Gelenke = { "1", "2", "3", "4", "5" };

        /// <summary>Wie alt eine Gelenkstellung aus ROS sein darf, bevor die Tafel sie veraltet nennt.</summary>
        private const float GelenkAlterGrenze = 2f;

        /// <summary>Wie lange der Knopf nach dem Anlegen der ROS-Bruecke auf bt_status wartet.</summary>
        public const float VerbindenSekunden = 8f;

        /// <summary>Wie lange ein fertiger Durchlauf stehen bleibt, bevor der naechste beginnt.</summary>
        private const float Halten = 2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            // Erst ab-, dann anmelden: Beim zweiten Szenenstart im Editor
            // laeuft diese Methode erneut.
            FeatureShowcase.Extend -= Aufbauen;
            FeatureShowcase.Extend += Aufbauen;
        }

        /// <summary>
        /// Der Baum des Standes, mit Knoten aus dem Katalog des Moduls.
        /// Seit beide Laeufe den SO-101 fahren, ist er fuer Unity und ROS
        /// derselbe; <paramref name="fuerRos"/> bleibt fuer Aufrufer, die ihn
        /// schon uebergeben.
        /// </summary>
        public static BtTree BuildTree(bool fuerRos = false)
        {
            var baum = new BtTree { Id = "PickAndPlace" };
            baum.Root.Name = "Pick and place";

            string abholen = So101Abholen;
            string ersatz = So101Ersatz;
            string ablegen = So101Ablegen;

            // Reaktiv, damit die Bedingung auch waehrend der Ersatzfahrt
            // jeden Tick geprueft wird. Ein einfacher Fallback taete das nicht.
            BtNode holen = Knoten("ReactiveFallback", "Get a part");
            holen.Add(Knoten("CheckSignal", "Part at pick?", ("signal", SignalTeil)));
            BtNode spare = Knoten("Sequence", "Fetch a spare");
            spare.Add(Knoten("MoveToJoints", "Go to spare", ("joints", ersatz)));
            spare.Add(Knoten("Wait", "Wait 1 s", ("seconds", "1.0")));
            holen.Add(spare);

            baum.Root.Add(Knoten("MoveToJoints", "Go to pick", ("joints", abholen)));
            baum.Root.Add(holen);
            baum.Root.Add(Knoten("SetSignal", "Close gripper",
                                 ("signal", SignalGreifer), ("value", "true")));
            baum.Root.Add(Knoten("MoveToJoints", "Go to place", ("joints", ablegen)));
            baum.Root.Add(Knoten("SetSignal", "Open gripper",
                                 ("signal", SignalGreifer), ("value", "false")));
            baum.MakeNamesUnique();
            return baum;
        }

        private static BtNode Knoten(string typ, string name, params (string, string)[] werte)
        {
            BtNodeDefinition def = BtCatalog.Find(typ);
            BtNode n = def != null
                ? def.CreateNode()
                : new BtNode { Type = typ, Kind = BtNodeKind.Action };
            n.Name = name;
            foreach ((string k, string v) in werte) n.Attributes[k] = v;
            return n;
        }


        private const string Grundlagen =
            "A <b>behavior tree</b> describes a task as a tree of small steps. "
            + "The leaves do the work: <b>actions</b> such as moving the arm or "
            + "setting the gripper, and <b>conditions</b> that only check "
            + "something. The inner nodes decide the order.\n\n"
            + "<b>The tick rule.</b> The tree is not run once from top to "
            + "bottom. It is <b>ticked</b>, many times per second, and every "
            + "tick enters at the root. Each node answers <b>success</b>, "
            + "<b>failure</b> or <b>running</b>. Running is what matters: the "
            + "tick returns, the arm keeps moving, and the next tick asks "
            + "again.\n\n"
            + "<b>Sequence</b> works through its children from left to right "
            + "and goes on only after a success (an AND). <b>Fallback</b> goes "
            + "on only after a failure (an OR: try this, otherwise that). Both "
            + "<b>remember</b> the child that is running: a finished child is "
            + "not ticked again. The <b>reactive</b> variants start at the "
            + "first child on every tick, so a condition in front is checked "
            + "again while the action behind it runs. When a control node "
            + "finishes, it resets its children to idle.\n\n"
            + "<b>Colours</b> on the desk in front of the robot: the fill is "
            + "the state now, <color=#f2b226>yellow running</color>, "
            + "<color=#40ad5c>green success</color>, "
            + "<color=#db473d>red failure</color>, grey idle. The strip at the "
            + "bottom of a box shows how the node ended last time in this run. "
            + "The white frame marks the leaf that is working right now.\n\n";

        private const string ErklaerungUnity =
            Grundlagen
            + "<b>Runs: in Unity.</b> The module's own runner executes the "
            + "tree with the rules of BehaviorTree.CPP v4 and drives the SO-101 "
            + "on this stand, with the same five joint values the ROS run "
            + "uses.\n\n"
            + "<b>Things to try.</b> Switch <b>Fail a step</b> on: \"Part at "
            + "pick?\" fails, and the reactive Fallback fetches a spare. Switch "
            + "it off again while the arm drives to the spare: the next tick "
            + "checks the condition again, it succeeds, and the fetch is "
            + "halted on the spot. <b>Stop</b> halts the ticks and not the "
            + "arm: a running move finishes, and the tree only learns about it "
            + "on the next <b>Step</b>. <b>Slow ticks</b> make each tick "
            + "visible.";

        private const string ErklaerungRos =
            Grundlagen
            + "<b>Runs: in ROS.</b> The same tree, sent as XML to "
            + "smartxr_bt_server in the container, which runs it with "
            + "BehaviorTree.CPP and reports every state change. The move nodes "
            + "send their five joint values as goals to MoveIt for the "
            + "<b>SO-101</b> of the ROS stack. MoveIt plans, the executor "
            + "drives the arm, and the node succeeds when the motion is done; "
            + "a goal that cannot be planned fails at once. <b>The arm on this "
            + "stand shows the ROS state live</b> (/joint_states): what you see "
            + "moving here is the arm in the container.\n\n"
            + "<b>Step</b>, <b>Stop</b> and <b>Slow ticks</b> work here too: "
            + "Step sends one tick to the server, Stop pauses its ticks without "
            + "resetting the tree, Slow ticks sets it to 2 per second. As in "
            + "Unity, Stop only pauses the ticks, so a running move finishes; "
            + "when a move node is halted, for example by the reactive guard, "
            + "the arm stops where it is.";

        private static void Aufbauen(FeatureShowcase schau)
        {
            ShowcaseStation stand = null;
            ShowcaseModel modell = null;
            ShowcaseArmTarget arm = null;
            BtTreeView ansicht = null;
            GameObject teil = null;
            Button laufKnopf = null;
            Button rosKnopf = null;

            var laeufer = new LocalBtRunner();
            BtTree baumUnity = BuildTree(false);
            BtTree baumRos = BuildTree(true);
            IBtBackend ros = null;
            bool imRos = false;

            bool tickt = true;
            bool langsam = false;
            bool fehler = false;
            float standZeit = 0f;
            float letzteZeit = -1f;
            float sammler = 0f;
            float fertigSeit = 0f;
            int durchlaeufe = 0;
            string hinweis = "";
            float hinweisBis = 0f;
            float rosKnopfZurueck = -1f;

            // EIN BESITZER FUER DEN ARM
            // ------------------------
            // Bis zum 26.11. hatte dieser Stand weder anschalten noch
            // abschalten: Wer im ROS-Betrieb wegging, liess den Baum im
            // Container weiterlaufen, und der Arm fuhr auch, waehrend Stand 11
            // plante. Jetzt beansprucht der Stand den Arm, sobald er auf ROS
            // schaltet, und gibt ihn beim Schlafen frei; die Uebergabe haelt
            // den Baum an (RosArmService). Kommt man zurueck, beansprucht er
            // ihn wieder, und die Bruecke schickt Baum und Start nach.
            Claim anspruch = null;

            // Nach dem Anlegen der Bruecke kommt die erste Statusmeldung erst
            // nach bis zu einer Sekunde (Herzschlag von bt_server). Bis dahin
            // wartet der Knopf, statt "not connected" zu sagen.
            float verbindenBis = -1f;

            IBtBackend Aktiv() => imRos && ros != null ? ros : laeufer;

            void ArmBeanspruchen(bool uebernehmen)
            {
                if (!(ros is IResourceUser nutzer)) return;
                nutzer.ActingFor = stand;
                anspruch = uebernehmen
                    ? ResourceArbiter.TakeOver(stand, nutzer.Resource)
                    : ResourceArbiter.Request(stand, nutzer.Resource);
            }

            void ArmFreigeben()
            {
                if (anspruch != null) anspruch.Release();
                anspruch = null;
            }

            // Wer den Arm gerade hat, wenn nicht dieser Stand; leer sonst.
            string FremderBesitzer()
            {
                if (!(ros is IResourceUser nutzer)) return "";
                IResourceOwner wer = ResourceArbiter.OwnerOf(nutzer.Resource);
                return wer != null && wer != stand ? wer.DisplayName : "";
            }

            // Die Gelenkstellung aus ROS, in Kettenreihenfolge, und ob sie frisch ist.
            float[] gespiegelt = null;
            string spiegelZeile = "";

            // Im ROS-Betrieb stellt /joint_states den Arm, ueber die Bruecke
            // (IBtJointStateSource), nicht der lokale Laeufer.
            void Spiegeln()
            {
                var quelle = ros as IBtJointStateSource;
                if (quelle == null)
                {
                    spiegelZeile = "<color=#ffb86b>This ROS bridge reports no joint state; "
                                   + "the arm here does not follow.</color>";
                    return;
                }
                float alter = Time.realtimeSinceStartup - quelle.JointStateTime;
                if (float.IsInfinity(alter) || alter > GelenkAlterGrenze)
                {
                    spiegelZeile = "<color=#ffb86b>Waiting for /joint_states; the arm here "
                                   + "shows the last state.</color>";
                    return;
                }
                if (gespiegelt == null) gespiegelt = (float[])arm.Joints.Clone();
                int treffer = 0;
                for (int i = 0; i < gespiegelt.Length && i < So101Gelenke.Length; i++)
                    if (quelle.TryGetJoint(So101Gelenke[i], out float w)) { gespiegelt[i] = w; treffer++; }
                if (treffer > 0) modell?.Set(gespiegelt);
                spiegelZeile = $"The arm here shows /joint_states live ({treffer} joints, "
                               + $"{alter:F1} s old).";
            }

            void Hinweis(string text, float sekunden = 12f)
            {
                hinweis = text;
                hinweisBis = standZeit + sekunden;
            }

            // Order 1: hinter den Staenden mit Order 0, damit deren Plaetze
            // bleiben. Unter gleichem Schluessel zaehlte der Titel.
            stand = schau.NewStation(Title, ErklaerungUnity,
                takt: t =>
                {
                    float dt = letzteZeit < 0f ? 0f : Mathf.Clamp(t - letzteZeit, 0f, 0.25f);
                    letzteZeit = t;
                    standZeit += dt;

                    if (verbindenBis > 0f)
                    {
                        if (ros != null && ros.IsAvailable)
                        {
                            verbindenBis = -1f;
                            ZuRos();
                        }
                        else if (Time.realtimeSinceStartup > verbindenBis)
                        {
                            verbindenBis = -1f;
                            NichtVerbunden();
                        }
                    }

                    if (rosKnopfZurueck > 0f && standZeit >= rosKnopfZurueck)
                    {
                        rosKnopfZurueck = -1f;
                        ShowcaseStyle.SetButtonLabel(rosKnopf, "Runs: in Unity");
                    }

                    if (!imRos)
                    {
                        arm?.Advance(dt);
                        if (tickt && dt > 0f)
                        {
                            if (laeufer.Status.State == BtRunState.Running)
                            {
                                sammler += dt;
                                float periode = langsam ? 0.5f : 0.1f;
                                if (sammler >= periode)
                                {
                                    sammler = Mathf.Min(sammler - periode, periode);
                                    laeufer.Update();
                                }
                            }
                            else if (laeufer.Status.State != BtRunState.Error)
                            {
                                // Fertig oder gescheitert: kurz stehen lassen, dann von vorn.
                                fertigSeit += dt;
                                if (fertigSeit >= Halten) Neustart();
                            }
                        }
                    }
                    else
                    {
                        ros.Update();
                        Spiegeln();
                        if (!ros.IsAvailable)
                        {
                            // Nicht mehr zurueck auf Unity: Der Dienst erkennt das
                            // Wiederverbinden, und die Bruecke schickt Baum und
                            // Start nach. Wer nicht warten will, drueckt den Knopf.
                            Hinweis("The ROS server stopped answering; waiting for it to come back. "
                                    + "Press 'Runs: in ROS' to go back to the Unity runner.", 1f);
                        }
                        else if (tickt && dt > 0f
                                 && (ros.Status.State == BtRunState.Success
                                     || ros.Status.State == BtRunState.Failure))
                        {
                            fertigSeit += dt;
                            if (fertigSeit >= Halten) Neustart();
                        }
                    }

                    Anzeigen();
                },
                anschalten: () =>
                {
                    // Zurueck an einem Stand, der im ROS lief: Arm wieder
                    // beanspruchen; die Bruecke schickt Baum, Takt und Start
                    // nach, sobald die Uebergabe durch ist.
                    if (imRos && ros != null) ArmBeanspruchen(false);
                },
                abschalten: () =>
                {
                    // Den Arm abgeben. Die Uebergabe haelt den Baum im
                    // Container an; der Stand bleibt im ROS-Betrieb und macht
                    // beim Wiederkommen dort weiter.
                    verbindenBis = -1f;
                    ArmFreigeben();
                },
                order: 1);

            void Neustart()
            {
                fertigSeit = 0f;
                sammler = 0f;
                if (Aktiv().Status.State == BtRunState.Success) durchlaeufe++;
                BtSignals.Set(SignalGreifer, false);
                Aktiv().Start();
            }

            void ZuUnity()
            {
                if (ros != null && imRos) ros.Stop();
                imRos = false;
                verbindenBis = -1f;
                ArmFreigeben();
                // Der lokale Laeufer faehrt dort weiter, wo ROS den Arm
                // hingestellt hat, statt erst an seine alte Stellung zu springen.
                if (gespiegelt != null) arm.Jump(gespiegelt);
                gespiegelt = null;
                stand.Explain(ErklaerungUnity);
                ShowcaseStyle.SetButtonLabel(rosKnopf, "Runs: in Unity");
                ShowcaseStyle.SetButtonLit(rosKnopf, false);
                laeufer.Load(baumUnity);
                fertigSeit = 0f;
                if (tickt) laeufer.Start();
            }

            void NichtVerbunden()
            {
                ShowcaseStyle.SetButtonLabel(rosKnopf, "ROS: not connected");
                rosKnopfZurueck = standZeit + 3f;
                Hinweis("No answer on /smartxr/bt_status. Start the container "
                        + "(SMART-XR-Docker/v4: docker compose up -d, see docs/Docker.md), "
                        + "Unity connects to 127.0.0.1:10000. If it stays silent, check "
                        + "that the ROS2 scripting define is set for this platform.", 20f);
            }

            void ZuRos()
            {
                laeufer.Stop();
                arm.Halt();
                imRos = true;
                fertigSeit = 0f;
                rosKnopfZurueck = -1f;
                // Ein Hinweis von vorhin ("not connected") gilt nicht mehr.
                hinweis = "";
                hinweisBis = 0f;
                // Erst der Anspruch, dann der Baum: Die Bruecke haelt ihn, bis
                // die Uebergabe durch ist, und schickt ihn dann.
                ArmBeanspruchen(false);
                ros.Load(baumRos);
                // Takt des Servers an den Knopf "Slow ticks" angleichen.
                RosAufruf("SetTickRate", langsam ? 2f : 20f);
                if (tickt) ros.Start();
                stand.Explain(ErklaerungRos);
                ShowcaseStyle.SetButtonLabel(rosKnopf, "Runs: in ROS (BehaviorTree.CPP)");
                ShowcaseStyle.SetButtonLit(rosKnopf, true);
            }

            // Tick, Pause und SetTickRate gehoeren nicht zu IBtBackend, sondern
            // nur zu RosBtBackend. Diese Assembly kennt dessen Typ nicht und
            // ruft sie deshalb ueber den Namen auf. false: Methode fehlt
            // (aeltere Bruecke) oder kein ROS-Ausfuehrer da.
            bool RosAufruf(string methode, params object[] argumente)
            {
                if (ros == null) return false;
                System.Reflection.MethodInfo m = ros.GetType().GetMethod(methode);
                if (m == null) return false;
                m.Invoke(ros, argumente);
                return true;
            }

            IBtBackend RosFinden()
            {
                foreach (IBtBackend b in BtBackends.All)
                    if (b != null && b != laeufer) return b;

                // Ueber den Namen, damit diese Assembly ROS nicht braucht.
                System.Type typ = System.Type.GetType(RosTyp);
                if (typ == null) return null;
                var go = new GameObject("BT ROS bridge");
                go.transform.SetParent(stand.Root, false);
                return go.AddComponent(typ) as IBtBackend;
            }

            void Anzeigen()
            {
                if (teil != null)
                {
                    bool zu = !imRos && BtSignals.Get(SignalGreifer);
                    if (teil.activeSelf != zu) teil.SetActive(zu);
                }

                BtStatus s = Aktiv().Status;
                ansicht?.Refresh(s);

                string zustand = s.State switch
                {
                    BtRunState.Running => "<color=#f2b226>running</color>",
                    BtRunState.Success => "<color=#40ad5c>success</color>",
                    BtRunState.Failure => "<color=#db473d>failure</color>",
                    BtRunState.Error => "<color=#db473d>error</color>",
                    _ => s.StateText,
                };
                string tempo = !tickt ? "ticks stopped"
                    : imRos ? (langsam ? "server ticks 2 per second" : "server ticks 20 per second")
                    : langsam ? "2 ticks per second" : "10 ticks per second";
                string wer = imRos ? "ROS, BehaviorTree.CPP" : "Unity";

                ansicht?.SetHeader(
                    $"<b>Tick {s.Tick}</b>   tree: {zustand}   ({wer}, {tempo})\n"
                    + "<size=80%><color=#a0a8b4>Every tick enters at the root. "
                    + "Sequence: on after success. Fallback: on after failure. "
                    + "Reactive: from the first child again.</color></size>");

                string zeilen = $"Runs in {wer}. Tick {s.Tick}, tree {zustand}, "
                                + $"cycles done: {durchlaeufe}\n"
                                + $"Signals: {SignalTeil} = {Wert(BtSignals.Get(SignalTeil))}, "
                                + $"{SignalGreifer} = {Wert(BtSignals.Get(SignalGreifer))}";
                if (imRos)
                    zeilen += "\nMoves go to MoveIt for the SO-101 in the container. "
                              + spiegelZeile;

                // Wer den Arm hat, steht als erste Zeile, mit "Take over" unter
                // dem Bedienfeld. Die Bruecke meldet dasselbe als Nachricht;
                // die wird dann nicht doppelt gezeigt.
                string fremd = imRos ? FremderBesitzer() : "";
                string belegt = fremd.Length > 0 ? $"ROS arm in use by {fremd}." : "";
                if (belegt.Length > 0) zeilen = $"<color=#ffb86b>{belegt}</color>\n" + zeilen;
                stand.ShowBusy(belegt, belegt.Length > 0 ? () => ArmBeanspruchen(true)
                                                         : (UnityEngine.Events.UnityAction)null);

                // "Flow sent." blieb als orange Zeile dauerhaft stehen und sah
                // wie ein Fehler aus; der laufende Baum zeigt ohnehin, dass er
                // angekommen ist.
                if (!string.IsNullOrEmpty(s.Message) && s.Message != "Flow sent." && s.Message != belegt)
                    zeilen += $"\n<color=#ffb86b>{s.Message}</color>";
                if (!imRos && modell == null)
                    zeilen += $"\n<color=#ffb86b>Model {Modellname} missing; the tree runs, "
                              + "the arm is not shown.</color>";
                if (standZeit < hinweisBis && !string.IsNullOrEmpty(hinweis))
                    zeilen += $"\n<color=#9fd0ff>{hinweis}</color>";
                stand.Readout(zeilen);
            }

            // --- Modell und Bewegungsziel --------------------------------
            modell = ShowcaseModel.Place(stand.Stage, Modellname);
            if (modell != null) stand.OnWake(modell.Follow);
            arm = new ShowcaseArmTarget(modell, modell != null && modell.JointCount > 0
                                                     ? modell.JointCount : So101Gelenke.Length);
            arm.Jump(Ruhe);
            laeufer.Motion = arm;
            laeufer.Clock = () => standZeit;

            // Ein Teil im Greifer, sichtbar solange der Greifer zu ist.
            if (modell != null && modell.Tool != null)
            {
                teil = GameObject.CreatePrimitive(PrimitiveType.Cube);
                teil.name = "Teil im Greifer";
                Object.Destroy(teil.GetComponent<Collider>());
                teil.transform.SetParent(modell.Tool, false);
                teil.transform.localPosition = Vector3.zero;
                // Gross genug fuer den Greifer des SO-101, eines Tischarms.
                teil.transform.localScale = Vector3.one * 0.03f;
                teil.GetComponent<MeshRenderer>().sharedMaterial =
                    VisualMaterial.Unlit(new Color(0.95f, 0.62f, 0.20f, 1f));
                teil.SetActive(false);
            }

            // --- Baum als Pult vor dem Roboter ----------------------------
            ansicht = BtTreeView.Create(stand.Root, baumUnity, 1.30f, 0.64f);
            float neigung = ShowcaseStation.FrontIsPlusZ ? -40f : 40f;
            ansicht.transform.localPosition = new Vector3(0f, 0.78f, -0.80f);
            ansicht.transform.localRotation =
                ShowcaseStation.SurfaceRotation(0f) * Quaternion.Euler(neigung, 0f, 0f);

            BtSignals.Set(SignalTeil, true);
            BtSignals.Set(SignalGreifer, false);
            laeufer.Load(baumUnity);
            laeufer.Start();

            // --- Knoepfe: Pause kommt von der Schau, dazu sieben ----------
            laufKnopf = stand.AddButton("Stop", null);
            ShowcaseStyle.SetButtonLit(laufKnopf, true);
            laufKnopf.onClick.AddListener(() =>
            {
                tickt = !tickt;
                if (imRos)
                {
                    // Wie in Unity: Stop haelt nur den Takt an ("pause"), der
                    // Baum bleibt stehen, wo er ist; Run setzt dort fort.
                    // "start" setzt auf dem Server einen pausierten Baum fort.
                    // Kennt die Bruecke kein Pause, bleibt das alte stop.
                    if (tickt)
                    {
                        if (ros.Status.State == BtRunState.Running) ros.Start();
                        else Neustart();
                    }
                    else if (!RosAufruf("Pause"))
                    {
                        ros.Stop();
                    }
                }
                else if (tickt && laeufer.Status.State != BtRunState.Running)
                {
                    Neustart();
                }
                ShowcaseStyle.SetButtonLabel(laufKnopf, tickt ? "Stop" : "Run");
                ShowcaseStyle.SetButtonLit(laufKnopf, tickt);
            });

            stand.AddButton("Step (one tick)", () =>
            {
                // Ein Schritt haelt das Ticken an, sonst waere er nicht zu sehen.
                if (tickt)
                {
                    tickt = false;
                    ShowcaseStyle.SetButtonLabel(laufKnopf, "Run");
                    ShowcaseStyle.SetButtonLit(laufKnopf, false);
                }
                if (imRos)
                {
                    // bt_command "tick": genau ein Tick, danach steht der Baum
                    // auf dem Server. Ein fertiger Baum beginnt dabei von vorn,
                    // wie bei Tree::tickOnce.
                    if (!RosAufruf("Tick"))
                        Hinweis("This ROS bridge has no single-tick command; "
                                + "SmartXR.BehaviorTrees.Ros is older than the station.");
                    Anzeigen();
                    return;
                }
                if (laeufer.Status.State != BtRunState.Running) Neustart();
                laeufer.Update();
                Anzeigen();
            });

            Button fehlerKnopf = stand.AddButton("Fail a step: off", null);
            fehlerKnopf.onClick.AddListener(() =>
            {
                fehler = !fehler;
                BtSignals.Set(SignalTeil, !fehler);
                ShowcaseStyle.SetButtonLabel(fehlerKnopf,
                    fehler ? "Fail a step: on" : "Fail a step: off");
                ShowcaseStyle.SetButtonLit(fehlerKnopf, fehler);
                Anzeigen();
            });

            Button tempoKnopf = stand.AddButton("Slow ticks: off", null);
            tempoKnopf.onClick.AddListener(() =>
            {
                langsam = !langsam;
                ShowcaseStyle.SetButtonLabel(tempoKnopf,
                    langsam ? "Slow ticks: on" : "Slow ticks: off");
                ShowcaseStyle.SetButtonLit(tempoKnopf, langsam);
                if (imRos && !RosAufruf("SetTickRate", langsam ? 2f : 20f))
                    Hinweis("This ROS bridge cannot change the server's tick rate; "
                            + "slow ticks apply to the Unity runner.");
            });

            stand.AddButton("Reset", () =>
            {
                tickt = false;
                durchlaeufe = 0;
                fertigSeit = 0f;
                sammler = 0f;
                BtSignals.Set(SignalGreifer, false);
                if (imRos)
                {
                    ros.Stop();
                    ros.Load(baumRos);
                }
                else
                {
                    laeufer.Stop();
                    laeufer.Load(baumUnity);
                    arm.Jump(Ruhe);
                }
                ShowcaseStyle.SetButtonLabel(laufKnopf, "Run");
                ShowcaseStyle.SetButtonLit(laufKnopf, false);
                Anzeigen();
            });

            rosKnopf = stand.AddButton("Runs: in Unity", null);
            rosKnopf.onClick.AddListener(() =>
            {
                if (verbindenBis > 0f) return;      // wartet schon
                if (imRos)
                {
                    ZuUnity();
                    return;
                }

                if (ros == null) ros = RosFinden();
                if (ros == null)
                {
                    ShowcaseStyle.SetButtonLabel(rosKnopf, "ROS: not in this build");
                    rosKnopfZurueck = standZeit + 3f;
                    Hinweis("No ROS bridge in this build: SmartXR.BehaviorTrees.Ros needs "
                            + "the ROS-TCP-Connector package.");
                    return;
                }
                if (!ros.IsAvailable)
                {
                    // Eine frisch angelegte Bruecke hat noch nichts gehoert.
                    // Beim ersten Mal baut der Connector die Verbindung erst
                    // auf, meldet die Themen an, und bt_server schickt seinen
                    // Herzschlag einmal je Sekunde: Im Lauf vom 26.11. reichten
                    // anderthalb Sekunden dafuer nicht (zweiter Klick noetig).
                    // Gewartet wird bis VerbindenSekunden, umgeschaltet sofort,
                    // sobald bt_status da ist.
                    verbindenBis = Time.realtimeSinceStartup + VerbindenSekunden;
                    ShowcaseStyle.SetButtonLabel(rosKnopf, "ROS: connecting...");
                    return;
                }
                ZuRos();
            });

            stand.AddButton("Save XML for Groot2", () =>
            {
                BtTree baum = imRos ? baumRos : baumUnity;
                try
                {
                    string ordner = Path.Combine(Application.persistentDataPath, "behavior_trees");
                    Directory.CreateDirectory(ordner);
                    string datei = Path.Combine(ordner, baum.Id + (imRos ? "_so101" : "_kr10") + ".xml");
                    File.WriteAllText(datei, baum.ToXml(true));
                    Hinweis("Saved for Groot2, with TreeNodesModel: " + datei, 30f);
                }
                catch (System.Exception e)
                {
                    Hinweis("Could not save the XML: " + e.Message, 20f);
                }
            });

            Anzeigen();
        }

        private static string Wert(bool b) => b ? "true" : "false";
    }
}
