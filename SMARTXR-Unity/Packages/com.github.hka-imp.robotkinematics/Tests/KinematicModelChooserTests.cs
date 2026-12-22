using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft die Entscheidung, mit welchem Verfahren gerechnet wird.
    ///
    /// Wichtig ist hier nicht nur, dass die richtige Wahl getroffen wird,
    /// sondern dass im Zweifel die vorsichtige gewinnt: Lieber numerisch
    /// rechnen, als eine geschlossene Loesung benutzen, die nicht passt.
    /// </summary>
    public class KinematicModelChooserTests
    {
        private static OpwParameters Mittelgross()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            return p;
        }

        [Test]
        public void SechsachserMitSpaerischemHandgelenkWirdGeschlossenGerechnet()
        {
            SerialChain chain = OpwChain.Build(Mittelgross());
            KinematicModelChoice wahl = KinematicModelChooser.Choose(chain);

            Assert.IsTrue(wahl.Closed, wahl.Verdict);
            Assert.IsInstanceOf<OpwRobot>(wahl.Kinematics);
            Assert.AreEqual(8, wahl.Kinematics.SolutionCount, "Acht Stellungen erwartet");
            Assert.IsNotNull(wahl.Derivation);
            Assert.IsTrue(wahl.Derivation.Usable);
        }

        /// <summary>
        /// Dieselbe Pose muss ueber das gewaehlte Modell und ueber die Kette
        /// herauskommen — sonst taugt die Wahl nichts, so richtig sie auch
        /// begruendet ist.
        /// </summary>
        [Test]
        public void DasGewaehlteModellTrifftDieKette()
        {
            SerialChain chain = OpwChain.Build(Mittelgross());
            KinematicModelChoice wahl = KinematicModelChooser.Choose(chain);

            float[] q = { 0.21f, -0.52f, 0.63f, 0.14f, -0.77f, 0.95f };
            Pose ausKette = chain.Forward(q, Pose.identity);
            Pose ausModell = wahl.Kinematics.Forward(q);
            Pose imFuss = SerialChain.Compose(wahl.Base,
                                              ausModell.position, ausModell.rotation);
            Pose imKettenrahmen = SerialChain.Compose(imFuss,
                                                      wahl.Tool.position, wahl.Tool.rotation);

            Assert.Less(Vector3.Distance(ausKette.position, imKettenrahmen.position), 1e-3f);
            Assert.Less(Quaternion.Angle(ausKette.rotation, imKettenrahmen.rotation), 0.2f);
        }

        [Test]
        public void VersetztesHandgelenkFuehrtZumNumerischenWeg()
        {
            // Dieselbe Kette, aber Achse 5 um zwei Zentimeter versetzt: Die
            // drei Handgelenkachsen schneiden sich dann nicht mehr in einem
            // Punkt, und die geschlossene Loesung gilt nicht mehr.
            SerialChain chain = OpwChain.Build(Mittelgross());
            chain.Joints[4].OriginPosition = new Vector3(0.02f, 0f, 0f);

            KinematicModelChoice wahl = KinematicModelChooser.Choose(chain);

            Assert.IsFalse(wahl.Closed, wahl.Verdict);
            Assert.IsInstanceOf<SerialChainKinematics>(wahl.Kinematics);
            Assert.IsFalse(wahl.Analysis.SphericalWrist, "Handgelenk ist nicht mehr spaerisch");
        }

        [Test]
        public void KeineKetteGibtKeinModell()
        {
            KinematicModelChoice wahl = KinematicModelChooser.Choose(null);
            Assert.IsNull(wahl.Kinematics);
            Assert.IsFalse(wahl.Closed);
        }
    }
}
