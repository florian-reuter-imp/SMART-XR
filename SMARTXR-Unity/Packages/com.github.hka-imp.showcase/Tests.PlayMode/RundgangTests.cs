using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Geht den Ring ab und laesst jeden Stand einmal laufen.
    ///
    /// WARUM DAS NOETIG WAR
    /// --------------------
    /// <c>SchauBautAufTests</c> prueft, dass die Staende <b>stehen</b>. Das
    /// ist weniger, als es klingt: Die Schau haelt immer nur <b>einen</b>
    /// Stand wach, naemlich den, vor dem der Betrachter steht. Ohne
    /// Betrachter laeuft also kein Takt, kein <c>anschalten</c> und kein
    /// <c>abschalten</c> -- und genau dort stecken die Fehler, die man in der
    /// Brille findet: ein Null-Verweis im Takt, ein Modell, das beim
    /// Anschalten fehlt, ein Aufraeumen, das zweimal zerstoert.
    ///
    /// Dieser Test stellt eine Kamera an jeden Platz, wartet ein paar Bilder
    /// und geht zurueck in die Mitte. Damit laufen Anschalten, Takt und
    /// Abschalten jedes Standes mindestens einmal durch. Das Pruefwerk laesst
    /// einen Play-Modus-Test bei einer unerwarteten Fehlermeldung oder
    /// Ausnahme scheitern: Der Rundgang braucht deshalb keine eigenen
    /// Behauptungen, um Fehler zu finden.
    ///
    /// DER STAND, DER AUSGELASSEN WIRD
    /// -------------------------------
    /// Die ROS-Schnittstelle. Ihr <c>anschalten</c> baut eine Verbindung nach
    /// 127.0.0.1:10000 auf, und laeuft dort kein Container, protokolliert der
    /// Connector Fehler, bis er aufgibt. Ein Test, der von einem laufenden
    /// Docker-Stapel abhaengt, ist kein Test, sondern eine Verabredung. Der
    /// Stand wird von Hand geprueft, und dieser Test sagt, dass er ihn
    /// ausgelassen hat.
    ///
    /// WAS IM PROTOKOLL STEHT
    /// ----------------------
    /// Je Platz eine Zeile mit dem Namen des Standes. Dazu alles, was die
    /// Staende selbst melden, waehrend sie wach sind -- zum Beispiel die
    /// Messung des Konventionsstandes aus dem Modul
    /// Vorwaertstransformation. Das Protokoll ist hier das Ergebnis, nicht
    /// die gruene Lampe.
    /// </summary>
    public class RundgangTests
    {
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
        public IEnumerator JederStandUeberstehtDenRundgang()
        {
            yield return ShowcaseRobots.Load();

            // Die Kamera zuerst: Die Schau sucht sich ihren Betrachter beim
            // ersten Update ueber Camera.main und merkt sich ihn. Wer sie
            // spaeter anlegt, wird nicht mehr gefunden.
            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";

            // Mitte: Von dort ist jeder Stand einen Radius weit weg, also
            // weiter als die Weckreichweite. Niemand ist wach.
            betrachter.transform.position = Vector3.zero;

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            for (int f = 0; f < 10; f++) yield return null;

            var namen = new List<string>();
            foreach (Transform t in schau.transform)
                if (t.name.Length > 2 && char.IsDigit(t.name[0])) namen.Add(t.name);
            namen.Sort();

            var bericht = new StringBuilder();
            int besucht = 0, ausgelassen = 0;

            foreach (string name in namen)
            {
                if (!int.TryParse(name.Substring(0, 2), out int nummer))
                {
                    bericht.AppendLine($"  {name}: Nummer nicht lesbar, ausgelassen");
                    ausgelassen++;
                    continue;
                }

                if (name.Contains("ROS"))
                {
                    bericht.AppendLine($"  {name}: ausgelassen, braucht einen "
                                       + "laufenden ROS-Endpunkt");
                    ausgelassen++;
                    continue;
                }

                // Genau auf den Platz: Naechster() misst den Abstand zur
                // Wurzel des Standes in der Ebene, und null ist der
                // kleinstmoegliche.
                betrachter.transform.position = ShowcaseStation.SlotPosition(nummer);

                // Ein Bild weckt, die weiteren lassen den Takt laufen. Dazu
                // ein Physikschritt, damit ein Modell seinem Antrieb folgen
                // kann.
                for (int f = 0; f < 8; f++) yield return null;
                yield return new WaitForFixedUpdate();
                for (int f = 0; f < 2; f++) yield return null;

                besucht++;
                bericht.AppendLine($"  {name}: wach gewesen, Takt gelaufen");

                // Zurueck in die Mitte, damit auch das Abschalten laeuft.
                betrachter.transform.position = Vector3.zero;
                for (int f = 0; f < 3; f++) yield return null;
            }

            Debug.Log($"[Rundgang] {besucht} Staende besucht, {ausgelassen} "
                      + $"ausgelassen.\n{bericht}");

            Assert.GreaterOrEqual(besucht, 10,
                $"Nur {besucht} Staende besucht, erwartet mindestens zehn.\n"
                + bericht);
        }
    }
}
