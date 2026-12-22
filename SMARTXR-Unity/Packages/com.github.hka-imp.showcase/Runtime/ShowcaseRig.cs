using System;
using System.Collections.Generic;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Verschafft der Schau einen Betrachter, ohne ein Projektobjekt zu
    /// kennen, und sagt, was sie von ihm erwartet.
    ///
    /// DAS PROBLEM
    /// -----------
    /// Die Schau braucht eine Kamera: Sie weckt den Stand, vor dem jemand
    /// steht, und ohne Kamera weckt sie immer denselben. Ein XR-Rig ist
    /// aber kein Paketinhalt. Die Rigs, die hier infrage kommen, liegen in
    /// den Beispielen der XR Interaction Toolkit und damit im
    /// <b>Projekt</b>.
    ///
    /// Trug die Szene des Pakets das Rig als Prefab-Instanz, verwies das
    /// Paket auf eine Projektdatei. Beim Empfaenger ist diese Datei nicht da,
    /// und er sieht ein fehlendes Prefab, ohne zu erfahren, welches.
    ///
    /// DIE DREI FAELLE
    /// ---------------
    /// Mehr gibt es nicht, und fuer jeden ist gesagt, was passiert:
    ///
    /// 1. <b>Das Rig steht beim Start in der Szene.</b> Der Normalfall im
    ///    Anwendungsprojekt. Erkannt wird es an einer eingeschalteten Kamera
    ///    mit dem Etikett <c>MainCamera</c>.
    /// 2. <b>Das Rig kommt spaeter</b>, weil das Projekt es nachlaedt. Dann
    ///    laeuft die Schau zunaechst mit der Ersatzkamera und <b>uebergibt,
    ///    sobald das echte Rig da ist</b>. Wer den Zeitpunkt kennt, ruft
    ///    <see cref="Register"/>; wer ihn nicht kennt, braucht nichts zu
    ///    tun, denn <see cref="Rescan"/> sucht weiter. Module, die auf den
    ///    Betrachter warten muessen, haengen sich an
    ///    <see cref="ViewerChanged"/>.
    /// 3. <b>Es gibt kein Rig.</b> Dann bleibt die Ersatzkamera, und
    ///    <see cref="Report"/> nennt ein konkretes Rig und den Weg, es zu
    ///    bekommen. Kein VR, aber nicht schwarz, und kein Raetsel.
    ///
    /// Der dritte Fall ist der Grund, warum das Paket ohne Beispiele
    /// uebersetzt <b>und</b> laeuft: Es fehlt dann die Brille, nicht die
    /// Schau.
    ///
    /// WAS DIE SCHAU ERWARTET
    /// ----------------------
    /// Die Liste steht in <see cref="Expectations"/>, einmal, und wird von
    /// <see cref="Check"/> gegen ein gefundenes Rig gehalten. Damit ist sie
    /// nicht Prosa, sondern pruefbar: Ein Rig, das eine Erwartung verletzt,
    /// erzeugt eine Warnung mit genau dem Satz, der sie beschreibt.
    /// </summary>
    public static class ShowcaseRig
    {
        /// <summary>
        /// Der verabredete Ort innerhalb von <c>Resources</c>. Derselbe
        /// Aufbau wie bei den Modellen: ein Ordner, ein Name, keine Kennung.
        /// </summary>
        public const string ResourcePath = "showcase/rig";

        /// <summary>
        /// Ein Rig, das es in diesem Oekosystem wirklich gibt, mit dem Weg
        /// dorthin. Steht hier und nicht nur in der Dokumentation, weil der
        /// Satz in der Warnung landen soll, die der Benutzer tatsaechlich
        /// liest.
        /// </summary>
        public const string Recommendation =
            "XR Origin (XR Rig) from the Starter Assets of the XR Interaction "
            + "Toolkit (Package Manager, package XR Interaction Toolkit, "
            + "Samples tab, import Starter Assets). With hand tracking: "
            + "XR Origin Hands (XR Rig) from the Hands Interaction Demo.";

        /// <summary>
        /// Die Unity-Beispiele, auf denen das mitgelieferte Rig aufbaut, mit
        /// dem Weg dorthin. Das Rig unter <see cref="ResourcePath"/> ist eine
        /// Prefab-Variante von <i>XR Origin Hands (XR Rig)</i> aus der
        /// Hands Interaction Demo; die Beispiele selbst liefert Unity unter
        /// eigener Lizenz aus, deshalb kommen sie nicht mit dem Repository.
        ///
        /// Steht hier aus demselben Grund wie <see cref="Recommendation"/>:
        /// Der Satz soll in der Meldung stehen, die man wirklich liest, und
        /// er soll genau sagen, was zu tun ist und dass danach nichts mehr
        /// fehlt.
        /// </summary>
        public const string RequiredSamples =
            "Import Unity's XR samples in Window > Package Manager: package "
            + "XR Interaction Toolkit, Samples tab: Starter Assets, XR Interaction "
            + "Simulator, Hands Interaction Demo; package XR Hands, Samples tab: "
            + "HandVisualizer. The rig then works without further steps.";

        /// <summary>
        /// Augenhoehe der Ersatzkamera. Dieselbe Hoehe, die ein stehender
        /// Betrachter in der Brille hat, damit die Tafeln aus derselben
        /// Richtung gelesen werden.
        /// </summary>
        public const float EyeHeight = 1.6f;

        /// <summary>
        /// Was die Schau von einem Rig erwartet, vollstaendig und in der
        /// Reihenfolge, in der ein Verstoss auffaellt.
        ///
        /// Jeder Punkt nennt seine Folge. Eine Erwartung ohne genannte Folge
        /// ist ein Wunsch, und Wuensche gehoeren nicht in eine
        /// Schnittstelle.
        /// </summary>
        public static readonly string[] Expectations =
        {
            "1. An enabled camera tagged MainCamera. By that and only that "
            + "the showcase recognises the viewer. Without it, the showcase "
            + "always wakes the same station.",

            "2. The floor is at y = 0, so the rig measures from the floor "
            + "(Tracking Origin Mode: Floor). All dimensions of the showcase "
            + "are floor dimensions: boards at 1.55 m, content at 0.95 m. If "
            + "the rig measures from eye height, everything sits about 1.6 m "
            + "too low.",

            "3. The rig starts at the centre of the ring, i.e. at the origin "
            + "of the showcase. Otherwise the viewer stands next to the ring "
            + "and no station wakes up.",

            "4. Pointer rays that can operate uGUI. The showcase creates the "
            + "EventSystem itself, and the Graphic Raycaster on the boards as "
            + "well. What the rig has to bring is an interactor for user "
            + "interfaces. Without it, all buttons are dummies.",

            "5. A way to move, i.e. teleport or continuous locomotion. The "
            + "ring has a radius of about 12.7 m. Without locomotion the "
            + "viewer reaches exactly one station.",
        };

        /// <summary>
        /// Woher der Betrachter kommt, in einem Satz fuer Tafel und
        /// Protokoll. Steht auch dann etwas Lesbares drin, wenn nichts
        /// gefunden wurde.
        /// </summary>
        public static string Report { get; private set; } = "not searched yet";

        /// <summary>
        /// Der Betrachter, sobald es einen gibt. Wer ihn braucht, liest ihn
        /// hier und merkt sich ihn <b>nicht</b>: Im zweiten Fall wird er
        /// ausgetauscht.
        /// </summary>
        public static Transform Viewer { get; private set; }

        /// <summary>
        /// Ob der Betrachter die Ersatzkamera ist. Solange das gilt, sucht
        /// <see cref="Rescan"/> weiter.
        /// </summary>
        public static bool IsFallback { get; private set; }

        /// <summary>
        /// Wird gerufen, wenn der Betrachter wechselt, also beim ersten Fund
        /// und bei jeder Uebergabe. <b>Der Weg fuer Module, die erst nach
        /// dem Rig anfangen duerfen.</b>
        ///
        /// Wer sich anmeldet, nachdem der Betrachter schon steht, bekommt
        /// kein Ereignis mehr. Deshalb erst <see cref="Viewer"/> lesen und
        /// nur bei null auf das Ereignis warten.
        /// </summary>
        public static event Action<Transform> ViewerChanged;

        /// <summary>
        /// Die Ersatzkamera, solange sie steht. Gemerkt wird sie, weil
        /// <c>Camera.main</c> sie sonst nicht von einem echten Rig
        /// unterscheiden kann: Sie traegt dasselbe Etikett.
        /// </summary>
        private static Camera ersatz;

        /// <summary>
        /// Sorgt dafuer, dass es einen Betrachter gibt, und sagt, woher er
        /// kommt.
        ///
        /// Ein selbst angelegter Betrachter haengt unter
        /// <paramref name="center"/>. Das ist kein Schoenheitsgrund: Wird die
        /// Schau zerstoert, verschwindet er mit ihr. Eine Kamera, die einen
        /// Test ueberlebt, macht den naechsten Test unberechenbar, weil
        /// <c>Camera.main</c> dann zwei Treffer hat.
        /// </summary>
        /// <param name="center">Die Wurzel der Schau, also die Ringmitte.</param>
        /// <returns>Der Betrachter, nie null.</returns>
        public static Transform Ensure(Transform center)
        {
            ersatz = null;
            IsFallback = false;
            Viewer = null;
            mitte = center;

            Camera vorhanden = Camera.main;
            if (vorhanden != null)
            {
                Report = $"Rig from the scene: camera '{vorhanden.name}'.";
                Check(RigWurzel(vorhanden), center);
                return Uebernehmen(vorhanden.transform, false);
            }

            GameObject vorbild = Resources.Load<GameObject>(ResourcePath);

            // Ein Rig ohne Kamera ist fast immer die mitgelieferte Variante,
            // deren Vorbild fehlt: Ohne die XR-Beispiele bleibt von ihr nur
            // Unitys Platzhalter fuer ein fehlendes Prefab. Den aufzustellen
            // hiesse, ohne Kamera zu laufen und immer denselben Stand zu
            // wecken. Also Ersatzkamera, und die Meldung sagt, welche
            // Beispiele fehlen.
            if (vorbild != null && vorbild.GetComponentInChildren<Camera>(true) == null)
            {
                string grund = $"The rig under Resources/{ResourcePath} has no "
                               + "camera: its base prefab is missing, so Unity's XR "
                               + "samples are not imported. " + RequiredSamples;
                Debug.LogWarning($"[Showcase] {grund}");
                return Ersatzkamera(center, grund);
            }

            if (vorbild != null)
            {
                GameObject rig = UnityEngine.Object.Instantiate(vorbild, center, false);
                rig.name = vorbild.name;
                rig.transform.localPosition = Vector3.zero;
                rig.transform.localRotation = Quaternion.identity;

                Camera kamera = rig.GetComponentInChildren<Camera>(true);
                Report = kamera == null
                    ? $"Rig from Resources/{ResourcePath} set up, but it "
                      + "brings no camera: the showcase will then always wake "
                      + "the same station."
                    : $"Rig from Resources/{ResourcePath}: '{rig.name}', camera "
                      + $"'{kamera.name}'.";
                Check(rig.transform, center);

                // Der Betrachter ist die Kamera und nicht die Wurzel. Das
                // ist kein Feinschliff: Die Wurzel eines Rigs liegt am
                // Boden und bleibt stehen, wenn der Traeger im Raum einen
                // Schritt macht. Der Stand soll aber wach werden, wo der
                // Kopf ist, nicht wo der Spielraum anfaengt.
                return Uebernehmen(
                    kamera != null ? kamera.transform : rig.transform, false);
            }

            return Ersatzkamera(center);
        }

        /// <summary>
        /// Die Ringmitte, gemerkt aus <see cref="Ensure"/>. Gebraucht fuer
        /// die Pruefung von Erwartung 3 bei einer spaeteren Uebergabe.
        /// </summary>
        private static Transform mitte;

        /// <summary>
        /// Meldet ein nachgeladenes Rig an. Der zweite Fall, mit bekanntem
        /// Zeitpunkt.
        ///
        /// Wer sein Rig selbst laedt, ruft das hier, sobald es steht. Die
        /// Ersatzkamera wird dabei abgeraeumt, damit nicht zwei Kameras mit
        /// dem Etikett MainCamera dastehen: <c>Camera.main</c> waehlt dann
        /// beliebig, und das sieht aus wie ein Fehler im Ring.
        /// </summary>
        /// <param name="viewer">Das Rig oder seine Kamera. Null wird
        /// abgelehnt, damit ein fehlgeschlagenes Laden nicht den
        /// funktionierenden Ersatz abraeumt.</param>
        public static void Register(Transform viewer)
        {
            if (viewer == null)
            {
                Debug.LogWarning("[Showcase] ShowcaseRig.Register(null): "
                                 + "ignored, the previous viewer stays.");
                return;
            }

            Camera kamera = viewer.GetComponentInChildren<Camera>(true);
            Report = kamera == null
                ? $"Rig registered late: '{viewer.name}', but without a camera."
                : $"Rig registered late: '{viewer.name}', camera '{kamera.name}'.";
            Debug.Log($"[Showcase] {Report}");
            Check(viewer, mitte);
            Uebernehmen(kamera != null ? kamera.transform : viewer, false);
        }

        /// <summary>
        /// Sucht noch einmal nach einem echten Rig. Der zweite Fall, ohne
        /// bekannten Zeitpunkt.
        ///
        /// Gerufen wird das von der Schau, solange sie auf der Ersatzkamera
        /// sitzt. Billig genug fuer jeden Takt: Zuerst wird nur
        /// <c>Camera.allCamerasCount</c> gelesen, und erst wenn mehr als die
        /// Ersatzkamera da ist, wird gesucht.
        ///
        /// <c>Camera.main</c> hilft hier nicht, denn die Ersatzkamera traegt
        /// dasselbe Etikett und kann selbst der Treffer sein.
        /// </summary>
        /// <returns>true, wenn uebergeben wurde.</returns>
        public static bool Rescan()
        {
            if (!IsFallback) return false;
            if (Camera.allCamerasCount <= 1) return false;

            Camera gefunden = null;
            foreach (Camera k in Camera.allCameras)
            {
                if (k == null || k == ersatz) continue;
                if (!k.isActiveAndEnabled) continue;

                // Ein Rig mit Etikett schlaegt eines ohne: Eine Nebenkamera
                // fuer eine Minikarte soll den Betrachter nicht stellen.
                if (k.CompareTag("MainCamera")) { gefunden = k; break; }
                if (gefunden == null) gefunden = k;
            }
            if (gefunden == null) return false;

            Report = $"Rig found later: camera '{gefunden.name}'. "
                     + "The fallback camera has been removed.";
            Debug.Log($"[Showcase] {Report}");
            Check(RigWurzel(gefunden), mitte);
            Uebernehmen(gefunden.transform, false);
            return true;
        }

        /// <summary>
        /// Haelt ein Rig gegen <see cref="Expectations"/> und warnt mit genau
        /// dem Satz, der verletzt ist.
        ///
        /// Geprueft wird, was sich pruefen laesst. Erwartung 2 und 5 haengen
        /// an Einstellungen fremder Pakete und werden deshalb nicht
        /// behauptet: Eine Erwartung, die faelschlich Alarm schlaegt, wird
        /// nach dem dritten Mal nicht mehr gelesen.
        /// </summary>
        /// <param name="rig">Das Rig oder seine Kamera.</param>
        /// <param name="center">Die Ringmitte, oder null, wenn unbekannt.</param>
        /// <returns>Die verletzten Erwartungen, leer wenn alles passt.</returns>
        public static List<string> Check(Transform rig, Transform center)
        {
            var maengel = new List<string>();
            if (rig == null) { maengel.Add(Expectations[0]); return maengel; }

            Camera kamera = rig.GetComponentInChildren<Camera>(true);
            if (kamera == null || !kamera.isActiveAndEnabled
                || !kamera.CompareTag("MainCamera"))
                maengel.Add(Expectations[0]);

            // Erwartung 3: Steht das Rig weiter von der Mitte weg als der
            // Ring breit ist, kann es nicht in der Mitte gestartet sein.
            if (center != null)
            {
                Vector3 d = rig.position - center.position;
                d.y = 0f;
                if (d.magnitude > ShowcaseStation.Radius)
                    maengel.Add(Expectations[2]);
            }

            // Erwartung 4: Ein Interaktor fuer Benutzeroberflaechen. Gesucht
            // ueber den Typnamen, weil dieses Paket die Toolkit nicht
            // referenzieren soll: siehe ShowcaseStyle.XriType.
            if (!HatUiInteraktor(rig)) maengel.Add(Expectations[3]);

            foreach (string m in maengel)
                Debug.LogWarning($"[Showcase] The rig '{rig.name}' does not meet "
                                 + $"an expectation. {m}");
            return maengel;
        }

        /// <summary>
        /// Die Wurzel des Rigs, von einer seiner Kameras aus gesucht.
        ///
        /// WARUM NICHT EINFACH DIE KAMERA
        /// ------------------------------
        /// Weil <c>Camera.main</c> die Kamera liefert und die in einem Rig
        /// ein <b>Kind</b> ist. Die Zeigestrahlen haengen an den Haenden
        /// oder Controllern und damit an Geschwistern der Kamera. Wer von
        /// der Kamera aus nach unten sucht, findet sie nie und warnt dann
        /// ein tadelloses Rig an.
        ///
        /// Gesucht wird nach oben nach einem <c>XROrigin</c>, ueber den
        /// Typnamen. Gibt es keines, bleibt die oberste Ebene: Ein Rig ohne
        /// XROrigin ist entweder selbst gebaut oder eine blanke Kamera, und
        /// in beiden Faellen ist die oberste Ebene die beste Schaetzung.
        /// </summary>
        private static Transform RigWurzel(Camera kamera)
        {
            if (kamera == null) return null;

            string[] namen =
            {
                "Unity.XR.CoreUtils.XROrigin",
                "UnityEngine.XR.Interaction.Toolkit.XROrigin",
            };
            foreach (string n in namen)
            {
                Type t = ShowcaseStyle.XriType(n);
                if (t == null) continue;
                Component c = kamera.GetComponentInParent(t, true);
                if (c != null) return c.transform;
            }
            return kamera.transform.root;
        }

        /// <summary>
        /// Ob irgendwo unter dem Rig ein Interaktor haengt, der uGUI bedienen
        /// kann. Geprueft werden beide Namen, die die Toolkit im Lauf ihrer
        /// Fassungen gefuehrt hat.
        ///
        /// Liegt die Toolkit gar nicht im Projekt, ist die Erwartung nicht
        /// pruefbar. Dann wird sie auch nicht behauptet, denn ein Projekt
        /// ohne Toolkit hat andere Sorgen als diese Warnung.
        /// </summary>
        private static bool HatUiInteraktor(Transform rig)
        {
            string[] namen =
            {
                "UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor",
                "UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor",
                "UnityEngine.XR.Interaction.Toolkit.XRRayInteractor",
            };

            bool toolkitDa = false;
            foreach (string n in namen)
            {
                Type t = ShowcaseStyle.XriType(n);
                if (t == null) continue;
                toolkitDa = true;
                if (rig.GetComponentInChildren(t, true) != null) return true;
            }
            return !toolkitDa;
        }

        /// <summary>Setzt den Betrachter und sagt es allen, die warten.</summary>
        private static Transform Uebernehmen(Transform viewer, bool ersatzIstEs)
        {
            if (!ersatzIstEs && ersatz != null)
            {
                UnityEngine.Object.Destroy(ersatz.gameObject);
                ersatz = null;
            }

            IsFallback = ersatzIstEs;
            Viewer = viewer;
            ViewerChanged?.Invoke(viewer);
            return viewer;
        }

        /// <summary>
        /// Die Notloesung, und sie sagt es auch.
        ///
        /// Sie sieht den ersten Stand an, damit beim Oeffnen der Szene etwas
        /// im Bild ist. Geweckt wird davon niemand: Aus der Ringmitte ist
        /// jeder Stand einen Radius weit weg und damit weiter als die
        /// Weckreichweite. Das ist so gewollt, denn zuerst soll man den
        /// Ueberblick haben.
        /// </summary>
        /// <param name="grund">Warum es keinen Betrachter gibt, wenn das schon
        /// bekannt ist; sonst null, und der allgemeine Satz steht da.</param>
        private static Transform Ersatzkamera(Transform center, string grund = null)
        {
            var go = new GameObject("Betrachter (Ersatz)", typeof(Camera));
            go.tag = "MainCamera";
            go.transform.SetParent(center, false);
            go.transform.localPosition = new Vector3(0f, EyeHeight, 0f);

            Vector3 ziel = ShowcaseStation.SlotPosition(0);
            ziel.y = EyeHeight;
            go.transform.localRotation = Quaternion.LookRotation(
                ziel - go.transform.localPosition, Vector3.up);

            ersatz = go.GetComponent<Camera>();
            if (grund != null)
            {
                // Schon als Warnung gemeldet; hier nur fuer Tafel und Protokoll.
                Report = "Fallback camera at the ring centre. " + grund;
                return Uebernehmen(go.transform, true);
            }

            Report = "No rig found, fallback camera at the ring centre. "
                     + "Expected is a camera tagged MainCamera "
                     + $"in the scene or a prefab under Resources/{ResourcePath}. "
                     + RequiredSamples + " If the rig file itself is missing, menu "
                     + "SMART-XR/Showcase/Register rig creates it. Other rigs: "
                     + Recommendation;
            Debug.Log($"[Showcase] {Report}");
            return Uebernehmen(go.transform, true);
        }
    }
}
