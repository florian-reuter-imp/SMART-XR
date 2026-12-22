using System;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;

namespace SmartXR.Workspace.Tests
{
    /// <summary>
    /// Prueft den Netzbau gegen eine Kugel: Dort kennt man Punktzahl,
    /// Dreieckszahl, Normalenrichtung und Volumen vorher.
    /// </summary>
    public class WorkspaceHullMeshTests
    {
        private static EnvelopeSample[] Kugel(int meridians, int parallels, float radius)
        {
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(meridians, parallels);
            var samples = new EnvelopeSample[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
                samples[i] = new EnvelopeSample { Direction = dirs[i], Radius = radius, Found = true };
            return samples;
        }

        // ── Masse ───────────────────────────────────────────────────────────

        [Test]
        public void OhneDeckelEntstehenZweiDreieckeJeViereck()
        {
            const int m = 12, p = 5;
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(m, p, 1f), m, p, closePoles: false);

            Assert.AreEqual(m * p, mesh.vertexCount);
            Assert.AreEqual(2 * m * (p - 1), mesh.triangles.Length / 3);
        }

        [Test]
        public void DieMasseDerGebackenenHuellenImProjektKommenWiederHeraus()
        {
            // 1152 Punkte und 2208 Dreiecke -- genau das, was in den
            // vorhandenen .asset-Dateien steht. Daran haengt, dass eine neu
            // gebackene Huelle dieselbe Form hat wie die alten.
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(48, 24, 1f), 48, 24, closePoles: false);

            Assert.AreEqual(1152, mesh.vertexCount);
            Assert.AreEqual(2208, mesh.triangles.Length / 3);
        }

        [Test]
        public void MitDeckelKommenZweiPunkteUndZweiDreieckskraenzeHinzu()
        {
            const int m = 12, p = 5;
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(m, p, 1f), m, p, closePoles: true);

            Assert.AreEqual(m * p + 2, mesh.vertexCount);
            Assert.AreEqual(2 * m * (p - 1) + 2 * m, mesh.triangles.Length / 3);
        }

        // ── Wicklung ───────────────────────────────────────────────────────

        [Test]
        public void AlleDreieckeZeigenNachAussen()
        {
            // Der Fehler, den dieser Test faengt, ist der haeufigste beim
            // Netzbau: Eine verdrehte Wicklung sieht aus wie eine
            // unsichtbare Huelle, weil Unity die Rueckseiten wegwirft -- und
            // man sucht den Fehler dann im Material.
            const int m = 16, p = 8;
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(m, p, 0.9f), m, p, closePoles: true);

            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;

            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                Vector3 centroid = (a + b + c) / 3f;

                Assert.Greater(Vector3.Dot(normal, centroid), 0f,
                    $"Dreieck {i / 3} zeigt nach innen.");
            }
        }

        [Test]
        public void AuchDerUntereDeckelZeigtNachAussen()
        {
            // Der Randfall fuer sich: Am unteren Pol muss die Wicklung
            // andersherum laufen als am oberen. Wer das uebersieht, bekommt
            // eine Huelle, die von unten offen aussieht.
            const int m = 10, p = 4;
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(m, p, 1f), m, p, closePoles: true);

            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;

            int untenGeprueft = 0;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 centroid = (a + b + c) / 3f;
                if (centroid.y > -0.5f) continue;

                Assert.Greater(Vector3.Dot(Vector3.Cross(b - a, c - a), centroid), 0f);
                untenGeprueft++;
            }

            Assert.Greater(untenGeprueft, 0, "Es muss Dreiecke unten gegeben haben.");
        }

        // ── Nicht gefundene Richtungen ─────────────────────────────────────

        [Test]
        public void KeinDreieckBeruehrtEineNichtGefundeneRichtung()
        {
            // Sonst zieht das Netz eine Spitze bis in den Ursprung. Das sieht
            // aus wie eine Einkerbung im Arbeitsraum und ist ein Fehler im
            // Netz.
            const int m = 12, p = 5;
            EnvelopeSample[] samples = Kugel(m, p, 1f);

            int[] fehlen = { 0, 7, 2 * m + 3, m * p - 1 };
            foreach (int i in fehlen)
            {
                samples[i].Found = false;
                samples[i].Radius = 0f;
            }

            Mesh mesh = WorkspaceHullMesh.Build(samples, m, p, closePoles: true);

            foreach (int index in mesh.triangles)
            {
                Assert.IsFalse(Array.IndexOf(fehlen, index) >= 0,
                    $"Punkt {index} war nicht gefunden und steckt doch in einem Dreieck.");
            }
        }

        [Test]
        public void EinLochKostetNurDieDreieckeAnSeinemRand()
        {
            // Die Gegenprobe zum vorigen Test: Das Netz soll ein Loch
            // bekommen, nicht zerfallen.
            const int m = 16, p = 6;
            EnvelopeSample[] voll = Kugel(m, p, 1f);
            Mesh ganz = WorkspaceHullMesh.Build(voll, m, p, closePoles: false);

            EnvelopeSample[] mitLoch = Kugel(m, p, 1f);
            mitLoch[2 * m + 5].Found = false;

            Mesh loechrig = WorkspaceHullMesh.Build(mitLoch, m, p, closePoles: false);

            int verloren = ganz.triangles.Length / 3 - loechrig.triangles.Length / 3;

            // Ein Gitterpunkt im Inneren steckt in sechs Dreiecken: drei im
            // Viereck links-oben-Richtung, drei rechts-unten.
            Assert.AreEqual(6, verloren,
                "Ein fehlender Punkt im Inneren kostet genau seine sechs Dreiecke.");
        }

        [Test]
        public void OhneJedenTrefferEntstehtEinLeeresNetzUndKeinKnoten()
        {
            const int m = 8, p = 4;
            EnvelopeSample[] samples = Kugel(m, p, 1f);
            for (int i = 0; i < samples.Length; i++) samples[i].Found = false;

            Mesh mesh = WorkspaceHullMesh.Build(samples, m, p, closePoles: true);

            Assert.AreEqual(0, mesh.triangles.Length, "Nichts gefunden, nichts zu zeichnen.");
            Assert.AreEqual(m * p, mesh.vertexCount,
                "Die Punkte bleiben, damit der Index weiter auf die Richtung zeigt.");
        }

        [Test]
        public void EineLeerePolzeileErzeugtKeinenDeckel()
        {
            const int m = 10, p = 4;
            EnvelopeSample[] samples = Kugel(m, p, 1f);
            for (int col = 0; col < m; col++) samples[col].Found = false;

            Mesh mesh = WorkspaceHullMesh.Build(samples, m, p, closePoles: true);

            // Nur ein Deckelpunkt -- der untere. Oben gab es nichts zu
            // mitteln, also auch keinen geschaetzten Pol.
            Assert.AreEqual(m * p + 1, mesh.vertexCount);
        }

        // ── Volumen ────────────────────────────────────────────────────────

        [Test]
        public void DasVolumenEinerKugelStimmtUndBleibtDarunter()
        {
            const float r = 0.75f;
            Mesh mesh = WorkspaceHullMesh.Build(Kugel(48, 24, r), 48, 24, closePoles: true);

            float exakt = 4f / 3f * Mathf.PI * r * r * r;
            float gemessen = WorkspaceHullMesh.EnclosedVolume(mesh);

            Assert.Less(gemessen, exakt,
                "Ein einbeschriebenes Vielflaechner-Netz muss unter der Kugel bleiben.");
            Assert.Greater(gemessen, exakt * 0.99f,
                "Bei 48 x 24 darf der Unterschied kein Prozent sein.");
        }

        [Test]
        public void DasVolumenWaechstMitDerDrittenPotenz()
        {
            Mesh klein = WorkspaceHullMesh.Build(Kugel(24, 12, 0.5f), 24, 12);
            Mesh gross = WorkspaceHullMesh.Build(Kugel(24, 12, 1.0f), 24, 12);

            Assert.AreEqual(8f,
                WorkspaceHullMesh.EnclosedVolume(gross) / WorkspaceHullMesh.EnclosedVolume(klein),
                0.01f);
        }

        [Test]
        public void EinLeeresNetzHatKeinVolumen()
        {
            Assert.AreEqual(0f, WorkspaceHullMesh.EnclosedVolume(null));
        }

        // ── Falsche Aufrufe ────────────────────────────────────────────────

        [Test]
        public void EineFalschePunktzahlWirdAbgelehnt()
        {
            // Der Fehler, der sonst als wirre Form endet: Gittermasse und
            // Abtastwerte passen nicht zusammen.
            EnvelopeSample[] samples = Kugel(12, 5, 1f);

            ArgumentException e = Assert.Throws<ArgumentException>(
                () => WorkspaceHullMesh.Build(samples, 12, 6));
            Assert.IsTrue(e.Message.Contains("60"), "Die Meldung soll die Zahlen nennen.");
        }

        [Test]
        public void ZuKleineGittermasseWerdenAbgelehnt()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => WorkspaceHullMesh.Build(new EnvelopeSample[8], 2, 4));
            Assert.Throws<ArgumentOutOfRangeException>(
                () => WorkspaceHullMesh.Build(new EnvelopeSample[8], 8, 1));
        }

        [Test]
        public void EinUebergebenesNetzWirdWiederverwendet()
        {
            // Beim Nachstellen im Editor sonst ein neues Netz je Bild -- und
            // der Speicher laeuft voll, weil Unity Netze nicht einsammelt.
            var vorhanden = new Mesh();
            Mesh ergebnis = WorkspaceHullMesh.Build(Kugel(8, 4, 1f), 8, 4, true, vorhanden);

            Assert.AreSame(vorhanden, ergebnis);
        }
    }
}
