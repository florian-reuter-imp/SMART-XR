using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Rendert jeden Stand aus der Sicht eines Betrachters in PNG-Dateien.
    ///
    /// WOZU
    /// ----
    /// Drei Brillenrunden lang kamen Befunde wie *"der text ist noch
    /// deutlich zu gross. mach dir da mal ein bild von"*. Ein Test, der
    /// Zahlen prueft, sieht keine Schriftgroesse, keine weisse Achse und
    /// keine Tafel von hinten. Dieser hier macht Bilder, und wer die Schau
    /// nicht aufsetzen kann, sieht trotzdem, was der Betrachter sieht.
    ///
    /// Er laeuft nur, wenn die Umgebungsvariable <see cref="Variable"/>
    /// einen Ordner nennt. Sonst meldet er sich als uebersprungen und
    /// kostet nichts. Er prueft nichts ausser, dass die Bilder nicht
    /// schwarz sind; das Urteil faellt, wer sie ansieht.
    ///
    /// Je Stand drei Bilder: der Ueberblick von dort, wo der Betrachter
    /// steht, die Tafel und das Bedienfeld. Dazu einmal die Rueckseite
    /// einer Tafel, denn genau die war der Befund.
    /// </summary>
    public class SchaubilderTests
    {
        public const string Variable = "SMARTXR_SCHAUBILDER";

        private const int Breite = 1600;
        private const int Hoehe = 1000;

        /// <summary>Bilder, bevor das erste Foto faellt: Der Arm soll sich bewegt haben.</summary>
        private const int Vorlauf = 90;

        private GameObject schau;
        private GameObject betrachter;
        private RenderTexture ziel;
        private Texture2D bild;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            if (ziel != null) Object.Destroy(ziel);
            if (bild != null) Object.Destroy(bild);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator JederStandImBild()
        {
            string ordner = System.Environment.GetEnvironmentVariable(Variable);
            if (string.IsNullOrEmpty(ordner))
            {
                Assert.Ignore($"{Variable} ist nicht gesetzt, keine Bilder.");
                yield break;
            }
            Directory.CreateDirectory(ordner);

            // DER SIMULATOR DER TOOLKIT
            // -------------------------
            // Ohne Brille stellt SimulatorBootstrap nach fuenf Sekunden den
            // XRInteractionSimulator der Toolkit auf, und der wirft im
            // Batchbetrieb in jedem Takt eine NullReferenceException, weil
            // er keine Maus und kein XR Origin findet. Der erste Bildlauf
            // brach damit bei Stand 12 ab. Hier zaehlt nur das Bild; der
            // Simulator wird abgeschaltet, sobald er auftaucht, und seine
            // Meldungen lassen den Test nicht durchfallen.
            LogAssert.ignoreFailingMessages = true;

            yield return ShowcaseRobots.Load();

            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            var kamera = betrachter.GetComponent<Camera>();
            kamera.fieldOfView = 70f;
            kamera.nearClipPlane = 0.05f;
            kamera.clearFlags = CameraClearFlags.SolidColor;
            kamera.backgroundColor = new Color(0.12f, 0.13f, 0.16f);

            ziel = new RenderTexture(Breite, Hoehe, 24);
            bild = new Texture2D(Breite, Hoehe, TextureFormat.RGB24, false);

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            SimulatorAbschalten();
            yield return null;

            var staende = new List<Transform>();
            foreach (Transform t in schau.transform)
                if (t.name.Length > 3 && char.IsDigit(t.name[0])) staende.Add(t);
            Assert.Greater(staende.Count, 0, "Kein Stand auf dem Ring.");

            var bericht = new StringBuilder();
            bericht.AppendLine($"Schaubilder nach {ordner}:");

            foreach (Transform stand in staende)
            {
                // Der Betrachter steht 2,2 m vor dem Stand, zur Ringmitte
                // hin (das ist -z), in Augenhoehe, und sieht auf die Buehne.
                Stellen(stand, new Vector3(0f, ShowcaseRig.EyeHeight, -2.2f),
                        new Vector3(0f, ShowcaseStation.ContentHeight + 0.15f, 0f), 70f);
                for (int f = 0; f < Vorlauf; f++)
                {
                    SimulatorAbschalten();
                    yield return null;
                }
                Knipsen(kamera, Pfad(ordner, stand, "ueberblick"), bericht);

                // Die Tafel, von dort, wo man sie liest.
                Vector3 tafel = new Vector3(ShowcaseStation.BoardSide,
                                            ShowcaseStation.BoardHeight,
                                            ShowcaseStation.BoardDistance);
                Stellen(stand, tafel + new Vector3(0f, 0.05f, -1.3f), tafel, 50f);
                yield return null;
                yield return null;
                Knipsen(kamera, Pfad(ordner, stand, "tafel"), bericht);

                // Das Bedienfeld gegenueber.
                Vector3 feld = new Vector3(-ShowcaseStation.BoardSide,
                                           ShowcaseStation.BoardHeight - 0.05f,
                                           ShowcaseStation.BoardDistance);
                Stellen(stand, feld + new Vector3(0f, 0.05f, -1.3f), feld, 50f);
                yield return null;
                yield return null;
                Knipsen(kamera, Pfad(ordner, stand, "bedienfeld"), bericht);
            }

            // Einmal von hinten auf die Tafel des ersten Standes: Dort muss
            // jetzt eine Rueckwand sein und keine spiegelverkehrte Schrift.
            {
                Transform stand = staende[0];
                Vector3 tafel = new Vector3(ShowcaseStation.BoardSide,
                                            ShowcaseStation.BoardHeight,
                                            ShowcaseStation.BoardDistance);
                Stellen(stand, tafel + new Vector3(0.3f, 0.1f, 1.3f), tafel, 50f);
                yield return null;
                yield return null;
                Knipsen(kamera, Pfad(ordner, stand, "tafel-von-hinten"), bericht);
            }

            Debug.Log(bericht.ToString());
        }

        /// <summary>
        /// Schaltet den Simulator der Toolkit ab, wo er auftaucht. Ueber den
        /// Typnamen, denn dieses Testpaket kennt die Toolkit nicht.
        /// </summary>
        private static void SimulatorAbschalten()
        {
            // Der Bootstrap ist HideAndDontSave und fuer FindObjectsByType
            // unsichtbar. Er stellt den Simulator nach fuenf Sekunden auf,
            // und dessen erster Takt wirft, bevor dieser Test ihn abschalten
            // kann. Also den Bootstrap selbst abraeumen, solange er wartet.
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
                if (go.name == "SmartXR Simulator Bootstrap") Object.Destroy(go);

            foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb != null && mb.enabled
                    && mb.GetType().Name == "XRInteractionSimulator")
                    mb.enabled = false;
            }
        }

        private void Stellen(Transform stand, Vector3 ort, Vector3 blickZiel, float sichtfeld)
        {
            Vector3 wo = stand.TransformPoint(ort);
            Vector3 wohin = stand.TransformPoint(blickZiel);
            betrachter.transform.position = wo;
            betrachter.transform.rotation = Quaternion.LookRotation(wohin - wo, Vector3.up);
            betrachter.GetComponent<Camera>().fieldOfView = sichtfeld;
        }

        private void Knipsen(Camera kamera, string pfad, StringBuilder bericht)
        {
            kamera.targetTexture = ziel;
            kamera.Render();
            RenderTexture.active = ziel;
            bild.ReadPixels(new Rect(0, 0, Breite, Hoehe), 0, 0);
            bild.Apply();
            RenderTexture.active = null;
            kamera.targetTexture = null;

            File.WriteAllBytes(pfad, bild.EncodeToPNG());

            // Nicht schwarz? Ein paar Hundert Proben genuegen fuer die Frage.
            float summe = 0f;
            int proben = 0;
            for (int y = 0; y < Hoehe; y += 50)
                for (int x = 0; x < Breite; x += 50)
                {
                    summe += bild.GetPixel(x, y).grayscale;
                    proben++;
                }
            float helligkeit = summe / proben;
            bericht.AppendLine($"  {Path.GetFileName(pfad)}  Helligkeit {helligkeit:F3}");
            Assert.Greater(helligkeit, 0.01f, $"Das Bild {pfad} ist schwarz.");
        }

        private static string Pfad(string ordner, Transform stand, string was)
        {
            string name = stand.name.Replace(' ', '-').Replace('/', '-');
            return Path.Combine(ordner, $"{name}-{was}.png");
        }
    }
}
