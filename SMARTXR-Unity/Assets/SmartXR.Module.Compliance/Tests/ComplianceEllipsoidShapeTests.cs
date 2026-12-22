using NUnit.Framework;
using SmartXR.Kinematics;
using SmartXR.Compliance;
using UnityEngine;

namespace SmartXR.Compliance.Tests
{
    /// <summary>
    /// Nagelt die Festlegung des Ellipsoids fest.
    ///
    /// Beim Zeichnen eines Ellipsoids aus einer Matrix gibt es vier
    /// vertretbare Festlegungen, und zwei davon bedeuten das Gegenteil der
    /// anderen zwei (siehe <see cref="ComplianceEllipsoidShape"/>). Ein
    /// Vorzeichenfehler faellt dabei nicht auf: Das Bild sieht richtig aus,
    /// nur die Aussage ist verdreht. Lernende bekommen dann die steife
    /// Richtung gezeigt und hoeren „hier gibt er am meisten nach".
    ///
    /// Deshalb diese Tests. Sie pruefen nicht, dass die Rechnung laeuft,
    /// sondern **dass sie das Richtige bedeutet**.
    /// </summary>
    public class ComplianceEllipsoidShapeTests
    {
        private const double Weich = 1e-5;    // m/N, weiche Richtung
        private const double Mittel = 1e-6;
        private const double Steif = 1e-7;    // m/N, steife Richtung

        private static readonly double[] Hauptwerte = { Weich, Mittel, Steif };

        [Test]
        public void LangeAchseIstDieWeicheRichtung_BeiAuslenkung()
        {
            float[] a = ComplianceEllipsoidShape.SemiAxes(
                Hauptwerte, ComplianceEllipsoidShape.Reading.Deflection);

            Assert.Greater(a[0], a[1], "Die weichste Richtung muss die laengste Halbachse haben");
            Assert.Greater(a[1], a[2], "Die steifste Richtung muss die kuerzeste haben");
        }

        [Test]
        public void LangeAchseIstDieWeicheRichtung_BeiEnergie()
        {
            float[] a = ComplianceEllipsoidShape.SemiAxes(
                Hauptwerte, ComplianceEllipsoidShape.Reading.Energy);

            Assert.Greater(a[0], a[1]);
            Assert.Greater(a[1], a[2]);
        }

        /// <summary>
        /// Die Lesart Energie ist die Niveaumenge der Steifigkeit:
        /// δᵀ K δ = const. Genau das ist die Stelle, an der man sich
        /// verrechnet, wenn man „Niveaumenge" und „Bild der Einheitskugel"
        /// verwechselt. Fuer jede Hauptrichtung muss derselbe Wert
        /// herauskommen.
        /// </summary>
        [Test]
        public void EnergieLesartIstNiveaumengeDerSteifigkeit()
        {
            const float massstab = 0.5f;
            double erster = ComplianceEllipsoidShape.EnergyFormValue(Hauptwerte[0], massstab);

            foreach (double c in Hauptwerte)
                Assert.AreEqual(erster, ComplianceEllipsoidShape.EnergyFormValue(c, massstab), 1e-12,
                    "Auf dem Energieellipsoid ist die Formaenderungsenergie ueberall gleich");

            Assert.AreEqual(massstab * massstab, erster, 1e-12,
                "Und sie ist gerade das Quadrat des Massstabs");
        }

        /// <summary>
        /// Warum beide Lesarten angeboten werden: Dieselbe Physik sieht
        /// unterschiedlich dramatisch aus. Ein Verhaeltnis von 100 zwischen
        /// weichster und steifster Richtung erscheint in der Energielesart
        /// als 10.
        /// </summary>
        [Test]
        public void DieLesartenZeigenDieAnisotropieUnterschiedlichStark()
        {
            double[] werte = { 1e-5, 1e-6, 1e-7 };     // Verhaeltnis 100

            Assert.AreEqual(100.0, ComplianceEllipsoidShape.ShownAnisotropy(
                werte, ComplianceEllipsoidShape.Reading.Deflection), 1e-9);
            Assert.AreEqual(10.0, ComplianceEllipsoidShape.ShownAnisotropy(
                werte, ComplianceEllipsoidShape.Reading.Energy), 1e-9);
        }

        [Test]
        public void StarreRichtungFaelltNichtAufNullZusammen()
        {
            float a = ComplianceEllipsoidShape.SemiAxis(
                0.0, ComplianceEllipsoidShape.Reading.Deflection, floor: 1e-4f);

            Assert.AreEqual(1e-4f, a, 1e-9f,
                "Sonst wird aus dem Ellipsoid eine Scheibe und die Darstellung bricht");
        }

        [Test]
        public void UeberhoehungUndBezugskraftWirkenLinear()
        {
            float einfach = ComplianceEllipsoidShape.SemiAxis(
                Weich, ComplianceEllipsoidShape.Reading.Deflection,
                referenceForce: 100f, magnification: 1f);
            float doppelt = ComplianceEllipsoidShape.SemiAxis(
                Weich, ComplianceEllipsoidShape.Reading.Deflection,
                referenceForce: 200f, magnification: 1f);

            Assert.AreEqual(2f * einfach, doppelt, 1e-9f,
                "Doppelte Bezugskraft heisst doppelte Auslenkung — das ist der Sinn der Lesart");
        }

        // -------------------------------------------------------------------
        // Der eigentliche Pruefstein: gegen einen echten Roboter, und die
        // Richtung unabhaengig nachgemessen.
        // -------------------------------------------------------------------

        /// <summary>
        /// Baut einen Sechsachser, rechnet die Nachgiebigkeit in einer
        /// gestreckten Stellung und prueft die Aussage **unabhaengig** nach:
        /// Die Steifigkeit entlang der langen Achse muss kleiner sein als
        /// entlang der kurzen. Das geht ueber
        /// <see cref="ComplianceResult.StiffnessAlong"/>, also einen anderen
        /// Rechenweg als die Eigenwertzerlegung.
        ///
        /// Dieser Test schlaegt an, wenn jemand C gegen K tauscht — und
        /// genau das ist der Fehler, den man im Bild nicht sieht.
        /// </summary>
        [Test]
        public void AmEchtenRoboterIstDieLangeAchseWeicher()
        {
            var p = OpwParameters.Default;
            p.c1 = 0.400f; p.a1 = 0.025f; p.b = 0f;
            p.c2 = 0.560f; p.a2 = -0.035f; p.c3 = 0.515f; p.c4 = 0.080f;
            SerialChain kette = OpwChain.Build(p);

            // Weit gestreckt: dort ist die Anisotropie ausgepraegt.
            float[] q = { 0f, -0.9f, 0.2f, 0f, 0.3f, 0f };
            var steifigkeiten = new float[6];
            for (int i = 0; i < 6; i++) steifigkeiten[i] = 1e6f;   // Nm/rad

            ComplianceResult r = CartesianCompliance.Compute(
                kette.Jacobian(q, Pose.identity), steifigkeiten);

            Vector3 lang = r.TranslationalAxes[0];
            Vector3 kurz = r.TranslationalAxes[2];

            Assert.Greater(r.TranslationalValues[0], r.TranslationalValues[2],
                "Die Zerlegung muss absteigend sortiert sein, weichste zuerst");

            double steifLang = r.StiffnessAlong(lang);
            double steifKurz = r.StiffnessAlong(kurz);
            Assert.Less(steifLang, steifKurz,
                $"Entlang der langen Achse muss der Roboter weicher sein: "
                + $"{steifLang:0.##e+00} N/m gegen {steifKurz:0.##e+00} N/m");

            // Und die Darstellung muss dieselbe Richtung lang machen.
            float[] achsen = ComplianceEllipsoidShape.SemiAxes(
                r.TranslationalValues, ComplianceEllipsoidShape.Reading.Deflection);
            Assert.Greater(achsen[0], achsen[2],
                "Die Halbachse der weichen Richtung muss die laengste sein");
        }

        /// <summary>
        /// Gegenprobe zur Verwechslung: Haette jemand die Steifigkeitswerte
        /// anstelle der Nachgiebigkeit in die Darstellung gegeben, waere die
        /// Reihenfolge umgekehrt. Dieser Test haelt fest, dass das auffaellt
        /// — er beschreibt den Fehlerfall, nicht das richtige Verhalten.
        /// </summary>
        [Test]
        public void MitVertauschtenGroessenKipptDieAussage()
        {
            double[] steifigkeiten = { 1.0 / Weich, 1.0 / Mittel, 1.0 / Steif };
            float[] falsch = ComplianceEllipsoidShape.SemiAxes(
                steifigkeiten, ComplianceEllipsoidShape.Reading.Deflection);

            Assert.Less(falsch[0], falsch[2],
                "Mit Steifigkeiten statt Nachgiebigkeiten zeigt die lange Achse "
                + "die steife Richtung — das ist die Verwechslung, um die es geht");
        }
    }
}
