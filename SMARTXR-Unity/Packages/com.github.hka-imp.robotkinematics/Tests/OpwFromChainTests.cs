using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Ableitung der OPW-Kennwerte aus einer Kette.
    ///
    /// Der Rundlauf geht hier ueber die Kennwerte: Aus bekannten Massen eine
    /// Kette bauen, aus der Kette die Masse zurueckgewinnen. Was
    /// herauskommt, muss dieselbe Bewegung beschreiben.
    ///
    /// Geprueft wird dabei nicht auf Zahlengleichheit aller sieben Masse,
    /// sondern auf das, was eindeutig bestimmt ist. Die Aufteilung zwischen
    /// a2 und c3 ist es naemlich nicht: Modell und Ableitung unterscheiden
    /// sich dort nur um einen Nullpunkt der dritten Achse. Eindeutig sind
    /// die Laengen c1, a1, b, c2, c4 und die Unterarmlaenge als Ganzes,
    /// also die Wurzel aus a2 Quadrat plus c3 Quadrat.
    /// </summary>
    public class OpwFromChainTests
    {
        private const float MassTol = 1e-4f;   // 0,1 mm

        private static OpwParameters Mittelgross()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            return p;
        }

        private static float Unterarm(OpwParameters p)
            => Mathf.Sqrt(p.a2 * p.a2 + p.c3 * p.c3);

        private static void PruefeRundlauf(OpwParameters original, string fall)
        {
            SerialChain chain = OpwChain.Build(original);
            OpwDerivation d = OpwFromChain.Derive(chain);

            Assert.IsTrue(d.Usable, $"{fall}: Ableitung nicht nutzbar.\n{d}");
            Assert.Less(d.MaxPositionError, 5e-4f, $"{fall}: Position.\n{d}");
            Assert.Less(d.MaxOrientationErrorDegrees, 0.1f, $"{fall}: Drehung.\n{d}");

            OpwParameters g = d.Parameters;
            Assert.AreEqual(original.c1, g.c1, MassTol, $"{fall}: c1");
            Assert.AreEqual(Mathf.Abs(original.a1), Mathf.Abs(g.a1), MassTol, $"{fall}: a1");
            Assert.AreEqual(Mathf.Abs(original.b), Mathf.Abs(g.b), MassTol, $"{fall}: b");
            Assert.AreEqual(original.c2, g.c2, MassTol, $"{fall}: c2");
            Assert.AreEqual(Unterarm(original), Unterarm(g), MassTol, $"{fall}: Unterarm");
            Assert.AreEqual(original.c4, g.c4, MassTol, $"{fall}: c4");

            // a2 und c3 einzeln, nicht nur als Laenge: Die Aufteilung ist
            // eindeutig bestimmt, weil a2 an der Verkippung des Unterarms
            // gegen die vierte Achse haengt und nicht an einem Nullpunkt.
            Assert.AreEqual(Mathf.Abs(original.a2), Mathf.Abs(g.a2), MassTol, $"{fall}: a2");
            Assert.AreEqual(Mathf.Abs(original.c3), Mathf.Abs(g.c3), MassTol, $"{fall}: c3");
        }

        [Test]
        public void KennwerteKommenAusDerKetteZurueck()
            => PruefeRundlauf(Mittelgross(), "Mittelgrosser Sechsachser");

        [Test]
        public void SeitlicherVersatzKommtZurueck()
        {
            OpwParameters p = Mittelgross();
            p.b = 0.040f;
            PruefeRundlauf(p, "Mit seitlichem Versatz");
        }

        [Test]
        public void OhneVersatzAnDerBasisKommtEsAuchZurueck()
        {
            OpwParameters p = Mittelgross();
            p.a1 = 0f;
            PruefeRundlauf(p, "Achse 2 schneidet Achse 1");
        }

        /// <summary>
        /// Der Fall, auf den es im Alltag ankommt: Ein importiertes Modell
        /// steht irgendwie im Raum, und seine Nullstellung ist nicht die
        /// rechnerische. Die Ableitung muss den Fuss und die Nullpunkte
        /// selbst finden.
        /// </summary>
        [Test]
        public void GedrehterFussUndFremdeNullstellungStoerenNicht()
        {
            OpwParameters p = Mittelgross();
            p.offsets = new[] { 0f, -Mathf.PI / 2f, Mathf.PI / 2f, 0f, 0.3f, 0f };
            p.signCorrections = new[] { 1f, 1f, -1f, 1f, -1f, 1f };

            SerialChain chain = OpwChain.Build(p);

            // Den ganzen Roboter schief in den Raum stellen: Die Kette wird
            // samt Fuss gedreht, indem der erste Ursprung eine Drehung
            // bekommt. Fuer die Ableitung ist das ein fremder Bezugsrahmen.
            Quaternion schief = Quaternion.Euler(12f, 34f, 56f);
            chain.Joints[0].OriginRotation = schief * chain.Joints[0].OriginRotation;
            chain.Joints[0].OriginPosition = new Vector3(1.5f, -0.7f, 0.3f);

            OpwDerivation d = OpwFromChain.Derive(chain);

            Assert.IsTrue(d.Usable, "Ableitung nicht nutzbar.\n" + d);
            Assert.AreEqual(Mittelgross().c2, d.Parameters.c2, MassTol, "c2");
            Assert.AreEqual(Unterarm(Mittelgross()), Unterarm(d.Parameters), MassTol, "Unterarm");

            // Und die Probe aufs Ganze: Modell plus Fusslage muss die Kette
            // treffen, auch an einer Stellung, die in der Probe nicht vorkam.
            float[] q = { 0.17f, 0.42f, -0.31f, 1.05f, 0.66f, -0.88f };
            Pose ausKette = chain.Forward(q, Pose.identity);
            Pose ausModell = Zusammensetzen(d, q);

            Assert.Less(Vector3.Distance(ausKette.position, ausModell.position), 1e-3f,
                        "Position weicht ab");
            Assert.Less(Quaternion.Angle(ausKette.rotation, ausModell.rotation), 0.2f,
                        "Drehung weicht ab");
        }

        /// <summary>
        /// Der Werkzeugpunkt eines importierten Modells sitzt selten genau
        /// auf dem Flansch. Querversatz und Verdrehung des Werkzeugs
        /// gehoeren nicht in die Kennwerte des Roboters, sondern werden
        /// getrennt erfasst — sonst scheitert die Ableitung an jedem
        /// angebauten Greifer.
        ///
        /// Der axiale Anteil ist dagegen nicht trennbar: Ob der Flansch
        /// laenger ist oder ein Werkzeug nach vorn absteht, laesst sich an
        /// der Kette nicht unterscheiden. Er landet in c4, und der Test
        /// haelt genau das fest.
        /// </summary>
        [Test]
        public void AngebautesWerkzeugWirdGetrenntErfasst()
        {
            OpwParameters original = Mittelgross();
            SerialChain chain = OpwChain.Build(original);

            // Greifer: sieben Zentimeter weiter, drei Zentimeter seitlich,
            // einen Zentimeter zur anderen Seite und um 30 Grad verdreht.
            chain.TcpPosition = new Vector3(0.03f, -0.01f, original.c4 + 0.07f);
            chain.TcpRotation = Quaternion.Euler(0f, 0f, 30f);

            OpwDerivation d = OpwFromChain.Derive(chain);

            Assert.IsTrue(d.Usable, "Ableitung nicht nutzbar.\n" + d);
            Assert.AreEqual(original.c4 + 0.07f, d.Parameters.c4, MassTol,
                            "Der axiale Anteil des Werkzeugs gehoert zu c4");
            Assert.AreEqual(0f, d.Tool.position.z, MassTol,
                            "Axial darf im Werkzeug nichts uebrig bleiben");

            // Geprueft wird der Betrag des Querversatzes, nicht x und y
            // einzeln: Die Lage der sechsten Achse ist aus der Geometrie
            // nicht bestimmt, deshalb darf dasselbe Werkzeug um die
            // Werkzeugachse gedreht ausgedrueckt werden. Entscheidend ist,
            // dass die Pose am Ende stimmt — das prueft der Rundlauf unten.
            float quer = new Vector2(d.Tool.position.x, d.Tool.position.y).magnitude;
            Assert.AreEqual(Mathf.Sqrt(0.03f * 0.03f + 0.01f * 0.01f), quer, MassTol,
                            "Betrag des Querversatzes");

            float[] q = { -0.4f, 0.6f, 0.2f, -1.1f, 0.5f, 1.3f };
            Pose ausKette = chain.Forward(q, Pose.identity);
            Pose ausModell = Zusammensetzen(d, q);
            Assert.Less(Vector3.Distance(ausKette.position, ausModell.position), 1e-3f);
            Assert.Less(Quaternion.Angle(ausKette.rotation, ausModell.rotation), 0.2f);
        }

        /// <summary>Fusslage, Modell und Werkzeuglage hintereinander.</summary>
        private static Pose Zusammensetzen(OpwDerivation d, float[] q)
        {
            Pose modell = new OpwRobot(d.Parameters).Forward(q);
            Pose imFuss = SerialChain.Compose(d.Base, modell.position, modell.rotation);
            return SerialChain.Compose(imFuss, d.Tool.position, d.Tool.rotation);
        }

        /// <summary>
        /// Eine Kette, die nicht zur Bauart passt, darf keine Kennwerte
        /// liefern — und auch nicht abstuerzen. Sie soll sagen, warum.
        /// </summary>
        [Test]
        public void NichtPassendeBauartWirdAbgelehnt()
        {
            var fuenfAchsen = new SerialChain
            {
                Joints = new[]
                {
                    Gelenk(Vector3.zero, Vector3.forward),
                    Gelenk(new Vector3(0f, 0f, 0.3f), Vector3.up),
                    Gelenk(new Vector3(0f, 0f, 0.4f), Vector3.up),
                    Gelenk(new Vector3(0f, 0f, 0.4f), Vector3.up),
                    Gelenk(Vector3.zero, Vector3.forward),
                },
                TcpPosition = new Vector3(0f, 0f, 0.1f),
            };

            OpwDerivation d = OpwFromChain.Derive(fuenfAchsen);

            Assert.IsFalse(d.Usable, "Fuenf Achsen sind keine OPW-Bauart");
            Assert.IsNotEmpty(d.Findings, "Die Ablehnung soll begruendet sein");
        }

        [Test]
        public void KeineKetteFuehrtNichtZumAbsturz()
        {
            OpwDerivation d = OpwFromChain.Derive(null);
            Assert.IsFalse(d.Usable);
        }

        private static ChainJoint Gelenk(Vector3 origin, Vector3 axis) => new ChainJoint
        {
            Kind = JointKind.Revolute,
            OriginPosition = origin,
            OriginRotation = Quaternion.identity,
            Axis = axis,
        };
    }
}
