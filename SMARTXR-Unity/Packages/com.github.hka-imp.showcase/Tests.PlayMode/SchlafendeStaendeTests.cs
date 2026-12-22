using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Ein schlafender Stand zeigt auf seiner Buehne nichts, auch nicht,
    /// wenn seine Zeichner mit eigenem LateUpdate weiterzeichnen.
    ///
    /// Befund vom 16.11.: Auf den Ueberblicksbildern standen an den
    /// Nachbarstaenden Dreibeine, Beschriftungen und Boegen, obwohl nur der
    /// Stand vor dem Betrachter wach ist. Dieser Test geht den Ring ab wie
    /// <c>RundgangTests</c> und prueft an jedem Platz alle <b>anderen</b>
    /// Staende: Kein Renderer in ihrer Naehe darf an sein, ausser Sockel,
    /// Bodenmarke und den Flaechen der Tafeln.
    ///
    /// Gemessen wird ueber die Naehe und nicht ueber die Hierarchie, damit
    /// auch ein Zeichner auffaellt, der seine Linien gar nicht unter die
    /// Buehne haengt.
    /// </summary>
    public class SchlafendeStaendeTests
    {
        /// <summary>Wie weit um die Wurzel eines Standes gesucht wird, in der Ebene.</summary>
        private const float Umkreis = 1.4f;

        private static readonly string[] Feste =
            { "Tafel", "Bedienfeld", "Lektion", "Bodenmarke", "Roboterpodest" };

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
        public IEnumerator SchlafendeStaendeZeigenNichts()
        {
            // Wie im Bildtest: Der Simulator der Toolkit wirft im
            // Batchbetrieb, und um ihn geht es hier nicht.
            LogAssert.ignoreFailingMessages = true;

            yield return ShowcaseRobots.Load();

            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            betrachter.transform.position = Vector3.zero;

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            for (int f = 0; f < 10; f++) yield return null;

            var staende = new List<Transform>();
            foreach (Transform t in schau.transform)
                if (t.name.Length > 3 && char.IsDigit(t.name[0]) && char.IsDigit(t.name[1]))
                    staende.Add(t);
            Assert.Greater(staende.Count, 0, "Kein Stand auf dem Ring.");

            var befund = new StringBuilder();

            // Erst aus der Mitte: Dort schlaeft jeder Stand.
            for (int f = 0; f < 30; f++) yield return null;
            Pruefen(staende, null, "Mitte", befund);

            foreach (Transform wach in staende)
            {
                // Die ROS-Schnittstelle baut beim Wecken eine Verbindung auf;
                // siehe RundgangTests. Als Nachbar wird sie trotzdem geprueft.
                if (wach.name.Contains("ROS")) continue;

                betrachter.transform.position = wach.position;
                for (int f = 0; f < 30; f++) yield return null;
                Pruefen(staende, wach, wach.name, befund);
            }

            // GEGENPROBE
            // ----------
            // Ein Test, der nie rot war, beweist wenig. Also einmal ohne
            // Vorhang: Sein LateUpdate wird abgeschaltet, uebrig bleibt das
            // einmalige Abschalten beim Einschlafen, also die alte Fassung.
            // Das Ergebnis wird nur gemeldet und nicht gefordert; es haengt
            // davon ab, welche Staende eigene Zeichner haben. Mit gesetztem
            // SMARTXR_SCHAUBILDER gibt es dazu je ein Bild vom Nachbarstand,
            // mit und ohne Vorhang.
            Transform hier = Platz(staende, 12) ?? staende[0];
            Transform nachbar = Platz(staende, Nummer(hier) + 1) ?? staende[staende.Count - 1];
            betrachter.transform.position = hier.position;
            for (int f = 0; f < 30; f++) yield return null;
            Knipsen(hier, nachbar, "mit-vorhang");

            foreach (Transform stand in staende)
                foreach (MonoBehaviour mb in stand.GetComponents<MonoBehaviour>())
                    if (mb != null && mb.GetType().Name == "StageCurtain") mb.enabled = false;
            for (int f = 0; f < 30; f++) yield return null;
            var ohne = new StringBuilder();
            Pruefen(staende, hier, hier.name + ", ohne Vorhang", ohne);
            Knipsen(hier, nachbar, "ohne-vorhang");
            int zeilen = ohne.ToString().Split('\n').Length - 1;
            Debug.Log($"[Schlaf] Gegenprobe ohne Vorhang: {zeilen} sichtbare Renderer an "
                      + $"schlafenden Staenden.\n{ohne}");

            Assert.IsEmpty(befund.ToString(),
                "Sichtbares an schlafenden Staenden:\n" + befund);
        }

        private static int Nummer(Transform stand)
            => int.TryParse(stand.name.Substring(0, 2), out int n) ? n : -1;

        private static Transform Platz(List<Transform> staende, int nummer)
        {
            foreach (Transform t in staende)
                if (Nummer(t) == nummer) return t;
            return null;
        }

        /// <summary>
        /// Ein Bild vom Betrachter am Stand <paramref name="hier"/> hinueber
        /// zur Buehne von <paramref name="nachbar"/>, nur mit gesetztem
        /// SMARTXR_SCHAUBILDER.
        /// </summary>
        private void Knipsen(Transform hier, Transform nachbar, string was)
        {
            string ordner = System.Environment.GetEnvironmentVariable(SchaubilderTests.Variable);
            if (string.IsNullOrEmpty(ordner)) return;
            System.IO.Directory.CreateDirectory(ordner);

            var kamera = betrachter.GetComponent<Camera>();
            Vector3 auge = hier.TransformPoint(new Vector3(0f, ShowcaseRig.EyeHeight, -2.2f));
            Vector3 ziel = nachbar.TransformPoint(new Vector3(0f, ShowcaseStation.ContentHeight + 0.3f, 0f));
            Vector3 alt = betrachter.transform.position;
            Quaternion altDreh = betrachter.transform.rotation;
            betrachter.transform.SetPositionAndRotation(auge, Quaternion.LookRotation(ziel - auge));
            kamera.fieldOfView = 40f;

            var rt = new RenderTexture(1600, 1000, 24);
            var bild = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
            kamera.targetTexture = rt;
            kamera.Render();
            RenderTexture.active = rt;
            bild.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0);
            bild.Apply();
            RenderTexture.active = null;
            kamera.targetTexture = null;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(ordner,
                $"nachbar-{nachbar.name.Replace(' ', '-')}-{was}.png"), bild.EncodeToPNG());
            Object.Destroy(rt);
            Object.Destroy(bild);

            betrachter.transform.SetPositionAndRotation(alt, altDreh);
        }

        private static void Pruefen(List<Transform> staende, Transform wach, string wo,
                                    StringBuilder befund)
        {
            Renderer[] alle = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (Transform stand in staende)
            {
                if (stand == wach) continue;
                Vector3 mitte = stand.position;

                foreach (Renderer r in alle)
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (IstFest(r.transform, staende)) continue;

                    Bounds b = r.bounds;
                    if (b.extents.magnitude > 20f) continue; // der Boden
                    Vector3 d = b.center - mitte;
                    d.y = 0f;
                    if (d.magnitude > Umkreis) continue;

                    befund.AppendLine($"  [{wo}] an {stand.name}: {Pfad(r.transform)} ({r.GetType().Name})");
                }
            }
        }

        /// <summary>
        /// Teil der festen Ausstattung eines Standes, die auch im Schlaf zu
        /// sehen ist: Sockel, Bodenmarke und alles, was zu einer Flaeche
        /// gehoert (Tafeln, Tabellen und ihre Rueckwaende haengen an einer
        /// Canvas).
        /// </summary>
        private static bool IstFest(Transform t, List<Transform> staende)
        {
            if (t.GetComponentInParent<Canvas>(true) != null) return true;
            for (Transform k = t; k != null; k = k.parent)
            {
                if (k.parent == null || !staende.Contains(k.parent)) continue;
                return System.Array.IndexOf(Feste, k.name) >= 0;
            }
            return false;
        }

        private static string Pfad(Transform t)
        {
            string p = t.name;
            for (Transform k = t.parent; k != null; k = k.parent) p = k.name + "/" + p;
            return p;
        }
    }
}
