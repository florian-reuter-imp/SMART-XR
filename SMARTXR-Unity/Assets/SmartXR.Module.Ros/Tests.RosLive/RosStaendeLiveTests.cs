using System.Collections;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RosMessageTypes.Sensor;
using SmartXR.Blocks;
using SmartXR.Showcase;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SmartXR.Ros.LiveTests
{
    /// <summary>
    /// Bedient die Staende "ROS interface" und "Behavior trees" gegen einen
    /// laufenden ROS-Stapel, Knopf fuer Knopf, und schreibt auf, was die Tafel
    /// meldet.
    ///
    /// WARUM EIGENE KATEGORIE UND IGNORE
    /// ---------------------------------
    /// Ein Test, der von einem laufenden Docker-Stapel abhaengt, darf einen
    /// gewoehnlichen Lauf nicht rot machen (siehe RundgangTests). Deshalb
    /// fragt jeder Test zuerst, ob auf 127.0.0.1:10000 jemand annimmt; wenn
    /// nicht, wird er ignoriert und nicht gezaehlt. Mit Container laeuft er
    /// wirklich, und gezielt startet man ihn ueber die Kategorie "RosLive".
    ///
    /// Erwartet wird der Stapel aus SMART-XR-Docker/v4 (so101_stack_v4-sim):
    /// ROS-TCP-Endpoint, MoveIt, unity_planner, Ausfuehrer, bt_server.
    /// </summary>
    [Category("RosLive")]
    public class RosStaendeLiveTests
    {
        private const string Adresse = "127.0.0.1";
        private const int Port = 10000;

        private GameObject schau;
        private FeatureShowcase schauKomponente;
        private GameObject betrachter;
        private readonly StringBuilder protokoll = new StringBuilder();

        // Die letzte Gelenkstellung aus /joint_states, unabhaengig von den Staenden.
        private readonly Dictionary<string, double> gelenke = new Dictionary<string, double>();
        private bool gelenkeAbonniert;

        [SetUp]
        public void NurMitContainer()
        {
            if (!Erreichbar())
                Assert.Ignore($"No ROS endpoint at {Adresse}:{Port}; start SMART-XR-Docker/v4 to run this.");
        }

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            // Erst trennen, dann zerstoeren. ROSConnection hat kein OnDestroy:
            // Ihr Verbindungsfaden lebt nach dem Zerstoeren weiter und verbindet
            // sich nach ein paar Sekunden neu, mit den Themen des alten Tests.
            // Der Endpunkt schickt dann alles an diese juengste Verbindung, und
            // im naechsten Test blieben /joint_states, Bahn und Quittung aus
            // (Lauf vom 26.11.: Plan ohne Antwort, Arm mitten in der Fahrt
            // "waiting for joint values").
            foreach (var verbindung in Object.FindObjectsByType<ROSConnection>(FindObjectsSortMode.None))
            {
                verbindung.Disconnect();
                Object.DestroyImmediate(verbindung.gameObject);
            }
            gelenkeAbonniert = false;
            Debug.Log("[RosLive] Protokoll\n" + protokoll);
            protokoll.Clear();
        }

        private static bool Erreichbar()
        {
            try
            {
                using (var c = new TcpClient())
                {
                    var versuch = c.BeginConnect(Adresse, Port, null, null);
                    bool ok = versuch.AsyncWaitHandle.WaitOne(500) && c.Connected;
                    if (ok) c.EndConnect(versuch);
                    return ok;
                }
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------
        // Stand 11

        [UnityTest]
        public IEnumerator RosStandKnoepfeInDerRichtigenUndFalschenReihenfolge()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("ROS interface", s => stand = s);
            Assert.NotNull(stand, "Station 'ROS interface' not found.");
            GelenkeAbonnieren();

            // Auf die Gelenkwerte aus ROS warten.
            yield return Warten(stand, "SO-101 in sync", 20f);
            // Erst nach der Uebergabe des Arms (Status und frische Gelenkwerte).
            yield return Warten(stand, "ROS arm ready", 10f);
            Notieren(stand, "geweckt");
            StringAssert.Contains("SO-101 in sync", stand.ReadoutText,
                                  "The SO-101 never synced from /joint_states.");
            StringAssert.Contains("Next: press <b>1", stand.ReadoutText);

            // Falsche Reihenfolge: ausfuehren ohne Plan, planen ohne Punkte.
            Druecken(stand, "3 Execute");
            yield return Bilder(3);
            Notieren(stand, "3 Execute ohne Plan");
            StringAssert.Contains("No plan to execute", stand.ReadoutText);

            Druecken(stand, "2 Plan (sends waypoints)");
            yield return Bilder(3);
            Notieren(stand, "2 Plan ohne Wegpunkte");
            StringAssert.Contains("No waypoints yet", stand.ReadoutText);

            // Richtige Reihenfolge.
            Druecken(stand, "1 Load default path");
            yield return Bilder(3);
            Notieren(stand, "1 Load default path");
            StringAssert.Contains("Default path loaded: 4", stand.ReadoutText);
            StringAssert.Contains("Next: press <b>2 Plan", stand.ReadoutText);
            List<Vector3> bahnVorher = Wegpunkte(stand);
            Assert.AreEqual(4, bahnVorher.Count);

            Druecken(stand, "3 Execute");
            yield return Bilder(3);
            Notieren(stand, "3 Execute nach Laden, ohne Plan");
            StringAssert.Contains("No plan to execute", stand.ReadoutText);

            Druecken(stand, "2 Plan (sends waypoints)");
            yield return Bilder(3);
            Notieren(stand, "2 Plan");
            yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after" }, 30f);
            Notieren(stand, "nach 2 Plan");
            StringAssert.Contains("Plan received", stand.ReadoutText);
            StringAssert.Contains("Next: press <b>3 Execute", stand.ReadoutText);

            Dictionary<string, double> vorher = Gelenkstand();
            Druecken(stand, "3 Execute");
            yield return Bilder(3);
            Notieren(stand, "3 Execute");
            yield return WartenAufEines(stand, new[] { "Execution finished", "Execution failed" }, 40f);
            Notieren(stand, "nach 3 Execute");
            StringAssert.Contains("Execution finished", stand.ReadoutText);
            yield return Bilder(30);
            double gefahren = GroessteAenderung(vorher, Gelenkstand());
            protokoll.AppendLine($"  groesste Gelenkaenderung durch Execute: {gefahren:F3} rad");

            // Wie nah steht der Werkzeugpunkt am letzten Wegpunkt?
            Transform tcp = Suchen(stand.Stage, "tcp");
            if (tcp != null)
                protokoll.AppendLine($"  Abstand tcp zum letzten Wegpunkt: "
                                     + $"{Vector3.Distance(tcp.position, WegpunktWelt(stand, 3)) * 1000f:F1} mm");

            // Nach der Fahrt ist der Plan verbraucht.
            Druecken(stand, "3 Execute");
            yield return Bilder(3);
            Notieren(stand, "3 Execute nach der Fahrt");
            StringAssert.Contains("No plan to execute", stand.ReadoutText);

            // Dieselbe Bahn, obwohl der Arm jetzt woanders steht.
            Druecken(stand, "1 Load default path");
            yield return Bilder(3);
            List<Vector3> bahnNachher = Wegpunkte(stand);
            float abweichung = 0f;
            for (int i = 0; i < bahnVorher.Count; i++)
                abweichung = Mathf.Max(abweichung, Vector3.Distance(bahnVorher[i], bahnNachher[i]));
            protokoll.AppendLine($"  Vorgabebahn vor/nach der Fahrt: groesste Abweichung {abweichung * 1000f:F2} mm");
            Assert.Less(abweichung, 0.001f, "The default path depends on where the arm stands.");

            // Plan, dann Wegpunkt bewegen: Execute verlangt neue Planung.
            Druecken(stand, "2 Plan (sends waypoints)");
            yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after" }, 30f);
            Notieren(stand, "2 Plan, zweite Runde");
            Transform letzter = WegpunktTransform(stand, 3);
            letzter.position += new Vector3(0f, 0.02f, 0f);
            yield return Bilder(3);
            Notieren(stand, "letzten Wegpunkt nach dem Planen bewegt");
            StringAssert.Contains("waypoints changed since planning", stand.ReadoutText);
            Druecken(stand, "3 Execute");
            yield return Bilder(3);
            Notieren(stand, "3 Execute nach Bewegen");
            StringAssert.Contains("changed after planning", stand.ReadoutText);

            // Unerreichbar: der letzte Punkt 1,5 m ueber dem Arm.
            letzter.position += new Vector3(0f, 1.5f, 0f);
            Druecken(stand, "2 Plan (sends waypoints)");
            yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after" }, 30f);
            Notieren(stand, "2 Plan, letzter Punkt unerreichbar");
            StringAssert.Contains("Planning failed", stand.ReadoutText);

            // Extra: nur senden.
            Druecken(stand, "Extra: send waypoints");
            yield return Bilder(3);
            Notieren(stand, "Extra: send waypoints");
            StringAssert.Contains("Nothing is planned", stand.ReadoutText);

            // Extra: Gelenkziel, dann Execute.
            Druecken(stand, "Extra: send joint goal");
            yield return Bilder(3);
            Notieren(stand, "Extra: send joint goal");
            yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after" }, 30f);
            Notieren(stand, "nach Extra: send joint goal");
            if (stand.ReadoutText.Contains("Plan received"))
            {
                vorher = Gelenkstand();
                Druecken(stand, "3 Execute");
                yield return WartenAufEines(stand, new[] { "Execution finished", "Execution failed" }, 40f);
                Notieren(stand, "3 Execute nach Gelenkziel");
                protokoll.AppendLine($"  Gelenkaenderung durch das Gelenkziel: "
                                     + $"{GroessteAenderung(vorher, Gelenkstand()):F3} rad");
            }

            Assert.Greater(gefahren, 0.05, "The arm did not move during Execute (/joint_states unchanged).");
        }

        /// <summary>
        /// Befund: Der Planer fuhr nur den letzten Wegpunkt an, und die
        /// Vorgabebahn endete dort, wo der Arm nach einer Fahrt stand; beim
        /// zweiten Mal bewegte er sich kaum. Jetzt faehrt er durch alle Punkte
        /// der Reihe nach. Geprueft am Modell des Standes, das /joint_states
        /// folgt: Sein Werkzeugpunkt muss jedem Wegpunkt waehrend der Fahrt
        /// auf 2 cm nahekommen, und das zweimal hintereinander, mit sichtbarer
        /// Bewegung auch beim zweiten Mal.
        /// </summary>
        [UnityTest]
        public IEnumerator VorgabebahnDurchAlleWegpunkteZweimal()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("ROS interface", s => stand = s);
            Assert.NotNull(stand, "Station 'ROS interface' not found.");
            BaumAnhalten();
            GelenkeAbonnieren();
            yield return Warten(stand, "SO-101 in sync", 20f);
            // Erst nach der Uebergabe des Arms (Status und frische Gelenkwerte).
            yield return Warten(stand, "ROS arm ready", 10f);
            StringAssert.Contains("SO-101 in sync", stand.ReadoutText);

            Druecken(stand, "1 Load default path");
            yield return Bilder(3);
            List<Transform> punkte = WegpunktListe(stand);
            Assert.AreEqual(4, punkte.Count);
            Assert.Greater(Vector3.Distance(punkte[0].position, punkte[3].position), 0.1f,
                           "The default path must start away from its end.");
            Transform tcp = Suchen(stand.Stage, "tcp");
            Assert.NotNull(tcp, "No tcp frame in the SO-101 model.");

            for (int runde = 1; runde <= 2; runde++)
            {
                Druecken(stand, "2 Plan (sends waypoints)");
                yield return Bilder(3);
                yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after" }, 30f);
                Notieren(stand, $"Runde {runde}: nach 2 Plan");
                protokoll.AppendLine($"  Runde {runde}: Verbindungen {Object.FindObjectsByType<ROSConnection>(FindObjectsSortMode.None).Length}, wach {stand.IsAwake}");
                StringAssert.Contains("Plan received", stand.ReadoutText);
                StringAssert.Contains("through all 4 waypoints", stand.ReadoutText);

                Dictionary<string, double> vorher = Gelenkstand();
                var naechste = new float[punkte.Count];
                for (int i = 0; i < naechste.Length; i++) naechste[i] = float.MaxValue;
                // Der Reihe nach: Punkt k zaehlt erst, wenn k-1 schon erreicht
                // war. Zu Beginn der zweiten Runde steht der Arm am letzten
                // Punkt; der zaehlt erst wieder am Ende.
                var zuerst = new float[punkte.Count];
                int erreicht = 0;
                Vector3 tcpStart = tcp.position;
                float weitesterWeg = 0f;

                Druecken(stand, "3 Execute");
                float bis = Time.realtimeSinceStartup + 60f;
                float start = Time.realtimeSinceStartup;
                bool fertig = false;
                while (Time.realtimeSinceStartup < bis)
                {
                    yield return null;
                    for (int i = 0; i < punkte.Count; i++)
                    {
                        float d = Vector3.Distance(tcp.position, punkte[i].position);
                        if (d < naechste[i]) naechste[i] = d;
                    }
                    if (erreicht < punkte.Count
                        && Vector3.Distance(tcp.position, punkte[erreicht].position) < 0.02f)
                        zuerst[erreicht++] = Time.realtimeSinceStartup - start;
                    weitesterWeg = Mathf.Max(weitesterWeg, Vector3.Distance(tcp.position, tcpStart));
                    if (fertig) break;
                    if (stand.ReadoutText.Contains("Execution finished") || stand.ReadoutText.Contains("Execution failed"))
                    {
                        // Noch eine halbe Sekunde weiter messen: /joint_states kommt nach.
                        fertig = true;
                        bis = Mathf.Min(bis, Time.realtimeSinceStartup + 0.5f);
                    }
                }
                Notieren(stand, $"Runde {runde}: nach 3 Execute");
                StringAssert.Contains("Execution finished", stand.ReadoutText);

                double gefahren = GroessteAenderung(vorher, Gelenkstand());
                var zeile = new StringBuilder($"  Runde {runde}: Gelenkaenderung Anfang-Ende {gefahren:F3} rad, Werkzeugpunkt bis {weitesterWeg * 1000f:F0} mm vom Start; naechster Abstand je Wegpunkt:");
                for (int i = 0; i < punkte.Count; i++)
                    zeile.Append($" {i + 1}: {naechste[i] * 1000f:F1} mm (ab {zuerst[i]:F1} s)");
                zeile.Append($"; am Ende zum letzten: {Vector3.Distance(tcp.position, punkte[3].position) * 1000f:F1} mm");
                protokoll.AppendLine(zeile.ToString());

                for (int i = 0; i < punkte.Count; i++)
                    Assert.Less(naechste[i], 0.02f, $"Run {runde}: the arm did not pass waypoint {i + 1}.");
                Assert.AreEqual(punkte.Count, erreicht,
                                $"Run {runde}: the waypoints were not passed in order (got to {erreicht}).");
                Assert.Greater(weitesterWeg, 0.1f, $"Run {runde}: the arm barely moved (tool point).");
            }
        }

        /// <summary>
        /// Haelt einen Baum an, den bt_server vielleicht noch im Kreis faehrt:
        /// Er bewegt denselben SO-101 und verdirbt sonst jede Messung.
        /// </summary>
        private static void BaumAnhalten()
        {
            ROSConnection ros = RosEndpoint.Resolve(null);
            ros.RegisterPublisher<RosMessageTypes.Std.StringMsg>("/smartxr/bt_command");
            ros.Publish("/smartxr/bt_command", new RosMessageTypes.Std.StringMsg("stop"));
        }

        // ------------------------------------------------------------------
        // Stand 14

        [UnityTest]
        public IEnumerator BehaviorTreeStandImRos()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("Behavior trees", s => stand = s);
            Assert.NotNull(stand, "Station 'Behavior trees' not found.");
            GelenkeAbonnieren();
            yield return Sekunden(2f);
            Notieren(stand, "geweckt (Unity)");

            // Ein einziger Druck muss reichen, auch beim kalten Start, wenn er
            // Bruecke, Abonnements und Verbindung erst anlegt (Befund aus dem
            // Windows-Build: erst der zweite Klick schaltete um). Dieser Test
            // laeuft in seiner Klasse als erster, also wirklich kalt.
            Druecken(stand, "Runs: in Unity");
            yield return Bilder(3);
            Notieren(stand, $"Runs-Knopf, erster Druck -> '{Beschriftung(stand, "Runs: in Unity")}'");
            float bisRos = Time.realtimeSinceStartup + 10f;
            while (!stand.ReadoutText.Contains("Runs in ROS") && Time.realtimeSinceStartup < bisRos)
                yield return null;
            Notieren(stand, $"nach dem ersten Druck -> '{Beschriftung(stand, "Runs: in Unity")}'");
            StringAssert.Contains("Runs in ROS", stand.ReadoutText, "The first click did not switch to ROS.");
            StringAssert.DoesNotContain("No answer on /smartxr/bt_status", stand.ReadoutText,
                                        "The hint from a failed attempt is still shown.");
            StringAssert.Contains("Runs in ROS", stand.ReadoutText, "Never switched to ROS.");

            // "Runs in ROS" steht sofort da; der eigene Baum laeuft erst nach
            // der Uebergabe des Arms. Bis dahin zeigt die Tafel den Zustand,
            // den bt_server noch vom letzten Mal hat (Lauf vom 26.11.: Tick
            // 1082 eines alten Baums, danach 28 des neuen).
            RosArmService dienstBt = RosArmService.For(null, "");
            yield return WartenBis(() => dienstBt.LastBtState == "running" && Tick(stand) < 200, 10f);
            yield return Sekunden(0.3f);

            // Laufen lassen und Takt sowie Gelenke beobachten.
            Dictionary<string, double> start = Gelenkstand();
            List<float> modellStart = ModellGelenke(stand);
            long tick0 = Tick(stand);
            yield return Sekunden(3f);
            long tick1 = Tick(stand);
            Notieren(stand, $"3 s im ROS, schnell: Tick {tick0} -> {tick1}");
            // Groesste Auslenkung WAEHREND der 12 s, nicht Anfang gegen Ende:
            // Ein Durchlauf dauert rund 5 s, und nach drei Durchlaeufen steht
            // der Arm wieder fast da, wo er anfing (Lauf vom 26.11.: 0,008 rad
            // Anfang gegen Ende, obwohl er dreimal gefahren war).
            double bewegt = 0;
            float modellBewegt = 0f;
            float messenBis = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < messenBis)
            {
                yield return null;
                bewegt = System.Math.Max(bewegt, GroessteAenderung(start, Gelenkstand()));
                List<float> q = ModellGelenke(stand);
                for (int i = 0; i < modellStart.Count && i < q.Count; i++)
                    modellBewegt = Mathf.Max(modellBewegt, Mathf.Abs(q[i] - modellStart[i]));
            }
            Notieren(stand, "15 s im ROS");
            protokoll.AppendLine($"  SO-101 /joint_states in 15 s: groesste Auslenkung {bewegt:F3} rad");

            // Der Arm auf dem Stand zeigt /joint_states: Er hat sich bewegt, und
            // zu jedem Armgelenk aus ROS steht ein Gelenk des Modells auf
            // demselben Wert.
            List<float> modellJetzt = ModellGelenke(stand);
            Dictionary<string, double> ros = Gelenkstand();
            int passend = 0;
            var abweichungen = new StringBuilder();
            foreach (string name in new[] { "1", "2", "3", "4", "5" })
            {
                if (!ros.TryGetValue(name, out double soll)) continue;
                float best = float.MaxValue;
                foreach (float q in modellJetzt) best = Mathf.Min(best, Mathf.Abs(q - (float)soll));
                abweichungen.Append($"{name}:{best:F3} ");
                if (best < 0.03f) passend++;
            }
            protokoll.AppendLine($"  Modell am Stand: groesste Aenderung {modellBewegt:F3} rad, "
                                 + $"{passend}/5 Gelenke wie /joint_states ({abweichungen})");

            // Step: haelt an und tickt einmal.
            long vorStep = Tick(stand);
            Druecken(stand, "Step (one tick)");
            yield return Sekunden(1.5f);
            long nachStep1 = Tick(stand);
            Notieren(stand, $"Step 1: Tick {vorStep} -> {nachStep1}, Stop-Knopf '{Beschriftung(stand, "Stop")}'");
            yield return Sekunden(2f);
            long ruhe = Tick(stand);
            Notieren(stand, $"2 s nach Step: Tick {ruhe}");
            Druecken(stand, "Step (one tick)");
            yield return Sekunden(1.5f);
            long nachStep2 = Tick(stand);
            Notieren(stand, $"Step 2: Tick {ruhe} -> {nachStep2}");

            // Run (der Stop-Knopf traegt nach Step "Run"), dann Stop.
            Druecken(stand, "Stop");
            yield return Sekunden(2f);
            Notieren(stand, $"Run gedrueckt -> '{Beschriftung(stand, "Stop")}'");
            Dictionary<string, double> vorStop = Gelenkstand();
            Druecken(stand, "Stop");
            yield return Bilder(3);
            long beimStop = Tick(stand);
            yield return Sekunden(3f);
            long nachStop = Tick(stand);
            Notieren(stand, $"Stop gedrueckt -> '{Beschriftung(stand, "Stop")}', Tick {beimStop} -> {nachStop} in 3 s");
            protokoll.AppendLine($"  Gelenke nach Stop noch bewegt: {GroessteAenderung(vorStop, Gelenkstand()):F3} rad");

            // Slow ticks im Lauf.
            Druecken(stand, "Slow ticks: off");
            yield return Bilder(3);
            Druecken(stand, "Stop");   // Run
            yield return Sekunden(1f);
            long langsam0 = Tick(stand);
            yield return Sekunden(4f);
            long langsam1 = Tick(stand);
            Notieren(stand, $"Slow ticks an, Lauf: Tick {langsam0} -> {langsam1} in 4 s "
                            + $"(Knopf '{Beschriftung(stand, "Slow ticks: off")}')");

            // Zurueck auf Unity, damit der Baum im Container nicht weiterlaeuft.
            Druecken(stand, "Slow ticks: off");
            Druecken(stand, "Runs: in Unity");
            yield return Sekunden(1f);
            Notieren(stand, "zurueck auf Unity");

            Assert.Greater(tick1, tick0, "bt_server status ticks did not advance in ROS mode.");
            Assert.Greater(bewegt, 0.05, "The SO-101 did not move while the tree ran in ROS.");
            Assert.Greater(modellBewegt, 0.05f, "The arm on the stand did not follow /joint_states.");
            Assert.AreEqual(5, passend, "The arm on the stand does not show the ROS joint values.");
        }

        // ------------------------------------------------------------------
        // Uebergabe des Arms

        /// <summary>
        /// Der Baum von Stand 14 laeuft im ROS-Betrieb, ein anderer beansprucht
        /// den Arm: Der Baum steht (bt_server meldet idle), der Arm haelt.
        /// Gibt der andere frei, bekommt die Bruecke den Arm zurueck und
        /// schickt Baum und Start nach.
        /// </summary>
        [UnityTest]
        public IEnumerator UebergabeHaeltBaumUndArmAn()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("Behavior trees", s => stand = s);
            Assert.NotNull(stand, "Station 'Behavior trees' not found.");
            GelenkeAbonnieren();
            yield return InRosSchalten(stand);
            StringAssert.Contains("Runs in ROS", stand.ReadoutText, "Never switched to ROS.");

            RosArmService dienst = RosArmService.For(null, "");
            yield return WartenBis(() => dienst.LastBtState == "running", 10f);
            Notieren(stand, $"Baum laeuft im ROS, bt_status {dienst.LastBtState}");
            Assert.AreEqual("running", dienst.LastBtState, "The tree does not run in ROS.");

            var fremd = new NamedOwner("Live test");
            // In der Schau gewinnt der wache Stand bei gleicher Prioritaet;
            // der Test uebernimmt deshalb wie der Knopf "Take over".
            Claim anspruch = ResourceArbiter.TakeOver(fremd, dienst.Key);
            float seit = Time.realtimeSinceStartup;
            yield return WartenBis(() => anspruch.IsGranted, 8f);
            protokoll.AppendLine($"  Uebergabe an den Test nach {Time.realtimeSinceStartup - seit:F2} s, "
                                 + $"bt_status {dienst.LastBtState}");
            Assert.IsTrue(anspruch.IsGranted, "The arm was not handed over.");
            Assert.That(dienst.LastBtState, Is.EqualTo("idle").Or.EqualTo("no_tree"),
                        "The tree still runs after the handover.");

            // Nach dem Anhalten noch einen Augenblick ausrollen lassen, dann messen.
            yield return Sekunden(0.5f);
            Dictionary<string, double> vorher = Gelenkstand();
            yield return Sekunden(2.5f);
            double nachlauf = GroessteAenderung(vorher, Gelenkstand());
            protokoll.AppendLine($"  Arm nach der Uebergabe in 2,5 s bewegt: {nachlauf:F4} rad");
            Assert.Less(nachlauf, 0.01, "The arm kept moving after the handover.");
            Assert.AreEqual("idle", dienst.LastBtState, "The tree started again while the test held the arm.");

            anspruch.Release();
            yield return WartenBis(() => dienst.LastBtState == "running", 10f);
            Notieren(stand, $"nach der Rueckgabe: bt_status {dienst.LastBtState}");
            Assert.AreEqual("running", dienst.LastBtState, "The bridge did not resend and start its tree.");

            Druecken(stand, "Runs: in Unity");
            yield return Sekunden(1f);
        }

        /// <summary>
        /// Der Rundgang aus dem Konzept (Bausteine-Konzept.md, Schritt 6):
        /// Stand 14 laeuft im ROS, man geht zu Stand 11. Der Baum steht, der
        /// Arm gehoert Stand 11, Planen und Ausfuehren gehen. Zurueck an
        /// Stand 14 schickt die Bruecke den Baum neu, und er laeuft wieder.
        /// </summary>
        [UnityTest]
        public IEnumerator VonVierzehnZuElfUndZurueck()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation vierzehn = null;
            yield return StandWecken("Behavior trees", s => vierzehn = s);
            Assert.NotNull(vierzehn, "Station 'Behavior trees' not found.");
            GelenkeAbonnieren();
            yield return InRosSchalten(vierzehn);
            StringAssert.Contains("Runs in ROS", vierzehn.ReadoutText, "Never switched to ROS.");
            RosArmService dienst = RosArmService.For(null, "");
            yield return WartenBis(() => dienst.LastBtState == "running", 10f);
            Notieren(vierzehn, $"14 im ROS, bt_status {dienst.LastBtState}");
            Assert.AreEqual("running", dienst.LastBtState);
            Assert.AreSame(vierzehn, ResourceArbiter.OwnerOf(dienst.Key), "14 does not own the arm.");

            // Zu Stand 11.
            ShowcaseStation elf = null;
            yield return Gehen("ROS interface", s => elf = s);
            Assert.NotNull(elf);
            Assert.IsFalse(vierzehn.IsAwake);
            yield return Warten(elf, "ROS arm ready", 15f);
            Notieren(elf, $"an 11, bt_status {dienst.LastBtState}");
            StringAssert.Contains("ROS arm ready", elf.ReadoutText, "Stand 11 never got the arm.");
            Assert.That(dienst.LastBtState, Is.EqualTo("idle").Or.EqualTo("no_tree"), "The tree of 14 still runs.");
            Assert.AreSame(elf, ResourceArbiter.OwnerOf(dienst.Key), "11 does not own the arm.");
            Assert.AreEqual("", elf.BusyText, "Stand 11 shows 'in use' although it owns the arm.");

            Dictionary<string, double> stillVorher = Gelenkstand();
            yield return Sekunden(2f);
            double still = GroessteAenderung(stillVorher, Gelenkstand());
            protokoll.AppendLine($"  Arm an 11 ohne Auftrag in 2 s bewegt: {still:F4} rad");
            Assert.Less(still, 0.01, "The arm moves although nobody drives it.");

            int quittungen = dienst.MotionDoneCount;
            Druecken(elf, "1 Load default path");
            yield return Bilder(3);
            Druecken(elf, "2 Plan (sends waypoints)");
            yield return WartenAufEines(elf, new[] { "Plan received", "Planning failed", "No trajectory after", "Nothing was sent" }, 30f);
            Notieren(elf, "11: nach 2 Plan");
            StringAssert.Contains("Plan received", elf.ReadoutText);
            Druecken(elf, "3 Execute");
            yield return WartenAufEines(elf, new[] { "Execution finished", "Execution failed", "Nothing was sent" }, 40f);
            Notieren(elf, "11: nach 3 Execute");
            StringAssert.Contains("Execution finished", elf.ReadoutText);
            protokoll.AppendLine($"  motion_done an 11: {dienst.MotionDoneCount - quittungen} Meldung(en)");
            Assert.AreEqual(1, dienst.MotionDoneCount - quittungen,
                            "Exactly one motion_done (the execution of 11) was expected; the tree of 14 reported too.");

            // Zurueck zu Stand 14.
            yield return Gehen("Behavior trees", s => { });
            Assert.IsTrue(vierzehn.IsAwake);
            yield return WartenBis(() => dienst.LastBtState == "running", 15f);
            Notieren(vierzehn, $"zurueck an 14, bt_status {dienst.LastBtState}");
            Assert.AreEqual("running", dienst.LastBtState, "The tree was not resent and started.");
            Assert.AreSame(vierzehn, ResourceArbiter.OwnerOf(dienst.Key));
            StringAssert.Contains("Runs in ROS", vierzehn.ReadoutText);
            long t0 = Tick(vierzehn);
            yield return Sekunden(3f);
            Notieren(vierzehn, "14, 3 s spaeter");
            Assert.Greater(Tick(vierzehn), t0, "The ticks of 14 do not advance.");

            Druecken(vierzehn, "Runs: in Unity");
            yield return Sekunden(1f);
        }

        /// <summary>
        /// Befund aus dem Windows-Build vom 26.11.: Am Stand 11 plante und
        /// fuhr der Container, das Modell blieb stehen. Ursache: Der
        /// RobotController des SO-101 bekam automatisch einen Griff, und wer
        /// ihn anfasste, schaltete den Werkzeugpunkt-Modus ein; danach schrieb
        /// die IK in jedem Bild ueber die Werte aus ROS. Hier: kein Griff am
        /// Modell, der Werkzeugpunkt-Modus laesst sich auch von Hand (wie der
        /// Joystick, RobotJog) nicht einschalten, ein Wegpunkt wird gezogen,
        /// und nach Planen und Ausfuehren steht das Modell auf /joint_states.
        /// </summary>
        [UnityTest]
        public IEnumerator ModellFolgtRosAuchNachGreifen()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("ROS interface", s => stand = s);
            Assert.NotNull(stand, "Station 'ROS interface' not found.");
            BaumAnhalten();
            GelenkeAbonnieren();
            yield return Warten(stand, "ROS arm ready", 20f);
            StringAssert.Contains("ROS arm ready", stand.ReadoutText);

            var rc = stand.Stage.GetComponentInChildren<SmartXR.Kinematics.Drives.RobotController>();
            Assert.NotNull(rc, "No RobotController on the SO-101.");
            Assert.IsTrue(rc.ExternallyDriven, "The ROS-mirrored robot is not marked as externally driven.");
            Assert.IsNull(rc.GetComponent<SmartXR.Interaction.TcpTargetGrab>(), "The ROS-mirrored robot has a grab handle.");
            Assert.AreNotSame(rc, SmartXR.Kinematics.Drives.RobotController.Latest,
                              "The ROS-mirrored robot became RobotController.Latest (joystick, panels).");

            // Wie Joystick und Griff: Werkzeugpunkt-Modus verlangen, Ziel ziehen.
            rc.SetMode(SmartXR.Kinematics.Drives.RobotController.Mode.Tcp);
            rc.MoveTarget(new Vector3(0f, 0.2f, 0f), Vector3.zero);
            Assert.AreEqual(SmartXR.Kinematics.Drives.RobotController.Mode.Joints, rc.ControlMode);

            Druecken(stand, "1 Load default path");
            yield return Bilder(3);
            Transform zweiter = WegpunktTransform(stand, 1);
            zweiter.position += new Vector3(0f, 0.01f, 0f);       // gezogen
            Druecken(stand, "2 Plan (sends waypoints)");
            yield return WartenAufEines(stand, new[] { "Plan received", "Planning failed", "No trajectory after", "Nothing was sent" }, 30f);
            Notieren(stand, "2 Plan nach Ziehen");
            StringAssert.Contains("Plan received", stand.ReadoutText);
            Druecken(stand, "3 Execute");
            yield return WartenAufEines(stand, new[] { "Execution finished", "Execution failed", "Nothing was sent" }, 40f);
            Notieren(stand, "3 Execute nach Ziehen");
            StringAssert.Contains("Execution finished", stand.ReadoutText);
            yield return Sekunden(0.5f);

            List<float> modell = ModellGelenke(stand);
            Dictionary<string, double> ros = Gelenkstand();
            int passend = 0;
            var abw = new StringBuilder();
            foreach (string name in new[] { "1", "2", "3", "4", "5" })
            {
                if (!ros.TryGetValue(name, out double soll)) continue;
                float best = float.MaxValue;
                foreach (float q in modell) best = Mathf.Min(best, Mathf.Abs(q - (float)soll));
                abw.Append($"{name}:{best:F3} ");
                if (best < 0.03f) passend++;
            }
            protokoll.AppendLine($"  Modell an 11 nach Ziehen und Ausfuehren: {passend}/5 wie /joint_states ({abw})");
            Assert.AreEqual(5, passend, "The model on stand 11 does not show the ROS joint values.");
        }

        /// <summary>
        /// Die Verbindung bricht mitten im Lauf ab (Stand 14 im ROS) und kommt
        /// nach drei Sekunden wieder. Der Dienst erkennt das Wiederverbinden
        /// genau einmal, der Stand ist erst nach frischem Zustand wieder
        /// bereit, und die Bruecke schickt Baum und Start neu.
        /// </summary>
        [UnityTest]
        public IEnumerator VerbindungBrichtAbMittenImLauf()
        {
            LogAssert.ignoreFailingMessages = true;
            ShowcaseStation stand = null;
            yield return StandWecken("Behavior trees", s => stand = s);
            Assert.NotNull(stand, "Station 'Behavior trees' not found.");
            GelenkeAbonnieren();
            yield return InRosSchalten(stand);
            StringAssert.Contains("Runs in ROS", stand.ReadoutText, "Never switched to ROS.");
            RosArmService dienst = RosArmService.For(null, "");
            yield return WartenBis(() => dienst.LastBtState == "running", 10f);
            Assert.AreEqual("running", dienst.LastBtState);

            IResourceUser bruecke = null;
            foreach (MonoBehaviour m in stand.Root.GetComponentsInChildren<MonoBehaviour>(true))
                if (m is IResourceUser u) bruecke = u;
            Assert.NotNull(bruecke, "No ROS bridge under the station.");
            int baeumeVorher = BaeumeGesendet(bruecke);
            Assert.IsTrue(bruecke.Ready);

            int wieder = 0;
            bool bereitBeimWiederverbinden = true;
            System.Action zaehlen = () => { wieder++; bereitBeimWiederverbinden = bruecke.Ready; };
            dienst.Reconnected += zaehlen;
            try
            {
                ROSConnection verbindung = dienst.Connection;
                verbindung.Disconnect();
                Notieren(stand, "Verbindung getrennt");
                yield return Sekunden(3f);
                Notieren(stand, "3 s ohne Verbindung");
                Assert.IsTrue(dienst.Silent, "The service did not notice the silence.");
                Assert.IsFalse(bruecke.Ready, "Ready although the connection is gone.");

                verbindung.Connect();
                yield return WartenBis(() => wieder > 0, 15f);
                Notieren(stand, $"wieder verbunden ({wieder}x)");
                Assert.AreEqual(1, wieder, "Exactly one reconnect expected.");
                Assert.IsFalse(bereitBeimWiederverbinden, "Ready before fresh state arrived.");

                yield return WartenBis(() => bruecke.Ready, 8f);
                Assert.IsTrue(bruecke.Ready, "Never ready again after the reconnect.");
                yield return WartenBis(() => BaeumeGesendet(bruecke) > baeumeVorher && dienst.LastBtState == "running", 10f);
                Notieren(stand, $"nach dem Wiederverbinden: Baeume {baeumeVorher} -> {BaeumeGesendet(bruecke)}, "
                                + $"bt_status {dienst.LastBtState}");
                Assert.Greater(BaeumeGesendet(bruecke), baeumeVorher, "The tree was not sent again.");
                Assert.AreEqual("running", dienst.LastBtState, "The tree does not run after the reconnect.");
                Assert.AreEqual(1, wieder);
            }
            finally
            {
                dienst.Reconnected -= zaehlen;
            }

            Druecken(stand, "Runs: in Unity");
            yield return Sekunden(1f);
        }

        // Ueber den Namen: Diese Assembly kennt die Bruecke nicht.
        private static int BaeumeGesendet(IResourceUser bruecke)
        {
            var p = bruecke.GetType().GetProperty("TreesSent");
            return p != null ? (int)p.GetValue(bruecke) : -1;
        }

        // ------------------------------------------------------------------
        // Hilfen

        /// <summary>Stellt den Betrachter vor einen anderen Stand und wartet, bis er wach ist.</summary>
        private IEnumerator Gehen(string titel, System.Action<ShowcaseStation> gefunden)
        {
            ShowcaseStation stand = null;
            foreach (ShowcaseStation s in schauKomponente.Stations)
                if (s.Title == titel) stand = s;
            gefunden(stand);
            if (stand == null) yield break;
            betrachter.transform.position = stand.Root.position;
            float bis = Time.realtimeSinceStartup + 5f;
            while (!stand.IsAwake && Time.realtimeSinceStartup < bis) yield return null;
            yield return Bilder(10);
        }

        /// <summary>Drueckt "Runs: in Unity", bis der Stand im ROS laeuft (hoechstens viermal).</summary>
        private IEnumerator InRosSchalten(ShowcaseStation stand)
        {
            for (int druck = 1; druck <= 4 && !stand.ReadoutText.Contains("Runs in ROS"); druck++)
            {
                Druecken(stand, "Runs: in Unity");
                float bis = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < bis && !stand.ReadoutText.Contains("Runs in ROS"))
                    yield return null;
                Notieren(stand, $"Runs-Knopf, Druck {druck} -> '{Beschriftung(stand, "Runs: in Unity")}'");
            }
        }

        private static IEnumerator WartenBis(System.Func<bool> bedingung, float s)
        {
            float bis = Time.realtimeSinceStartup + s;
            while (!bedingung() && Time.realtimeSinceStartup < bis) yield return null;
        }

        private IEnumerator StandWecken(string titel, System.Action<ShowcaseStation> gefunden)
        {
            yield return ShowcaseRobots.Load();

            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            betrachter.transform.position = Vector3.zero;

            schau = new GameObject("SMART-XR Schau");
            var fs = schau.AddComponent<FeatureShowcase>();
            schauKomponente = fs;
            yield return Bilder(10);

            ShowcaseStation stand = null;
            foreach (ShowcaseStation s in fs.Stations)
                if (s.Title == titel) stand = s;
            gefunden(stand);
            if (stand == null) yield break;

            betrachter.transform.position = stand.Root.position;
            float bis = Time.realtimeSinceStartup + 5f;
            while (!stand.IsAwake && Time.realtimeSinceStartup < bis) yield return null;
            yield return Bilder(10);
        }

        private static List<float> ModellGelenke(ShowcaseStation stand)
        {
            var q = new List<float>();
            foreach (ArticulationBody b in stand.Stage.GetComponentsInChildren<ArticulationBody>(true))
                if (b.jointType == ArticulationJointType.RevoluteJoint && b.dofCount > 0)
                    q.Add(b.jointPosition[0]);
            return q;
        }

        private static void Druecken(ShowcaseStation stand, string beschriftung)
        {
            Button knopf = Knopf(stand, beschriftung);
            Assert.NotNull(knopf, $"Button '{beschriftung}' not found on '{stand.Title}'.");
            knopf.onClick.Invoke();
        }

        private static Button Knopf(ShowcaseStation stand, string beschriftung)
        {
            // Der Name des Knopfes bleibt der vom Bau, auch wenn ein Umschalter
            // seine Beschriftung aendert.
            foreach (Button b in stand.Root.GetComponentsInChildren<Button>(true))
                if (b.name == "Knopf " + beschriftung) return b;
            return null;
        }

        private static string Beschriftung(ShowcaseStation stand, string knopfName)
        {
            Button b = Knopf(stand, knopfName);
            if (b == null) return "?";
            var t = b.GetComponentInChildren<TMPro.TMP_Text>(true);
            return t != null ? t.text : "?";
        }

        private void Notieren(ShowcaseStation stand, string was)
        {
            string text = stand.ReadoutText.Replace("\n", " | ");
            protokoll.AppendLine($"[{Time.realtimeSinceStartup:F1}] {was}: {text}");
        }

        private static IEnumerator Bilder(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static IEnumerator Sekunden(float s)
        {
            float bis = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < bis) yield return null;
        }

        private static IEnumerator Warten(ShowcaseStation stand, string text, float s)
            => WartenAufEines(stand, new[] { text }, s);

        private static IEnumerator WartenAufEines(ShowcaseStation stand, string[] texte, float s)
        {
            float bis = Time.realtimeSinceStartup + s;
            while (Time.realtimeSinceStartup < bis)
            {
                foreach (string t in texte)
                    if (stand.ReadoutText.Contains(t)) yield break;
                yield return null;
            }
        }

        private static long Tick(ShowcaseStation stand)
        {
            Match m = Regex.Match(stand.ReadoutText, @"Tick (\d+)");
            return m.Success ? long.Parse(m.Groups[1].Value) : -1;
        }

        private static List<Transform> WegpunktListe(ShowcaseStation stand)
        {
            var liste = new List<Transform>();
            foreach (Transform t in stand.Stage.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("ROS-Wegpunkt-")) liste.Add(t);
            liste.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return liste;
        }

        private static List<Vector3> Wegpunkte(ShowcaseStation stand)
        {
            var orte = new List<Vector3>();
            foreach (Transform t in WegpunktListe(stand))
                orte.Add(stand.Stage.InverseTransformPoint(t.position));
            return orte;
        }

        private static Transform WegpunktTransform(ShowcaseStation stand, int index)
            => WegpunktListe(stand)[index];

        private static Vector3 WegpunktWelt(ShowcaseStation stand, int index)
            => WegpunktListe(stand)[index].position;

        private static Transform Suchen(Transform wurzel, string name)
        {
            foreach (Transform t in wurzel.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        private void GelenkeAbonnieren()
        {
            if (gelenkeAbonniert) return;
            gelenkeAbonniert = true;
            RosEndpoint.Resolve(null).Subscribe<JointStateMsg>("/joint_states", m =>
            {
                int n = Mathf.Min(m.name.Length, m.position.Length);
                for (int i = 0; i < n; i++) gelenke[m.name[i]] = m.position[i];
            });
        }

        private Dictionary<string, double> Gelenkstand()
        {
            GelenkeAbonnieren();
            return new Dictionary<string, double>(gelenke);
        }

        private static double GroessteAenderung(Dictionary<string, double> a, Dictionary<string, double> b)
        {
            double max = 0;
            foreach (KeyValuePair<string, double> kv in a)
                if (b.TryGetValue(kv.Key, out double w))
                    max = System.Math.Max(max, System.Math.Abs(w - kv.Value));
            return max;
        }
    }
}
