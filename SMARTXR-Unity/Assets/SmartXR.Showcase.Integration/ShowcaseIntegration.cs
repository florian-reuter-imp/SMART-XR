using System.Linq;
using System.Collections.Generic;
using SmartXR.Blocks;
using SmartXR.Kinematics.Drives;
using SmartXR.Ros;
using SmartXR.Showcase;
using Unity.Robotics.ROSTCPConnector;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace SmartXR.Showcase.Integration
{

    /// <summary>
    /// Haengt die Staende an die Schau, die <b>Projektcode</b> brauchen:
    /// Roboterbibliothek, Bahnplanung und die ROS-Schnittstelle.
    ///
    /// WARUM DIESE DATEI KEINE ASMDEF HAT
    /// ----------------------------------
    /// Sie liegt bewusst in <c>Assembly-CSharp</c>, der vordefinierten Assembly.
    /// Von dort aus ist alles sichtbar, was ein Projekt mitbringt: Eine asmdef
    /// kann <c>Assembly-CSharp</c> nicht referenzieren, die Abhaengigkeit
    /// laeuft andersherum. Seit dem 24.11. liegen Bahnbau und ROS-Skripte in
    /// eigenen Assemblies (<c>SmartXR.PathPlanning</c>, <c>SmartXR.Ros</c>,
    /// vorher <c>00-work-here</c>); Assembly-CSharp sieht sie ohne Zutun.
    ///
    /// Die Schau selbst bleibt deshalb in ihrer eigenen Assembly und ruft hier
    /// ueber <see cref="FeatureShowcase.Extend"/> herein. Bibliothek unten,
    /// Anwendung oben -- und nicht umgekehrt.
    ///
    /// WAS DIE STAENDE EHRLICH ZEIGEN
    /// ------------------------------
    /// Jeder dieser drei haengt an etwas, das fehlen kann: ein Katalog, ein
    /// Prefab, ein laufender ROS-Container. Fehlt es, sagt die Tafel das in
    /// einem Satz, statt leer zu bleiben. Ein leerer Stand sieht aus wie ein
    /// Fehler; ein Stand, der seinen Mangel benennt, ist eine Anleitung.
    /// </summary>
    public static class ShowcaseIntegration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            // Doppelte Anmeldung vermeiden, wenn die Szene mehrfach geladen wird.
            FeatureShowcase.Extend -= Aufbauen;
            FeatureShowcase.Extend += Aufbauen;

            // Die Liste der Modelle gehoert zur Sitzung und nicht zum Editor.
            // Ohne das Zuruecksetzen traegt der zweite Start im Editor noch die
            // Objekte des ersten, und die sind zerstoert.
            bibliothek = null;
            bibliothekVollstaendig = false;
        }

        private static void Aufbauen(FeatureShowcase schau)
        {
            StandRoboterbibliothek(schau);
            StandBahnplanung(schau);
            StandRos(schau);
        }

        // --- Roboterbibliothek ---------------------------------------------------

        private static void StandRoboterbibliothek(FeatureShowcase schau)
        {
            ShowcaseStation stand = null;
            GameObject aktueller = null;
            int index = 0;
            int katalogAnzahl = -1;
            int katalogSeite = 0;
            Transform katalogInhalt = null;

            stand = schau.NewStation("Robot library",
                "The same scene, different robots. The kinematics is read "
                + "off the chain, not entered per model: that is why "
                + "swapping the prefab is enough.\n\n"
                + "What is shown below is <b>read off, not stored</b>: the "
                + "number of joints, the tool point found, the extent of the "
                + "model and whether it is a five-axis arm. Nowhere is it "
                + "written which joint is which.\n\n"
                + "<b>The catalogue below</b> shows every robot in your "
                + "library, each with a picture taken from the model itself. "
                + "Tap one to put it on the pedestal, use the arrows to page. "
                + "Two robots are included. In the Editor, every robot you "
                + "import into Assets/Robots/Prefabs shows up here by itself; "
                + "a build shows them once they are packed as a robot "
                + "bundle (docs/Roboter-holen.md).",
                takt: null,
                anschalten: () =>
                {
                    // Erst hier gefragt und nicht beim Aufbauen: Die beigelegten
                    // Modelle werden nebenher geladen und sind beim Start noch
                    // nicht da. Wer die Liste zu frueh holt, bekommt sie leer und
                    // merkt es nie.
                    RobotLibraryIndex.Model[] prefabs = Bibliothek();
                    if (prefabs.Length == 0)
                    {
                        stand.Readout("<color=#ffb86b>No robot models included.</color>  "
                                        + ShowcaseRobots.Origin
                                        + "   Where to get them is in docs/Roboter-holen.md.");
                        return;
                    }
                    // Neu fuellen, sobald sich die Zahl aendert: Die beigelegten
                    // Modelle kommen nach und nach.
                    if (katalogAnzahl != prefabs.Length)
                    {
                        katalogAnzahl = prefabs.Length;
                        KatalogFuellen(prefabs);
                    }
                    Zeigen(stand, prefabs, ref aktueller, ref index);
                },
                abschalten: () =>
                {
                    if (aktueller != null) Object.Destroy(aktueller);
                    aktueller = null;
                });

            stand.AddButton("Next robot", () =>
            {
                RobotLibraryIndex.Model[] prefabs = Bibliothek();
                if (prefabs.Length == 0) return;
                Zeigen(stand, prefabs, ref aktueller, ref index);
            });

            stand.AddButton("Previous robot", () =>
            {
                RobotLibraryIndex.Model[] prefabs = Bibliothek();
                if (prefabs.Length == 0) return;
                // Zwei zurueck, weil Zeigen() danach wieder eins vorrueckt.
                index = (index - 2 + 2 * prefabs.Length) % prefabs.Length;
                Zeigen(stand, prefabs, ref aktueller, ref index);
            });

            // DER KATALOG UNTER DER TAFEL
            // ---------------------------
            // Befund aus der Brille: *"stand aus Szene 1 nutzen: schoene
            // previews und einfach die jeweilige robolibrary einbinden. ist
            // ok, dass die nur 2 ausliefert, aber dann ist ja klar, wie man
            // sie fuellen kann."*
            //
            // In Szene 1 klebte am Podest eine Bibliothekstafel mit Bild und
            // Namen je Roboter (Library.prefab mit RobotCatalogueUI). Die
            // Bilder dort waren gespeicherte PNGs unter Assets/Robots/
            // Thumbnails, und es gab sie nur fuer die Roboter des
            // Datensatzes. Hier werden sie beim ersten Wecken aus dem Modell
            // selbst gerendert: Wer der Bibliothek ein Prefab gibt, bekommt
            // sein Bild dazu, ohne eines zu malen.
            //
            // Die Tafel haengt unter der Erklaerungstafel, gleiche Seite,
            // gleiche Neigung: 1,0 x 0,42 m, Mitte auf 0,80 m.
            Canvas katalog = ShowcaseStyle.Surface(stand.Root, "Katalog", 1.0f, 0.42f);
            katalog.transform.localPosition = new Vector3(
                ShowcaseStation.BoardSide, 0.80f, ShowcaseStation.BoardDistance);
            katalog.transform.localRotation = ShowcaseStation.SurfaceRotation(+1f);

            var kacheln = new GameObject("Kacheln", typeof(RectTransform));
            kacheln.transform.SetParent(katalog.transform, false);
            ShowcaseStyle.Fill((RectTransform)kacheln.transform, ShowcaseStyle.PanelPadding);
            var reihe = kacheln.AddComponent<HorizontalLayoutGroup>();
            reihe.spacing = 12f;
            reihe.childAlignment = TextAnchor.MiddleLeft;
            reihe.childControlWidth = false;
            reihe.childControlHeight = false;
            reihe.childForceExpandWidth = false;
            reihe.childForceExpandHeight = false;
            katalogInhalt = kacheln.transform;

            // BLAETTERN STATT ABSCHNEIDEN
            // ---------------------------
            // Befund vom 13.11.: Der Katalog soll die ganze lokale Bibliothek
            // zeigen, auch die Roboter, die nicht ausgeliefert werden. Das
            // sind ueber zweihundert, und auf die Tafel passen drei Kacheln
            // und zwei Pfeile. Gerendert wird nur die Seite, die zu sehen
            // ist; ihre Bilder werden beim Weiterblaettern freigegeben.
            void KatalogFuellen(RobotLibraryIndex.Model[] prefabs)
            {
                const int JeSeite = 3;
                int seiten = Mathf.Max(1, (prefabs.Length + JeSeite - 1) / JeSeite);
                katalogSeite = ((katalogSeite % seiten) + seiten) % seiten;

                for (int k = katalogInhalt.childCount - 1; k >= 0; k--)
                {
                    Transform alt = katalogInhalt.GetChild(k);
                    var altesBild = alt.GetComponentInChildren<RawImage>();
                    if (altesBild != null && altesBild.texture != null)
                        Object.Destroy(altesBild.texture);
                    Object.Destroy(alt.gameObject);
                }

                if (seiten > 1)
                    Blaettern(katalogInhalt, "<", () =>
                    {
                        katalogSeite--;
                        KatalogFuellen(Bibliothek());
                    });

                int ende = Mathf.Min(prefabs.Length, (katalogSeite + 1) * JeSeite);
                for (int k = katalogSeite * JeSeite; k < ende; k++)
                {
                    int i = k;
                    // Laedt das Modell, falls der Hintergrund noch nicht so weit ist.
                    GameObject vorbild = prefabs[k].Template;
                    Texture2D bild = vorbild != null ? Vorschau(vorbild, 256) : null;
                    Kachel(katalogInhalt, bild, prefabs[k].Name, () =>
                    {
                        index = i;
                        Zeigen(stand, Bibliothek(), ref aktueller, ref index);
                    });
                }

                if (seiten > 1)
                    Blaettern(katalogInhalt, $">  {katalogSeite + 1}/{seiten}", () =>
                    {
                        katalogSeite++;
                        KatalogFuellen(Bibliothek());
                    });
            }
        }

        /// <summary>Ein schmaler Knopf am Rand des Katalogs zum Blaettern.</summary>
        private static void Blaettern(Transform eltern, string zeichen,
                                      UnityEngine.Events.UnityAction bei)
        {
            Button knopf = ShowcaseStyle.MakeButton(eltern, zeichen, bei);
            ((RectTransform)knopf.transform).sizeDelta = new Vector2(90f, 330f);
            var text = knopf.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
            if (text != null) text.fontSizeMin = 16f;
        }

        /// <summary>
        /// Eine Kachel des Katalogs: Bild oben, Name unten, das Ganze ein
        /// Knopf. 230 x 330 Canvas-Einheiten, also 23 x 33 cm.
        /// </summary>
        private static void Kachel(Transform eltern, Texture2D bild, string name,
                                   UnityEngine.Events.UnityAction bei)
        {
            var go = new GameObject($"Kachel {name}", typeof(RectTransform),
                                    typeof(Image), typeof(Button));
            go.transform.SetParent(eltern, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(230f, 330f);
            go.GetComponent<Image>().color = new Color(0.17f, 0.22f, 0.30f, 0.95f);
            go.GetComponent<Button>().onClick.AddListener(bei);

            var bildGo = new GameObject("Bild", typeof(RectTransform), typeof(RawImage));
            bildGo.transform.SetParent(go.transform, false);
            ShowcaseStyle.Set((RectTransform)bildGo.transform, 15f, 15f, 200f, 200f);
            bildGo.GetComponent<RawImage>().texture = bild;

            var text = ShowcaseStyle.Text(go.transform, name, ShowcaseStyle.FontSmall,
                                          ShowcaseStyle.TextColor,
                                          TMPro.TextAlignmentOptions.Center);
            var textRt = (RectTransform)text.transform;
            textRt.anchorMin = new Vector2(0f, 0f);
            textRt.anchorMax = new Vector2(1f, 0f);
            textRt.pivot = new Vector2(0.5f, 0f);
            textRt.offsetMin = new Vector2(10f, 10f);
            textRt.offsetMax = new Vector2(-10f, 100f);
            text.enableAutoSizing = true;
            text.fontSizeMin = 18f;
            text.fontSizeMax = ShowcaseStyle.FontSmall;
        }

        /// <summary>
        /// Rendert ein Prefab in ein quadratisches Bild.
        ///
        /// Die Kopie steht 500 m unter dem Ring, wo nichts anderes ist, und
        /// lebt nur fuer dieses eine Bild. Die Kamera schaut schraeg von vorn
        /// oben, so weit weg, dass das ganze Modell ins Bild passt. Ein
        /// Roboter mit fehlenden Materialien wird vorher geheilt, sonst
        /// waere die Vorschau rosa.
        /// </summary>
        private static Texture2D Vorschau(GameObject prefab, int groesse)
        {
            GameObject kopie = Object.Instantiate(prefab);
            kopie.name = "Vorschau " + prefab.name;
            kopie.transform.position = new Vector3(0f, -500f, 0f);
            ShowcaseRobots.RemoveForeignControllers(kopie);
            ShowcaseStyle.HealMaterials(kopie, new Color(0.8f, 0.8f, 0.85f));

            Renderer[] teile = kopie.GetComponentsInChildren<Renderer>();
            var grenzen = new Bounds(kopie.transform.position, Vector3.one * 0.2f);
            if (teile.Length > 0)
            {
                grenzen = teile[0].bounds;
                foreach (Renderer r in teile) grenzen.Encapsulate(r.bounds);
            }

            var kameraGo = new GameObject("Vorschaukamera");
            var kamera = kameraGo.AddComponent<Camera>();
            kamera.clearFlags = CameraClearFlags.SolidColor;
            kamera.backgroundColor = new Color(0.10f, 0.11f, 0.14f, 1f);
            kamera.fieldOfView = 30f;
            kamera.nearClipPlane = 0.01f;
            kamera.farClipPlane = 50f;
            float radius = Mathf.Max(grenzen.extents.magnitude, 0.05f);
            float abstand = radius / Mathf.Sin(15f * Mathf.Deg2Rad) * 1.1f;
            Vector3 richtung = new Vector3(1f, 0.6f, -1f).normalized;
            kamera.transform.position = grenzen.center + richtung * abstand;
            kamera.transform.LookAt(grenzen.center);

            var ziel = new RenderTexture(groesse, groesse, 24);
            kamera.targetTexture = ziel;
            kamera.Render();
            RenderTexture.active = ziel;
            var bild = new Texture2D(groesse, groesse, TextureFormat.RGB24, false);
            bild.ReadPixels(new Rect(0, 0, groesse, groesse), 0, 0);
            bild.Apply();
            RenderTexture.active = null;
            kamera.targetTexture = null;

            // Destroy wirkt erst am Ende des Bildes. Bis dahin stuende die
            // Kopie im Bild des naechsten Roboters: Am 13.11. zeigte die
            // Kachel des KR 10 den SO-101 mit.
            kopie.SetActive(false);
            Object.Destroy(ziel);
            Object.Destroy(kameraGo);
            Object.Destroy(kopie);
            return bild;
        }

        private static void Zeigen(ShowcaseStation stand, RobotLibraryIndex.Model[] prefabs,
                                   ref GameObject aktueller, ref int index)
        {
            if (aktueller != null) Object.Destroy(aktueller);

            RobotLibraryIndex.Model modell = prefabs[index % prefabs.Length];
            GameObject prefab = modell.Template;
            if (prefab == null)
            {
                // Die Liste ist aelter als der Ordner: Das Prefab ist weg oder
                // hat keine Gelenke mehr. Sagen statt leer stehen.
                stand.Readout($"{index % prefabs.Length + 1} of {prefabs.Length}: {modell.Name}  "
                              + "<color=#ffb86b>could not be loaded or has no joints. "
                              + "SMART-XR > Robot library > Rebuild index refreshes the list.</color>");
                index++;
                return;
            }
            aktueller = Object.Instantiate(prefab, stand.Stage);
            aktueller.transform.localPosition = Vector3.zero;
            AmPodestVerankern(aktueller);

            // Das Prefab bringt nur Articulation Bodies mit. Erst der
            // RobotController liest daraus die Kette -- genau das soll dieser
            // Stand zeigen.
            RobotController rc = Steuerbar(aktueller);

            // ANTRIEB IN KLARTEXT STATT AUFZAEHLUNGSNAME
            // ------------------------------------------
            // Befund aus der Brille: *"kein text zu realvirtual. wird nicht
            // verwendet, also kann es auch nicht fehlen"*.
            //
            // Auf der Tafel stand der Name des Aufzaehlungswerts, also
            // "ArticulationBodies". Das ist kein Satz, und wer es nicht
            // kennt, liest daraus einen Mangel. Hier steht jetzt, womit der
            // Roboter bewegt wird und woher das kommt.
            //
            // realvirtual kommt in diesem Text gar nicht vor, und das ist
            // Absicht: Diese Bibliothek braucht es nicht. Sein Name gehoert
            // nur dorthin, wo jemand es ausdruecklich verlangt hat und es
            // fehlt -- und das meldet RobotChainBuilder selbst.
            string antrieb = rc.ActiveBackend == JointBackend.ArticulationBodies
                ? "Articulation Bodies from the URDF import"
                : "realvirtual drives";

            string info = rc.Chain != null
                ? $"{rc.Chain.Dof} joints   drive: {antrieb}   "
                  + $"tool point: {(rc.Tcp != null ? rc.Tcp.name : "not found")}"
                  + (rc.IsFiveAxis ? "   <i>five-axis</i>" : "")
                : $"<color=#ffb86b>No readable chain: {rc.Problem}</color>";

            string gross = Ausdehnung(aktueller);
            stand.Readout($"{index % prefabs.Length + 1} of {prefabs.Length}: "
                            + $"{prefab.name}  {info}"
                            + (gross != null
                                ? $"   extent {gross}"
                                : "   <color=#ffb86b>nothing visible: this prefab "
                                  + "brings no meshes.</color>"));
            index++;
        }

        /// <summary>
        /// Die Roboterbibliothek: zuerst die beigelegten Modelle, im Editor
        /// zusaetzlich die Prefabs unter <c>Assets/Robots/Prefabs</c>.
        ///
        /// WARUM NICHT MEHR NUR DER EDITORPFAD
        /// -----------------------------------
        /// Weil er im Build nicht existiert. <c>AssetDatabase</c> gibt es nur im
        /// Editor, und bis zum 27.10. stand die ganze Suche hinter
        /// <c>#if UNITY_EDITOR</c>: In der Brille lieferte sie ein leeres Feld,
        /// und dieser Stand blieb leer, egal was im Projekt lag. Aufgefallen ist
        /// das erst beim Nachmessen, weil es am Schreibtisch nie auftritt.
        ///
        /// Dazu kommt die Lizenz: Die 229 Prefabs unter
        /// <c>Assets/Robots/Prefabs</c> sind Importe aus einem fremden Datensatz
        /// und duerfen nicht mitgeliefert werden. Nach dem Schnitt fuer das
        /// oeffentliche Repository ist der Ordner leer. Was bleibt, sind die
        /// Modelle, die der Nutzer selbst beilegt: siehe
        /// <see cref="ShowcaseRobots"/>.
        ///
        /// Der Editorpfad bleibt trotzdem, weil er bei der Arbeit nuetzlich ist:
        /// 229 Roboter durchzublaettern ist der beste Test fuer eine Kinematik,
        /// die aus der Kette gelesen wird.
        ///
        /// WARUM NICHT DER ROBOTCATALOG
        /// ----------------------------
        /// Der enthaelt fuenf Modelle, und alle fuenf haengen an je sechs
        /// realvirtual-Antrieben. Ohne das realvirtual-Controllerobjekt in der
        /// Szene meldet jeder davon beim Erwachen einen Fehler
        /// (<c>realvirtualBehavior.InitGame4Automation</c>), und mit „Error
        /// Pause" in der Konsole haelt das den Play-Modus an. Genau das ist
        /// am 21.10. passiert, und danach kamen die spaeteren Staende gar
        /// nicht mehr dran.
        ///
        /// Unter <c>Assets/Robots/Prefabs</c> liegen dagegen 232 Modelle, die der
        /// URDF-Importer gebaut hat: reine Articulation Bodies, ohne fremde
        /// Laufzeit. Das ist zugleich die Bibliothek, um die es im Kurs geht.
        /// </summary>
        private static RobotLibraryIndex.Model[] Bibliothek()
        {
            // Der Zwischenspeicher gilt nur, solange die Suche nach beigelegten
            // Modellen durch ist. Vorher waere er eine eingefrorene Luecke.
            if (bibliothek != null && bibliothekVollstaendig) return bibliothek;

            var gefunden = new List<RobotLibraryIndex.Model>();

            foreach (string name in ShowcaseRobots.Names)
            {
                GameObject go = ShowcaseRobots.Template(name);
                if (go != null && go.GetComponentInChildren<ArticulationBody>() != null)
                    gefunden.Add(new RobotLibraryIndex.Model(go));
            }

            // DER ORDNER KOMMT AUS DER LISTE, NICHT AUS DEM LADEN
            // ---------------------------------------------------
            // Bis zum 23.11. stand hier FindAssets und LoadAssetAtPath ueber den
            // ganzen Ordner, beim ersten Wecken und in einem Zug: 229 Prefabs,
            // und der Editor stand dabei. Jetzt kommen Namen und Pfade aus
            // RobotLibraryIndex, die der Editor vorher baut; geladen wird ein
            // Modell erst, wenn es gebraucht wird, und im Hintergrund nach und
            // nach (RobotLibraryPreloader). Im Player ist die Liste leer.
            //
            // Gleicher Name wie ein beigelegtes Modell: das beigelegte
            // gewinnt. Der Datensatz enthaelt auch den KR 10, und ohne
            // diesen Vergleich stand er zweimal im Katalog (Befund des
            // Testimports, 13.11.: 4 Kacheln statt 3).
            foreach (RobotLibraryIndex.Model m in RobotLibraryIndex.FolderModels())
            {
                if (!gefunden.Exists(g => string.Equals(g.Name, m.Name,
                                                        System.StringComparison.OrdinalIgnoreCase)))
                    gefunden.Add(m);
            }

            gefunden.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            bibliothek = gefunden.ToArray();
            bibliothekVollstaendig = ShowcaseRobots.Ready;
            return bibliothek;
        }

        private static RobotLibraryIndex.Model[] bibliothek;
        private static bool bibliothekVollstaendig;

        /// <summary>
        /// Sucht ein Modell mit diesem Namen: zuerst unter den beigelegten, im
        /// Editor danach im ganzen Projekt.
        ///
        /// Der Editorpfad ist der bequeme und der Beilagepfad der, der auch auf
        /// dem Geraet traegt. Beide zu haben kostet nichts; nur den Editorpfad zu
        /// haben hat die Staende 11 und 12 in der Brille leer gelassen.
        /// </summary>
        private static GameObject Prefab(string name)
        {
            GameObject beigelegt = ShowcaseRobots.Template(name);
            if (beigelegt != null) return beigelegt;

    #if UNITY_EDITOR
            foreach (string guid in AssetDatabase.FindAssets($"\"{name}\" t:Prefab"))
            {
                string pfad = AssetDatabase.GUIDToAssetPath(guid);
                if (pfad.EndsWith($"/{name}.prefab"))
                    return AssetDatabase.LoadAssetAtPath<GameObject>(pfad);
            }
    #endif
            return null;
        }

        /// <summary>
        /// Haengt die Steuerung an ein reines Modell und liefert sie zurueck.
        ///
        /// Das ist der Kern dessen, was die Bibliothek verspricht: Ein Prefab aus
        /// dem URDF-Import bringt nur Articulation Bodies mit, sonst nichts.
        /// <see cref="RobotController"/> liest daraus die Kette, findet den
        /// Werkzeugpunkt und macht das Modell steuerbar -- ohne dass irgendwo
        /// eingetragen waere, welches Gelenk welches ist.
        /// </summary>
        private static RobotController Steuerbar(GameObject modell)
        {
            var rc = modell.GetComponentInChildren<RobotController>();
            if (rc == null) rc = modell.AddComponent<RobotController>();
            if (!rc.IsReady) rc.Rebuild();
            return rc;
        }

        /// <summary>
        /// Stellt ein Modell so auf das Podest, dass es dort auch bleibt.
        ///
        /// WAS SCHIEFGING
        /// --------------
        /// Befund: Der Roboter erscheint in der Luft und sinkt zu Boden, und
        /// am Nachbarstand schienen die beweglichen Teile nicht mit der Basis
        /// verbunden und drifteten nach oben weg. Die Erklaerung dazu
        /// trifft zu: Die Glieder haben Masse, und beim Instanziieren hat ein
        /// Gelenk nicht zwangslaeufig die Geschwindigkeit null.
        ///
        /// Drei Dinge fehlten, und erst alle drei zusammen verankern:
        ///
        /// 1. <b>Antriebe.</b> Ohne Antrieb mit Steifigkeit ist jedes Gelenk ein
        ///    <b>freies Scharnier mit Masse</b>. Dann genuegt eine
        ///    Restgeschwindigkeit, und der Arm sinkt oder treibt auseinander.
        ///    <c>PrepareForPositionControl</c> setzt Steifigkeit, Daempfung und
        ///    Kraftgrenze und nimmt die Schwerkraft weg.
        /// 2. <b>Ein Sollwert, der dem Istwert entspricht.</b> Ein scharfer
        ///    Antrieb ohne passenden Sollwert reisst das Gelenk augenblicklich
        ///    dorthin, wo sein Sollwert aus dem Prefab gerade steht. Deshalb
        ///    bekommt jedes Gelenk seine <b>eigene</b> Stellung als Ziel, und
        ///    <c>SetPosition(..., immediate)</c> nullt dabei die Geschwindigkeit.
        /// 3. <b>Die Lage im Physikmotor.</b> Eine Articulation-Hierarchie haelt
        ///    sie dort und nicht im Transform. Wer sie nach dem Instanziieren
        ///    umhaengt -- und dieser Stand setzt sie auf seine Buehne --
        ///    verschiebt nur die Darstellung, waehrend der Solver mit der alten
        ///    Lage weiterrechnet. <c>TeleportRoot</c> zieht sie nach.
        /// </summary>
        private static string AmPodestVerankern(GameObject modell)
        {
            // Die ganze Arbeit steckt in ShowcaseRobots.Verankern: Antriebe
            // scharf machen, Sollwert gleich Istwert, mehrere
            // Articulation-Wurzeln zusammenfassen, Lage im Physikmotor
            // nachziehen. Warum jeder Schritt noetig ist, steht dort.
            string bericht = ShowcaseRobots.Anchor(modell);
            Debug.Log($"[Showcase] '{modell.name}' anchored: {bericht}");
            return bericht;
        }

        /// <summary>
        /// Wie gross das Modell ist, in Metern, oder null, wenn nichts zu sehen
        /// ist.
        ///
        /// WOFUER DIESE ZAHL GUT IST
        /// -------------------------
        /// Befund zu Stand 10: die Bibliothek sei leer. Der Stand hatte
        /// aber einen Roboter aufgestellt, das Protokoll sagte es. Ein Modell
        /// kann vollstaendige Gelenke haben und trotzdem nichts zeigen, wenn
        /// seine Netze beim Umziehen in ein Paket liegen geblieben sind.
        ///
        /// Leer und unsichtbar sind zwei verschiedene Fehler mit demselben Bild.
        /// Diese Zahl trennt sie, und zwar auf der Tafel und nicht nur im
        /// Protokoll.
        /// </summary>
        private static string Ausdehnung(GameObject modell)
        {
            Renderer[] sichtbar = modell.GetComponentsInChildren<Renderer>(false);
            if (sichtbar.Length == 0) return null;

            Bounds b = sichtbar[0].bounds;
            for (int i = 1; i < sichtbar.Length; i++) b.Encapsulate(sichtbar[i].bounds);
            return $"{b.size.x:F2} x {b.size.y:F2} x {b.size.z:F2} m";
        }

        // --- Bahnplanung ---------------------------------------------------------

        // Der Stand "Path planning" liegt seit dem 02.12. im Modul Bahnplanung
        // (SmartXR.PathPlanning.Showcase.PathPlanningStation). Gerufen wird er
        // hier, damit er seinen Platz im Ring behaelt.
        private static void StandBahnplanung(FeatureShowcase schau)
            => SmartXR.PathPlanning.Showcase.PathPlanningStation.Build(schau);

        // --- ROS -----------------------------------------------------------------

        // Der Stand "ROS interface" liegt seit dem 02.12. im ROS-Modul
        // (SmartXR.Ros.Showcase.RosStation). Gerufen wird er hier, damit er
        // seinen Platz im Ring behaelt.
        private static void StandRos(FeatureShowcase schau) => SmartXR.Ros.Showcase.RosStation.Build(schau);
    }
}
