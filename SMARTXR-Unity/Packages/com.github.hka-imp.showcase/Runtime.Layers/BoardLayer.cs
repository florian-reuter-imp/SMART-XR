using SmartXR.Blocks;
using System;
using System.Reflection;
using Unity.XR.CompositionLayers;
using Unity.XR.CompositionLayers.Extensions;
using Unity.XR.CompositionLayers.Layers;
using Unity.XR.CompositionLayers.Services;
using Unity.XR.CompositionLayers.UIInteraction;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.CompositionLayers;

namespace SmartXR.Showcase.Layers
{
    /// <summary>
    /// Zeigt die Tafel eines Standes wahlweise als Compositor-Ebene (Quad
    /// Layer) oder als gewoehnliche Weltflaeche, mit einem Knopf zum
    /// Umschalten. Ein Prototyp: Er soll in der Brille zeigen, ob die Ebene
    /// das Flimmern der Tafeln behebt.
    ///
    /// WARUM EINE EBENE GEGEN FLIMMERN HELFEN KANN
    /// -------------------------------------------
    /// Eine Weltflaeche wird zweimal abgetastet: erst beim Zeichnen ins
    /// Augenbild, dann vom Compositor, der das Augenbild fuer Linse und
    /// letzte Kopfbewegung noch einmal verzerrt. Duenne Striche der Schrift
    /// treffen dabei von Bild zu Bild andere Pixel, und das sieht man als
    /// Flimmern. Eine Quad-Ebene gibt dem Compositor die Tafel als eigenes
    /// Bild mit eigener Lage; er tastet sie nur einmal ab, direkt in die
    /// Linsenverzerrung. Dazu kann die Quest beim Abtasten mitteln
    /// (<see cref="MetaLayerFilter"/>).
    ///
    /// WIE DIE UI IN DIE EBENE KOMMT
    /// -----------------------------
    /// Unitys Weg, <see cref="InteractableUIMirror"/>: Eine Kamera rendert die
    /// Canvas in eine Textur, die Ebene zeigt sie, und ein Collider auf der
    /// Ebene leitet die Strahlen der XR Interaction Toolkit an die Canvas
    /// weiter. Die Canvas muss dafuer das erste Kind der Ebene sein; deshalb
    /// wird die Tafel des Standes umgehaengt und nicht kopiert. Eine Kopie
    /// muesste jeden Messwert und jede Erklaerung doppelt fuehren.
    ///
    /// WIE SIE SICH WIE EIN DING IN DER WELT VERHAELT
    /// ----------------------------------------------
    /// Eine Ebene UEBER der Szene (Overlay) laege vor allem, auch vor der
    /// Hand und dem Roboter, der vor ihr steht. Deshalb liegt sie UNTER der
    /// Szene (Order kleiner 0) und wird durch ein Loch im Augenbild
    /// sichtbar: ein Viereck genau auf der Tafel, das Farbe und Alpha 0
    /// schreibt und Tiefe (Shader <c>Hidden/SmartXR/BoardLayerHole</c>). Was
    /// davor gezeichnet wird, deckt die Ebene ab; was dahinter steht,
    /// scheitert am Tiefentest. Damit das Loch beim Compositor ankommt,
    /// braucht das Augenbild einen Alphakanal bis zum Schluss:
    /// <see cref="KameraVorbereiten"/>.
    ///
    /// WANN SIE AN IST
    /// ---------------
    /// Seit dem Befund *"der layer modus ist deutlich besser, bitte fuer alle
    /// so machen"* bekommt jede Tafel jedes Standes eine solche Komponente,
    /// dazu die Lektionen (<see cref="BoardLayerHook.Offer"/>). Ebene ist
    /// eine Tafel aber nur an einem wachen Stand. Wach ist hoechstens einer,
    /// also sind es hoechstens zwei Ebenen zur Zeit (Tafel und Lektion), dazu
    /// die Szene selbst. Die Quest verkraftet etwa fuenfzehn; alle Tafeln im
    /// Blick als Ebene waeren bei sechzehn Staenden mit Lektion schon ueber
    /// dreissig, und schlafende Tafeln sind gedimmt und ohnehin nicht zum
    /// Lesen da.
    ///
    /// Zuerst entscheidet <see cref="LayersAvailable"/>: Ebenen nur, wenn
    /// das OpenXR-Feature fuer Composition Layers aktiv ist und eine Brille
    /// laeuft, sonst immer die gewohnte Tafel, auch gegen die Wahl am Knopf.
    /// Im Editor ohne Brille und im XR-Simulator gibt es keinen Compositor,
    /// die Ebene bliebe schwarz. Der eine Umschalter an Stand 0
    /// (<see cref="GlobalPreference"/>) gilt fuer alle Tafeln zugleich.
    ///
    /// DER SPRINGENDE CONTROLLER IM SIMULATOR
    /// --------------------------------------
    /// Befund: *"der controller springt wild bei kontinuierlichen mouse
    /// drags, aber nur im layer setting"*. Ursache, aus dem Code von
    /// Simulator und Spiegel gelesen (ohne Maus nicht nachzustellen): Der
    /// Spiegel setzt die
    /// Kamera, die die Tafel in ihre Textur rendert (orthografisch, 100
    /// Einheiten vor der Tafel), als <c>worldCamera</c> der Canvas, und eine
    /// Canvas mit worldCamera wird ueber diese Kamera abgefragt. Der
    /// Simulator richtet im Zeigen-und-Klicken den Controller auf den
    /// naechsten Treffer unter der Maus, Physik ODER UI, und fragt die UI
    /// mit der Bildschirmposition ab (XRUIInputModule.PerformRaycast). Die
    /// unsichtbare Tafel antwortet dann ueber ihre Spiegelkamera fast
    /// ueberall auf dem Bildschirm, mit einem Weltpunkt, der zur Maus nicht
    /// passt; je nachdem, ob Physik oder diese Tafel naeher war, sprang der
    /// Controller hin und her. In der Brille gibt es dieses Zeigen nicht
    /// (die Strahlen gehen ueber den Collider der Ebene an den Spiegel), und
    /// ohne Compositor wird jetzt nie eine Ebene gebaut: Als Weltflaeche hat
    /// die Tafel keine worldCamera.
    /// </summary>
    public sealed class BoardLayer : MonoBehaviour, IResourceOwner
    {
        /// <summary>Name der Einstellung "Panels as layers" beim Vermittler (<see cref="ResourceKey.Setting"/>).</summary>
        public const string PanelsAsLayersSetting = "panelsAsLayers";
        /// <summary>Beschriftung, solange die Tafeln als Ebenen gezeigt werden.</summary>
        public const string LabelLayer = "All panels: layer";

        /// <summary>Beschriftung, solange die Tafeln Weltflaechen sind.</summary>
        public const string LabelScene = "All panels: scene";

        /// <summary>
        /// Beschriftung, solange es keinen Compositor gibt (keine laufende
        /// Brillensitzung, etwa im Simulator): Ebenen sind dann nicht waehlbar.
        /// </summary>
        public const string LabelUnavailable = "All panels: scene (no headset)";

        /// <summary>Pfad des Lochshaders unter Resources.</summary>
        public const string HoleShader = "SmartXR/BoardLayerHole";

        /// <summary>Name des Objekts, das die Ebene traegt.</summary>
        public const string LayerObjectName = "Tafel als Ebene";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            // Erst ab, dann an: Ohne Domain-Reload bliebe sonst die Anmeldung
            // aus dem letzten Play-Lauf stehen, und jeder Stand bekaeme zwei
            // Knoepfe.
            BoardLayerHook.Created -= Anbauen;
            BoardLayerHook.Created += Anbauen;
            BoardLayerHook.SwitchRequested -= SchalterAnbauen;
            BoardLayerHook.SwitchRequested += SchalterAnbauen;

            // Die Wahl gehoert zur Sitzung: Ohne Domain-Reload bliebe sonst
            // die Wahl aus dem letzten Play-Lauf stehen.
            GlobalPreference = null;
            AvailabilityOverride = null;
            alle.Clear();
            schalter = null;
            filterGemeldet = false;
            kameraNutzer.Clear();
            kamera = null;
            naechstePruefung = 0f;
            verfuegbarBild = -1;
            freieSchichten = -1;
            CapacityOverride = null;
        }

        private static void Anbauen(BoardLayerHook haken)
        {
            if (haken?.Station == null || haken.Board == null) return;
            var ebene = haken.Station.Root.gameObject.AddComponent<BoardLayer>();
            ebene.Einrichten(haken.Station, haken.Board);
        }

        private static void SchalterAnbauen(ShowcaseStation station)
        {
            if (station == null) return;
            // Ohne Compositor bleibt der Knopf ohne Wirkung; seine Beschriftung
            // sagt, warum (LabelUnavailable).
            schalter = station.AddButton(LabelScene, () =>
            {
                if (LayersAvailable) SetGlobalPreference(!Wanted);
                else SchalterBeschriften();
            });
            SchalterBeschriften();

            // Den Schalter zeigt, wer den Bedienort haelt (Vermittler,
            // Setting "panelsAsLayers"): in der Schau Stand 0 im Namen der
            // Schau, mit deren Vorrang. Kommt ein zweiter Schalter dazu,
            // erscheint trotzdem nur einer.
            FeatureShowcase schau = station.Root.GetComponentInParent<FeatureShowcase>();
            IResourceOwner wer = schau != null ? schau.Settings : new NamedOwner("Panels switch");
            Claim ort = SettingControl.Bind(wer, PanelsAsLayersSetting, schalter.gameObject,
                                            schau != null ? FeatureShowcase.SettingsPriority : 0);
            Button meiner = schalter;
            ort.Granted += _ => schalter = meiner;
            var aufraeumer = station.Root.gameObject.AddComponent<SchalterOrt>();
            aufraeumer.Ort = ort;
        }

        /// <summary>Gibt den Bedienort des Schalters frei, wenn sein Stand verschwindet.</summary>
        [AddComponentMenu("")]
        private sealed class SchalterOrt : MonoBehaviour
        {
            public Claim Ort;
            private void OnDestroy() => Ort?.Release();
        }

        // --- Ebenen beim Vermittler ------------------------------------------

        /// <summary>
        /// Nur fuer Tests: wie viele Ebenen es gleichzeitig geben darf. null:
        /// so viele, wie Unity-Schichten frei sind (8 bis 31 ohne Namen; jeder
        /// Spiegel braucht eine).
        /// </summary>
        public static int? CapacityOverride { get; set; }

        private static int freieSchichten = -1;

        /// <summary>
        /// Wie viele Tafeln zugleich Ebene sein duerfen: die freien
        /// Unity-Schichten, in diesem Projekt sieben. Jede Ebene braucht fuer
        /// ihren Spiegel eine; sind alle belegt, kaeme die naechste Tafel nicht
        /// mehr in ihre Textur.
        /// </summary>
        public static int LayerCapacity
        {
            get
            {
                if (CapacityOverride.HasValue) return CapacityOverride.Value;
                if (freieSchichten < 0)
                {
                    freieSchichten = 0;
                    for (int i = 8; i < 32; i++)
                        if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) freieSchichten++;
                }
                return freieSchichten;
            }
        }

        private Claim ebenenAnspruch;

        string IResourceOwner.OwnerId => "board-layer:" + GetInstanceID();

        /// <summary>Fuer "in use by X".</summary>
        public string DisplayName => (station != null ? station.Title : name) + " (" + (tafel != null ? tafel.name : "panel") + ")";

        /// <summary>
        /// Fragt den Vermittler nach einer Ebene (<see cref="ResourceKey.Layers"/>,
        /// Menge 1). Einmal gestellt, bleibt der Anspruch stehen, bis die Tafel
        /// keine Ebene mehr sein soll; wird er spaeter erteilt, zeigt die Tafel
        /// die Ebene, wird er entzogen, faellt sie auf die Weltflaeche zurueck.
        /// </summary>
        private bool EbeneBeanspruchen()
        {
            int n = LayerCapacity;
            if (ResourceArbiter.Capacity(ResourceKey.Layers) != n) ResourceArbiter.SetCapacity(ResourceKey.Layers, n);
            if (ebenenAnspruch == null || ebenenAnspruch.State == ClaimState.Released)
            {
                ebenenAnspruch = ResourceArbiter.Request(this, ResourceKey.Layers);
                ebenenAnspruch.Granted += _ => Anwenden();
                ebenenAnspruch.Revoked += _ =>
                {
                    if (!ShowsLayer) return;
                    SzeneZeigen();
                    ShowsLayer = false;
                };
            }
            return ebenenAnspruch.IsGranted;
        }

        private void EbeneFreigeben()
        {
            Claim c = ebenenAnspruch;
            ebenenAnspruch = null;
            c?.Release();
        }

        // --- Die eine Einstellung fuer alle Tafeln ----------------------------

        /// <summary>
        /// Die Wahl am Umschalter, fuer alle Tafeln: null heisst "wie
        /// <see cref="LayersAvailable"/>", sonst gilt die Wahl, bis sie
        /// wieder umgeschaltet wird, auch ueber Schlafen und Wecken hinweg.
        /// </summary>
        public static bool? GlobalPreference { get; private set; }

        /// <summary>
        /// Ob Tafeln gerade als Ebene gezeigt werden sollen, sobald ihr Stand
        /// wach ist.
        ///
        /// NUR MIT COMPOSITOR
        /// ------------------
        /// Befund aus dem Windows-Player mit dem XR Interaction Simulator:
        /// *"die panel variante ist einfach schwarz"*. Die Wahl am Knopf galt
        /// bisher auch ohne Brille. Ohne laufende OpenXR-Sitzung zeichnet aber
        /// niemand die Ebene, und uebrig blieb das Loch im Augenbild: schwarz.
        /// Jetzt gilt die Wahl nur, solange <see cref="LayersAvailable"/>;
        /// sonst ist jede Tafel eine Weltflaeche, und der Knopf sagt warum.
        /// </summary>
        public static bool Wanted => LayersAvailable && (GlobalPreference ?? true);

        /// <summary>
        /// Nur fuer Tests: ersetzt die Frage, ob ein Compositor laeuft. null
        /// fragt die XR-Laufzeit wirklich.
        /// </summary>
        public static bool? AvailabilityOverride { get; set; }

        /// <summary>
        /// Setzt die Wahl wie der Umschalter: true Ebenen, false Weltflaechen,
        /// null automatisch. Fuer Tests und fuer Aufrufer ohne Strahl.
        /// </summary>
        public static void SetGlobalPreference(bool? ebenenZeigen)
        {
            GlobalPreference = ebenenZeigen;
            alle.RemoveAll(e => e == null);
            foreach (BoardLayer e in alle.ToArray()) e.Anwenden();
            SchalterBeschriften();
        }

        private static readonly System.Collections.Generic.List<BoardLayer> alle =
            new System.Collections.Generic.List<BoardLayer>();

        private static Button schalter;

        // Ob schon gesagt wurde, dass es den Filter der Quest nicht gibt. Am
        // PC ueber Link ist das der Normalfall und keine Meldung je Wecken wert.
        private static bool filterGemeldet;

        private static void SchalterBeschriften()
        {
            if (schalter == null) return;
            ShowcaseStyle.SetButtonLabel(schalter,
                !LayersAvailable ? LabelUnavailable : Wanted ? LabelLayer : LabelScene);
            ShowcaseStyle.SetButtonLit(schalter, Wanted);
        }

        /// <summary>
        /// Ob es einen Compositor gibt, der Ebenen zeichnet: OpenXR-Feature
        /// fuer Composition Layers aktiv, eine Brille, die wirklich laeuft,
        /// und kein XR Interaction Simulator in der Szene (der meldet zwar
        /// simulierte Geraete, aber keine Sitzung mit Compositor). Je Bild
        /// einmal gefragt.
        /// </summary>
        public static bool LayersAvailable
        {
            get
            {
                if (AvailabilityOverride.HasValue) return AvailabilityOverride.Value;
                if (verfuegbarBild != Time.frameCount)
                {
                    verfuegbarBild = Time.frameCount;
                    verfuegbar = FeatureAktiv() && XrLaeuft() && !SimulatorLaeuft();
                }
                return verfuegbar;
            }
        }

        private static int verfuegbarBild = -1;
        private static bool verfuegbar;

        // Wann zuletzt nachgefragt wurde (Update).
        private static float naechstePruefung;

        /// <summary>Ob die Tafel gerade als Ebene gezeigt wird.</summary>
        public bool ShowsLayer { get; private set; }

        /// <summary>Die Wahl fuer diese Tafel, also die globale (<see cref="GlobalPreference"/>).</summary>
        public bool? Preference => GlobalPreference;

        /// <summary>Die Tafel, die diese Komponente als Ebene zeigt.</summary>
        public Canvas Board => tafel;

        /// <summary>Ob die Ebene unter der Szene liegt (mit Loch) oder darueber.</summary>
        public bool IsUnderlay { get; private set; }

        /// <summary>Das Objekt der Ebene, oder null, solange die Tafel keine Ebene ist.</summary>
        public GameObject LayerObject => ebeneGo;

        private ShowcaseStation station;
        private Canvas tafel;

        // Wo die Tafel hingehoert, wenn sie keine Ebene ist.
        private Transform tafelEltern;
        private Vector3 tafelPos;
        private Quaternion tafelRot;
        private Vector3 tafelSkala;
        private int tafelIndex;
        private int tafelSchicht;
        private Vector2 tafelMeter;

        private GameObject ebeneGo;
        private CompositionLayer ebene;
        private bool reihenfolgeGesetzt;

        // Die Kamera, die der Spiegel anlegt; gemerkt, um ihr HDR abzuschalten.
        private Camera spiegelKamera;

        // Die Hauptkamera teilen sich alle Ebenen, die gerade an sind (Tafel
        // und Lektion). Ihr Zustand von vorher wird einmal gemerkt und erst
        // zurueckgestellt, wenn keine Ebene mehr an ist. Je Tafel gemerkt,
        // haette die zweite den schon umgestellten Zustand als "vorher"
        // gesichert und beim Abschalten HDR aus gelassen.
        private static readonly System.Collections.Generic.HashSet<BoardLayer> kameraNutzer =
            new System.Collections.Generic.HashSet<BoardLayer>();
        private static Camera kamera;
        private static bool kameraHdr;
        private static Component kameraDaten;
        private static bool kameraPostAus;

        private void Einrichten(ShowcaseStation s, Canvas board)
        {
            station = s;
            tafel = board;
            alle.Add(this);

            Transform t = tafel.transform;
            tafelEltern = t.parent;
            tafelPos = t.localPosition;
            tafelRot = t.localRotation;
            tafelSkala = t.localScale;
            tafelIndex = t.GetSiblingIndex();
            tafelSchicht = tafel.gameObject.layer;

            var rt = (RectTransform)t;
            tafelMeter = new Vector2(rt.rect.width * tafelSkala.x, rt.rect.height * tafelSkala.y);

            s.OnWake(Anwenden);
            s.OnSleep(Anwenden);

            // Eine Lektion kommt erst ein Bild nach dem Aufbau, und ihr Stand
            // kann dann schon wach sein.
            Anwenden();
        }

        /// <summary>
        /// Setzt die Wahl fuer alle Tafeln, wie der Umschalter. Bleibt hier,
        /// damit Aufrufer, die eine Tafel in der Hand haben, nicht nach der
        /// globalen suchen muessen.
        /// </summary>
        public void SetPreference(bool? ebeneZeigen) => SetGlobalPreference(ebeneZeigen);

        private void Anwenden()
        {
            if (station == null || tafel == null) return;

            bool soll = station.IsAwake && Wanted;
            if (soll != ShowsLayer)
            {
                if (soll) ShowsLayer = EbeneZeigen();
                else
                {
                    SzeneZeigen();
                    ShowsLayer = false;
                }
            }
            // Wer keine Ebene mehr sein soll, gibt seinen Platz frei, auch
            // einen, der noch wartet.
            if (!soll) EbeneFreigeben();
        }

        private void Update()
        {
            // WARUM NACHGEFRAGT WIRD
            // ----------------------
            // Die OpenXR-Sitzung beginnt oft erst nach dem ersten Wecken; dann
            // entschied das Wecken fuer die Weltflaeche, obwohl Sekunden
            // spaeter eine Brille laeuft. Ebenso kann die Sitzung enden (Brille
            // abgenommen, Link getrennt), und dann muss die Tafel zurueck in die
            // Szene, sonst bleibt das schwarze Loch. Einmal je Sekunde
            // nachfragen, fuer alle Tafeln zusammen, kostet nichts. Verglichen
            // wird mit dem Zustand jeder Tafel und nicht mit dem letzten
            // Ergebnis: Eine Tafel, die nach dieser Abfrage entstand (Lektion,
            // neue Schau), haette sonst den Wechsel verpasst. Anwenden tut
            // nichts, solange der Zustand schon stimmt.
            if (Time.unscaledTime < naechstePruefung) return;
            naechstePruefung = Time.unscaledTime + 1f;
            alle.RemoveAll(e => e == null);
            foreach (BoardLayer e in alle.ToArray()) e.Anwenden();
            SchalterBeschriften();
        }

        private void LateUpdate()
        {
            if (!ShowsLayer) return;
            SpiegelErfassen();
            ReihenfolgeSetzen();
            SzeneVormultipliziert();
            KameraVorbereiten();
        }

        // --- Umschalten ------------------------------------------------------

        private bool EbeneZeigen()
        {
            // Ohne Zusage des Vermittlers bleibt die Tafel Weltflaeche.
            if (!EbeneBeanspruchen()) return false;
            if (ShowsLayer && ebeneGo != null) return true;
            if (ebeneGo == null && !Aufbauen()) return false;

            Transform t = tafel.transform;
            t.SetParent(ebeneGo.transform, false);
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = tafelSkala;
            // Der Spiegel und QuadUIScale nehmen das ERSTE Kind als Canvas.
            t.SetSiblingIndex(0);

            ebeneGo.SetActive(true);
            ReihenfolgeSetzen();
            // Einmal je Sitzung und nicht bei jedem Wecken: Im Player-Log vom
            // Windows-Build stand dieselbe Zeile bei jedem Stand, an dem man
            // vorbeiging. Dass es den Filter der Quest am PC nicht gibt, ist
            // dort der Normalfall.
            if (!filterGemeldet)
            {
                filterGemeldet = true;
                Debug.Log($"[Showcase] Boards shown as composition layers "
                          + $"({(IsUnderlay ? "underlay with hole punch" : "overlay")}, "
                          + $"layer filter {(MetaLayerFilter.Available ? "on" : "not available")}).");
            }
            return true;
        }

        /// <summary>
        /// Bringt die Tafel als Weltflaeche zurueck und baut die Ebene ab.
        ///
        /// WARUM ABBAUEN UND NICHT NUR ABSCHALTEN
        /// --------------------------------------
        /// Der Prototyp schaltete die Ebene nur ab und behielt den Spiegel
        /// fuer das naechste Wecken. Bei einer Tafel ging das. Jeder Spiegel
        /// belegt aber eine freie Unity-Schicht (8 bis 31) fuer seine Kamera,
        /// und dieses Projekt hat nur sieben freie. Mit einer Tafel je Stand
        /// und einer Lektion daneben waeren nach dem vierten besuchten Stand
        /// alle belegt, und die naechste Tafel kaeme nicht mehr in ihre
        /// Textur. Abgebaut gibt der Spiegel seine Schicht, Kamera und
        /// Textur zurueck (sein OnDestroy), und belegt sind nur die Schichten
        /// des wachen Standes.
        ///
        /// Sofort und nicht am Ende des Bildes (DestroyImmediate): Der Spiegel
        /// setzt die Canvas beim Abbau auf die Schicht Default, und erst danach
        /// darf sie ihre eigene zurueckbekommen.
        /// </summary>
        private void SzeneZeigen()
        {
            if (ebeneGo != null)
            {
                Transform t = tafel.transform;
                t.SetParent(tafelEltern, false);
                t.localPosition = tafelPos;
                t.localRotation = tafelRot;
                t.localScale = tafelSkala;
                t.SetSiblingIndex(tafelIndex);

                GameObject weg = ebeneGo;
                ebeneGo = null;
                ebene = null;
                reihenfolgeGesetzt = false;
                spiegelKamera = null;
                DestroyImmediate(weg);

                // Was der Spiegel an der Canvas haengen liess, falls er es nicht
                // selbst abbaut: seine Kamera haengt als Kind an der Tafel.
                if (tafel.worldCamera != null)
                {
                    Camera rest = tafel.worldCamera;
                    if (rest.transform.IsChildOf(t)) Destroy(rest.gameObject);
                }
                Schicht(t, tafelSchicht);
                tafel.worldCamera = null;

                // Der Spiegel sperrt Strahlen auf die Canvas, bis einer seine
                // Ebene trifft. Als Weltflaeche muss sie sie wieder annehmen,
                // sonst rollt der Text nicht.
                var gruppe = tafel.GetComponent<CanvasGroup>();
                if (gruppe != null) gruppe.blocksRaycasts = true;
            }
            KameraZurueck();
        }

        private static void Schicht(Transform t, int schicht)
        {
            if (schicht < 0) return;
            t.gameObject.layer = schicht;
            foreach (Transform kind in t) Schicht(kind, schicht);
        }

        // --- Aufbau ----------------------------------------------------------

        /// <summary>
        /// Legt die Ebene an, beim ersten Umschalten und nicht vorher: Ein
        /// Stand, dessen Tafel nie Ebene wird, bekommt auch keine Kamera,
        /// keine Textur und keine Schicht aus der Ebenenliste.
        /// </summary>
        private bool Aufbauen()
        {
            Shader loch = Resources.Load<Shader>(HoleShader);
            IsUnderlay = loch != null && loch.isSupported;
            if (!IsUnderlay)
                Debug.LogWarning($"[Showcase] Shader '{HoleShader}' missing or not supported: "
                                 + "the board layer falls back to an overlay and covers "
                                 + "everything in front of it.");

            // Inaktiv aufbauen: Der Spiegel sucht die Canvas in Awake, und
            // die haengt erst in EbeneZeigen unter der Ebene.
            ebeneGo = new GameObject(LayerObjectName);
            ebeneGo.SetActive(false);
            ebeneGo.transform.SetParent(tafelEltern, false);
            ebeneGo.transform.localPosition = tafelPos;
            ebeneGo.transform.localRotation = tafelRot;
            ebeneGo.transform.localScale = Vector3.one;

            ebene = ebeneGo.AddComponent<CompositionLayer>();
            var daten = (QuadLayerData)CompositionLayerUtils.CreateLayerData(typeof(QuadLayerData));
            daten.Size = tafelMeter;
            daten.ApplyTransformScale = true;
            // Die Kamera des Spiegels rendert die Tafel mit den UI-Shadern,
            // und die liefern vormultiplizierte Farbe. Als "Alpha" gemischt,
            // wuerde die Tafel ein zweites Mal mit ihrem Alpha multipliziert
            // und dunkler als die Weltflaeche, mit der man sie vergleicht.
            daten.BlendType = BlendType.Premultiply;
            ebene.ChangeLayerDataType(daten);

            ebeneGo.AddComponent<TexturesExtension>();
            ebeneGo.AddComponent<MetaLayerFilter>();
            ebeneGo.AddComponent<InteractableUIMirror>();

            if (IsUnderlay)
            {
                // Das Loch liegt in der Ebene der Tafel und zeigt zur
                // lesbaren Seite (-z, wie die Tafel, siehe
                // ShowcaseStation.FrontIsPlusZ). Von hinten wird es
                // weggeschnitten; dort steht die Rueckwand.
                GameObject lochGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                lochGo.name = "Loch fuer die Ebene";
                Destroy(lochGo.GetComponent<Collider>());
                lochGo.transform.SetParent(ebeneGo.transform, false);
                lochGo.transform.localScale = new Vector3(tafelMeter.x, tafelMeter.y, 1f);
                var r = lochGo.GetComponent<MeshRenderer>();
                r.sharedMaterial = new Material(loch) { name = "Ebenenloch" };
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }

            // Die Rueckwand der Tafel haengt an der Canvas und wandert mit
            // ihr auf die Schicht des Spiegels, die die Hauptkamera nicht
            // mehr sieht. Ohne Ersatz waere die Tafel von hinten
            // verschwunden, und man saehe hindurch.
            GameObject wand = GameObject.CreatePrimitive(PrimitiveType.Quad);
            wand.name = "Rueckwand der Ebene";
            Destroy(wand.GetComponent<Collider>());
            wand.transform.SetParent(ebeneGo.transform, false);
            wand.transform.localPosition = new Vector3(0f, 0f, 0.003f);
            wand.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            wand.transform.localScale = new Vector3(tafelMeter.x, tafelMeter.y, 1f);
            wand.GetComponent<MeshRenderer>().sharedMaterial =
                Kinematics.Visuals.VisualMaterial.Unlit(new Color(0.06f, 0.07f, 0.09f, 1f));

            return true;
        }

        /// <summary>
        /// Merkt sich Kamera und Schicht, die der Spiegel bei seinem ersten
        /// Start angelegt hat. Nach dem Zurueckhaengen gehoeren sie nicht mehr
        /// der Ebene, und ohne sie fand die Tafel beim naechsten Umschalten
        /// nicht mehr in die Textur.
        /// </summary>
        private void SpiegelErfassen()
        {
            if (spiegelKamera != null || tafel.worldCamera == null) return;
            spiegelKamera = tafel.worldCamera;

            // Ohne HDR, damit die Textur ihren Alphakanal behaelt: Der
            // HDR-Zwischenpuffer von URP hat keinen, und die Tafel kaeme
            // ueberall deckend an, auch wo sie durchscheinen soll.
            spiegelKamera.allowHDR = false;
        }

        private void ReihenfolgeSetzen()
        {
            if (reihenfolgeGesetzt || ebene == null || !ebene.isActiveAndEnabled) return;
            if (!IsUnderlay)
            {
                reihenfolgeGesetzt = true;
                return;
            }
            // Unter die Szene. Beim Einschalten vergibt das Paket fuer eine
            // Quad-Ebene einen Platz darueber; der erste freie darunter ist
            // -1, solange es keine weitere Ebene gibt.
            ebene.Order = CompositionLayerManager.GetFirstUnusedLayer(false);
            reihenfolgeGesetzt = ebene.Order < 0;
        }

        /// <summary>
        /// Laesst den Compositor die Szene vormultipliziert mischen.
        ///
        /// WARUM
        /// -----
        /// Sobald es eine Ebene gibt, geht auch die Szene als Ebene mit
        /// Alpha an den Compositor, und das Paket waehlt dafuer "Alpha", also
        /// Farbe mal Alpha. Durchscheinende Shader schreiben aber oft ein
        /// Alpha kleiner 1 ins Augenbild, auch mitten in der Szene. Mit
        /// "Alpha" wuerde jede solche Stelle abgedunkelt, auch weit weg von
        /// der Tafel. Vormultipliziert bleibt die Farbe, wie sie ist, und nur
        /// wo wirklich die Ebene darunter liegt, scheint sie anteilig durch.
        /// </summary>
        private static void SzeneVormultipliziert()
        {
            CompositionLayer szene = CompositionLayerManager.Instance?.DefaultSceneCompositionLayer;
            if (szene == null || szene.LayerData == null) return;
            if (szene.LayerData.BlendTypeDirectly != BlendType.Premultiply)
                szene.LayerData.BlendType = BlendType.Premultiply;
        }

        // --- Alpha im Augenbild ---------------------------------------------

        /// <summary>
        /// Sorgt dafuer, dass das Loch beim Compositor ankommt.
        ///
        /// DREI STELLEN, AN DENEN URP DAS ALPHA VERLIERT
        /// ---------------------------------------------
        /// 1. HDR: Der Zwischenpuffer B10G11R11 hat keinen Alphakanal. Beide
        ///    Rendereinstellungen des Projekts haben HDR an.
        /// 2. Nachbearbeitung: Der letzte Durchgang schreibt Alpha 1, solange
        ///    "Alpha Processing" in der Pipeline aus ist; es ist aus.
        /// 3. MSAA: Haelt das Alpha. Beim Aufloesen wird es gemittelt, an der
        ///    Kante der Tafel also weich, und das ist richtig. Nur
        ///    Alpha-to-Coverage-Materialien koennen Loecher stanzen; mit der
        ///    vormultiplizierten Szene scheint dort hoechstens die Ebene
        ///    anteilig durch, wo sie ohnehin liegt.
        ///
        /// Deshalb an der Hauptkamera, solange die Ebene an ist: HDR aus und,
        /// nur wenn noetig, die Nachbearbeitung aus. Pro Kamera und nicht in
        /// der Pipeline, weil die Pipeline allen Szenen gehoert und eine
        /// Aenderung dort im Editor in die Datei geschrieben wuerde. Beim
        /// Zurueckschalten kommt der alte Zustand wieder. Der Vergleich in der
        /// Brille hat damit einen Unterschied mehr als die Ebene; bei den
        /// Farben dieser Szene (nichts ueber 1) ist er nicht zu sehen.
        /// </summary>
        private void KameraVorbereiten()
        {
            kameraNutzer.Add(this);
            Camera k = Camera.main;
            if (k == kamera) return;
            KameraHerstellen();
            kamera = k;
            if (kamera == null) return;

            kameraHdr = kamera.allowHDR;
            kamera.allowHDR = false;

            // Ueber Reflexion: Die Schicht soll URP nicht voraussetzen. Ohne
            // URP gibt es die Komponente nicht, und es bleibt bei HDR.
            kameraDaten = kamera.GetComponent("UniversalAdditionalCameraData");
            PropertyInfo post = kameraDaten?.GetType().GetProperty("renderPostProcessing");
            if (post != null && (bool)post.GetValue(kameraDaten) && !PipelineHaeltAlpha())
            {
                post.SetValue(kameraDaten, false);
                kameraPostAus = true;
            }
        }

        private void KameraZurueck()
        {
            kameraNutzer.Remove(this);
            if (kameraNutzer.Count == 0) KameraHerstellen();
        }

        private static void KameraHerstellen()
        {
            if (kamera != null)
            {
                kamera.allowHDR = kameraHdr;
                if (kameraPostAus && kameraDaten != null)
                    kameraDaten.GetType().GetProperty("renderPostProcessing")
                        ?.SetValue(kameraDaten, true);
            }
            kamera = null;
            kameraDaten = null;
            kameraPostAus = false;
        }

        private static bool PipelineHaeltAlpha()
        {
            RenderPipelineAsset p = GraphicsSettings.currentRenderPipeline;
            PropertyInfo alpha = p?.GetType().GetProperty("allowPostProcessAlphaOutput");
            return alpha != null && (bool)alpha.GetValue(p);
        }

        // --- Wann ------------------------------------------------------------

        private static bool FeatureAktiv()
        {
            try
            {
                OpenXRSettings s = OpenXRSettings.Instance;
                var f = s != null ? s.GetFeature<OpenXRCompositionLayersFeature>() : null;
                return f != null && f.enabled;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool XrLaeuft()
        {
            if (!XRSettings.isDeviceActive) return false;
            try { return !string.IsNullOrEmpty(OpenXRRuntime.name); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// Ob der XR Interaction Simulator laeuft. SimulatorBootstrap holt ihn
        /// nur, wenn keine Brille kommt; laeuft er, gibt es keinen Compositor,
        /// auch wenn eine OpenXR-Laufzeit geladen ist und ein Display meldet.
        /// </summary>
        private static bool SimulatorLaeuft()
        {
            var sim = UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator.instance;
            return sim != null && sim.isActiveAndEnabled;
        }

        private void OnDestroy()
        {
            alle.Remove(this);
            EbeneFreigeben();
            KameraZurueck();
        }
    }
}
