using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Prueft, dass der feste Versatz vor und hinter einer Kinematik in
    /// beide Richtungen zusammenpasst.
    ///
    /// Der Fehler, um den es geht, ist leise: Wer Base oder Tool vergisst,
    /// bekommt Posen, die um wenige Zentimeter daneben liegen. Das sieht
    /// richtig aus und ist es nicht. Deshalb steht hier der Rundlauf und
    /// nicht nur ein Formtest.
    /// </summary>
    public class TransformedKinematicsTests
    {
        private static readonly Pose Base = new Pose(
            new Vector3(0.1f, 0.4f, -0.2f), Quaternion.Euler(0f, 37f, 0f));

        private static readonly Pose Werkzeug = new Pose(
            new Vector3(0f, 0f, 0.15f), Quaternion.Euler(0f, 0f, 45f));

        private static OpwParameters Kr10Artig => new OpwParameters
        {
            a1 = 0.025f, a2 = -0.035f, b = 0f,
            c1 = 0.400f, c2 = 0.560f, c3 = 0.515f, c4 = 0.080f
        };

        private static readonly float[] Stellung =
            { 0.21f, -0.52f, 0.63f, 0.14f, -0.77f, 0.95f };

        [Test]
        public void DerVersatzWirdVornUndHintenAngelegt()
        {
            IRobotKinematics innen = new OpwRobot(Kr10Artig);
            var aussen = new TransformedKinematics(innen, Base, Werkzeug);

            Pose modell = innen.Forward(Stellung);
            Pose erwartet = SerialChain.Compose(
                SerialChain.Compose(Base, modell.position, modell.rotation),
                Werkzeug.position, Werkzeug.rotation);

            Pose bekommen = aussen.Forward(Stellung);

            Assert.Less(Vector3.Distance(erwartet.position, bekommen.position), 1e-4f);
            Assert.Less(Quaternion.Angle(erwartet.rotation, bekommen.rotation), 0.01f);
        }

        [Test]
        public void HinUndZurueckErgibtWiederDieselbePose()
        {
            IRobotKinematics innen = new OpwRobot(Kr10Artig);
            var aussen = new TransformedKinematics(innen, Base, Werkzeug);

            Pose imModell = innen.Forward(Stellung);
            Pose imKettenrahmen = aussen.Forward(Stellung);
            Pose zurueck = aussen.ToModelFrame(imKettenrahmen);

            Assert.Less(Vector3.Distance(imModell.position, zurueck.position), 1e-4f,
                "ToModelFrame muss Forward genau umkehren.");
            Assert.Less(Quaternion.Angle(imModell.rotation, zurueck.rotation), 0.01f);
        }

        [Test]
        public void EineGeloesteStellungFuehrtWiederAufDasZiel()
        {
            // Der eigentliche Rundlauf: Ziel im Kettenrahmen vorgeben,
            // rueckwaerts rechnen, vorwaerts zurueck -- und das Ziel muss
            // wieder herauskommen. Waere die Richtung des Versatzes
            // verdreht, kaeme die Pose um den Werkzeugversatz daneben an.
            IRobotKinematics innen = new OpwRobot(Kr10Artig);
            var aussen = new TransformedKinematics(innen, Base, Werkzeug);

            Pose ziel = aussen.Forward(Stellung);
            var loesungen = new IkSolution[aussen.SolutionCount];
            int anzahl = aussen.SolveAll(ziel, loesungen);

            Assert.Greater(anzahl, 0, "Die eigene Pose muss erreichbar sein.");

            int geprueft = 0;
            foreach (IkSolution l in loesungen)
            {
                if (!l.Reachable) continue;

                Pose wieder = aussen.Forward(l.Joints);
                Assert.Less(Vector3.Distance(ziel.position, wieder.position), 1e-3f,
                    "Jede gemeldete Loesung muss das Ziel treffen.");
                geprueft++;
            }

            Assert.Greater(geprueft, 0);
        }

        [Test]
        public void OhneVersatzWirdNichtsUmgehuellt()
        {
            // Sonst bezahlt jeder Aufruf eine Umrechnung, die nichts tut --
            // und beim Abtasten des Arbeitsraums sind das Zehntausende.
            IRobotKinematics innen = new OpwRobot(Kr10Artig);

            Assert.AreSame(innen,
                TransformedKinematics.Wrap(innen, Pose.identity, Pose.identity));
        }

        [Test]
        public void MitVersatzWirdUmgehuellt()
        {
            IRobotKinematics innen = new OpwRobot(Kr10Artig);

            Assert.AreNotSame(innen,
                TransformedKinematics.Wrap(innen, Base, Pose.identity));
            Assert.AreNotSame(innen,
                TransformedKinematics.Wrap(innen, Pose.identity, Werkzeug));
        }

        [Test]
        public void DasWerkzeugVerschiebtDenArbeitsraum()
        {
            // Warum der Versatz beim Abtasten wirklich zaehlt: Ein Werkzeug
            // von 15 cm verschiebt die Huelle. Wer Tool vergisst, backt die
            // Huelle des Flansches und nennt sie die des Werkzeugs.
            IRobotKinematics ohne = new OpwRobot(Kr10Artig);
            IRobotKinematics mit = new TransformedKinematics(
                ohne, Pose.identity, new Pose(new Vector3(0f, 0f, 0.3f), Quaternion.identity));

            var settings = EnvelopeSettings.Default;
            settings.Meridians = 8;
            settings.Parallels = 4;
            settings.Refinements = 8;

            EnvelopeSample[] a = ReachabilityEnvelope.Sample(ohne, settings);
            EnvelopeSample[] b = ReachabilityEnvelope.Sample(mit, settings);

            int verschieden = 0;
            for (int i = 0; i < a.Length; i++)
                if (Mathf.Abs(a[i].Radius - b[i].Radius) > 1e-3f) verschieden++;

            Assert.Greater(verschieden, 0,
                "Ein Werkzeug von 30 cm muss die Huelle messbar veraendern.");
        }
    }
}
