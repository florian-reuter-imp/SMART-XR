using NUnit.Framework;
using SmartXR.BehaviorTrees;
using UnityEngine;

namespace SmartXR.BehaviorTrees.Tests
{
    /// <summary>
    /// Prueft das XML und die Ablaufregeln.
    ///
    /// Das XML ist die Schnittstelle zum ROS-Server und zu Groot2 — ein
    /// Fehler darin faellt sonst erst auf, wenn der Server den Baum
    /// ablehnt, und dann steht man in VR und weiss nicht warum.
    ///
    /// Die Ablaufregeln werden gegen den lokalen Laeufer geprueft. Der muss
    /// sich wie BehaviorTree.CPP verhalten, sonst lernt man in der Szene
    /// etwas anderes als draussen gilt.
    /// </summary>
    public class BtModelTests
    {
        private static BtNode Knoten(string typ, BtNodeKind art, string name)
            => new BtNode { Type = typ, Kind = art, Name = name };

        [SetUp]
        public void Setup() => BtSignals.Clear();

        // ---------------------------------------------------------------- XML

        [Test]
        public void XmlTraegtKopfUndBaumkennung()
        {
            string xml = new BtTree().ToXml();
            Assert.That(xml, Does.Contain("BTCPP_format=\"4\""), "Formatangabe fehlt");
            Assert.That(xml, Does.Contain("<BehaviorTree ID=\"MainTree\">"));
            Assert.That(xml, Does.Contain("</root>"));
        }

        [Test]
        public void SchritteStehenGeschachteltUndMitAttributen()
        {
            var baum = new BtTree();
            BtNode warte = Knoten("Wait", BtNodeKind.Action, "Kurz warten");
            warte.Attributes["seconds"] = "2.5";
            baum.Root.Add(warte);

            string xml = baum.ToXml();
            Assert.That(xml, Does.Contain("<Sequence name=\"Flow\">"));
            Assert.That(xml, Does.Contain("<Wait name=\"Kurz warten\" seconds=\"2.5\"/>"));
            Assert.That(xml, Does.Contain("</Sequence>"));
        }

        [Test]
        public void LeereAttributeWerdenWeggelassen()
        {
            var baum = new BtTree();
            BtNode n = Knoten("CheckSignal", BtNodeKind.Condition, "Pruefen");
            n.Attributes["signal"] = "";
            baum.Root.Add(n);

            Assert.That(baum.ToXml(), Does.Not.Contain("signal="),
                        "Ein leeres Attribut im XML wuerde der Server als leeren Port lesen");
        }

        [Test]
        public void SonderzeichenWerdenMaskiert()
        {
            var baum = new BtTree();
            baum.Root.Name = "Greifer \"auf\" & zu <1>";
            string xml = baum.ToXml();
            Assert.That(xml, Does.Contain("&quot;"), "Anfuehrungszeichen");
            Assert.That(xml, Does.Contain("&amp;"), "Ampersand");
            Assert.That(xml, Does.Contain("&lt;"), "Kleiner-Zeichen");
        }

        /// <summary>
        /// Groot2 oeffnet eine Datei mit eigenen Knoten nur sauber, wenn
        /// sie ihre Typen im TreeNodesModel beschreibt. Eingebaute Typen
        /// gehoeren nicht hinein.
        /// </summary>
        [Test]
        public void XmlBeschreibtEigeneKnotenFuerGroot2()
        {
            var baum = new BtTree();
            BtNode fahren = Knoten("MoveToJoints", BtNodeKind.Action, "Fahren");
            fahren.Attributes["joints"] = "0;0;0;0;0";
            baum.Root.Add(fahren);

            string xml = baum.ToXml();
            Assert.That(xml, Does.Contain("<TreeNodesModel>"));
            Assert.That(xml, Does.Contain("<Action ID=\"MoveToJoints\">"));
            Assert.That(xml, Does.Contain("<input_port name=\"joints\">"));
            Assert.That(xml, Does.Contain("<Condition ID=\"CheckSignal\">"));
            Assert.That(xml, Does.Not.Contain("ID=\"Sequence\""));

            Assert.That(baum.ToXml(false), Does.Not.Contain("TreeNodesModel"),
                        "An den Server geht der Baum ohne Modell");
        }

        [Test]
        public void XmlLaesstSichZuruecklesen()
        {
            var baum = new BtTree { Id = "Probe" };
            BtNode notnagel = Knoten("ReactiveFallback", BtNodeKind.Control, "Holen");
            BtNode pruefen = Knoten("CheckSignal", BtNodeKind.Condition, "Da?");
            pruefen.Attributes["signal"] = "teil_da";
            notnagel.Add(pruefen);
            notnagel.Add(Knoten("Wait", BtNodeKind.Action, "Warten"));
            baum.Root.Add(notnagel);

            BtTree zurueck = BtTree.FromXml(baum.ToXml());
            Assert.AreEqual("Probe", zurueck.Id);
            Assert.AreEqual("Sequence", zurueck.Root.Type);
            BtNode h = zurueck.Root.Children[0];
            Assert.AreEqual("ReactiveFallback", h.Type);
            Assert.AreEqual(BtNodeKind.Control, h.Kind);
            Assert.AreEqual("Da?", h.Children[0].Name);
            Assert.AreEqual(BtNodeKind.Condition, h.Children[0].Kind);
            Assert.AreEqual("teil_da", h.Children[0].Attributes["signal"]);
            Assert.AreEqual(2, h.Children.Count);
        }

        /// <summary>
        /// Die Zuordnung des Zustands laeuft ueber den Namen. Zwei gleich
        /// benannte Schritte wuerden in der Anzeige verschmelzen, also
        /// muessen sie eindeutig werden.
        /// </summary>
        [Test]
        public void GleicheNamenWerdenDurchnummeriert()
        {
            var baum = new BtTree();
            baum.Root.Add(Knoten("Wait", BtNodeKind.Action, "Warten"));
            baum.Root.Add(Knoten("Wait", BtNodeKind.Action, "Warten"));
            baum.Root.Add(Knoten("Wait", BtNodeKind.Action, "Warten"));
            baum.MakeNamesUnique();

            Assert.AreEqual("Warten", baum.Root.Children[0].Name);
            Assert.AreEqual("Warten 2", baum.Root.Children[1].Name);
            Assert.AreEqual("Warten 3", baum.Root.Children[2].Name);
        }

        [Test]
        public void KatalogUndBeispielPassenZusammen()
        {
            BtTree baum = BtCatalog.ExampleTree();
            foreach (BtNode n in baum.Root.Flatten())
                Assert.IsNotNull(BtCatalog.Find(n.Type),
                                 $"Der Beispielablauf benutzt '{n.Type}', das der Katalog nicht kennt");
        }

        // ------------------------------------------------------- Baum aendern

        [Test]
        public void EntfernenUndElternteilFindenArbeitenInDerTiefe()
        {
            var baum = new BtTree();
            BtNode gruppe = Knoten("Sequence", BtNodeKind.Control, "Gruppe");
            BtNode tief = Knoten("Wait", BtNodeKind.Action, "Tief");
            gruppe.Add(tief);
            baum.Root.Add(gruppe);

            Assert.AreSame(gruppe, baum.Root.ParentOf(tief));
            Assert.IsTrue(baum.Root.Remove(tief));
            Assert.IsNull(baum.Root.ParentOf(tief));
            Assert.AreEqual(1, baum.Root.Children.Count);
        }

        // --------------------------------------------------- Ablauf ausfuehren

        private static LocalBtRunner Laeufer(BtTree baum)
        {
            var l = new LocalBtRunner();
            l.Load(baum);
            l.Start();
            return l;
        }

        [Test]
        public void ReihenfolgeBrichtBeimErstenFehlschlagAb()
        {
            var baum = new BtTree();
            BtNode pruefen = Knoten("CheckSignal", BtNodeKind.Condition, "Teil da?");
            pruefen.Attributes["signal"] = "teil_da";
            BtNode danach = Knoten("SetSignal", BtNodeKind.Action, "Greifen");
            danach.Attributes["signal"] = "greifer";
            danach.Attributes["value"] = "true";
            baum.Root.Add(pruefen);
            baum.Root.Add(danach);

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            Assert.AreEqual(BtRunState.Failure, l.Status.State, "Ohne Signal muss es scheitern");
            Assert.IsFalse(BtSignals.Get("greifer"), "Der zweite Schritt darf nicht gelaufen sein");
        }

        [Test]
        public void MitErfuellterBedingungLaeuftDieReihenfolgeDurch()
        {
            BtSignals.Set("teil_da", true);

            var baum = new BtTree();
            BtNode pruefen = Knoten("CheckSignal", BtNodeKind.Condition, "Teil da?");
            pruefen.Attributes["signal"] = "teil_da";
            BtNode greifen = Knoten("SetSignal", BtNodeKind.Action, "Greifen");
            greifen.Attributes["signal"] = "greifer";
            greifen.Attributes["value"] = "true";
            baum.Root.Add(pruefen);
            baum.Root.Add(greifen);

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            Assert.AreEqual(BtRunState.Success, l.Status.State, l.Status.Message);
            Assert.IsTrue(BtSignals.Get("greifer"));
            // Wie in BehaviorTree.CPP setzt die fertige Sequence ihre Kinder
            // auf Idle zurueck; das Ergebnis steht im Gedaechtnis.
            Assert.AreEqual(BtNodeStatus.Idle, l.Status.Of(greifen));
            Assert.AreEqual(BtNodeStatus.Success, l.Status.LastOf(greifen));
        }

        [Test]
        public void NotnagelNimmtDenZweitenWeg()
        {
            var baum = new BtTree();
            BtNode notnagel = Knoten("Fallback", BtNodeKind.Control, "Erst so, dann so");
            BtNode scheitert = Knoten("CheckSignal", BtNodeKind.Condition, "Gibt es nicht");
            scheitert.Attributes["signal"] = "fehlt";
            BtNode ersatz = Knoten("SetSignal", BtNodeKind.Action, "Ersatzweg");
            ersatz.Attributes["signal"] = "ersatz";
            ersatz.Attributes["value"] = "true";
            notnagel.Add(scheitert);
            notnagel.Add(ersatz);
            baum.Root.Add(notnagel);

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            Assert.AreEqual(BtRunState.Success, l.Status.State, l.Status.Message);
            Assert.IsTrue(BtSignals.Get("ersatz"));
        }

        [Test]
        public void UmkehrenDrehtDasErgebnis()
        {
            var baum = new BtTree();
            BtNode umkehren = Knoten("Inverter", BtNodeKind.Decorator, "Nicht");
            BtNode pruefen = Knoten("CheckSignal", BtNodeKind.Condition, "Teil da?");
            pruefen.Attributes["signal"] = "teil_da";
            umkehren.Add(pruefen);
            baum.Root.Add(umkehren);

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            Assert.AreEqual(BtRunState.Success, l.Status.State,
                            "Kein Teil da, umgekehrt heisst das Erfolg");
        }

        [Test]
        public void BewegungOhneZielScheitertMitHinweis()
        {
            var baum = new BtTree();
            BtNode fahren = Knoten("MoveToJoints", BtNodeKind.Action, "Fahren");
            fahren.Attributes["joints"] = "0;0;0;0;0";
            baum.Root.Add(fahren);

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            Assert.AreEqual(BtRunState.Failure, l.Status.State);
            Assert.That(l.Status.Message, Does.Contain("motion target"),
                        "Die Anzeige soll sagen, was fehlt");
        }

        [Test]
        public void MitBewegungszielLaeuftUndMeldetFertig()
        {
            var ziel = new Attrappe();
            var baum = new BtTree();
            BtNode fahren = Knoten("MoveToJoints", BtNodeKind.Action, "Fahren");
            fahren.Attributes["joints"] = "0.1;0.2;0.3;0.4;0.5";
            baum.Root.Add(fahren);

            var l = new LocalBtRunner { Motion = ziel };
            l.Load(baum);
            l.Start();

            l.Update();
            Assert.AreEqual(BtRunState.Running, l.Status.State, "Erst laeuft die Bewegung");
            Assert.AreEqual(5, ziel.Letzte.Length, "Alle fuenf Winkel muessen ankommen");
            Assert.AreEqual(0.3f, ziel.Letzte[2], 1e-5f);

            ziel.Status = BtNodeStatus.Success;
            l.Update();
            Assert.AreEqual(BtRunState.Success, l.Status.State);
        }

        [Test]
        public void FertigeBewegungFragtDasZielNichtErneut()
        {
            // Jeder Tick laeuft wieder von oben durch. Die erste Bewegung ist
            // fertig, die zweite faehrt: Die erste muss fertig bleiben und
            // darf nicht den Zustand der zweiten melden.
            var ziel = new Attrappe();
            var baum = new BtTree();
            BtNode hin = Knoten("MoveToJoints", BtNodeKind.Action, "Hin");
            hin.Attributes["joints"] = "0.1;0;0;0;0";
            BtNode her = Knoten("MoveToJoints", BtNodeKind.Action, "Her");
            her.Attributes["joints"] = "0.2;0;0;0;0";
            baum.Root.Add(hin).Add(her);

            var l = new LocalBtRunner { Motion = ziel };
            l.Load(baum);
            l.Start();

            l.Update();
            ziel.Status = BtNodeStatus.Success;
            l.Update();
            Assert.AreEqual(0.2f, ziel.Letzte[0], 1e-5f, "Die zweite Bewegung muss begonnen haben");

            ziel.Status = BtNodeStatus.Running;
            l.Update();
            Assert.AreEqual(BtNodeStatus.Success, l.Status.Of(hin), "Fertig bleibt fertig");
            Assert.AreEqual(BtNodeStatus.Running, l.Status.Of(her));

            ziel.Status = BtNodeStatus.Success;
            l.Update();
            Assert.AreEqual(BtRunState.Success, l.Status.State);
        }

        [Test]
        public void UnbekannterBausteinScheitertStattZuUeberspringen()
        {
            var baum = new BtTree();
            baum.Root.Add(Knoten("GibtEsNicht", BtNodeKind.Action, "Fremd"));

            LocalBtRunner l = Laeufer(baum);
            l.Update();

            // Wie createTreeFromText: Ein unbekannter Typ wird schon beim
            // Laden abgelehnt, nicht erst beim Tick.
            Assert.AreEqual(BtRunState.Error, l.Status.State);
            Assert.That(l.Status.Message, Does.Contain("Unknown node type"));
        }

        private sealed class Attrappe : IBtMotionTarget
        {
            public float[] Letzte = new float[0];
            public BtNodeStatus Status = BtNodeStatus.Running;

            public bool BeginJoints(float[] radians, out string problem)
            {
                Letzte = radians;
                problem = null;
                return true;
            }

            public bool BeginPose(Vector3 position, Quaternion rotation, out string problem)
            {
                problem = null;
                return true;
            }

            public BtNodeStatus Poll() => Status;
        }
    }
}
