using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics.Drives;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Tests fuer die Bahnabarbeitung.
    ///
    /// WARUM ES SIE GIBT
    /// -----------------
    /// <c>IkPath.startPath</c> war bis zum 21.10. eine leere Huelle, und das
    /// fiel erst auf dem Geraet auf: Der Waypoint-Ablauf lief bis zum letzten
    /// Schritt durch und tat dann nichts. Eine leere Methode, die sich nur
    /// einmal meldet, faellt in keinem Test auf, den es nicht gibt.
    ///
    /// WIE OHNE ROBOTER GEPRUEFT WIRD
    /// ------------------------------
    /// Die Ankunft wird am <b>Werkzeugpunkt</b> gemessen, und
    /// <c>IkSolver.GetTCPPosGlobal</c> liefert schlicht die Lage des
    /// zugewiesenen <c>TCP</c>-Transforms. Ein Test kann dieses Transform
    /// also von Hand bewegen und damit einen Roboter spielen, der ankommt --
    /// ganz ohne Gelenke, Antriebe und Physik.
    ///
    /// Getaktet wird ueber <see cref="IkPath.Schritt"/> statt ueber
    /// <c>Update</c>: Im EditMode laeuft keine Schleife.
    /// </summary>
    public class IkPathTests
    {
        private readonly List<GameObject> muell = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in muell)
                if (go != null) Object.DestroyImmediate(go);
            muell.Clear();
        }

        private GameObject Neu(string name)
        {
            var go = new GameObject(name);
            muell.Add(go);
            return go;
        }

        /// <summary>Baut Bahn, Loeser und eine Reihe von Zielen auf.</summary>
        private IkPath Aufbau(out Transform tcp, out IkTarget[] ziele,
                              params Vector3[] orte)
        {
            GameObject roboter = Neu("Roboter");
            var loeser = roboter.AddComponent<IkSolver>();

            // Echte Masse statt der Vorgabe null: Sonst baut der Loeser ein
            // Kinematikmodell aus lauter Nullen, und was es dann tut, ist
            // nicht Gegenstand dieser Tests. Dieselben sieben Zahlen wie in
            // den OPW-Tests.
            loeser.a1 = 0.05f; loeser.a2 = -0.02f; loeser.b = 0f;
            loeser.c1 = 0.4f; loeser.c2 = 0.56f; loeser.c3 = 0.515f; loeser.c4 = 0.08f;

            GameObject tcpGo = Neu("TCP");
            tcp = tcpGo.transform;
            loeser.TCP = tcp;

            var bahn = roboter.AddComponent<IkPath>();
            bahn.RobotIK = loeser;
            bahn.TargetTimeout = 0f;   // In Tests nicht aufgeben.

            ziele = new IkTarget[orte.Length];
            for (int i = 0; i < orte.Length; i++)
            {
                GameObject go = Neu($"Ziel{i}");
                go.transform.position = orte[i];
                ziele[i] = go.AddComponent<IkTarget>();
                ziele[i].RobotIK = loeser;
                bahn.Path.Add(ziele[i]);
            }
            return bahn;
        }

        // --- Start ----------------------------------------------------------

        [Test]
        public void StartPathSetztDasErsteZiel()
        {
            IkPath bahn = Aufbau(out _, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));

            bahn.startPath();

            Assert.IsTrue(bahn.PathIsActive, "Die Bahn soll laufen.");
            Assert.IsFalse(bahn.PathIsFinished);
            Assert.AreSame(ziele[0], bahn.CurrentTarget);
            Assert.AreEqual(0, bahn.NumTarget);
        }

        /// <summary>
        /// Der Fall, der vorher still durchging: eine Bahn ohne Ziele. Sie
        /// soll sich melden und als beendet gelten, statt auf ein Ziel zu
        /// warten, das es nicht gibt.
        /// </summary>
        [Test]
        public void LeereBahnMeldetSichUndGiltAlsBeendet()
        {
            IkPath bahn = Aufbau(out _, out _);

            LogAssert.ignoreFailingMessages = true;
            bahn.startPath();
            LogAssert.ignoreFailingMessages = false;

            Assert.IsFalse(bahn.PathIsActive);
            Assert.IsTrue(bahn.PathIsFinished);
        }

        [Test]
        public void OhneLoeserStartetDieBahnNicht()
        {
            IkPath bahn = Aufbau(out _, out _, new Vector3(1f, 0f, 0f));
            bahn.RobotIK = null;

            LogAssert.ignoreFailingMessages = true;
            bahn.startPath();
            LogAssert.ignoreFailingMessages = false;

            Assert.IsFalse(bahn.PathIsActive);
        }

        // --- Durchlauf --------------------------------------------------------

        [Test]
        public void DieBahnSchaltetErstWeiterWennDerWerkzeugpunktAnkommt()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            bahn.startPath();

            // Werkzeugpunkt steht noch im Ursprung: kein Weiterschalten,
            // egal wie oft getaktet wird.
            for (int i = 0; i < 20; i++) bahn.Schritt(0.05f);
            Assert.AreSame(ziele[0], bahn.CurrentTarget, "Ohne Ankunft kein Wechsel.");

            // Jetzt ankommen.
            tcp.position = ziele[0].transform.position;
            bahn.Schritt(0.05f);
            Assert.AreSame(ziele[1], bahn.CurrentTarget, "Nach Ankunft das naechste Ziel.");

            tcp.position = ziele[1].transform.position;
            bahn.Schritt(0.05f);
            Assert.IsFalse(bahn.PathIsActive, "Nach dem letzten Ziel ist die Bahn aus.");
            Assert.IsTrue(bahn.PathIsFinished);
        }

        [Test]
        public void MitLoopPathBeginntDieBahnVonVorn()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            bahn.LoopPath = true;
            bahn.startPath();

            tcp.position = ziele[0].transform.position;
            bahn.Schritt(0.05f);
            tcp.position = ziele[1].transform.position;
            bahn.Schritt(0.05f);

            Assert.IsTrue(bahn.PathIsActive, "Eine Schleife endet nicht.");
            Assert.IsFalse(bahn.PathIsFinished);
            Assert.AreSame(ziele[0], bahn.CurrentTarget);
        }

        /// <summary>
        /// Die Wartezeit ist der Grund, warum der Takt eine Zeitspanne
        /// bekommt: Ohne sie waere sie nicht pruefbar.
        /// </summary>
        [Test]
        public void WaitForSecondsHaeltAmZiel()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            ziele[0].WaitForSeconds = 1.0f;
            bahn.startPath();

            tcp.position = ziele[0].transform.position;
            bahn.Schritt(0.1f);
            Assert.AreSame(ziele[0], bahn.CurrentTarget, "Die Wartezeit laeuft noch.");

            for (int i = 0; i < 9; i++) bahn.Schritt(0.1f);
            Assert.AreSame(ziele[0], bahn.CurrentTarget, "Nach 0,9 s noch nicht weiter.");

            bahn.Schritt(0.2f);
            Assert.AreSame(ziele[1], bahn.CurrentTarget, "Nach Ablauf das naechste Ziel.");
        }

        /// <summary>
        /// <c>SpeedOverride</c> ist der Geschwindigkeitsgriff der ganzen Bahn.
        /// Bei 0 steht alles still, und zwar auch die Wartezeiten: Ein
        /// angehaltener Roboter soll nicht heimlich seine Pause abarbeiten.
        /// </summary>
        [Test]
        public void SpeedOverrideNullHaeltAuchDieWartezeitAn()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            ziele[0].WaitForSeconds = 0.5f;
            bahn.startPath();

            tcp.position = ziele[0].transform.position;
            bahn.Schritt(0.1f);          // Ankunft, Wartezeit beginnt
            bahn.SpeedOverride = 0f;

            for (int i = 0; i < 50; i++) bahn.Schritt(0.1f);
            Assert.AreSame(ziele[0], bahn.CurrentTarget,
                           "Bei SpeedOverride 0 laeuft auch die Wartezeit nicht.");

            bahn.SpeedOverride = 1f;
            bahn.Schritt(0.6f);
            Assert.AreSame(ziele[1], bahn.CurrentTarget);
        }

        [Test]
        public void ForceStopHaeltDieBahnAn()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            bahn.startPath();
            bahn.ForceStop = true;

            tcp.position = ziele[0].transform.position;
            for (int i = 0; i < 10; i++) bahn.Schritt(0.1f);

            Assert.AreSame(ziele[0], bahn.CurrentTarget,
                           "Mit ForceStop wird nicht weitergeschaltet.");
        }

        /// <summary>
        /// Zielpunkte lassen sich zur Laufzeit wegwerfen. Eine Luecke in der
        /// Liste soll uebersprungen werden und nicht die Bahn beenden.
        /// </summary>
        [Test]
        public void EinGeloeschtesZielWirdUebersprungen()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f),
                                 new Vector3(2f, 0f, 0f),
                                 new Vector3(3f, 0f, 0f));
            bahn.startPath();

            // Das mittlere Ziel verschwindet, waehrend die Bahn laeuft.
            Vector3 drittesOrt = ziele[2].transform.position;
            Object.DestroyImmediate(ziele[1].gameObject);

            tcp.position = ziele[0].transform.position;
            bahn.Schritt(0.1f);

            Assert.IsTrue(bahn.PathIsActive, "Die Bahn laeuft weiter.");
            Assert.AreSame(ziele[2], bahn.CurrentTarget,
                           "Das geloeschte Ziel wird uebersprungen.");

            tcp.position = drittesOrt;
            bahn.Schritt(0.1f);
            Assert.IsTrue(bahn.PathIsFinished);
        }

        [Test]
        public void EineBahnAusLauterLueckenMeldetSich()
        {
            IkPath bahn = Aufbau(out _, out IkTarget[] ziele, new Vector3(1f, 0f, 0f));
            Object.DestroyImmediate(ziele[0].gameObject);

            LogAssert.ignoreFailingMessages = true;
            bahn.startPath();
            LogAssert.ignoreFailingMessages = false;

            Assert.IsFalse(bahn.PathIsActive);
            Assert.IsTrue(bahn.PathIsFinished);
        }

        // --- Toleranzen --------------------------------------------------------

        /// <summary>
        /// Die Drehtoleranz darf abschaltbar sein. Bei einem Fuenfachser ist
        /// nicht jede Ausrichtung erreichbar, und eine harte Winkelpruefung
        /// wuerde die Bahn dort fuer immer blockieren.
        /// </summary>
        [Test]
        public void OhneDrehtoleranzZaehltNurDerAbstand()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            ziele[0].transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            bahn.RotationTolerance = 0f;
            bahn.startPath();

            tcp.position = ziele[0].transform.position;
            tcp.rotation = Quaternion.identity;   // 90 Grad daneben
            bahn.Schritt(0.1f);

            Assert.AreSame(ziele[1], bahn.CurrentTarget,
                           "Ohne Drehtoleranz entscheidet allein der Abstand.");
        }

        [Test]
        public void MitDrehtoleranzZaehltDieAusrichtungMit()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f), new Vector3(2f, 0f, 0f));
            ziele[0].transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            bahn.RotationTolerance = 2f;
            bahn.startPath();

            tcp.position = ziele[0].transform.position;
            tcp.rotation = Quaternion.identity;
            bahn.Schritt(0.1f);
            Assert.AreSame(ziele[0], bahn.CurrentTarget, "Die Drehung stimmt noch nicht.");

            tcp.rotation = ziele[0].transform.rotation;
            bahn.Schritt(0.1f);
            Assert.AreSame(ziele[1], bahn.CurrentTarget);
        }

        // --- Lineare Bewegung ---------------------------------------------------

        /// <summary>
        /// Der Unterschied, um den es bei PNP gegen LIN geht: Bei linearer
        /// Interpolation bekommt die Rechnung nicht das Endziel, sondern ein
        /// Hilfsziel, das auf der Geraden dorthin wandert. Nur so entsteht
        /// eine gerade Bahn im Raum.
        /// </summary>
        [Test]
        public void LinearSchiebtDenSollwertAufDerGeraden()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f));
            ziele[0].InterpolationToTarget = IkTarget.InterpolationMode.Linear;
            ziele[0].LinearSpeedToTarget = 250f;   // 0,25 m/s
            tcp.position = Vector3.zero;

            bahn.startPath();
            Assert.IsTrue(bahn.LinearPathActive, "Das Ziel ist auf linear gestellt.");

            bahn.Schritt(1.0f);   // 0,25 m von 1,00 m
            Assert.AreEqual(0.25f, bahn.LinearPathPos, 1e-3f);
            Assert.AreEqual(0.25f, bahn.LastPlannedPosition.x, 1e-3f,
                            "Der Sollwert liegt auf einem Viertel der Strecke.");

            bahn.Schritt(1.0f);
            Assert.AreEqual(0.5f, bahn.LinearPathPos, 1e-3f);

            // Bis zum Ende durchfahren und ankommen lassen.
            for (int i = 0; i < 5; i++) bahn.Schritt(1.0f);
            Assert.AreEqual(1f, bahn.LinearPathPos, 1e-3f, "Der Sollwert ist am Ziel.");
        }

        [Test]
        public void PunktZuPunktBenutztDasZielDirekt()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f));
            ziele[0].InterpolationToTarget = IkTarget.InterpolationMode.PointToPoint;
            tcp.position = Vector3.zero;

            bahn.startPath();
            Assert.IsFalse(bahn.LinearPathActive);

            bahn.Schritt(0.1f);
            Assert.AreEqual(1f, bahn.LastPlannedPosition.x, 1e-4f,
                            "Punkt-zu-Punkt gibt gleich das Endziel vor.");
        }

        /// <summary>
        /// Hat der Bahnplaner festgestellt, dass die Gerade den Zweig
        /// wechselt (<see cref="IkTarget.LinearAllowed"/> false), faehrt die
        /// Bahn Punkt-zu-Punkt, obwohl Linear gewaehlt ist.
        /// </summary>
        [Test]
        public void LinearOhneGemeinsamenZweigFaehrtPunktZuPunkt()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f));
            ziele[0].InterpolationToTarget = IkTarget.InterpolationMode.Linear;
            ziele[0].LinearAllowed = false;
            tcp.position = Vector3.zero;

            bahn.startPath();
            Assert.IsFalse(bahn.LinearPathActive, "Zweigwechsel: nur Punkt-zu-Punkt.");

            bahn.Schritt(0.1f);
            Assert.AreEqual(1f, bahn.LastPlannedPosition.x, 1e-4f,
                            "Punkt-zu-Punkt gibt gleich das Endziel vor.");
        }

        // --- Punkt-zu-Punkt mit gefuehrter Geschwindigkeit --------------------

        /// <summary>
        /// Befund vom 23.11.: PTP war viel zu schnell, LIN geregelt. Die
        /// Dauer einer PTP-Fahrt bestimmt jetzt die Achse mit dem weitesten
        /// Weg bei der eingestellten Gelenkgeschwindigkeit.
        /// </summary>
        [Test]
        public void PtpDauerKommtVonDerAchseMitDemWeitestenWeg()
        {
            var von = new float[] { 0f, 0f, 0f };
            var nach = new float[] { 0.2f, -90f * Mathf.Deg2Rad, 0.1f };

            float dauer = IkPath.PtpDuration(von, nach, 45f, 0f, 0f);

            Assert.AreEqual(2f, dauer, 1e-3f, "90 Grad bei 45 Grad je Sekunde sind zwei Sekunden.");
        }

        /// <summary>
        /// PTP soll nicht schneller sein als LIN zum selben Punkt: Die gerade
        /// Strecke bei der linearen Geschwindigkeit ist die Untergrenze.
        /// </summary>
        [Test]
        public void PtpDauertMindestensSoLangeWieDieGeradeBeiLinearerGeschwindigkeit()
        {
            var von = new float[] { 0f, 0f };
            var nach = new float[] { 10f * Mathf.Deg2Rad, 0f };

            float nurGelenke = IkPath.PtpDuration(von, nach, 45f, 0f, 0f);
            float mitStrecke = IkPath.PtpDuration(von, nach, 45f, 0.8f, 0.5f);

            Assert.Less(nurGelenke, 0.5f);
            Assert.AreEqual(1.6f, mitStrecke, 1e-3f, "0,8 m bei 0,5 m/s sind 1,6 s.");
        }

        [Test]
        public void PtpDauerOhneWegIstKurzAberNichtNull()
        {
            var q = new float[] { 0.3f, 0.3f };
            float dauer = IkPath.PtpDuration(q, q, 45f, 0f, 0.5f);
            Assert.Greater(dauer, 0f, "Sonst teilt die Fuehrung durch null.");
            Assert.LessOrEqual(dauer, 0.1f);
        }

        /// <summary>
        /// Ohne abgelesene Kette (nur die Masse, wie in diesen Tests) bleibt
        /// es beim alten Weg: keine gefuehrte PTP-Fahrt, das Ziel geht direkt
        /// an den Loeser.
        /// </summary>
        [Test]
        public void OhneKetteKeineGefuehrtePtpFahrt()
        {
            IkPath bahn = Aufbau(out _, out IkTarget[] ziele, new Vector3(1f, 0f, 0f));
            bahn.startPath();
            bahn.Schritt(0.1f);
            Assert.IsFalse(bahn.PtpActive);
        }

        /// <summary>
        /// Befund vom 23.11.: Nach dem Ziehen am Werkzeuggriff startete die
        /// Bahn nicht. Der Controller stand im Werkzeugpunkt-Modus und holte
        /// den Arm in jedem LateUpdate auf sein Ziel zurueck. Die Bahn
        /// schaltet ihn beim Start in den Gelenkmodus.
        /// </summary>
        [Test]
        public void BahnstartSchaltetDenControllerAusDemWerkzeugpunktModus()
        {
            IkPath bahn = Aufbau(out _, out _, new Vector3(1f, 0f, 0f));
            var rc = bahn.gameObject.AddComponent<RobotController>();
            rc.ControlMode = RobotController.Mode.Tcp;

            bahn.startPath();
            Assert.AreEqual(RobotController.Mode.Joints, rc.ControlMode, "Start gibt die Gelenke frei.");

            // Schaltet jemand waehrend der Fahrt zurueck, holt die Bahn sie sich wieder.
            rc.ControlMode = RobotController.Mode.Tcp;
            bahn.Schritt(0.05f);
            Assert.AreEqual(RobotController.Mode.Joints, rc.ControlMode, "Die Bahn faehrt, nicht der Controller.");
        }

        /// <summary>
        /// Steht der Werkzeugpunkt schon am Ziel, gibt es keine Gerade zu
        /// fahren. Dann soll kein Hilfsobjekt entstehen und nicht durch null
        /// geteilt werden.
        /// </summary>
        [Test]
        public void LinearAufNullstreckeFaelltAufPunktZuPunktZurueck()
        {
            IkPath bahn = Aufbau(out Transform tcp, out IkTarget[] ziele,
                                 new Vector3(1f, 0f, 0f));
            ziele[0].InterpolationToTarget = IkTarget.InterpolationMode.Linear;
            tcp.position = ziele[0].transform.position;

            bahn.startPath();

            Assert.IsFalse(bahn.LinearPathActive,
                           "Ohne Strecke ist die lineare Bewegung gegenstandslos.");
            Assert.DoesNotThrow(() => bahn.Schritt(0.1f));
        }
    }
}
