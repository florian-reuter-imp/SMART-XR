using System.Collections;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Trifft der Fuenfachserstand sein eigenes Ziel, und bewegt er sich
    /// dabei?
    ///
    /// WARUM ES DIESEN TEST BRAUCHT
    /// ----------------------------
    /// Weil ein gruener Test einen offensichtlichen Fehler durchgelassen hat,
    /// und das ist der schlimmere von beiden Befunden.
    ///
    /// In der Brille war am 11.11. zu sehen: *"die gelbe kugel und die frames
    /// soll/erreichbar liegen auseinander. der so101 rendert aber bewegt sich
    /// nicht"*. Gemessen waren das 32 bis 66 cm Abstand und <b>null</b> von
    /// zwoelf loesbaren Stellen.
    ///
    /// <see cref="ModellFolgtSkelettTests"/> war trotzdem gruen, und zu
    /// Recht: Er befiehlt Gelenkwinkel und prueft, dass das Modell ihnen
    /// folgt. Das tat es. Was er nicht prueft, ist, ob der <b>Stand</b>
    /// ueberhaupt Winkel befiehlt. Ein Test, der die Mechanik hinter einem
    /// Stand prueft, sagt nichts darueber, ob der Stand sie benutzt.
    ///
    /// Dieser Test geht deshalb den Weg des Betrachters: Kamera an den Platz
    /// stellen, den Stand wecken, ihn laufen lassen und nachsehen, <b>was
    /// dabei im Raum passiert</b>.
    ///
    /// WAS ER PRUEFT
    /// -------------
    /// Zwei Dinge, und beide waeren vorher durchgefallen:
    ///
    /// 1. <b>Die Kugel und der Werkzeugpunkt liegen beieinander.</b>
    ///    <c>FiveAxisIk</c> hat die Rangfolge Position vor Ausrichtung, also
    ///    muss der Punkt getroffen werden. Liegen beide auseinander, ist
    ///    entweder der Rahmen verwechselt oder der Loeser der falsche.
    /// 2. <b>Der Werkzeugpunkt wandert.</b> Ein Arm, der sein Ziel trifft
    ///    und dabei stillsteht, zeigt nichts.
    /// </summary>
    public class FuenfachsstandTests
    {
        /// <summary>
        /// Wie weit Kugel und Werkzeugpunkt auseinanderliegen duerfen.
        /// <c>FiveAxisIk.PositionTolerance</c> ist 2 mm; 5 mm lassen Raum
        /// fuer die Stellen der Bahn, an denen der Arm knapp nicht hinkommt,
        /// ohne einen verwechselten Rahmen durchzulassen -- der kostet
        /// Dezimeter.
        /// </summary>
        private const float Schranke = 0.005f;

        /// <summary>
        /// Wie weit der Werkzeugpunkt im beobachteten Fenster mindestens
        /// wandern muss. Der gefundene Bahnradius liegt bei 5 cm, ein
        /// Viertelbogen ist also einige Zentimeter. 2 cm sind deutlich
        /// weniger und trennen trotzdem sicher von „steht still".
        /// </summary>
        private const float MindestWeg = 0.02f;

        private GameObject schau;
        private GameObject betrachter;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator FuenfachsstandTrifftSeinZiel()
        {
            yield return ShowcaseRobots.Load();

            // Die Kamera zuerst: Die Schau sucht sich ihren Betrachter beim
            // Aufbauen. Sie steht genau auf dem Platz des Standes, damit
            // dieser und nur dieser wach wird.
            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            yield return null;

            Transform stand = Stand(schau.transform, "Five-axis arm");
            if (stand == null)
            {
                Assert.Ignore("Kein Stand 'Five-axis arm' auf dem Ring.");
                yield break;
            }

            betrachter.transform.position = stand.position;

            Transform kugel = stand.Find("Buehne/Ziel");
            Transform werkzeug = stand.Find("Buehne/Kette/Werkzeug");
            Assert.IsNotNull(kugel, "Der Stand hat keine Zielkugel 'Ziel'.");
            Assert.IsNotNull(werkzeug,
                             "Der Stand hat kein Skelett mit Knoten 'Werkzeug'.");

            // Ein paar Bilder zum Wachwerden, dann messen.
            for (int f = 0; f < 5; f++) yield return null;

            var bericht = new StringBuilder();
            bericht.AppendLine("Fuenfachserstand, Kugel gegen Werkzeugpunkt:");

            float groesster = 0f;
            Vector3 ersterOrt = werkzeug.position;
            float weg = 0f;
            Vector3 vorher = ersterOrt;

            // 120 Bilder und nicht 30: Die Bahn hat 5 cm Radius und braucht
            // rund sieben Sekunden fuer einen Umlauf. In einer halben Sekunde
            // ist der Weg kleiner als die Schranke, und dann faellt ein
            // laufender Stand durch, ohne dass etwas kaputt ist.
            // Nach Zeit und nicht nach Bildern: Im Batch dauert ein Bild
            // mit dem schnelleren Loeser unter einer Millisekunde, und 120
            // Bilder waren am 13.11. nur 3 mm Weg.
            float messEnde = Time.time + 3f;
            for (int probe = 0; Time.time < messEnde && probe < 200000; probe++)
            {
                yield return null;

                float abstand = Vector3.Distance(kugel.position, werkzeug.position);
                groesster = Mathf.Max(groesster, abstand);
                weg += Vector3.Distance(vorher, werkzeug.position);
                vorher = werkzeug.position;

                if (probe % 24 == 0)
                    bericht.AppendLine($"  Probe {probe,2}: Kugel {kugel.position}  "
                                       + $"Werkzeug {werkzeug.position}  "
                                       + $"Abstand {abstand * 1000f:F1} mm");
            }

            bericht.AppendLine($"Groesster Abstand {groesster * 1000f:F1} mm "
                               + $"(Schranke {Schranke * 1000f:F0} mm)");
            bericht.AppendLine($"Zurueckgelegter Weg {weg * 1000f:F1} mm "
                               + $"(mindestens {MindestWeg * 1000f:F0} mm)");
            Debug.Log(bericht.ToString());

            Assert.Less(groesster, Schranke,
                        "Kugel und Werkzeugpunkt liegen auseinander. Das ist "
                        + "entweder ein verwechselter Rahmen oder der falsche "
                        + "Loeser. " + bericht);
            Assert.Greater(weg, MindestWeg,
                           "Der Werkzeugpunkt steht still. Der Loeser findet "
                           + "vermutlich keine Loesung. " + bericht);
        }

        /// <summary>
        /// Der Stand mit diesem Titel. Gesucht ueber den Namen, weil seine
        /// Nummer von der Reihenfolge abhaengt und die sich aendern darf.
        /// </summary>
        private static Transform Stand(Transform wurzel, string titel)
        {
            foreach (Transform t in wurzel)
                if (t.name.EndsWith(titel)) return t;
            return null;
        }
    }
}
