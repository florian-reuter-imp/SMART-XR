using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using UnityEngine;
using UnityEngine.Networking;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Findet die Robotermodelle, die der Schau <b>beigelegt</b> wurden.
    ///
    /// WARUM NICHT MITGELIEFERT
    /// ------------------------
    /// Weil Robotergeometrie nicht uns gehoert. Die 229 Prefabs unter
    /// <c>Assets/Robots/Prefabs</c> sind lokale Importe aus einem fremden
    /// Datensatz, und die Lizenzpruefung sagt dazu: nicht mitliefern,
    /// Klonbefehl dokumentieren. Ein oeffentliches Repository mit 229
    /// Robotern waere eine Weiterverbreitung, die wir nicht erlauben koennen.
    ///
    /// Modelle sind deshalb <b>Zubehoer</b>. Holen muss sie der Nutzer, und
    /// die Schau laeuft ohne sie: Dann zeigt jeder Stand das Skelett aus
    /// <see cref="ShowcaseChain"/>, so wie bisher.
    ///
    /// DER NORMALWEG IST RESOURCES
    /// ---------------------------
    /// <c>Resources/roboter/</c> ist der Ordner, der <b>ueberall gleich</b>
    /// funktioniert: im Editor, im PC-Build und im Android-Build. Unity nimmt
    /// mit, was dort liegt, und <see cref="Resources.LoadAll"/> zaehlt es zur
    /// Laufzeit auf, ohne <c>AssetDatabase</c>.
    ///
    /// Genau daran hing der Fehler, den diese Klasse ersetzt: Die
    /// Roboterbibliothek suchte ihre Modelle ueber <c>AssetDatabase</c>
    /// hinter <c>#if UNITY_EDITOR</c>. Am Schreibtisch sah man 229 Roboter,
    /// in der Brille keinen, und nichts meldete etwas.
    ///
    /// Der Ordner liegt unter <c>Assets/SmartXR.Showcase.Robots/</c> und ist
    /// gitignoriert. Wer nichts holt, hat ihn nicht.
    ///
    /// DIE ZWEI ANDEREN ORTE
    /// ---------------------
    /// 1. <b>persistentDataPath</b>: Der einzige Ort, an dem auf dem Headset
    ///    <b>nachtraeglich</b> etwas landen kann. Ein Bundle dorthin
    ///    geschoben (adb push), und ein fertiger APK zeigt mehr Roboter,
    ///    ohne neu gebaut zu werden. Deshalb steht er in der Reihenfolge
    ///    vorn: Was jemand aufs Geraet schiebt, soll gewinnen.
    /// 2. <b>StreamingAssets</b>: Fuer den Fall, dass die Modelle nicht ins
    ///    Projekt sollen, aber in den Build. Braucht ein Bundle, weil Unity
    ///    diesen Ordner nicht importiert.
    ///
    /// Keiner der beiden ist Pflicht. Wer nur <c>Resources</c> benutzt,
    /// braucht kein Bundle und kein Werkzeug.
    ///
    /// Seit dem 13.11. steht davor noch ein dritter, nur im Player: eine
    /// Bibliothek <b>ausserhalb</b> des Builds, auf die man ihn verweist
    /// (<see cref="ExternalLibraryBundle"/>). So liest ein Windows-Build
    /// die ganze lokale Bibliothek, ohne sie bei jedem Bauen zu kopieren.
    ///
    /// WARUM DAS LADEN ASYNCHRON IST
    /// -----------------------------
    /// Wegen Android. Was unter <c>StreamingAssets</c> liegt, steckt dort im
    /// APK und ist mit Dateipfaden <b>nicht</b> lesbar:
    /// <c>Application.streamingAssetsPath</c> ist auf Android eine URL, und
    /// Unitys Doku verlangt dafuer <c>UnityWebRequestAssetBundle</c>. Also
    /// laeuft das Laden ueber eine Koroutine, und die Staende fragen
    /// <see cref="Ready"/> oder warten auf <see cref="Loaded"/>.
    ///
    /// Ein Bundle ist zudem <b>plattformgebunden</b>: Eines fuer Windows
    /// laedt auf Android nicht. Deshalb liegt es unter einem Ordner, der die
    /// Plattform nennt.
    /// </summary>
    public static class ShowcaseRobots
    {
        /// <summary>
        /// Ordnername: unter persistentDataPath, unter StreamingAssets und
        /// innerhalb von <c>Resources</c>. Derselbe Name an allen drei
        /// Stellen, damit man ihn einmal lernt.
        /// </summary>
        public const string Folder = "roboter";

        /// <summary>Dateiname des Bundles, ohne Endung.</summary>
        public const string BundleName = "roboter";

        private static AssetBundle bundle;
        private static string[] namen = new string[0];

        /// <summary>Pfad im Bundle je Kurzname, weil LoadAsset beides kennt.</summary>
        private static readonly Dictionary<string, string> pfade =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Ist die Suche durch? Auch ohne Fund wird das true.</summary>
        public static bool Ready { get; private set; }

        /// <summary>
        /// Woher die Modelle kommen, in einem Satz fuer die Tafel. Steht auch
        /// dann etwas Lesbares drin, wenn nichts gefunden wurde: Ein leerer
        /// Stand ohne Erklaerung ist das, was in der Brille ratlos macht.
        /// </summary>
        public static string Origin { get; private set; } = "not searched yet";

        /// <summary>Namen der gefundenen Modelle, alphabetisch.</summary>
        public static IReadOnlyList<string> Names => namen;

        /// <summary>Wird einmal ausgeloest, wenn die Suche durch ist.</summary>
        public static event Action Loaded;

        /// <summary>
        /// Ein Modell, oder null.
        ///
        /// Erst das Bundle, dann <c>Resources/roboter/</c>, dann
        /// <c>Resources/</c> selbst. Das Bundle steht vorn, weil es die
        /// Absicht desjenigen ausdrueckt, der es aufs Geraet geschoben hat.
        /// Der letzte Versuch ohne Unterordner ist fuer Namen, die direkt
        /// unter <c>Resources</c> liegen.
        /// </summary>
        public static GameObject Template(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            if (bundle != null && pfade.TryGetValue(name, out string pfad))
            {
                GameObject aus = bundle.LoadAsset<GameObject>(pfad);
                if (aus != null) return aus;
            }

            return Resources.Load<GameObject>(Folder + "/" + name)
                   ?? Resources.Load<GameObject>(name);
        }

        /// <summary>
        /// Was unter <c>Resources/roboter/</c> liegt.
        ///
        /// Das ist der Weg, der im Editor und im Build derselbe ist:
        /// <see cref="Resources.LoadAll"/> braucht keine
        /// <c>AssetDatabase</c>. Gezaehlt wird nur, was auch wirklich ein
        /// Roboter ist, also mindestens einen Articulation Body mitbringt.
        /// Ein Prefab ohne Gelenke waere in der Bibliothek eine Attrappe.
        /// </summary>
        private static List<string> AusResources()
        {
            var gefunden = new List<string>();

            foreach (GameObject go in Resources.LoadAll<GameObject>(Folder))
            {
                if (go == null) continue;
                if (go.GetComponentInChildren<ArticulationBody>(true) == null) continue;
                gefunden.Add(go.name);
            }

            return gefunden;
        }

        /// <summary>
        /// Sucht die Modelle. Von <see cref="FeatureShowcase"/> in
        /// <c>Start</c> gestartet, laeuft einmal pro Sitzung.
        /// </summary>
        public static IEnumerator Load()
        {
            if (Ready) yield break;

            // 0. Eine Bibliothek ausserhalb des Builds, auf die der Player
            //    ausdruecklich verwiesen wurde. Nur im Player: Im Editor
            //    kommt die Bibliothek ueber die AssetDatabase, und dasselbe
            //    Modell zweimal zu zeigen hilft niemandem.
            if (!Application.isEditor)
            {
                string extern_ = ExternalLibraryBundle(out string woher);
                if (extern_ != null)
                {
                    AssetBundleCreateRequest r = AssetBundle.LoadFromFileAsync(extern_);
                    yield return r;
                    if (Uebernehmen(r.assetBundle, "external library (" + woher + ")")) yield break;

                    Debug.LogWarning($"[Showcase] {extern_} ({woher}) is there but does not load. "
                                     + "Usually it is a bundle for the wrong platform or Unity version.");
                }
            }

            // 1. Auf der Platte, also nachtraeglich aufs Geraet geschoben.
            string platte = Path.Combine(Application.persistentDataPath,
                                         Folder, PlatformFolder(), BundleName);
            if (File.Exists(platte))
            {
                AssetBundleCreateRequest r = AssetBundle.LoadFromFileAsync(platte);
                yield return r;
                if (Uebernehmen(r.assetBundle, "persistentDataPath")) yield break;

                Debug.LogWarning($"[Showcase] {platte} is there but does not load. "
                                 + "Usually it is a bundle for the wrong platform.");
            }

            // 2. Im Build mitgeliefert. Immer ueber UnityWebRequest, auch am
            //    Schreibtisch: Auf Android geht es nur so, und zwei Wege zu
            //    pflegen heisst, einen davon selten zu pruefen.
            string url = Application.streamingAssetsPath
                         + "/" + Folder + "/" + PlatformFolder() + "/" + BundleName;
            if (!url.Contains("://")) url = "file:///" + url;

            using (UnityWebRequest anfrage = UnityWebRequestAssetBundle.GetAssetBundle(url))
            {
                yield return anfrage.SendWebRequest();

                if (anfrage.result == UnityWebRequest.Result.Success
                    && Uebernehmen(DownloadHandlerAssetBundle.GetContent(anfrage),
                                   "StreamingAssets"))
                    yield break;
            }

            // 3. Kein Bundle. Das ist der Normalfall und kein Fehler:
            //    Resources traegt die Modelle, und das Skelett braucht
            //    ohnehin keine.
            Fertig(null, null);
        }

        private static bool Uebernehmen(AssetBundle geladen, string woher)
        {
            if (geladen == null) return false;

            bundle = geladen;
            pfade.Clear();
            var gefunden = new List<string>();

            foreach (string pfad in bundle.GetAllAssetNames())
            {
                if (!pfad.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) continue;

                string kurz = Path.GetFileNameWithoutExtension(pfad);
                if (pfade.ContainsKey(kurz)) continue;
                pfade[kurz] = pfad;
                gefunden.Add(kurz);
            }

            Fertig(gefunden, woher);
            return true;
        }

        /// <summary>
        /// Schliesst die Suche ab: Bundlenamen und Resources zusammenlegen,
        /// Herkunft fuer die Tafel formulieren, Bescheid geben.
        ///
        /// Beides wird <b>vereinigt</b> und nicht gegeneinander ausgespielt.
        /// Wer ein Bundle aufs Geraet schiebt, will seine Modelle zusaetzlich
        /// sehen und nicht die anderen verlieren.
        /// </summary>
        private static void Fertig(List<string> ausBundle, string woher)
        {
            var alle = ausBundle ?? new List<string>();
            int imBundle = alle.Count;

            foreach (string name in AusResources())
                if (!alle.Contains(name)) alle.Add(name);

            alle.Sort(StringComparer.OrdinalIgnoreCase);
            namen = alle.ToArray();
            int inResources = namen.Length - imBundle;

            Ready = true;
            Origin = namen.Length == 0
                ? $"nothing found: neither a bundle nor Resources/{Folder}"
                : imBundle == 0
                    ? $"Resources/{Folder}: {inResources} models"
                    : $"{woher}: {imBundle} im Bundle, {inResources} in Resources/{Folder}";

            Debug.Log($"[Showcase] Robot models, {Origin}: "
                      + (namen.Length > 0 ? string.Join(", ", namen) : "none"));

            Loaded?.Invoke();
            LibraryReport();
        }

        /// <summary>Kommandozeile: <c>SMART-XR.exe -smartxrLibraryReport bericht.txt</c>.</summary>
        public const string ReportArgument = "-smartxrLibraryReport";

        /// <summary>
        /// Diagnose fuer einen fertigen Player, sonst aus: Mit
        /// <see cref="ReportArgument"/> schreibt er nach der Suche Herkunft,
        /// Zahl und Namen der Modelle in die Datei und beendet sich. So laesst
        /// sich ein Build ohne Brille und ohne Blick auf den Bildschirm
        /// pruefen (verwendet am 16.11. fuer die drei Wege zur externen
        /// Bibliothek). Ohne das Argument passiert nichts.
        /// </summary>
        private static void LibraryReport()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (!string.Equals(args[i], ReportArgument, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    // Nicht nur die Namen: jedes Modell wirklich laden, so
                    // wie der Katalog es tut.
                    int ladbar = 0;
                    var kaputt = new List<string>();
                    foreach (string n in namen)
                    {
                        GameObject vorbild = Template(n);
                        if (vorbild != null && vorbild.GetComponentInChildren<ArticulationBody>(true) != null) ladbar++;
                        else kaputt.Add(n);
                    }
                    File.WriteAllLines(args[i + 1], new[]
                    {
                        "origin: " + Origin,
                        "count: " + namen.Length,
                        "loadable with Articulation Body: " + ladbar
                            + (kaputt.Count > 0 ? " (not: " + string.Join(", ", kaputt) + ")" : ""),
                        "names: " + string.Join(", ", namen),
                    });
                }
                catch (Exception e)
                {
                    Debug.LogError("[Showcase] library report not written: " + e.Message);
                }
                if (!Application.isEditor) Application.Quit();
                return;
            }
        }

        /// <summary>
        /// Verankert ein Robotermodell, sodass es stehen bleibt, und meldet
        /// in einem Satz, was getan wurde.
        ///
        /// WARUM DAS MEHR IST ALS EIN UNBEWEGLICHER FUSS
        /// ---------------------------------------------
        /// Befund: Das Modell fliegt auf, weil es Geschwindigkeit hat, seine
        /// Basis aber nicht mit seinen Gliedern verbunden ist. Genau so ist
        /// es, und es liegt nicht an
        /// der Physik, sondern am Modell.
        ///
        /// Der URDF-Importer haengt einen Articulation Body an jedes Glied,
        /// das ueber ein <b>Gelenk</b> angebunden ist. Das Wurzelglied hat
        /// kein Gelenk, bekommt also keinen Koerper. Beim KR 10 heisst es
        /// <c>base_link</c>, und darunter haengen zwei Glieder: <c>base</c>
        /// (fest) und <c>link_1</c> (drehend). Beide haben einen Koerper,
        /// keiner hat einen Koerper ueber sich.
        ///
        /// Damit gibt es <b>zwei unabhaengige Articulation-Wurzeln</b>: den
        /// Fuss und den ganzen Arm. Wer nur die erste findet und unbeweglich
        /// macht, nagelt den Fuss fest und laesst den Arm frei fliegen. Von
        /// aussen sieht es aus, als waere die Basis nicht mit den Gliedern
        /// verbunden, und genau das ist es auch.
        ///
        /// Die Abhilfe ist nicht, beide Wurzeln festzunageln -- dann waere
        /// der Arm starr. Sie ist, dem <b>gemeinsamen Elternteil</b> einen
        /// Koerper zu geben. Danach sind Fuss und Arm seine Kinder, die
        /// Gelenkarten aus dem URDF gelten unveraendert weiter, und es gibt
        /// genau eine Wurzel, die man festnageln kann.
        ///

        /// <summary>
        /// Wie sich die Stossflaechen eines Schaumodells verhalten sollen.
        ///
        /// WARUM DAS EINE WAHL IST UND KEIN AN/AUS
        /// ---------------------------------------
        /// Die Vorgabe: eine der beiden Moeglichkeiten waehlen und sie
        /// gesammelt im Code ein- oder ausschalten.
        ///
        /// Das Problem, das gelöst werden muss, ist eng: Ein Schaumodell
        /// soll <b>keine Kontakte</b> haben. Es stellt eine Rechnung dar,
        /// jeder Gelenkwinkel kommt von aussen, und ein Kontakt mit dem Boden
        /// oder mit dem eigenen uebernaechsten Glied stemmt sich dagegen --
        /// das war Stand 0 und Stand 1.
        ///
        /// Das heisst aber nicht, dass die Collider weg muessen. Sie tun
        /// mehr als stossen: Auf ihnen landen Strahlen und Abfragen, und
        /// darauf baut alles auf, was spaeter einmal einen Roboter antasten,
        /// anfassen oder in eine Schutzzone stellen soll.
        /// </summary>
        public enum ColliderMode
        {
            /// <summary>
            /// Collider ganz abgeschaltet. Billigste Fassung, aber ein
            /// abgeschalteter Collider ist auch fuer Strahlen und Abfragen
            /// nicht mehr da.
            /// </summary>
            Aus,

            /// <summary>
            /// Collider an, Kontakte aus: <c>excludeLayers</c> schliesst
            /// alle Ebenen aus.
            ///
            /// Das ist die <b>Voreinstellung</b>, weil es genau das
            /// Problem loest und nichts darueber hinaus wegnimmt. Der
            /// Physikmotor rechnet keinen Stoss mehr, und
            /// <c>Physics.Raycast</c>, <c>OverlapBox</c> und die
            /// Interaktoren der Toolkit treffen weiter: Ebenenueberschreibungen
            /// gelten fuer die Kollisionserkennung, nicht fuer Abfragen.
            /// </summary>
            QueryOnly,

            /// <summary>
            /// Unangetastet. Fuer einen Stand, der echte Kontakte zeigen
            /// will -- und der dann auch damit rechnen muss, dass sein
            /// Modell nicht mehr genau dort steht, wo die Kinematik es
            /// hinrechnet.
            /// </summary>
            Full,
        }

        /// <summary>
        /// Was <see cref="Anchor"/> mit den Stossflaechen macht. Wer es
        /// anders will, setzt es <b>vor</b> dem Aufstellen, oder ruft
        /// <see cref="SetColliders"/> fuer sein Modell allein.
        /// </summary>
        public static ColliderMode Colliders = ColliderMode.QueryOnly;

        /// <summary>
        /// Setzt das Stossverhalten aller Collider unter
        /// <paramref name="modell"/> und gibt zurueck, wie viele es waren.
        ///
        /// Der gesammelte Zugriff: ein Aufruf fuer das
        /// ganze Modell, unabhaengig davon, wie viele Glieder und wie viele
        /// Kollisionsnetze es mitbringt.
        /// </summary>
        public static int SetColliders(GameObject modell, ColliderMode wie)
        {
            if (modell == null) return 0;

            Collider[] alle = modell.GetComponentsInChildren<Collider>(true);
            foreach (Collider c in alle)
            {
                switch (wie)
                {
                    case ColliderMode.Aus:
                        c.enabled = false;
                        break;

                    case ColliderMode.QueryOnly:
                        c.enabled = true;
                        // Alle 32 Ebenen ausgeschlossen. ~0 statt -1
                        // geschrieben, weil es hier um Bits geht und nicht
                        // um eine Zahl.
                        c.excludeLayers = ~0;
                        break;

                    case ColliderMode.Full:
                        c.enabled = true;
                        c.excludeLayers = 0;
                        break;
                }
            }
            return alle.Length;
        }

        /// Das ist die Bauform <b>jedes</b> URDF-Imports und keine
        /// Besonderheit des KR 10. Deshalb steht es hier und nicht an einem
        /// einzelnen Stand.
        /// </summary>
        public static string Anchor(GameObject modell)
        {
            if (modell == null) return "no model";

            // Vor allem anderen: Das Prefab bringt die Tastatursteuerung des
            // URDF-Importers mit, und die wuerde unsere Antriebe wieder
            // entscharfen. Siehe FremdsteuerungEntfernen.
            int fremd = RemoveForeignControllers(modell);

            ArticulationBody[] alle = modell.GetComponentsInChildren<ArticulationBody>(true);
            if (alle.Length == 0) return "no Articulation Bodies";

            var wurzeln = new List<ArticulationBody>();
            foreach (ArticulationBody k in alle)
                if (ArticulationVorfahr(k.transform) == null) wurzeln.Add(k);

            string zusatz = "";
            if (wurzeln.Count > 1)
            {
                Transform gemeinsam = GemeinsamerVorfahr(wurzeln);
                if (gemeinsam != null && gemeinsam.GetComponent<ArticulationBody>() == null)
                {
                    ArticulationBody dach = gemeinsam.gameObject.AddComponent<ArticulationBody>();
                    zusatz = $"{wurzeln.Count} Wurzeln zusammengefasst unter "
                             + $"'{gemeinsam.name}'; ";
                    wurzeln.Clear();
                    wurzeln.Add(dach);
                    alle = modell.GetComponentsInChildren<ArticulationBody>(true);
                }
                else
                {
                    zusatz = $"<color=#ffb86b>{wurzeln.Count} articulation roots, "
                             + "no common parent without a body</color>; ";
                }
            }

            int geklemmt = 0;
            foreach (ArticulationBody k in alle)
            {
                ArticulationJointActuator.PrepareForPositionControl(k);
                if (!ArticulationJointActuator.IsJoint(k)) continue;

                // Sollwert gleich Istwert, und dabei die Geschwindigkeit auf
                // null: Ein scharfer Antrieb ohne passenden Sollwert reisst
                // das Gelenk dorthin, wo der Sollwert aus dem Prefab steht.
                var antrieb = new ArticulationJointActuator(k);
                // Liegt die Ruhelage ausserhalb der Grenzen (Kinova, FR3,
                // KR 150), setzt SetPosition das Gelenk gleich auf die
                // naechste Grenze, statt es vom Antrieb dorthin ziehen zu
                // lassen. Gezaehlt, damit es auf der Tafel steht.
                float ist = antrieb.Position;
                if (antrieb.HasLimits && (ist < antrieb.Lower || ist > antrieb.Upper)) geklemmt++;
                antrieb.SetPosition(ist, immediate: true);
            }

            int stossflaechen = SetColliders(modell, Colliders);

            // Womit sich ein unsichtbares Modell verraet. Ein Prefab, dessen
            // Netze beim Kopieren liegen geblieben sind, hat weiter seine
            // Gelenke und sieht in jedem Protokoll gesund aus -- in der
            // Brille steht dort aber nichts. Diese Zahl sagt es.
            int netze = 0;
            foreach (Renderer r in modell.GetComponentsInChildren<Renderer>(true))
                if (r.enabled) netze++;

            foreach (ArticulationBody w in wurzeln)
            {
                w.immovable = true;
                // Die Lage steht im Physikmotor und nicht im Transform. Wer
                // ein Modell nach dem Instanziieren umhaengt, verschiebt nur
                // die Darstellung.
                w.TeleportRoot(w.transform.position, w.transform.rotation);
            }

            Physics.SyncTransforms();

            return zusatz
                   + $"{alle.Length} Koerper, {wurzeln.Count} Wurzel(n) festgenagelt, "
                   + $"{stossflaechen} Stossflaechen {Colliders}, "
                   + (netze > 0
                       ? $"{netze} sichtbare Netze"
                       : "<color=#ffb86b>NO visible mesh</color>")
                   + (fremd > 0 ? $", {fremd} foreign controller(s) removed" : "")
                   + (geklemmt > 0 ? $", {geklemmt} joint(s) moved into their limits" : "");
        }


        /// <summary>
        /// Die Namen der Skripte, die ein URDF-Import mitbringt und die in
        /// einer Schau nichts zu suchen haben.
        ///
        /// WAS DIESE SKRIPTE TUN
        /// ---------------------
        /// <c>Unity.Robotics.UrdfImporter.Control.Controller</c> ist die
        /// Tastatursteuerung, die der Importer seinen Beispielen beilegt. Sie
        /// ist fuer eine Demo am Schreibtisch gedacht und tut beim Start vier
        /// Dinge:
        ///
        /// <list type="bullet">
        /// <item>sie zeichnet ueber <c>OnGUI</c> zwei Zeilen mitten ins Bild:
        /// „Press left/right arrow keys to select a robot joint."</item>
        /// <item>sie haengt an <b>jeden</b> Articulation Body ein
        /// <c>JointControl</c>, das in jedem Physikschritt den Sollwert des
        /// Gelenks aus den Pfeiltasten fortschreibt</item>
        /// <item>sie setzt Steifigkeit, Daempfung und Kraftgrenze aller
        /// Antriebe auf die Werte ihrer eigenen Felder -- im beigelegten
        /// Prefab stehen dort <b>Nullen</b></item>
        /// <item>sie faerbt die Netze des gewaehlten Gelenks rot</item>
        /// </list>
        ///
        /// Jeder einzelne Punkt ist in einer Schau falsch. Die eingeblendete
        /// Zeile ist in der Brille nicht lesbar und wegen
        /// <c>Screen.width</c> ohnehin an der falschen Stelle; das
        /// mitgeschriebene Gelenkziel kaempft gegen das, was die Schau
        /// kommandiert; und eine Kraftgrenze von null heisst, dass der
        /// Antrieb nichts mehr halten kann.
        ///
        /// Gemeldet wurde genau das: Mit diesem Modell ging auch das
        /// Steuerskript des Importers an, samt seinem Hinweis, mit den
        /// Pfeiltasten einen Roboter zu waehlen. Der Befund stimmte, und er
        /// gilt nicht nur fuer die Bibliothek: Das Skript steckt im
        /// beigelegten KR-10-Prefab und kam damit an <b>jedem</b> Stand mit.
        ///
        /// WARUM ENTFERNEN UND NICHT ABSCHALTEN
        /// ------------------------------------
        /// Weil Abschalten nur <c>Update</c> und <c>OnGUI</c> stillstellt.
        /// Die <c>JointControl</c>-Komponenten bleiben liegen und schreiben
        /// in jedem Physikschritt weiter, denn sie haengen an eigenen
        /// Objekten. Weg ist weg.
        ///
        /// WARUM UEBER NAMEN
        /// -----------------
        /// Damit dieses Paket den URDF-Importer nicht als Abhaengigkeit
        /// braucht. Wer die Schau ohne ihn benutzt, hat die Typen nicht, und
        /// dann ist hier auch nichts zu entfernen.
        /// </summary>
        private static readonly string[] Fremdskripte =
        {
            "Unity.Robotics.UrdfImporter.Control.Controller",
            "JointControl",
            "FKRobot",
            "IKRobot",
        };

        /// <summary>
        /// Nimmt dem Modell die mitgelieferte Fremdsteuerung und sagt, wie
        /// viele Skripte das waren.
        ///
        /// Aufgerufen aus <see cref="Anchor"/>, also bevor die Antriebe
        /// scharf gemacht werden: Sonst setzt der Importer-Controller in
        /// seinem <c>Start</c> die Kraftgrenzen wieder auf null, und zwar
        /// nach uns.
        ///
        /// Erst abschalten, dann zerstoeren. <c>Destroy</c> raeumt am Ende
        /// des Bildes auf, <c>Start</c> laeuft aber nur auf eingeschalteten
        /// Komponenten: Ein ausgeschaltetes Skript kommt also nicht mehr dazu,
        /// seine <c>JointControl</c>-Kinder anzulegen.
        /// </summary>
        public static int RemoveForeignControllers(GameObject modell)
        {
            if (modell == null) return 0;

            int entfernt = 0;
            foreach (Component c in modell.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;

                string name = c.GetType().FullName;
                bool fremd = false;
                foreach (string f in Fremdskripte)
                    if (name == f) { fremd = true; break; }
                if (!fremd) continue;

                if (c is MonoBehaviour mb) mb.enabled = false;
                UnityEngine.Object.Destroy(c);
                entfernt++;
            }

            if (entfernt > 0)
                Debug.Log($"[Showcase] '{modell.name}': {entfernt} bundled "
                          + "control script(s) removed (keyboard control of the "
                          + "URDF importer).");
            return entfernt;
        }

        /// <summary>Der naechste Articulation Body <b>oberhalb</b> von t.</summary>
        private static ArticulationBody ArticulationVorfahr(Transform t)
        {
            for (Transform p = t.parent; p != null; p = p.parent)
            {
                var k = p.GetComponent<ArticulationBody>();
                if (k != null) return k;
            }
            return null;
        }

        /// <summary>
        /// Das naechste gemeinsame Elternteil aller uebergebenen Koerper,
        /// oder null.
        /// </summary>
        private static Transform GemeinsamerVorfahr(List<ArticulationBody> koerper)
        {
            if (koerper.Count == 0) return null;

            for (Transform kandidat = koerper[0].transform.parent;
                 kandidat != null; kandidat = kandidat.parent)
            {
                bool fuerAlle = true;
                for (int i = 1; i < koerper.Count && fuerAlle; i++)
                {
                    bool gefunden = false;
                    for (Transform p = koerper[i].transform.parent; p != null; p = p.parent)
                        if (p == kandidat) { gefunden = true; break; }
                    fuerAlle = gefunden;
                }
                if (fuerAlle) return kandidat;
            }
            return null;
        }



        /// <summary>
        /// Liest die Kette eines beigelegten Modells, ohne OPW-Umweg, samt
        /// dem Rahmen, auf den sie sich bezieht.
        ///
        /// WOFUER, WENN ES DOCH KennwerteAbleiten GIBT
        /// -------------------------------------------
        /// Weil nicht jeder Roboter ein OPW-Sechsachser ist. Der SO-101 hat
        /// fuenf Achsen; die geschlossene Loesung gibt es fuer ihn nicht, die
        /// Kette aber schon. Und alles, was der Fuenfachserstand braucht --
        /// <see cref="FiveAxisProjection"/> und der numerische Loeser --
        /// arbeitet auf einer Kette und nicht auf sieben Kennwerten.
        ///
        /// <paramref name="rahmen"/> ist die Lage des Kettenfusses im Rahmen
        /// der <b>Modellwurzel</b>, nicht in der Welt: Das Modell wird hier
        /// nur ausgemessen und gleich wieder weggeworfen, waehrend der Stand
        /// sein eigenes aufstellt.
        /// </summary>
        public static SerialChain DeriveChain(string name, out Pose rahmen)
        {
            rahmen = Pose.identity;

            GameObject vorbild = Template(name);
            if (vorbild == null)
            {
                // Stilles null war hier ein Fehler. Am 10.11. zeigte der
                // Fuenfachserstand keinen SO-101, und weil diese Zeile
                // nichts sagte, war im Protokoll kein Unterschied zwischen
                // "kein Modell beigelegt" und "Kette nicht lesbar" zu sehen.
                Debug.Log($"[Showcase] No model '{name}' in {Origin}. "
                          + "The chain is computed instead of read.");
                return null;
            }

            GameObject probe = UnityEngine.Object.Instantiate(vorbild);
            probe.name = "Model for measuring";
            probe.SetActive(false);

            try
            {
                var antriebe = RobotChainBuilder.FindActuators(probe.transform,
                                                               JointBackend.Auto);
                Transform tcp = RobotChainBuilder.FindTcp(probe.transform, antriebe);

                if (!RobotChainBuilder.TryBuild(antriebe, tcp,
                                                out RobotChainBuilder.Result ergebnis,
                                                out string problem))
                {
                    Debug.LogWarning($"[Showcase] Model '{name}' yields no chain: "
                                     + problem);
                    return null;
                }

                if (ergebnis.Base != null)
                {
                    rahmen = new Pose(
                        probe.transform.InverseTransformPoint(ergebnis.Base.position),
                        Quaternion.Inverse(probe.transform.rotation)
                            * ergebnis.Base.rotation);
                }

                return ergebnis.Chain;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(probe);
                else UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        /// <summary>
        /// Leitet die OPW-Kennwerte aus einem beigelegten Modell ab, oder
        /// gibt null zurueck.
        ///
        /// WARUM HIER UND NICHT IN DER SCHAU
        /// ---------------------------------
        /// Weil es eine Aussage ueber ein <b>Modell</b> ist und nicht ueber
        /// einen Rundgang. Und weil ein Test denselben Weg gehen muss wie die
        /// Schau: Steht die Ableitung in einer privaten Methode, prueft der
        /// Test eine Nachbildung.
        ///
        /// Das Modell wird dafuer instanziiert, ausgemessen und wieder
        /// weggeworfen. Abgeschaltet, damit in der Zwischenzeit keine Physik
        /// daran rechnet.
        /// </summary>
        public static OpwDerivation DeriveParameters(string name)
        {
            GameObject vorbild = Template(name);
            if (vorbild == null) return null;

            // DIE PROBE NUR EINMAL
            // --------------------
            // Ausmessen heisst: das Modell instanziieren, die Kette lesen,
            // acht Kandidaten gegenrechnen. Das geschah bei jedem Start des
            // Play-Modus, mitten in FeatureShowcase.Start. Das Ergebnis haengt
            // aber nur am Prefab. Also wird es gemerkt: fuer die Sitzung im
            // Speicher, und im Editor zusaetzlich im SessionState, damit es
            // den Domain Reload beim naechsten Play-Modus uebersteht. Der
            // Schluessel enthaelt den Abhaengigkeits-Hash des Prefabs; wer
            // es aendert, bekommt eine neue Probe.
            string schluessel = AbleitungSchluessel(name, vorbild);
            if (ableitungen.TryGetValue(schluessel, out OpwDerivation gemerkt)) return gemerkt;
            OpwDerivation ausSitzung = AbleitungAusSitzung(schluessel);
            if (ausSitzung != null)
            {
                ableitungen[schluessel] = ausSitzung;
                return ausSitzung;
            }

            OpwDerivation neu = ProbeAbleiten(name, vorbild);
            if (neu != null)
            {
                ableitungen[schluessel] = neu;
                AbleitungMerken(schluessel, neu);
            }
            return neu;
        }

        private static readonly Dictionary<string, OpwDerivation> ableitungen =
            new Dictionary<string, OpwDerivation>();

        /// <summary>Schluessel einer Ableitung: Name, Herkunft und, im Editor, der Stand des Prefabs.</summary>
        private static string AbleitungSchluessel(string name, GameObject vorbild)
        {
            string stand = vorbild.GetInstanceID().ToString();
#if UNITY_EDITOR
            string pfad = UnityEditor.AssetDatabase.GetAssetPath(vorbild);
            if (!string.IsNullOrEmpty(pfad))
                stand = pfad + "#" + UnityEditor.AssetDatabase.GetAssetDependencyHash(pfad);
#endif
            return name + "|" + stand;
        }

        /// <summary>Form fuer den SessionState: OpwDerivation selbst hat eine nur lesbare Liste.</summary>
        [Serializable]
        private sealed class GemerkteAbleitung
        {
            public bool Usable;
            public OpwParameters Parameters;
            public Pose Base;
            public Pose Tool;
            public float MaxPositionError;
            public float MaxOrientationErrorDegrees;
            public List<string> Findings = new List<string>();
        }

        private const string SitzungsPraefix = "SmartXR.ShowcaseRobots.Derivation.";

        private static OpwDerivation AbleitungAusSitzung(string schluessel)
        {
#if UNITY_EDITOR
            // Nur fuer Prefabs aus dem Projekt: Ein Bundle hat keinen Pfad,
            // und seine Instanz-ID gilt nur fuer diesen Lauf.
            if (!schluessel.Contains("#")) return null;
            string json = UnityEditor.SessionState.GetString(SitzungsPraefix + schluessel, null);
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var g = JsonUtility.FromJson<GemerkteAbleitung>(json);
                if (g == null) return null;
                var d = new OpwDerivation
                {
                    Usable = g.Usable,
                    Parameters = g.Parameters,
                    Base = g.Base,
                    Tool = g.Tool,
                    MaxPositionError = g.MaxPositionError,
                    MaxOrientationErrorDegrees = g.MaxOrientationErrorDegrees,
                };
                if (g.Findings != null) d.Findings.AddRange(g.Findings);
                return d;
            }
            catch (Exception)
            {
                return null;
            }
#else
            return null;
#endif
        }

        private static void AbleitungMerken(string schluessel, OpwDerivation d)
        {
#if UNITY_EDITOR
            if (!schluessel.Contains("#")) return;
            var g = new GemerkteAbleitung
            {
                Usable = d.Usable,
                Parameters = d.Parameters,
                Base = d.Base,
                Tool = d.Tool,
                MaxPositionError = d.MaxPositionError,
                MaxOrientationErrorDegrees = d.MaxOrientationErrorDegrees,
            };
            g.Findings.AddRange(d.Findings);
            UnityEditor.SessionState.SetString(SitzungsPraefix + schluessel, JsonUtility.ToJson(g));
#endif
        }

        /// <summary>Die eigentliche Probe: instanziieren, ausmessen, wegwerfen.</summary>
        private static OpwDerivation ProbeAbleiten(string name, GameObject vorbild)
        {
            GameObject probe = UnityEngine.Object.Instantiate(vorbild);
            probe.name = "Model for measuring";
            probe.SetActive(false);

            try
            {
                var antriebe = RobotChainBuilder.FindActuators(probe.transform,
                                                               JointBackend.Auto);
                Transform tcp = RobotChainBuilder.FindTcp(probe.transform, antriebe);

                if (!RobotChainBuilder.TryBuild(antriebe, tcp,
                                                out RobotChainBuilder.Result ergebnis,
                                                out string problem))
                {
                    Debug.LogWarning($"[Showcase] Model '{name}' yields no chain: "
                                     + problem);
                    return null;
                }

                return OpwFromChain.Derive(ergebnis.Chain);
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(probe);
                else UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        /// <summary>Kommandozeile: <c>SMART-XR.exe -robotLibrary D:\RobotLibraryBundles</c>.</summary>
        public const string LibraryArgument = "-robotLibrary";

        /// <summary>Umgebungsvariable mit demselben Inhalt.</summary>
        public const string LibraryVariable = "SMARTXR_ROBOT_LIBRARY";

        /// <summary>Textdatei neben der exe, erste Zeile ist der Pfad.</summary>
        public const string LibraryPointerFile = "robot-library.txt";

        /// <summary>
        /// Wo eine Bibliothek <b>ausserhalb</b> des Builds liegt, oder null.
        ///
        /// WARUM ES DAS GIBT
        /// -----------------
        /// Die ganze lokale Bibliothek ist ein Bundle von einigen hundert
        /// Megabyte. In <c>Resources</c> oder <c>StreamingAssets</c> ginge sie
        /// bei jedem Build mit, und jeder Build kopierte sie neu. Ein
        /// Windows-Player kann sie stattdessen <b>dort lesen, wo sie liegt</b>:
        /// einmal gebaut (Tools &gt; SMART-XR &gt; Robot Library &gt; Build
        /// bundle), dann nur noch darauf verwiesen.
        ///
        /// Drei Wege, der erste gefundene gilt: Kommandozeile
        /// (<see cref="LibraryArgument"/>), Umgebungsvariable
        /// (<see cref="LibraryVariable"/>), Datei <see cref="LibraryPointerFile"/>
        /// neben der exe. Der Pfad darf auf die Bundledatei zeigen oder auf
        /// den Ordner darueber (<c>&lt;ordner&gt;/&lt;Plattform&gt;/roboter</c>);
        /// ein relativer Pfad gilt ab dem Ordner der exe.
        /// </summary>
        public static string ExternalLibraryBundle(out string woher)
        {
            woher = null;
            string ort = null;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length && ort == null; i++)
                if (string.Equals(args[i], LibraryArgument, StringComparison.OrdinalIgnoreCase))
                {
                    ort = args[i + 1];
                    woher = "command line";
                }

            if (ort == null)
            {
                string v = Environment.GetEnvironmentVariable(LibraryVariable);
                if (!string.IsNullOrWhiteSpace(v))
                {
                    ort = v;
                    woher = LibraryVariable;
                }
            }

            string exeOrdner = Path.GetDirectoryName(Application.dataPath);
            if (ort == null && !string.IsNullOrEmpty(exeOrdner))
            {
                string zeiger = Path.Combine(exeOrdner, LibraryPointerFile);
                try
                {
                    if (File.Exists(zeiger))
                        foreach (string zeile in File.ReadAllLines(zeiger))
                        {
                            string z = zeile.Trim();
                            if (z.Length == 0 || z.StartsWith("#")) continue;
                            ort = z;
                            woher = LibraryPointerFile;
                            break;
                        }
                }
                catch (IOException) { }
            }

            if (ort == null) return null;

            ort = ort.Trim().Trim('"');
            if (!Path.IsPathRooted(ort) && !string.IsNullOrEmpty(exeOrdner))
                ort = Path.Combine(exeOrdner, ort);

            string gefunden = BundleIn(ort);
            if (gefunden == null)
                Debug.LogWarning($"[Showcase] Robot library from {woher} points to '{ort}', "
                                 + $"but there is no {PlatformFolder()}/{BundleName} bundle there.");
            return gefunden;
        }

        /// <summary>Die Bundledatei unter einem Ort, oder null.</summary>
        public static string BundleIn(string ort)
        {
            if (string.IsNullOrEmpty(ort)) return null;
            if (File.Exists(ort)) return ort;

            string[] kandidaten =
            {
                Path.Combine(ort, PlatformFolder(), BundleName),
                Path.Combine(ort, Folder, PlatformFolder(), BundleName),
                Path.Combine(ort, BundleName),
            };
            foreach (string k in kandidaten)
                if (File.Exists(k)) return k;
            return null;
        }

        /// <summary>
        /// Der Ordner, der zur laufenden Plattform gehoert. Dieselben Namen
        /// vergibt das Editorwerkzeug beim Bauen des Bundles.
        /// </summary>
        public static string PlatformFolder()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.Android:
                    return "Android";
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXEditor:
                    return "macOS";
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxEditor:
                    return "Linux";
                default:
                    return "Windows";
            }
        }

        /// <summary>
        /// Raeumt die Statik auf, bevor eine neue Sitzung anfaengt.
        ///
        /// Ohne das bricht der zweite Start im Editor: Ein Bundle, das schon
        /// geladen ist, laesst sich nicht zweimal laden, und die Statik
        /// ueberlebt den Play-Modus, wenn der Domain Reload abgeschaltet ist.
        /// Der Fehler lautet dann „another AssetBundle with the same files is
        /// already loaded" und sieht aus wie ein Fehler der Datei.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Zurueck()
        {
            // Erst sammeln, dann entladen: Das Entladen aendert die Aufzaehlung,
            // ueber die wir sonst gerade laufen.
            var offene = new List<AssetBundle>(AssetBundle.GetAllLoadedAssetBundles());
            foreach (AssetBundle offen in offene)
            {
                if (offen != null && offen.name == BundleName) offen.Unload(true);
            }

            bundle = null;
            namen = new string[0];
            pfade.Clear();
            Ready = false;
            Origin = "not searched yet";
            Loaded = null;
            ableitungen.Clear();

            // Auch die Wahl zurueck auf die Voreinstellung. Ein statisches
            // Feld ueberlebt das Verlassen des Spielmodus, und ein Stand, der
            // es fuer sich umgestellt hat, wuerde es sonst dem naechsten Lauf
            // vererben: ein Fehler, der nur beim zweiten Start auftritt.
            Colliders = ColliderMode.QueryOnly;
        }
    }
}
