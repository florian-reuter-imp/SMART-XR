using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Safety.Tests
{
    /// <summary>
    /// Prueft die Zonenlogik: Zaehlung, Stufen, Verriegelung und die beiden
    /// Bremswege.
    ///
    /// Die realvirtual-Antriebsart laesst sich hier nicht in die Szene
    /// stellen -- sie braucht das Fremdpaket. Nachgestellt wird sie ueber
    /// <see cref="SafetyZoneController.UseJoints"/> mit einem Gelenk, das
    /// <see cref="ISpeedGovernor"/> umsetzt. Genau dafuer ist die Methode da.
    /// </summary>
    public class SafetyZoneControllerTests
    {
        /// <summary>Ein Gelenk, das sich bremsen laesst -- wie ein realvirtual-Drive.</summary>
        private sealed class GovernedJoint : IJointActuator, ISpeedGovernor
        {
            public float Factor = 1f;
            public bool Halted;

            public float SpeedFactor { get => Factor; set => Factor = Mathf.Max(0f, value); }
            public bool IsHalted => Halted;
            public void Halt() => Halted = true;
            public void Release() => Halted = false;

            public string Name => "gebremst";
            public Transform Transform => null;
            public Component Source => null;
            public JointKind Kind => JointKind.Revolute;
            public Vector3 AxisInOwnFrame => Vector3.up;
            public float Position => 0f;
            public bool HasLimits => false;
            public float Lower => 0f;
            public float Upper => 0f;
            public void SetPosition(float value, bool immediate) { }
        }

        /// <summary>Ein Gelenk, das nur dem Sollwert folgt -- wie ein Articulation Body.</summary>
        private sealed class PlainJoint : IJointActuator
        {
            public string Name => "ungebremst";
            public Transform Transform => null;
            public Component Source => null;
            public JointKind Kind => JointKind.Revolute;
            public Vector3 AxisInOwnFrame => Vector3.up;
            public float Position => 0f;
            public bool HasLimits => false;
            public float Lower => 0f;
            public float Upper => 0f;
            public void SetPosition(float value, bool immediate) { }
        }

        private readonly List<GameObject> _angelegt = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in _angelegt)
                if (go != null) Object.DestroyImmediate(go);
            _angelegt.Clear();
        }

        /// <summary>
        /// Baut einen Pruefstand. <paramref name="defer"/> ist aus, damit
        /// die Stufen fuer sich geprueft werden koennen -- das Aufschieben
        /// bei Punkt-zu-Punkt-Fahrten hat eigene Tests weiter unten.
        /// </summary>
        private (SafetyZoneController regler, IkPath bahn, GovernedJoint[] gebremst)
            Aufbauen(int gebremst = 0, int ungebremst = 0, bool latch = true,
                     bool defer = false)
        {
            var go = new GameObject("Pruefstand");
            _angelegt.Add(go);

            IkPath bahn = go.AddComponent<IkPath>();

            SafetyZoneController regler = go.AddComponent<SafetyZoneController>();
            regler.Path = bahn;
            regler.LatchAfterStop = latch;
            regler.DeferSlowDuringPtp = defer;
            regler.SlowFactor = 0.3f;

            var mitBremse = new GovernedJoint[gebremst];
            var liste = new List<IJointActuator>();
            for (int i = 0; i < gebremst; i++)
            {
                mitBremse[i] = new GovernedJoint();
                liste.Add(mitBremse[i]);
            }
            for (int i = 0; i < ungebremst; i++) liste.Add(new PlainJoint());

            regler.UseJoints(liste);
            return (regler, bahn, mitBremse);
        }

        // ── Zaehlen statt schalten ──────────────────────────────────────────

        [Test]
        public void EineBesetzteLangsamzoneBremst()
        {
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
            Assert.AreEqual(0.3f, bahn.SpeedOverride, 1e-6f);
            Assert.IsFalse(bahn.ForceStop);
        }

        [Test]
        public void UeberlappendeZonenWerdenGezaehlt()
        {
            // Der Fehler, den dieser Test faengt: Wer beim Eintritt einen
            // Schalter setzt und beim Austritt loescht, gibt den Roboter
            // frei, sobald man die erste von zwei Zonen verlaesst -- obwohl
            // man noch in der zweiten steht.
            var (regler, _, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneExit(SafetyZoneKind.Slow);

            Assert.AreEqual(1, regler.SlowContacts);
            Assert.AreEqual(SafetyLevel.Slow, regler.Level,
                "Noch eine Zone besetzt -- es muss gebremst bleiben.");
        }

        [Test]
        public void ErstBeiNullIstEsFrei()
        {
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneExit(SafetyZoneKind.Slow);
            regler.OnZoneExit(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Clear, regler.Level);
            Assert.AreEqual(1f, bahn.SpeedOverride, 1e-6f);
        }

        [Test]
        public void EinAustrittOhneEintrittGehtNichtUnterNull()
        {
            // Passiert wirklich: Ein Collider, der in der Zone zerstoert
            // wird, meldet keinen Austritt -- ein spaeterer Austritt eines
            // anderen Koerpers wuerde den Zaehler sonst negativ machen, und
            // danach stimmt nichts mehr.
            var (regler, _, _) = Aufbauen();

            regler.OnZoneExit(SafetyZoneKind.Slow);
            regler.OnZoneExit(SafetyZoneKind.Stop);

            Assert.AreEqual(0, regler.SlowContacts);
            Assert.AreEqual(0, regler.StopContacts);
            Assert.AreEqual(SafetyLevel.Clear, regler.Level);
        }

        // ── Die Stufen ──────────────────────────────────────────────────────

        [Test]
        public void HaltGehtVorLangsam()
        {
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);

            Assert.AreEqual(SafetyLevel.Stop, regler.Level);
            Assert.IsTrue(bahn.ForceStop);
            Assert.AreEqual(0f, bahn.SpeedOverride, 1e-6f);
        }

        [Test]
        public void DieStufeWirdGemeldetUndNurBeiAenderung()
        {
            var (regler, _, _) = Aufbauen();

            var gemeldet = new List<SafetyLevel>();
            regler.LevelChanged += gemeldet.Add;

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Slow);   // keine Aenderung
            regler.OnZoneEnter(SafetyZoneKind.Stop);

            Assert.AreEqual(new[] { SafetyLevel.Slow, SafetyLevel.Stop }, gemeldet);
        }

        // ── Die Verriegelung ────────────────────────────────────────────────

        [Test]
        public void NachEinemHaltBleibtErStehenSolangeDieLangsamzoneBesetztIst()
        {
            // Der Lehrinhalt des Kapitels: Wer von der Haltezone in die
            // Langsamzone tritt, steht noch im Weg.
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Stop);

            Assert.AreEqual(0, regler.StopContacts, "Die Haltezone ist frei ...");
            Assert.AreEqual(SafetyLevel.Stop, regler.Level,
                "... und er bleibt trotzdem stehen.");
            Assert.IsTrue(bahn.ForceStop);
        }

        [Test]
        public void ErstWennBeideZonenFreiSindFaehrtErWieder()
        {
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Clear, regler.Level);
            Assert.IsFalse(bahn.ForceStop);
            Assert.AreEqual(1f, bahn.SpeedOverride, 1e-6f);
        }

        [Test]
        public void OhneVerriegelungGehtErDirektAufLangsam()
        {
            var (regler, _, _) = Aufbauen(latch: false);

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Stop);

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
        }

        [Test]
        public void ZuruecksetzenGibtAllesFrei()
        {
            var (regler, bahn, _) = Aufbauen();

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);
            regler.Reset();

            Assert.AreEqual(SafetyLevel.Clear, regler.Level);
            Assert.AreEqual(0, regler.SlowContacts);
            Assert.AreEqual(0, regler.StopContacts);
            Assert.IsFalse(bahn.ForceStop);
        }

        // ── Die beiden Bremswege ────────────────────────────────────────────

        [Test]
        public void DieGelenkeWerdenMitgebremstWennSieEsKoennen()
        {
            var (regler, _, gebremst) = Aufbauen(gebremst: 3);

            Assert.AreEqual(3, regler.GovernedJoints);

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            foreach (GovernedJoint j in gebremst)
                Assert.AreEqual(0.3f, j.SpeedFactor, 1e-6f);
        }

        [Test]
        public void BeiHaltWerdenDieGelenkeAngehaltenUndNichtNurGebremst()
        {
            // Der Unterschied, der sich erst beim Freigeben zeigt: Nach
            // Faktor 0 faehrt ein eigenstaendiger Antrieb zu seinem alten
            // Ziel los, nach einem Halt bleibt er stehen.
            var (regler, _, gebremst) = Aufbauen(gebremst: 2);

            regler.OnZoneEnter(SafetyZoneKind.Stop);

            foreach (GovernedJoint j in gebremst)
                Assert.IsTrue(j.IsHalted);
        }

        [Test]
        public void NachDemFreigebenIstWederHaltNochBremseUebrig()
        {
            // Sonst bleibt der Roboter dauerhaft langsam, ohne dass eine
            // Zone aktiv ist -- ein Fehler, den man erst Minuten spaeter
            // bemerkt.
            var (regler, _, gebremst) = Aufbauen(gebremst: 2);

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneEnter(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Stop);
            regler.OnZoneExit(SafetyZoneKind.Slow);

            foreach (GovernedJoint j in gebremst)
            {
                Assert.IsFalse(j.IsHalted);
                Assert.AreEqual(1f, j.SpeedFactor, 1e-6f);
            }
        }

        [Test]
        public void OhneRegelbareGelenkeBremstDieBahnAlleinUndDasIstKeinFehler()
        {
            // Der Articulation-Body-Fall. Null geregelte Gelenke ist hier
            // der richtige Wert; gebremst wird trotzdem, naemlich ueber die
            // Bahn.
            var (regler, bahn, _) = Aufbauen(ungebremst: 6);

            Assert.AreEqual(0, regler.GovernedJoints);

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
            Assert.AreEqual(0.3f, bahn.SpeedOverride, 1e-6f);
            Assert.IsTrue(regler.Summary().Contains("path only"));
        }

        // ── Die Punkt-zu-Punkt-Feinheit ─────────────────────────────────────

        [Test]
        public void BeiEigenstaendigenAntriebenWirdDasBremsenAufgeschoben()
        {
            // Mitten in einer Punkt-zu-Punkt-Fahrt zu bremsen laesst die
            // Achsen auseinanderlaufen, und der Werkzeugpunkt nimmt einen
            // anderen Weg als geplant.
            var (regler, bahn, _) = Aufbauen(gebremst: 3, defer: true);
            bahn.LinearPathActive = false;
            bahn.CurrentTarget = null;

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Clear, regler.Level,
                "Der laufende Abschnitt wird noch zu Ende gefahren.");
            Assert.AreEqual(1f, bahn.SpeedOverride, 1e-6f);
            Assert.IsTrue(regler.Summary().Contains("next target"));
        }

        [Test]
        public void AbDemNaechstenZielWirdDannGebremst()
        {
            var (regler, bahn, _) = Aufbauen(gebremst: 3, defer: true);
            bahn.LinearPathActive = false;
            bahn.CurrentTarget = null;

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            Assert.AreEqual(SafetyLevel.Clear, regler.Level);

            // Das Ziel wechselt -- der naechste Abschnitt beginnt.
            var zielGo = new GameObject("Ziel");
            _angelegt.Add(zielGo);
            bahn.CurrentTarget = zielGo.AddComponent<IkTarget>();

            regler.Poll();

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
            Assert.AreEqual(0.3f, bahn.SpeedOverride, 1e-6f);
        }

        [Test]
        public void BeiEinerLinearfahrtWirdSofortGebremst()
        {
            // Dort gibt es keine Synchronisation zu schuetzen.
            var (regler, bahn, _) = Aufbauen(gebremst: 3, defer: true);
            bahn.LinearPathActive = true;

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
        }

        [Test]
        public void OhneEigenstaendigeAntriebeWirdSofortGebremst()
        {
            // Folgen die Gelenke nur einem Sollwert, laeuft nichts
            // auseinander -- dann ist sofortiges Bremsen das sicherere
            // Verhalten.
            var (regler, bahn, _) = Aufbauen(ungebremst: 6, defer: true);
            bahn.LinearPathActive = false;

            regler.OnZoneEnter(SafetyZoneKind.Slow);

            Assert.AreEqual(SafetyLevel.Slow, regler.Level);
        }

        [Test]
        public void EinHaltHebtDasAufgeschobeneBremsenSofortAuf()
        {
            // Aufschieben ist eine Ruecksicht auf die Bahnform. Bei einem
            // Halt gibt es keine Ruecksicht mehr.
            var (regler, bahn, gebremst) = Aufbauen(gebremst: 2, defer: true);
            bahn.LinearPathActive = false;

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            Assert.AreEqual(SafetyLevel.Clear, regler.Level);

            regler.OnZoneEnter(SafetyZoneKind.Stop);

            Assert.AreEqual(SafetyLevel.Stop, regler.Level);
            foreach (GovernedJoint j in gebremst) Assert.IsTrue(j.IsHalted);
        }

        [Test]
        public void VerlaesstManDieZoneWaehrendDesAufschubsPassiertNichts()
        {
            var (regler, bahn, _) = Aufbauen(gebremst: 2, defer: true);
            bahn.LinearPathActive = false;

            regler.OnZoneEnter(SafetyZoneKind.Slow);
            regler.OnZoneExit(SafetyZoneKind.Slow);
            regler.Poll();

            Assert.AreEqual(SafetyLevel.Clear, regler.Level);
            Assert.AreEqual(1f, bahn.SpeedOverride, 1e-6f);
        }
    }
}
