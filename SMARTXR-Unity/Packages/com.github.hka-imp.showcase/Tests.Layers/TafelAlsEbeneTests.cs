using SmartXR.Blocks;
using System.Collections;
using NUnit.Framework;
using TMPro;
using Unity.XR.CompositionLayers;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace SmartXR.Showcase.Layers.Tests
{
    /// <summary>
    /// Prueft den Versuch mit der Tafel als Compositor-Ebene an Stand 0,
    /// soweit das ohne Brille geht.
    ///
    /// WAS SICH OHNE BRILLE PRUEFEN LAESST
    /// -----------------------------------
    /// Ob es flimmert, nicht: Das entscheidet der Compositor der Quest. Aber
    /// alles, was davor kaputtgehen kann, und das ist das Meiste: dass ohne
    /// Brille die gewohnte Tafel bleibt, dass das Umschalten die Tafel unter
    /// die Ebene haengt und unversehrt zurueckbringt, auch zweimal, dass die
    /// Ebene unter der Szene liegt und dass ein schlafender Stand keine
    /// Ebene behaelt. Im Editor zeigt das Paket die Ebene nachgeahmt; eine
    /// Fehlermeldung dabei liesse den Test scheitern, das Pruefwerk achtet
    /// darauf.
    /// </summary>
    public class TafelAlsEbeneTests
    {
        private GameObject schau;
        private GameObject betrachter;

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
            ShowcaseChain.ResetFrames();
            BoardLayer.AvailabilityOverride = null;
            BoardLayer.CapacityOverride = null;
            BoardLayer.SetGlobalPreference(null);
        }

        /// <summary>
        /// Tut so, als liefe eine Brille mit Compositor. Ohne das gibt es im
        /// Test keine Ebenen mehr, auch nicht auf Wunsch.
        /// </summary>
        private static void MitCompositor() => BoardLayer.AvailabilityOverride = true;

        private IEnumerator SchauVorStandNull()
        {
            // Die Kamera zuerst, wie im Rundgang: Die Schau sucht ihren
            // Betrachter ueber Camera.main.
            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            betrachter.transform.position = ShowcaseStation.SlotPosition(0);

            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            for (int f = 0; f < 10; f++) yield return null;
        }

        private BoardLayer EbeneVonStandNull(out Transform wurzel)
        {
            wurzel = null;
            foreach (Transform t in schau.transform)
                if (t.name.StartsWith("00 ")) wurzel = t;
            Assert.IsNotNull(wurzel, "Stand 0 fehlt.");
            return TafelEbene(wurzel);
        }

        /// <summary>Die Ebene der Stationstafel (nicht der Lektion) an einer Wurzel.</summary>
        private static BoardLayer TafelEbene(Transform wurzel)
        {
            foreach (BoardLayer e in wurzel.GetComponents<BoardLayer>())
                if (e.Board != null && e.Board.name == "Tafel") return e;
            Assert.Fail($"{wurzel.name}: keine Ebene fuer die Tafel.");
            return null;
        }

        private static string Beschriftung(Transform wurzel)
        {
            foreach (Button b in wurzel.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null && t.text.StartsWith("All panels:")) return t.text;
            }
            return null;
        }

        [Test]
        public void LochshaderLiegtBei()
        {
            var shader = Resources.Load<Shader>(BoardLayer.HoleShader);
            Assert.IsNotNull(shader, "Der Lochshader fehlt unter Resources.");
            Assert.IsTrue(shader.isSupported, "Der Lochshader laeuft auf dieser Plattform nicht.");
        }

        [UnityTest]
        public IEnumerator OhneBrilleBleibtDieGewohnteTafel()
        {
            yield return SchauVorStandNull();
            BoardLayer ebene = EbeneVonStandNull(out Transform wurzel);

            Assert.IsFalse(BoardLayer.LayersAvailable, "Im Test laeuft keine Brille.");
            Assert.IsFalse(ebene.ShowsLayer);
            Assert.IsNull(ebene.LayerObject, "Ohne Bedarf darf keine Ebene angelegt werden.");
            Assert.AreEqual(BoardLayer.LabelUnavailable, Beschriftung(wurzel),
                            "Ohne Brille sagt der Knopf, warum es keine Ebenen gibt.");

            // Jeder Stand bietet seine Tafel an, aber nur Stand 0 traegt den
            // einen Umschalter, und ohne Brille ist keine Tafel Ebene.
            int staende = 0, umschalter = 0;
            foreach (Transform t in schau.transform)
            {
                if (t.name.Length < 3 || !char.IsDigit(t.name[0])) continue;
                staende++;
                Assert.IsFalse(TafelEbene(t).ShowsLayer, t.name);
                if (Beschriftung(t) != null) umschalter++;
            }
            Assert.Greater(staende, 1);
            Assert.AreEqual(1, umschalter, "Genau ein Umschalter fuer alle Tafeln.");
        }

        /// <summary>
        /// Befund aus dem Windows-Player mit Simulator: Tafeln als Ebene waren
        /// schwarz, und der Controller sprang beim Ziehen mit der Maus. Ohne
        /// Compositor darf deshalb auch die Wahl am Knopf keine Ebene bauen,
        /// und die Tafel behaelt keine Spiegelkamera als worldCamera (ueber
        /// die der Simulator die unsichtbare Tafel unter der Maus fand).
        /// </summary>
        [UnityTest]
        public IEnumerator OhneCompositorBautAuchDieWahlKeineEbene()
        {
            yield return SchauVorStandNull();
            BoardLayer ebene = EbeneVonStandNull(out Transform wurzel);
            Canvas tafel = ebene.Board;

            BoardLayer.SetGlobalPreference(true);
            Button knopf = null;
            foreach (Button b in wurzel.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null && t.text.StartsWith("All panels:")) knopf = b;
            }
            Assert.IsNotNull(knopf);
            knopf.onClick.Invoke();
            for (int f = 0; f < 5; f++) yield return null;

            Assert.IsFalse(BoardLayer.Wanted);
            Assert.IsFalse(ebene.ShowsLayer, "Ohne Compositor bleibt die Tafel in der Szene.");
            Assert.IsNull(ebene.LayerObject);
            Assert.IsNull(tafel.worldCamera, "Als Weltflaeche hat die Tafel keine Spiegelkamera.");
            Assert.AreSame(wurzel, tafel.transform.parent);
            Assert.AreEqual(BoardLayer.LabelUnavailable, Beschriftung(wurzel));
        }

        /// <summary>
        /// Beginnt oder endet die Sitzung der Brille waehrend der Schau, folgen
        /// die Tafeln binnen einer Sekunde: Ebene, sobald es einen Compositor
        /// gibt, Weltflaeche, sobald er weg ist (sonst bliebe das schwarze
        /// Loch), und wieder Ebene, wenn er zurueckkommt.
        /// </summary>
        [UnityTest]
        public IEnumerator SitzungBeginntUndEndetZurLaufzeit()
        {
            yield return SchauVorStandNull();
            BoardLayer ebene = EbeneVonStandNull(out Transform wurzel);
            Assert.IsFalse(ebene.ShowsLayer);

            MitCompositor();
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.IsTrue(ebene.ShowsLayer, "Sitzung begonnen: Die Tafel wird Ebene.");
            Assert.AreEqual(BoardLayer.LabelLayer, Beschriftung(wurzel));

            BoardLayer.AvailabilityOverride = false;
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.IsFalse(ebene.ShowsLayer, "Sitzung beendet: Die Tafel muss zurueck in die Szene.");
            Assert.IsNull(ebene.LayerObject);
            Assert.IsNull(ebene.Board.worldCamera);
            Assert.AreEqual(BoardLayer.LabelUnavailable, Beschriftung(wurzel));

            MitCompositor();
            yield return new WaitForSecondsRealtime(1.3f);
            Assert.IsTrue(ebene.ShowsLayer, "Sitzung wieder da: wieder Ebene.");

            BoardLayer.SetGlobalPreference(false);
            yield return null;
        }

        [UnityTest]
        public IEnumerator UmschaltenBringtDieTafelUnversehrtZurueck()
        {
            BoardLayer.SetGlobalPreference(false);
            MitCompositor();
            yield return SchauVorStandNull();
            BoardLayer ebene = EbeneVonStandNull(out Transform wurzel);

            Canvas tafel = null;
            foreach (Canvas c in wurzel.GetComponentsInChildren<Canvas>(true))
                if (c.name == "Tafel") tafel = c;
            Assert.IsNotNull(tafel);

            Vector3 pos = tafel.transform.position;
            Quaternion rot = tafel.transform.rotation;
            Vector3 skala = tafel.transform.lossyScale;
            int schicht = tafel.gameObject.layer;

            for (int runde = 0; runde < 2; runde++)
            {
                ebene.SetPreference(true);
                for (int f = 0; f < 5; f++) yield return null;

                Assert.IsTrue(ebene.ShowsLayer, $"Runde {runde}: Ebene nicht an.");
                Assert.AreEqual(BoardLayer.LabelLayer, Beschriftung(wurzel));
                Assert.AreSame(ebene.LayerObject.transform, tafel.transform.parent,
                               $"Runde {runde}: Tafel haengt nicht unter der Ebene.");
                Assert.AreEqual(0, tafel.transform.GetSiblingIndex(),
                                "Der Spiegel nimmt das erste Kind als Canvas.");
                Assert.Less(Vector3.Distance(pos, ebene.LayerObject.transform.position), 1e-4f,
                            "Die Ebene muss genau dort haengen, wo die Tafel hing.");
                Assert.Less(Quaternion.Angle(rot, ebene.LayerObject.transform.rotation), 0.01f);

                var schicht0 = ebene.LayerObject.GetComponent<CompositionLayer>();
                Assert.IsNotNull(schicht0);
                if (ebene.IsUnderlay)
                    Assert.Less(schicht0.Order, 0, "Die Ebene muss unter der Szene liegen.");

                Assert.IsNotNull(tafel.worldCamera,
                                 $"Runde {runde}: Der Spiegel rendert die Tafel nicht.");
                Assert.IsTrue(tafel.worldCamera.enabled);
                Assert.IsNotNull(tafel.worldCamera.targetTexture);

                ebene.SetPreference(false);
                for (int f = 0; f < 3; f++) yield return null;

                Assert.IsFalse(ebene.ShowsLayer, $"Runde {runde}: Ebene nicht aus.");
                Assert.AreEqual(BoardLayer.LabelScene, Beschriftung(wurzel));
                Assert.AreSame(wurzel, tafel.transform.parent,
                               $"Runde {runde}: Tafel nicht zurueck am Stand.");
                Assert.Less(Vector3.Distance(pos, tafel.transform.position), 1e-4f);
                Assert.Less(Quaternion.Angle(rot, tafel.transform.rotation), 0.01f);
                Assert.Less(Vector3.Distance(skala, tafel.transform.lossyScale), 1e-7f);
                Assert.AreEqual(schicht, tafel.gameObject.layer,
                                "Die Tafel muss zurueck auf ihre Schicht, sonst sieht "
                                + "die Hauptkamera sie nicht.");
                Assert.IsNull(tafel.worldCamera);
                Assert.IsNull(ebene.LayerObject, "Die Ebene wird abgebaut und gibt ihre Schicht frei.");
            }
        }

        [UnityTest]
        public IEnumerator SchlafenderStandGibtDieEbeneAb()
        {
            BoardLayer.SetGlobalPreference(false);
            MitCompositor();
            yield return SchauVorStandNull();
            BoardLayer ebene = EbeneVonStandNull(out Transform wurzel);

            ebene.SetPreference(true);
            for (int f = 0; f < 5; f++) yield return null;
            Assert.IsTrue(ebene.ShowsLayer);

            // In die Mitte: Kein Stand ist mehr wach.
            betrachter.transform.position = Vector3.zero;
            for (int f = 0; f < 3; f++) yield return null;

            Assert.IsFalse(ebene.ShowsLayer, "Ein schlafender Stand darf keine Ebene halten.");
            Assert.IsNull(ebene.LayerObject);

            // Zurueck an den Stand: Die Wahl gilt weiter.
            betrachter.transform.position = ShowcaseStation.SlotPosition(0);
            for (int f = 0; f < 5; f++) yield return null;
            Assert.IsTrue(ebene.ShowsLayer, "Die Wahl am Knopf muss das Schlafen ueberstehen.");

            ebene.SetPreference(false);
            yield return null;
        }

        /// <summary>
        /// Der eine Umschalter gilt fuer alle Tafeln, und Ebenen hat nur der
        /// wache Stand. Geht man mit Ebenen an den Ring entlang, darf hinter
        /// einem keine Ebene stehen bleiben: Jede belegt eine der wenigen
        /// freien Unity-Schichten fuer ihre Kamera.
        /// </summary>
        [UnityTest]
        public IEnumerator EinUmschalterFuerAlleUndNurDerWacheStand()
        {
            yield return SchauVorStandNull();
            EbeneVonStandNull(out Transform null0);
            // Erst die Wahl "Szene", dann kommt der Compositor: Die Wahl gilt.
            BoardLayer.SetGlobalPreference(false);
            MitCompositor();

            // Der Knopf an Stand 0 schaltet alle.
            Button knopf = null;
            foreach (Button b in null0.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t != null && t.text.StartsWith("All panels:")) knopf = b;
            }
            Assert.IsNotNull(knopf);
            knopf.onClick.Invoke();
            Assert.AreEqual(true, BoardLayer.GlobalPreference);
            Assert.AreEqual(BoardLayer.LabelLayer, Beschriftung(null0));

            var wurzeln = new System.Collections.Generic.List<Transform>();
            foreach (Transform t in schau.transform)
                if (t.name.Length > 3 && char.IsDigit(t.name[0]) && char.IsDigit(t.name[1])) wurzeln.Add(t);

            int besucht = 0;
            foreach (Transform wach in wurzeln)
            {
                if (wach.name.Contains("ROS")) continue;   // baut eine Verbindung auf, siehe RundgangTests
                if (++besucht > 6) break;
                betrachter.transform.position = wach.position;
                for (int f = 0; f < 5; f++) yield return null;

                int an = 0;
                foreach (BoardLayer e in schau.GetComponentsInChildren<BoardLayer>(true))
                {
                    bool hier = e.transform == wach;
                    if (e.ShowsLayer) an++;
                    Assert.AreEqual(hier, e.ShowsLayer, $"{e.name}: Ebene an einem {(hier ? "wachen" : "schlafenden")} Stand.");
                    if (!hier) Assert.IsNull(e.LayerObject, $"{e.name}: Ebene nicht abgebaut.");
                }
                Assert.LessOrEqual(an, 2, "Hoechstens Tafel und Lektion des wachen Standes.");
            }

            knopf.onClick.Invoke();
            Assert.AreEqual(false, BoardLayer.GlobalPreference);
            foreach (BoardLayer e in schau.GetComponentsInChildren<BoardLayer>(true))
                Assert.IsFalse(e.ShowsLayer);
        }

        private int ZeigenEbene()
        {
            int n = 0;
            foreach (BoardLayer e in schau.GetComponentsInChildren<BoardLayer>(true))
            {
                if (e.ShowsLayer) n++;
                else Assert.IsNull(e.LayerObject, e.DisplayName + ": Weltflaeche, aber die Ebene steht noch.");
            }
            return n;
        }

        /// <summary>
        /// Mehr Tafeln, als es Ebenen gibt: Der Vermittler gibt so viele
        /// Ebenen aus, wie Platz ist (Kapazitaet, sonst die freien
        /// Unity-Schichten), der Rest bleibt Weltflaeche. Die juengste Tafel
        /// bekommt die Ebene, und wird sie frei, bekommt sie die naechste.
        /// </summary>
        [UnityTest]
        public IEnumerator MehrTafelnAlsKapazitaetRestAlsWeltflaeche()
        {
            BoardLayer.CapacityOverride = 1;
            MitCompositor();
            BoardLayer.SetGlobalPreference(true);
            yield return SchauVorStandNull();
            for (int f = 0; f < 5; f++) yield return null;
            Assert.AreEqual(1, ZeigenEbene(), "Eine Ebene, auch wenn Stand 0 mehr Tafeln hat.");

            // Ein zweiter wacher Stand mit Tafel, ausserhalb des Rings.
            var extra = new ShowcaseStation(schau.transform, 15, "Extra", "Second board.");
            BoardLayerHook.Offer(extra, extra.Board);
            extra.Wake();
            for (int f = 0; f < 3; f++) yield return null;
            BoardLayer extraEbene = TafelEbene(extra.Root);
            Assert.IsTrue(extraEbene.ShowsLayer, "Die juengste Tafel bekommt die Ebene.");
            Assert.AreEqual(1, ZeigenEbene(), "Der Rest faellt auf die Weltflaeche zurueck.");
            Assert.AreEqual(1, ResourceArbiter.Capacity(ResourceKey.Layers));

            extra.Sleep();
            for (int f = 0; f < 3; f++) yield return null;
            Assert.IsFalse(extraEbene.ShowsLayer);
            Assert.AreEqual(1, ZeigenEbene(), "Frei geworden: Stand 0 bekommt sie zurueck.");

            BoardLayer.CapacityOverride = null;
            for (int f = 0; f < 3; f++) yield return null;
        }

        /// <summary>
        /// Globale Einstellungen haben einen Bedienort: Den Schalter zeigt, wer
        /// den Anspruch auf die Einstellung haelt. In der Schau ist das Stand 0,
        /// genau einmal; beansprucht ein anderer mit Vorrang, verschwindet der
        /// Schalter, und er kommt zurueck, sobald der andere freigibt.
        /// </summary>
        [UnityTest]
        public IEnumerator SchalterZeigtNurDerBesitzerDesBedienorts()
        {
            yield return SchauVorStandNull();
            Button ebenen = null, rahmen = null;
            int zahlEbenen = 0, zahlRahmen = 0;
            foreach (Button b in schau.GetComponentsInChildren<Button>(true))
            {
                var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
                if (t == null) continue;
                if (t.text.StartsWith("All panels:")) { ebenen = b; zahlEbenen++; }
                if (t.text.StartsWith("Frames:")) { rahmen = b; zahlRahmen++; }
            }
            Assert.AreEqual(1, zahlEbenen, "Ein Schalter fuer die Tafeln.");
            Assert.AreEqual(1, zahlRahmen, "Ein Schalter fuer die Rahmen.");
            Assert.IsTrue(ebenen.gameObject.activeSelf && rahmen.gameObject.activeSelf);
            Assert.IsNotNull(ResourceArbiter.OwnerOf(ResourceKey.Setting(BoardLayer.PanelsAsLayersSetting)));

            var lehrer = new NamedOwner("Teacher console");
            Claim c = ResourceArbiter.Request(lehrer, ResourceKey.Setting(BoardLayer.PanelsAsLayersSetting), priority: 5);
            Assert.IsTrue(c.IsGranted);
            Assert.IsFalse(ebenen.gameObject.activeSelf, "Ein anderer Besitzer zeigt den Schalter.");
            Assert.IsTrue(rahmen.gameObject.activeSelf, "Die andere Einstellung bleibt.");

            c.Release();
            Assert.IsTrue(ebenen.gameObject.activeSelf, "Freigegeben: der Schalter ist wieder da.");
            yield return null;
        }
    }
}
