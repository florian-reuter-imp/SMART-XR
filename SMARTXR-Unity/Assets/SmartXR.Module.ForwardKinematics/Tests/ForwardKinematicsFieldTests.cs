using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Tests
{
    /// <summary>
    /// Prueft das rechnende Bauteil und die Rahmenanzeige.
    ///
    /// Beides laeuft ohne Spielmodus: Die Bauteile holen ihre Nachbarn
    /// traege statt in <c>Awake</c>, und die Rechnung wird mit
    /// <see cref="ForwardKinematicsField.Recompute"/> von Hand ausgeloest.
    /// Genau dafuer ist sie oeffentlich.
    /// </summary>
    public class ForwardKinematicsFieldTests
    {
        /// <summary>Eine Quelle, deren Kette und Werte der Test vorgibt.</summary>
        private sealed class FakeState : MonoBehaviour, IKinematicState
        {
            public SerialChain TheChain;
            public float[] TheValues = new float[0];
            public Pose TheBasis = Pose.identity;
            public bool Ready = true;

            public SerialChain Chain => TheChain;
            public float[] JointValues => TheValues;
            public Pose Base => TheBasis;
            public bool IsReady => Ready;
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
        /// Eine Kette aus drei Drehgelenken: eines um die Hochachse, dann
        /// zwei um die Querachse, jeweils einen halben Meter weiter.
        /// </summary>
        private static SerialChain DreiGelenke() => new SerialChain
        {
            Joints = new[]
            {
                new ChainJoint
                {
                    Name = "A1", Kind = JointKind.Revolute,
                    OriginPosition = new Vector3(0f, 0.4f, 0f),
                    OriginRotation = Quaternion.identity,
                    Axis = Vector3.up
                },
                new ChainJoint
                {
                    Name = "A2", Kind = JointKind.Revolute,
                    OriginPosition = new Vector3(0f, 0.5f, 0f),
                    OriginRotation = Quaternion.identity,
                    Axis = Vector3.right
                },
                new ChainJoint
                {
                    Name = "A3", Kind = JointKind.Revolute,
                    OriginPosition = new Vector3(0f, 0.5f, 0f),
                    OriginRotation = Quaternion.identity,
                    Axis = Vector3.right
                }
            },
            TcpPosition = new Vector3(0f, 0.1f, 0f),
            TcpRotation = Quaternion.identity
        };

        private (ForwardKinematicsField feld, FakeState quelle) Aufbauen(
            SerialChain chain = null, float[] q = null, Pose? basis = null)
        {
            var go = new GameObject("Pruefstand");
            _angelegt.Add(go);

            var quelle = go.AddComponent<FakeState>();
            quelle.TheChain = chain ?? DreiGelenke();
            quelle.TheValues = q ?? new float[quelle.TheChain.Dof];
            quelle.TheBasis = basis ?? Pose.identity;

            var feld = go.AddComponent<ForwardKinematicsField>();
            feld.Source = quelle;
            feld.Rebind();
            feld.Recompute();

            return (feld, quelle);
        }

        // ── Was fehlen kann ─────────────────────────────────────────────────

        [Test]
        public void OhneQuelleSagtDasFeldWasFehlt()
        {
            var go = new GameObject("Pruefstand");
            _angelegt.Add(go);

            var feld = go.AddComponent<ForwardKinematicsField>();
            feld.Rebind();
            feld.Recompute();

            Assert.IsFalse(feld.IsReady);
            Assert.IsNotNull(feld.Problem);
            Assert.IsTrue(feld.Problem.Contains("Source"),
                "Die Meldung soll sagen, welches Feld zu fuellen ist.");
        }

        [Test]
        public void EineQuelleOhneDieSchnittstelleWirdBenannt()
        {
            var go = new GameObject("Pruefstand");
            _angelegt.Add(go);

            // Ein beliebiges anderes Bauteil als Quelle.
            var feld = go.AddComponent<ForwardKinematicsField>();
            feld.Source = go.AddComponent<FrameView>();
            feld.Rebind();
            feld.Recompute();

            Assert.IsFalse(feld.IsReady);
            Assert.IsTrue(feld.Problem.Contains("FrameView"),
                "Die Meldung soll den Typ nennen, der eingetragen wurde.");
        }

        [Test]
        public void EineNochNichtLesbareKetteIstKeinFehler()
        {
            var (feld, quelle) = Aufbauen();
            quelle.Ready = false;
            feld.Recompute();

            Assert.IsFalse(feld.IsReady);
            Assert.IsNotNull(feld.Problem);
        }

        [Test]
        public void ZuWenigeWerteWerdenGemeldetUndNichtGerechnet()
        {
            // Der Fehler, der sonst eine IndexOutOfRangeException mitten in
            // der Vorwaertsrechnung ergibt -- an einer Stelle, wo niemand
            // nach der Ursache sucht.
            var (feld, quelle) = Aufbauen();
            quelle.TheValues = new float[2];
            feld.Recompute();

            Assert.IsFalse(feld.IsReady);
            Assert.IsTrue(feld.Problem.Contains("2") && feld.Problem.Contains("3"),
                "Die Meldung soll beide Zahlen nennen: geliefert und gebraucht.");
        }

        // ── Die Zaehlung, und zwar der eigentliche Punkt ────────────────────

        [Test]
        public void FrameAtNullIstDerFussUndNichtDasErsteGelenk()
        {
            var basis = new Pose(new Vector3(1f, 0f, -2f), Quaternion.Euler(0f, 30f, 0f));
            var (feld, _) = Aufbauen(basis: basis);

            Assert.Less(Vector3.Distance(basis.position, feld.FrameAt(0).position), 1e-5f);
        }

        [Test]
        public void FrameAtEinsIstDasErsteGelenkAlsoPlatzNull()
        {
            // Die Verschiebung um eins: T0_1 ist das erste Gelenk und steht
            // im Feld an Platz 0. Wer sie vergisst, liest den Nachbarn --
            // und beide Werte sehen plausibel aus.
            var (feld, _) = Aufbauen();

            Assert.Less(Vector3.Distance(feld.Frames[0].position, feld.FrameAt(1).position),
                        1e-6f);
            Assert.AreNotEqual(feld.FrameAt(0).position, feld.FrameAt(1).position);
        }

        [Test]
        public void FrameAtDofIstDasLetzteGelenkUndNichtDerFlansch()
        {
            // Beim Pruefmodell sitzt der Werkzeugpunkt 10 cm hinter dem
            // letzten Gelenk. Waere FrameAt(Dof) der Flansch, fiele dieser
            // Test -- und die Tafel zeigte eine Matrix, die nicht zum Kreuz
            // gehoert.
            var (feld, _) = Aufbauen();

            Assert.Less(Vector3.Distance(feld.Frames[2].position, feld.FrameAt(3).position),
                        1e-6f);
            Assert.Greater(Vector3.Distance(feld.FlangePose.position, feld.FrameAt(3).position),
                           0.05f);
        }

        [Test]
        public void EinIndexJenseitsDerKetteLiefertDenFlansch()
        {
            var (feld, _) = Aufbauen();

            Assert.Less(Vector3.Distance(feld.FlangePose.position, feld.FrameAt(99).position),
                        1e-6f);
        }

        [Test]
        public void EinNegativerIndexLiefertDenFuss()
        {
            var (feld, _) = Aufbauen();

            Assert.Less(Vector3.Distance(feld.BasePose.position, feld.FrameAt(-5).position),
                        1e-6f);
        }

        // ── Die Rechnung ────────────────────────────────────────────────────

        [Test]
        public void DieKetteWirdGelesenUndDieStellungUebernommen()
        {
            float[] q = { 0.3f, -0.2f, 0.5f };
            var (feld, _) = Aufbauen(q: q);

            Assert.IsTrue(feld.IsReady);
            Assert.IsNull(feld.Problem);
            Assert.AreEqual(3, feld.Dof);
            Assert.AreEqual(q, feld.JointValues);
        }

        [Test]
        public void DerFlanschStimmtMitDerKettenrechnungUeberein()
        {
            float[] q = { 0.4f, 0.3f, -0.6f };
            SerialChain chain = DreiGelenke();
            var basis = new Pose(new Vector3(0.2f, 0f, 0.1f), Quaternion.Euler(0f, 15f, 0f));

            var (feld, _) = Aufbauen(chain, q, basis);

            Pose erwartet = chain.Forward(q, basis);
            Assert.Less(Vector3.Distance(erwartet.position, feld.FlangePose.position), 1e-5f);
            Assert.Less(Quaternion.Angle(erwartet.rotation, feld.FlangePose.rotation), 0.01f);
        }

        [Test]
        public void DieAchseKommtGedrehtInDerWeltAn()
        {
            // Achse 1 zeigt im eigenen Rahmen nach oben. Steht die Basis
            // aufrecht, zeigt sie auch in der Welt nach oben -- und eine
            // Drehung um sie selbst aendert daran nichts.
            var (feld, _) = Aufbauen(q: new[] { 1.2f, 0f, 0f });

            Assert.Less(Vector3.Distance(feld.AxisInWorld(0), Vector3.up), 1e-5f);

            // Achse 2 dreht um die Querachse. Nach 1,2 rad um die Hochachse
            // zeigt sie nicht mehr nach rechts.
            Assert.Greater(Vector3.Angle(feld.AxisInWorld(1), Vector3.right), 10f);
        }

        [Test]
        public void EineGekippteBasisKipptDieAchsenMit()
        {
            var basis = new Pose(Vector3.zero, Quaternion.Euler(0f, 0f, 90f));
            var (feld, _) = Aufbauen(basis: basis);

            // Um 90 Grad um Z gekippt zeigt die Hochachse nach links.
            Assert.Less(Vector3.Distance(feld.AxisInWorld(0), Vector3.left), 1e-5f);
        }

        [Test]
        public void DieGelenknamenKommenAusDerKette()
        {
            var (feld, _) = Aufbauen();

            Assert.AreEqual("A1", feld.JointName(0));
            Assert.AreEqual("A3", feld.JointName(2));
            Assert.AreEqual("A7", feld.JointName(6), "Jenseits der Kette ein Ersatzname.");
        }

        [Test]
        public void DieFelderWerdenWiederverwendetUndNichtJeBildNeuAngelegt()
        {
            // Je Bild ein neues Feld waere Abfall, den der Sammler jede
            // Sekunde einsammeln muss -- in VR der Grund fuer ruckelnde
            // Bilder.
            var (feld, _) = Aufbauen();

            Pose[] vorher = feld.Frames;
            float[] werteVorher = feld.JointValues;

            feld.Recompute();

            Assert.AreSame(vorher, feld.Frames);
            Assert.AreSame(werteVorher, feld.JointValues);
        }

        // ── Die Kopfzeile ───────────────────────────────────────────────────

        [Test]
        public void DieKopfzeileSchreibtDasProduktHin()
        {
            Assert.AreEqual("T0_1 = T0_1", FrameView.BuildHeader(1));
            Assert.AreEqual("T0_3 = T0_1 · T1_2 · T2_3", FrameView.BuildHeader(3));
        }

        [Test]
        public void DerFussrahmenWirdAlsEinheitsmatrixBenannt()
        {
            // Nicht verschweigen: Der Fussrahmen ist der Bezug, nicht
            // "nichts". Wer dort eine leere Kopfzeile sieht, haelt die
            // Anzeige fuer kaputt.
            string kopf = FrameView.BuildHeader(0);

            Assert.IsTrue(kopf.Contains("T0_0"));
            Assert.IsTrue(kopf.Contains("I"));
        }

        // ── Das Durchschalten ───────────────────────────────────────────────

        private FrameView AnsichtAufbauen()
        {
            var (feld, _) = Aufbauen();
            var ansicht = feld.gameObject.AddComponent<FrameView>();
            return ansicht;
        }

        [Test]
        public void DurchschaltenLaeuftUeberAlleUndUmLaufendZurueck()
        {
            FrameView ansicht = AnsichtAufbauen();
            Assert.AreEqual(0, ansicht.Highlighted, "Zu Beginn alle.");

            for (int i = 1; i <= 3; i++)
            {
                ansicht.Next();
                Assert.AreEqual(i, ansicht.Highlighted);
            }

            ansicht.Next();
            Assert.AreEqual(0, ansicht.Highlighted,
                "Nach dem letzten Rahmen kommt wieder „alle“.");
        }

        [Test]
        public void RueckwaertsLandetBeimLetztenRahmen()
        {
            FrameView ansicht = AnsichtAufbauen();

            ansicht.Previous();

            // Der Rest in C# ist bei negativen Zahlen negativ. Ohne
            // Korrektur greift das hier ins Leere.
            Assert.AreEqual(3, ansicht.Highlighted);
        }

        [Test]
        public void SelectBegrenztStattZuWerfen()
        {
            FrameView ansicht = AnsichtAufbauen();

            ansicht.Select(99);
            Assert.AreEqual(3, ansicht.Highlighted);

            ansicht.Select(-4);
            Assert.AreEqual(0, ansicht.Highlighted);
        }

        [Test]
        public void ShowAllSetztZurueck()
        {
            FrameView ansicht = AnsichtAufbauen();
            ansicht.Select(2);

            ansicht.ShowAll();

            Assert.AreEqual(0, ansicht.Highlighted);
            Assert.AreEqual("all", ansicht.HighlightedLabel);
        }

        [Test]
        public void OhneLesbareKetteTutDasDurchschaltenNichts()
        {
            // Sonst laeuft der Benutzer durch eine leere Liste und haelt die
            // Taste fuer kaputt.
            var go = new GameObject("Pruefstand");
            _angelegt.Add(go);
            var ansicht = go.AddComponent<FrameView>();

            Assert.DoesNotThrow(() => ansicht.Next());
            Assert.DoesNotThrow(() => ansicht.Previous());
            Assert.AreEqual(0, ansicht.Highlighted);
        }
    }
}
