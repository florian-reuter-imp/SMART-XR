using System;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Abtastung des Arbeitsraums gegen Modelle, deren Antwort man
    /// vorher kennt.
    ///
    /// WARUM MIT PRUEFMODELLEN UND NICHT MIT EINEM ECHTEN ROBOTER
    /// ----------------------------------------------------------
    /// Bei einem echten Roboter weiss niemand, wo die Grenze genau liegt --
    /// man koennte nur pruefen, dass das Ergebnis plausibel aussieht. Eine
    /// Kugelschale dagegen hat eine Grenze, die man hinschreiben kann, und
    /// damit laesst sich die Suche auf den Millimeter nachrechnen. Das
    /// Zusammenspiel mit der echten OPW-Kinematik pruefen die
    /// Rundlauftests in <see cref="OpwRobotTests"/>.
    /// </summary>
    public class ReachabilityEnvelopeTests
    {
        // ── Pruefmodelle ────────────────────────────────────────────────────

        /// <summary>
        /// Erreichbar genau in einer Kugelschale um den Ursprung. Das Loch in
        /// der Mitte ist der Punkt: Es steht fuer den Innenhohlraum eines
        /// echten Sechsachsers.
        /// </summary>
        private sealed class ShellRobot : IRobotKinematics
        {
            public float Inner = 0.3f;
            public float Outer = 0.8f;

            public string TypeName => "Kugelschale (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                float r = target.position.magnitude;
                results[0] = r >= Inner && r <= Outer
                    ? new IkSolution { Reachable = true, Joints = new float[JointCount] }
                    : IkSolution.Unreachable(JointCount, "ausserhalb der Schale");
                return 1;
            }
        }

        /// <summary>
        /// Reicht weit, aber nur geradeaus: Mit der Einheitsdrehung bis
        /// <see cref="Far"/>, mit jeder anderen nur bis <see cref="Near"/>.
        /// Damit trennen sich die beiden Lesarten von Erreichbarkeit.
        /// </summary>
        private sealed class TiltSensitiveRobot : IRobotKinematics
        {
            public float Near = 0.4f;
            public float Far = 0.9f;

            public string TypeName => "Richtungsempfindlich (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                bool straight = Quaternion.Angle(target.rotation, Quaternion.identity) < 1f;
                float limit = straight ? Far : Near;
                results[0] = target.position.magnitude <= limit
                    ? new IkSolution { Reachable = true, Joints = new float[JointCount] }
                    : IkSolution.Unreachable(JointCount, "zu weit fuer diese Ausrichtung");
                return 1;
            }
        }

        /// <summary>
        /// Erreicht alles und legt den Abstand in Achse 1 ab, damit ein
        /// Filter daran etwas zu pruefen hat.
        /// </summary>
        private sealed class DistanceInJointRobot : IRobotKinematics
        {
            public string TypeName => "Abstand in Achse 1 (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                var q = new float[JointCount];
                q[0] = target.position.magnitude;
                results[0] = new IkSolution { Reachable = true, Joints = q };
                return 1;
            }
        }

        /// <summary>Erreicht nichts.</summary>
        private sealed class DeadRobot : IRobotKinematics
        {
            public string TypeName => "Unbeweglich (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                results[0] = IkSolution.Unreachable(JointCount, "nichts erreichbar");
                return 1;
            }
        }

        private static EnvelopeSettings Fine(int coarse = 25, int refine = 14)
        {
            EnvelopeSettings s = EnvelopeSettings.Default;
            s.Meridians = 8;
            s.Parallels = 4;
            s.CoarseSteps = coarse;
            s.Refinements = refine;
            return s;
        }

        // ── Das Gitter ──────────────────────────────────────────────────────

        [Test]
        public void DasGitterHatSoVielePunkteWieSpaltenMalZeilen()
        {
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(48, 24);

            // 1152 -- genau die Zahl, die in den gebackenen Huellen des
            // Projekts steht. Daran haengt, dass alte und neue Netze
            // dieselbe Form haben.
            Assert.AreEqual(1152, dirs.Length);
        }

        [Test]
        public void AlleRichtungenSindEinheitsvektoren()
        {
            foreach (Vector3 d in ReachabilityEnvelope.GridDirections(17, 9))
                Assert.AreEqual(1f, d.magnitude, 1e-5f);
        }

        [Test]
        public void DiePoleWerdenNichtAbgetastet()
        {
            // Am Pol fallen alle Spalten zusammen. Taste man ihn ab, stuenden
            // dort Meridians gleiche Punkte -- eine Spitze aus Dubletten, an
            // der jedes Netz entartete Dreiecke bekommt.
            foreach (Vector3 d in ReachabilityEnvelope.GridDirections(12, 6))
            {
                Assert.Less(Mathf.Abs(d.y), 0.999f,
                    "Keine Richtung darf auf einem Pol liegen.");
            }
        }

        [Test]
        public void KeineRichtungKommtZweimalVor()
        {
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(12, 6);

            for (int i = 0; i < dirs.Length; i++)
                for (int j = i + 1; j < dirs.Length; j++)
                    Assert.Greater((dirs[i] - dirs[j]).magnitude, 1e-4f,
                        $"Richtung {i} und {j} sind dieselbe.");
        }

        [Test]
        public void DieReihenfolgeIstZeilenweise()
        {
            const int cols = 10, rows = 5;
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(cols, rows);

            // Innerhalb einer Zeile ist die Hoehe gleich, zwischen Zeilen
            // faellt sie. Ein Netz baut seine Dreiecke auf diese Zusage.
            for (int row = 0; row < rows; row++)
            {
                float y = dirs[row * cols].y;
                for (int col = 1; col < cols; col++)
                    Assert.AreEqual(y, dirs[row * cols + col].y, 1e-5f,
                        "Eine Zeile muss auf gleicher Hoehe liegen.");

                if (row > 0)
                    Assert.Less(y, dirs[(row - 1) * cols].y,
                        "Die Zeilen muessen von oben nach unten laufen.");
            }
        }

        [Test]
        public void ZuWenigSpaltenOderZeilenWirdAbgelehnt()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.GridDirections(2, 4));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.GridDirections(8, 1));
        }

        // ── Die Suchrichtung: der eigentliche Punkt ─────────────────────────

        [Test]
        public void DieHuelleFindetDieAussengrenzeUndNichtDasLochInDerMitte()
        {
            // Das ist der Test, um den es geht. Eine Vorsuche von innen nach
            // aussen wuerde beim Loch anhalten und 0,3 melden -- also die
            // Grenze des Innenhohlraums statt der Huelle. Weil die Suche von
            // aussen nach innen laeuft, kommt 0,8 heraus.
            var robot = new ShellRobot { Inner = 0.3f, Outer = 0.8f };

            EnvelopeSample[] samples = ReachabilityEnvelope.Sample(robot, Fine());

            foreach (EnvelopeSample s in samples)
            {
                Assert.IsTrue(s.Found);
                Assert.AreEqual(0.8f, s.Radius, 1e-3f,
                    "Gesucht ist die aeussere Grenze, nicht die innere.");
            }
        }

        [Test]
        public void DieHuelleVerschweigtDasLochUndIsReachableNicht()
        {
            // Die Kehrseite derselben Sache, offen hingeschrieben: Die Huelle
            // behandelt alles unter der Aussengrenze als voll und liegt damit
            // im Loch falsch. Wer es genau wissen will, fragt den Punkt
            // direkt -- dafuer ist IsReachable da.
            var robot = new ShellRobot { Inner = 0.3f, Outer = 0.8f };
            var settings = Fine();

            EnvelopeSample[] samples = ReachabilityEnvelope.Sample(robot, settings);
            Vector3 dir = samples[0].Direction;

            Vector3 imLoch = dir * 0.15f;
            Assert.Less(0.15f, samples[0].Radius,
                "Die Huelle zaehlt den Punkt zum Arbeitsraum ...");
            Assert.IsFalse(ReachabilityEnvelope.IsReachable(robot, imLoch, settings),
                "... obwohl er nicht erreichbar ist. Genau dafuer gibt es IsReachable.");
        }

        // ── Die innere Grenze von aussen ───────────────────────────────────

        [Test]
        public void VonAussenNachInnenFindetDieInnereGrenzeDerSchale()
        {
            // Die Suche fuer den geschickten Arbeitsraum: kein Hohlraum mit
            // eigener Mitte, sondern je Strahl von der aeusseren Grenze nach
            // innen, bis der Punkt unerreichbar wird.
            var robot = new ShellRobot { Inner = 0.3f, Outer = 0.8f };
            EnvelopeSettings settings = Fine();

            foreach (EnvelopeSample s in ReachabilityEnvelope.Sample(robot, settings))
            {
                float innen = ReachabilityEnvelope.InnerRadiusFromOuter(
                    robot, s.Direction, s.Radius, settings);
                Assert.AreEqual(0.3f, innen, 1e-3f, "Die innere Grenze der Schale.");
                Assert.GreaterOrEqual(innen, 0.3f - 1e-6f,
                    "Gemeldet wird der erreichbare Rand, wie aussen.");
                Assert.IsTrue(ReachabilityEnvelope.IsReachable(robot, s.Direction * innen, settings));

                // Dieselbe Zahl, wenn die Suche die aeussere Grenze selbst findet.
                Assert.AreEqual(innen,
                    ReachabilityEnvelope.InnerRadiusFromOuter(robot, s.Direction, settings), 1e-6f);
            }
        }

        [Test]
        public void VonAussenOhneInnereGrenzeKommtNullHeraus()
        {
            // Bis MinRadius erreichbar: keine innere Grenze im Bereich.
            var voll = new ShellRobot { Inner = 0f, Outer = 0.8f };
            EnvelopeSettings settings = Fine();
            Assert.AreEqual(0f, ReachabilityEnvelope.InnerRadiusFromOuter(
                voll, Vector3.up, 0.8f, settings));

            // Nichts erreichbar: ebenfalls nichts.
            Assert.AreEqual(0f, ReachabilityEnvelope.InnerRadiusFromOuter(
                new DeadRobot(), Vector3.up, settings));
        }

        [Test]
        public void VonAussenGiltAuchFuerDieGeschickteLesart()
        {
            // Geschickt mit mehreren Ausrichtungen: Die Schale haengt von der
            // Ausrichtung ab, die schlechteste bestimmt beide Grenzen.
            var robot = new OrientedShellRobot();
            EnvelopeSettings settings = Fine();
            settings.Orientations = new[] { Quaternion.identity, Quaternion.Euler(0f, 90f, 0f) };
            settings.Kind = ReachabilityKind.Dexterous;

            float aussen = ReachabilityEnvelope.OuterRadius(robot, Vector3.right, settings);
            float innen = ReachabilityEnvelope.InnerRadiusFromOuter(robot, Vector3.right, aussen, settings);
            Assert.AreEqual(0.7f, aussen, 1e-3f);
            Assert.AreEqual(0.4f, innen, 1e-3f);
        }

        /// <summary>
        /// Eine Schale je Ausrichtung: geradeaus 0,3 bis 0,8, sonst 0,4 bis
        /// 0,7. Geschickt bleibt nur die engere.
        /// </summary>
        private sealed class OrientedShellRobot : IRobotKinematics
        {
            public string TypeName => "Schale je Ausrichtung (Pruefmodell)";
            public int JointCount => 6;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                bool gerade = Quaternion.Angle(target.rotation, Quaternion.identity) < 1f;
                float innen = gerade ? 0.3f : 0.4f, aussen = gerade ? 0.8f : 0.7f;
                float r = target.position.magnitude;
                results[0] = r >= innen && r <= aussen
                    ? new IkSolution { Reachable = true, Joints = new float[JointCount] }
                    : IkSolution.Unreachable(JointCount, "ausserhalb der Schale");
                return 1;
            }
        }

        // ── Die Halbierung ─────────────────────────────────────────────────

        [Test]
        public void JedeHalbierungHalbiertDenFehler()
        {
            var robot = new ShellRobot { Inner = 0f, Outer = 0.777f };

            EnvelopeSample grob = ReachabilityEnvelope.Sample(robot, Fine(refine: 1))[0];
            EnvelopeSample fein = ReachabilityEnvelope.Sample(robot, Fine(refine: 12))[0];

            float fehlerGrob = Mathf.Abs(grob.Radius - 0.777f);
            float fehlerFein = Mathf.Abs(fein.Radius - 0.777f);

            Assert.Greater(fehlerGrob, fehlerFein * 10f,
                "Elf Halbierungen mehr muessen den Fehler um Groessenordnungen druecken.");
            Assert.Less(fehlerFein, 1e-3f);
        }

        [Test]
        public void DerGemeldeteRadiusLiegtImmerInnerhalbDerGrenze()
        {
            // Die Halbierung behaelt den erreichbaren Rand. Das ist Absicht:
            // Eine Huelle, die zu gross ist, verspricht Reichweite, die es
            // nicht gibt. Zu klein ist der sichere Fehler.
            var robot = new ShellRobot { Inner = 0f, Outer = 0.613f };

            foreach (EnvelopeSample s in ReachabilityEnvelope.Sample(robot, Fine()))
                Assert.LessOrEqual(s.Radius, 0.613f + 1e-6f);
        }

        // ── Die Raender des abgetasteten Bereichs ──────────────────────────

        [Test]
        public void WerNichtsErreichtWirdAlsNichtGefundenGemeldet()
        {
            foreach (EnvelopeSample s in ReachabilityEnvelope.Sample(new DeadRobot(), Fine()))
            {
                Assert.IsFalse(s.Found);
                Assert.AreEqual(0f, s.Radius);

                // Der Grund, warum Found ueberhaupt existiert: Ein Netz, das
                // nur den Radius liest, zieht hier eine Delle bis in den
                // Ursprung statt die Richtung auszulassen.
            }
        }

        [Test]
        public void EineGrenzeJenseitsDesBereichsWirdNichtGeratenSondernGekappt()
        {
            // Reicht der Roboter weiter als MaxRadius, kann die Abtastung
            // nicht wissen, wie weit. Sie meldet MaxRadius -- und dass der
            // Wert genau dort klebt, ist der Hinweis an den Benutzer, den
            // Bereich groesser zu waehlen.
            var robot = new ShellRobot { Inner = 0f, Outer = 5f };
            var settings = Fine();

            foreach (EnvelopeSample s in ReachabilityEnvelope.Sample(robot, settings))
            {
                Assert.IsTrue(s.Found);
                Assert.AreEqual(settings.MaxRadius, s.Radius, 1e-6f);
            }
        }

        [Test]
        public void UnsinnigeVorgabenWerdenAbgelehnt()
        {
            var robot = new ShellRobot();

            var zuWenigSchritte = Fine(coarse: 1);
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.Sample(robot, zuWenigSchritte));

            var verdreht = Fine();
            verdreht.MinRadius = 1.0f;
            verdreht.MaxRadius = 0.5f;
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.Sample(robot, verdreht));
        }

        // ── Die beiden Lesarten von Erreichbarkeit ─────────────────────────

        [Test]
        public void DerGeschickteArbeitsraumIstKleinerAlsDerErreichbare()
        {
            // Das Lehrbuchpaar: "irgendwie hinkommen" gegen "dort noch
            // drehen koennen". Mit mehreren Ausrichtungen muessen sich die
            // beiden Zahlen trennen -- sonst hat die Unterscheidung keinen
            // Gehalt.
            var robot = new TiltSensitiveRobot { Near = 0.4f, Far = 0.9f };
            Quaternion[] ausrichtungen =
            {
                Quaternion.identity,
                Quaternion.Euler(0f, 30f, 0f),
                Quaternion.Euler(30f, 0f, 0f)
            };

            var erreichbar = Fine();
            erreichbar.Orientations = ausrichtungen;
            erreichbar.Kind = ReachabilityKind.Reachable;

            var geschickt = Fine();
            geschickt.Orientations = ausrichtungen;
            geschickt.Kind = ReachabilityKind.Dexterous;

            float rErreichbar = ReachabilityEnvelope.Sample(robot, erreichbar)[0].Radius;
            float rGeschickt = ReachabilityEnvelope.Sample(robot, geschickt)[0].Radius;

            Assert.AreEqual(0.9f, rErreichbar, 1e-3f,
                "Erreichbar: eine passende Ausrichtung genuegt.");
            Assert.AreEqual(0.4f, rGeschickt, 1e-3f,
                "Geschickt: die schlechteste Ausrichtung bestimmt die Grenze.");
            Assert.Less(rGeschickt, rErreichbar);
        }

        [Test]
        public void MitEinerEinzigenAusrichtungFallenBeideLesartenZusammen()
        {
            // Wichtig fuer die Erwartung des Benutzers: Wer "geschickt"
            // einstellt, ohne mehrere Ausrichtungen anzugeben, bekommt die
            // Unterscheidung nicht geschenkt. Sie ist dann bedeutungslos,
            // nicht erfuellt.
            var robot = new TiltSensitiveRobot { Near = 0.4f, Far = 0.9f };

            var erreichbar = Fine();
            erreichbar.Kind = ReachabilityKind.Reachable;
            var geschickt = Fine();
            geschickt.Kind = ReachabilityKind.Dexterous;

            Assert.AreEqual(
                ReachabilityEnvelope.Sample(robot, erreichbar)[0].Radius,
                ReachabilityEnvelope.Sample(robot, geschickt)[0].Radius,
                1e-6f);
        }

        // ── Die Zusatzbedingung an die Achsen ──────────────────────────────

        [Test]
        public void DieZusatzbedingungVerkleinertDenArbeitsraum()
        {
            // Achsgrenzen stehen nicht in der Bauart, sondern im Datenblatt
            // des Modells. Darum gehen sie als Filter hinein und nicht in
            // IRobotKinematics.
            var robot = new DistanceInJointRobot();

            var ohne = Fine();
            var mit = Fine();
            mit.JointFilter = q => q[0] <= 0.55f;

            Assert.AreEqual(ohne.MaxRadius,
                ReachabilityEnvelope.Sample(robot, ohne)[0].Radius, 1e-6f,
                "Ohne Filter reicht der Roboter bis an den Rand des Bereichs.");
            Assert.AreEqual(0.55f,
                ReachabilityEnvelope.Sample(robot, mit)[0].Radius, 1e-3f,
                "Mit Filter endet er, wo die Bedingung bricht.");
        }

        // ── Die Kegelausrichtungen ─────────────────────────────────────────

        [Test]
        public void DerKegelZaehltDieMitteNurEinmal()
        {
            // Am Kegelspitz fallen alle Randschritte zusammen. Wer sie
            // mitzaehlt, prueft dieselbe Ausrichtung zwoelfmal und bezahlt
            // das mit Rechenzeit.
            Quaternion[] q = ReachabilityEnvelope.ConeOrientations(
                Vector3.forward, 30f, layers: 3, rimSteps: 12, rollSteps: 4);

            Assert.AreEqual((1 + 2 * 12) * 4, q.Length);
        }

        [Test]
        public void EinKegelMitEinerLageIstEineEinzigeRichtung()
        {
            Quaternion[] q = ReachabilityEnvelope.ConeOrientations(
                Vector3.forward, 45f, layers: 1, rimSteps: 8, rollSteps: 1);

            Assert.AreEqual(1, q.Length);
            Assert.AreEqual(0f, Quaternion.Angle(q[0], Quaternion.identity), 1e-3f);
        }

        [Test]
        public void KeineAusrichtungNeigtSichWeiterAlsDerHalbeOeffnungswinkel()
        {
            const float halb = 25f;
            Vector3 ziel = new Vector3(0.3f, 0.5f, 1f).normalized;

            foreach (Quaternion q in ReachabilityEnvelope.ConeOrientations(
                         ziel, halb, layers: 4, rimSteps: 9, rollSteps: 3))
            {
                float neigung = Vector3.Angle(q * Vector3.forward, ziel);
                Assert.LessOrEqual(neigung, halb + 1e-2f,
                    "Die Neigung darf den Kegel nicht verlassen.");
            }
        }

        [Test]
        public void EineZielrichtungLaengsDerHochachseBringtDenKegelNichtInsStrudeln()
        {
            // Der Randfall jeder Kegelkonstruktion: Zeigt das Ziel genau
            // nach oben, ist das Kreuzprodukt mit der Hochachse null und die
            // Neigeachse unbestimmt. Dann muss die Ausweichachse greifen.
            foreach (Vector3 ziel in new[] { Vector3.up, Vector3.down })
            {
                Quaternion[] q = ReachabilityEnvelope.ConeOrientations(
                    ziel, 20f, layers: 3, rimSteps: 6, rollSteps: 2);

                foreach (Quaternion einzeln in q)
                {
                    Assert.IsFalse(float.IsNaN(einzeln.x) || float.IsNaN(einzeln.y)
                                   || float.IsNaN(einzeln.z) || float.IsNaN(einzeln.w),
                        "Keine Ausrichtung darf entarten.");
                    Assert.LessOrEqual(Vector3.Angle(einzeln * Vector3.forward, ziel), 20f + 1e-2f);
                }
            }
        }

        [Test]
        public void EineLeereZielrichtungWirdAufgefangen()
        {
            Quaternion[] q = ReachabilityEnvelope.ConeOrientations(
                Vector3.zero, 15f, layers: 2, rimSteps: 4, rollSteps: 1);

            Assert.AreEqual(1 + 4, q.Length);
            foreach (Quaternion einzeln in q)
                Assert.IsFalse(float.IsNaN(einzeln.w));
        }

        [Test]
        public void UnsinnigeKegelvorgabenWerdenAbgelehnt()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.ConeOrientations(Vector3.forward, 30f, 0, 4, 1));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.ConeOrientations(Vector3.forward, 30f, 2, 0, 1));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => ReachabilityEnvelope.ConeOrientations(Vector3.forward, 30f, 2, 4, 0));
        }

        // ── Zusammenspiel mit der echten Kinematik ─────────────────────────

        private static IRobotKinematics Kr10Artig() =>
            RobotKinematicsCatalog.Create(RobotType.Opw6R, new OpwParameters
            {
                a1 = 0.025f, a2 = -0.035f, b = 0f,
                c1 = 0.400f, c2 = 0.560f, c3 = 0.515f, c4 = 0.080f
            });

        [Test]
        public void AnEinemEchtenSechsachserFindetDieSucheEineEchteGrenze()
        {
            // Die Aussage, die ohne Achsenkonvention gilt und trotzdem etwas
            // beweist: Die gemeldete Weite ist wirklich eine Grenze. Innen
            // dran erreichbar, ein Stueck weiter aussen nicht mehr. Waere die
            // Suche falsch -- etwa am Innenhohlraum haengen geblieben --,
            // waere jenseits der gemeldeten Weite noch etwas erreichbar, und
            // dieser Test fiele.
            IRobotKinematics robot = Kr10Artig();

            var settings = EnvelopeSettings.Default;
            settings.Meridians = 12;
            settings.Parallels = 6;
            settings.Refinements = 10;

            EnvelopeSample[] samples = ReachabilityEnvelope.Sample(robot, settings);

            int geprueft = 0;
            foreach (EnvelopeSample s in samples)
            {
                if (!s.Found) continue;

                // Die aeusserste Weite des Bereichs ist keine gefundene
                // Grenze, sondern eine Kappung -- die ist hier nichts zu
                // pruefen.
                if (s.Radius >= settings.MaxRadius - 1e-5f) continue;

                Assert.IsTrue(
                    ReachabilityEnvelope.IsReachable(robot, s.Direction * s.Radius, settings),
                    "Die gemeldete Weite selbst muss erreichbar sein.");

                // Ein Millimeter weiter muss es vorbei sein. Der Abstand ist
                // bewusst groesser als die Genauigkeit der Halbierung
                // (Stufe 45 mm, zehn Halbierungen, also 0,04 mm).
                Assert.IsFalse(
                    ReachabilityEnvelope.IsReachable(
                        robot, s.Direction * (s.Radius + 0.001f), settings),
                    "Einen Millimeter dahinter darf nichts mehr erreichbar sein.");

                geprueft++;
            }

            Assert.Greater(geprueft, 0,
                "Mindestens eine Richtung muss eine echte Grenze gehabt haben.");
        }

        /// <summary>
        /// Achsgrenzen des KR 10 R1100 sixx aus dem Datenblatt, in Radiant.
        /// Die Werte aus <c>IkSolution.Joints</c> stehen in
        /// Herstellerzaehlweise und lassen sich deshalb unmittelbar
        /// vergleichen.
        /// </summary>
        private static readonly float[,] Kr10Grenzen =
        {
            { -170f,  170f },
            { -190f,   45f },
            { -120f,  156f },
            { -185f,  185f },
            { -120f,  120f },
            { -350f,  350f }
        };

        private static bool InnerhalbKr10Grenzen(float[] q)
        {
            for (int i = 0; i < 6 && i < q.Length; i++)
            {
                float grad = q[i] * Mathf.Rad2Deg;
                if (grad < Kr10Grenzen[i, 0] - 1e-3f) return false;
                if (grad > Kr10Grenzen[i, 1] + 1e-3f) return false;
            }
            return true;
        }

        /// <summary>
        /// Zaehlt Punkte, die unter der Huelle liegen und trotzdem nicht
        /// erreichbar sind -- also das Mass dafuer, wie stark die Sternform
        /// luegt.
        /// </summary>
        private static int PunkteUnterDerHuelleDieFehlen(
            IRobotKinematics robot, EnvelopeSettings settings)
        {
            EnvelopeSample[] samples = ReachabilityEnvelope.Sample(robot, settings);

            int fehlen = 0;
            foreach (EnvelopeSample s in samples)
            {
                if (!s.Found) continue;

                for (int k = 1; k <= 10; k++)
                {
                    float r = s.Radius * k / 11f;
                    if (r < settings.MinRadius) continue;
                    if (!ReachabilityEnvelope.IsReachable(robot, s.Direction * r, settings))
                        fehlen++;
                }
            }
            return fehlen;
        }

        [Test]
        public void OhneAchsgrenzenIstDieHuelleEhrlich()
        {
            // Das ueberraschende Ergebnis, und es stand nicht so in der
            // ersten Fassung: Ohne Achsgrenzen liegt unter der Huelle kein
            // unerreichbarer Punkt. Der Arm klappt sich durch, und weil
            // SolveAll alle acht Konfigurationen liefert, genuegt eine davon.
            //
            // Die Sternform ist hier also keine Einschraenkung, sondern
            // zutreffend.
            var settings = EnvelopeSettings.Default;
            settings.Meridians = 12;
            settings.Parallels = 6;
            settings.Refinements = 8;

            Assert.AreEqual(0, PunkteUnterDerHuelleDieFehlen(Kr10Artig(), settings));
        }

        [Test]
        public void ErstDieAchsgrenzenReissenDasLochInDieMitte()
        {
            // Und das ist der Lehrsatz: Der Innenhohlraum, den jedes
            // Datenblatt zeigt, kommt nicht aus der Armgeometrie, sondern aus
            // den Achsgrenzen. Dieselbe Geometrie, nur mit den Grenzen des
            // KR 10 -- und ploetzlich stimmt die Huelle im Inneren nicht mehr.
            var settings = EnvelopeSettings.Default;
            settings.Meridians = 12;
            settings.Parallels = 6;
            settings.Refinements = 8;
            settings.JointFilter = InnerhalbKr10Grenzen;

            Assert.Greater(PunkteUnterDerHuelleDieFehlen(Kr10Artig(), settings), 0,
                "Mit Achsgrenzen muss es Punkte unter der Huelle geben, die nicht "
                + "erreichbar sind -- sonst waere der Hinweis auf die Sternform "
                + "gegenstandslos.");
        }

        [Test]
        public void AchsgrenzenMachenDieHuelleKleiner()
        {
            var ohne = EnvelopeSettings.Default;
            ohne.Meridians = 12;
            ohne.Parallels = 6;
            ohne.Refinements = 8;

            var mit = ohne;
            mit.JointFilter = InnerhalbKr10Grenzen;

            IRobotKinematics robot = Kr10Artig();
            EnvelopeSample[] a = ReachabilityEnvelope.Sample(robot, ohne);
            EnvelopeSample[] b = ReachabilityEnvelope.Sample(robot, mit);

            float summeOhne = 0f, summeMit = 0f;
            for (int i = 0; i < a.Length; i++)
            {
                summeOhne += a[i].Found ? a[i].Radius : 0f;
                summeMit += b[i].Found ? b[i].Radius : 0f;

                Assert.LessOrEqual(
                    b[i].Found ? b[i].Radius : 0f,
                    (a[i].Found ? a[i].Radius : 0f) + 1e-4f,
                    "Eine Zusatzbedingung darf den Arbeitsraum in keiner "
                    + "Richtung groesser machen.");
            }

            Assert.Less(summeMit, summeOhne,
                "Insgesamt muss er kleiner werden, sonst greifen die Grenzen nicht.");
        }

        // ── Einzelne Richtungen ────────────────────────────────────────────

        [Test]
        public void OuterRadiusIstDieWeiteAusSample()
        {
            // Eine Suche, zwei Wege: Wer Richtungen einzeln rechnet (etwa
            // ueber Bilder verteilt), muss dasselbe bekommen wie Sample.
            var settings = EnvelopeSettings.Default;
            settings.Meridians = 8;
            settings.Parallels = 4;
            settings.Refinements = 6;
            settings.JointFilter = InnerhalbKr10Grenzen;
            IRobotKinematics robot = Kr10Artig();

            EnvelopeSample[] samples = ReachabilityEnvelope.Sample(robot, settings);
            foreach (EnvelopeSample s in samples)
            {
                float r = ReachabilityEnvelope.OuterRadius(robot, s.Direction, settings);
                Assert.AreEqual(s.Found ? s.Radius : 0f, r, 0f);
            }
        }

        /// <summary>
        /// Ein gedachter Roboter mit bekanntem Hohlraum: erreichbar ist alles
        /// bis 1 m vom Fuss, ausser einer Kugel mit 0,15 m Radius um
        /// (0, 0, 0,4). So liegt der Hohlraum wie beim Sechsachser um die
        /// Schulter, und die Naehe des Fusses ist erreichbar.
        /// </summary>
        private sealed class KugelHohlraum : IRobotKinematics
        {
            public static readonly Vector3 Mitte = new Vector3(0f, 0f, 0.4f);
            public const float Radius = 0.15f;

            public string TypeName => "Kugelhohlraum";
            public int JointCount => 1;
            public int SolutionCount => 1;
            public Pose Forward(float[] joints) => Pose.identity;

            public int SolveAll(Pose target, IkSolution[] results)
            {
                Vector3 p = target.position;
                bool ok = p.magnitude <= 1f && (p - Mitte).magnitude >= Radius;
                results[0] = new IkSolution { Reachable = ok, Joints = new float[1] };
                return 1;
            }
        }

        [Test]
        public void DerHohlraumWirdVonSeinerMitteAusGemessen()
        {
            var settings = EnvelopeSettings.Default;
            settings.CoarseSteps = 14;
            settings.Refinements = 12;
            var robot = new KugelHohlraum();

            // Vom Fuss aus ist die Naehe erreichbar: Eine Suche von dort
            // faende keinen Hohlraum. Auf der Achse findet sie ihn.
            Assert.IsTrue(ReachabilityEnvelope.IsReachable(robot, Vector3.forward * 0.1f, settings));

            bool gefunden = ReachabilityEnvelope.FindHollowOnLine(
                robot, Vector3.zero, Vector3.forward, 1f, 0.01f, settings,
                out Vector3 mitte, out float halb);

            Assert.IsTrue(gefunden, "Auf der Achse muss der Hohlraum liegen.");
            Assert.AreEqual(KugelHohlraum.Mitte.z, mitte.z, 0.011f);
            Assert.AreEqual(KugelHohlraum.Radius, halb, 0.011f);

            foreach (Vector3 d in ReachabilityEnvelope.GridDirections(8, 4))
            {
                float r = ReachabilityEnvelope.InnerRadius(robot, mitte, d, 0.8f, settings);
                float erwartet = KugelHohlraum.Radius;
                // Die gefundene Mitte liegt bis 1 cm daneben; der Abstand zur
                // Kugelflaeche aendert sich dann hoechstens um so viel.
                Assert.AreEqual(erwartet, r, 0.012f, $"Richtung {d}");
            }

            // Ist die Mitte erreichbar, gibt es dort keinen Hohlraum.
            Assert.AreEqual(0f, ReachabilityEnvelope.InnerRadius(
                robot, Vector3.zero, Vector3.up, 0.8f, settings));
        }

        [Test]
        public void OhneHohlraumMeldetDieSucheNichts()
        {
            var settings = EnvelopeSettings.Default;
            bool gefunden = ReachabilityEnvelope.FindHollowOnLine(
                new KugelHohlraum(), Vector3.zero, Vector3.right, 1f, 0.01f, settings,
                out Vector3 _, out float _);
            Assert.IsFalse(gefunden);
        }
    }
}
