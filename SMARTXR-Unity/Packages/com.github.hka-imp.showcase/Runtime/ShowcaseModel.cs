using System.Collections.Generic;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Ein echtes Robotermodell neben dem Skelett, angetrieben von denselben
    /// Gelenkwinkeln.
    ///
    /// WOZU, WENN DAS SKELETT DOCH REICHT
    /// ----------------------------------
    /// Es reicht zum Rechnen und nicht zum Verstehen: Die bunten Striche
    /// helfen, aber ohne Roboter fehlt sichtbar etwas.
    /// Ein Dreibein an einer Kugel sagt nichts darueber, wo ein Gelenk
    /// wirklich sitzt und wohin ein Arm reicht.
    ///
    /// WARUM DAS SKELETT TROTZDEM BLEIBT
    /// ---------------------------------
    /// Weil es der Pruefstein ist. Die Kugeln und Staebe entstehen
    /// unmittelbar aus <c>chain.Frames(...)</c>: Rechnet die Kette falsch,
    /// sieht man es sofort. Ein Modell kaschiert das, weil es ohnehin nach
    /// Roboter aussieht.
    ///
    /// DIE GELENKREIHENFOLGE KOMMT AUS DERSELBEN QUELLE WIE DIE KETTE
    /// --------------------------------------------------------------
    /// Die erste Fassung sammelte die Gelenke in der Reihenfolge der
    /// Hierarchie und nahm an, das sei die Reihenfolge der Kette. Beim KR 10
    /// stimmt das zufaellig, weil der Importer die Glieder ineinander haengt
    /// -- aber unter <c>base_link</c> haengen zwei Glieder, und welches von
    /// beiden Unity zuerst nennt, ist nicht zugesichert.
    ///
    /// Jetzt baut <see cref="RobotChainBuilder"/> die Kette, und dessen
    /// <c>ChainToActuator</c> sagt, welcher Antrieb zu welchem Kettengelenk
    /// gehoert. Das ist genau die Zuordnung, mit der auch
    /// <see cref="OpwFromChain"/> die Kennwerte abgeleitet hat: eine Quelle,
    /// keine Annahme.
    /// </summary>
    public sealed class ShowcaseModel
    {
        private readonly GameObject objekt;
        private readonly IList<IJointActuator> antriebe;
        private readonly int[] kettenGelenkZuAntrieb;

        /// <summary>Wie viele Gelenke die Kette des Modells hat.</summary>
        public int JointCount => kettenGelenkZuAntrieb.Length;

        /// <summary>Der Name, unter dem das Modell geladen wurde.</summary>
        public string Name { get; }

        /// <summary>Der Werkzeugpunkt des Modells, in Weltkoordinaten.</summary>
        public Vector3 ToolPoint => Tool != null
            ? Tool.position : objekt.transform.position;

        /// <summary>Das Objekt, das die Kette als Werkzeugpunkt gefunden hat.</summary>
        public Transform Tool { get; }

        /// <summary>
        /// Das aufgestellte Modell selbst.
        ///
        /// WOFUER DAS NOETIG IST
        /// ---------------------
        /// Damit ein Modul seine eigenen Ansichten an das Modell haengen
        /// kann, ohne es selbst aufzustellen. Die Schau weiss, wie man ein
        /// Modell beilegt, verankert, von Fremdskripten befreit und wieder
        /// einschlafen laesst; ein Modul weiss, was es daran zeigen will.
        /// Ohne diesen Zugang muesste jedes Modul das Aufstellen
        /// nachbauen -- und genau die Doppelung soll die Schau-Schicht
        /// vermeiden.
        ///
        /// Lesend gedacht. Wer hier die Hierarchie abschaltet, faellt in die
        /// Ruhelagenfalle, die bei <see cref="Visible"/> beschrieben steht.
        /// </summary>
        public GameObject Instance => objekt;

        /// <summary>
        /// Wo die Wurzel des Modells steht, in Weltkoordinaten.
        ///
        /// Zum Unterscheiden zweier Fehler, die dasselbe Bild machen:
        /// Verschiebt sich die Wurzel, hat der Physikmotor das Modell
        /// versetzt. Bleibt sie und wandert nur der Werkzeugpunkt, sind es
        /// die Gelenke. Ohne diese Unterscheidung raet man.
        /// </summary>
        public Pose RootPose => objekt != null
            ? new Pose(objekt.transform.position, objekt.transform.rotation)
            : Pose.identity;

        private ShowcaseModel(GameObject objekt, string name,
                               IList<IJointActuator> antriebe,
                               int[] kettenGelenkZuAntrieb, Transform werkzeug)
        {
            this.objekt = objekt;
            this.antriebe = antriebe;
            this.kettenGelenkZuAntrieb = kettenGelenkZuAntrieb;
            Name = name;
            Tool = werkzeug;

            // Wo die Articulation-Wurzeln im Modell stehen, solange es noch
            // auf seiner Buehne steht. Siehe Follow.
            foreach (ArticulationBody k in objekt.GetComponentsInChildren<ArticulationBody>(true))
            {
                if (!k.isRoot && k.transform.parent != null
                    && k.transform.parent.GetComponentInParent<ArticulationBody>() != null) continue;
                wurzelLagen.Add(new KeyValuePair<Transform, Pose>(k.transform, new Pose(
                    objekt.transform.InverseTransformPoint(k.transform.position),
                    Quaternion.Inverse(objekt.transform.rotation) * k.transform.rotation)));
            }
        }

        private readonly List<KeyValuePair<Transform, Pose>> wurzelLagen
            = new List<KeyValuePair<Transform, Pose>>();

        /// <summary>
        /// Stellt das Modell auf die Buehne, oder gibt null zurueck, wenn es
        /// keines gibt.
        ///
        /// Null ist der Normalfall und kein Fehler: Die Schau laeuft ohne
        /// Geometrie, und dann bleibt das Skelett allein uebrig.
        /// </summary>
        public static ShowcaseModel Place(Transform buehne, string name)
        {
            GameObject vorbild = ShowcaseRobots.Template(name);
            if (vorbild == null)
            {
                // Frueher war das stilles Nichts, und genau daran ist am
                // 10.11. eine halbe Stunde Suche gehangen: Stand 7 zeigte
                // keinen SO-101, und kein Protokoll sagte, warum. Ein Stand
                // ohne Modell ist in Ordnung, ein Stand ohne Modell und ohne
                // Grund nicht.
                Debug.Log($"[Showcase] No model '{name}' found "
                          + $"({ShowcaseRobots.Origin}). The station shows "
                          + "only the skeleton.");
                return null;
            }

            GameObject objekt = Object.Instantiate(vorbild, buehne);
            objekt.name = name;
            objekt.transform.localPosition = Vector3.zero;
            objekt.transform.localRotation = Quaternion.identity;

            // Ohne das fliegt es auseinander: Der Importer laesst das
            // Wurzelglied ohne Koerper, und damit hat das Modell zwei
            // unabhaengige Articulation-Wurzeln.
            Debug.Log($"[Showcase] '{name}' placed: "
                      + ShowcaseRobots.Anchor(objekt));

            var antriebe = RobotChainBuilder.FindActuators(objekt.transform,
                                                           JointBackend.Auto);
            Transform tcp = RobotChainBuilder.FindTcp(objekt.transform, antriebe);

            if (!RobotChainBuilder.TryBuild(antriebe, tcp,
                                            out RobotChainBuilder.Result ergebnis,
                                            out string problem))
            {
                Debug.LogWarning($"[Showcase] Model '{name}' yields no chain "
                                 + $"({problem}); it stays as it is.", objekt);
                return new ShowcaseModel(objekt, name, antriebe, new int[0], tcp);
            }

            return new ShowcaseModel(objekt, name, antriebe,
                                      ergebnis.ChainToActuator, tcp);
        }

        /// <summary>Stellt die Gelenke, Winkel in <b>Bogenmass</b>.</summary>
        public void Set(float[] qBogen)
        {
            if (qBogen == null) return;

            int n = Mathf.Min(JointCount, qBogen.Length);
            for (int i = 0; i < n; i++)
                Actuator(i)?.SetPosition(qBogen[i], immediate: true);

            // Gemerkt fuer Nachziehen(). Eine eigene Kopie, weil der Aufrufer
            // sein Feld im naechsten Takt weiterbeschreibt.
            if (letzteWinkel == null || letzteWinkel.Length != n)
                letzteWinkel = new float[n];
            for (int i = 0; i < n; i++) letzteWinkel[i] = qBogen[i];
        }

        /// <summary>Stellt die Gelenke, Winkel in <b>Grad</b>.</summary>
        public void SetDegrees(float[] qGrad)
        {
            if (qGrad == null) return;

            int n = Mathf.Min(JointCount, qGrad.Length);
            for (int i = 0; i < n; i++)
                Actuator(i)?.SetPosition(qGrad[i] * Mathf.Deg2Rad, immediate: true);
        }

        /// <summary>
        /// Wo das Kettengelenk <paramref name="i"/> im Modell sitzt, in
        /// Weltkoordinaten. Fuer den Vergleich mit dem Skelett.
        /// </summary>
        public Vector3 JointPoint(int i)
        {
            IJointActuator a = Actuator(i);
            return a != null ? a.Transform.position : objekt.transform.position;
        }

        /// <summary>Der Antrieb zum Kettengelenk <paramref name="i"/>.</summary>
        public IJointActuator Actuator(int i)
        {
            if (i < 0 || i >= kettenGelenkZuAntrieb.Length) return null;
            int index = kettenGelenkZuAntrieb[i];
            return index >= 0 && index < antriebe.Count ? antriebe[index] : null;
        }

        /// <summary>
        /// Zeigt oder verbirgt das Modell.
        ///
        /// Ueber die Renderer und nicht ueber <c>SetActive</c>, und zwar aus
        /// demselben Grund wie in <c>ShowcaseStation.Zeigen</c>: Unity baut
        /// eine abgeschaltete Articulation beim Einschalten aus den
        /// Transforms neu auf und nimmt deren Lage als Ruhelage. Danach
        /// stimmt jeder Gelenkwinkel und trotzdem keine Stellung.
        /// </summary>
        public void Visible(bool an)
        {
            if (objekt == null) return;

            foreach (Renderer r in objekt.GetComponentsInChildren<Renderer>(true))
                r.enabled = an;
        }

        /// <summary>
        /// Nagelt das Modell wieder fest, nachdem sein Stand geschlafen hat.
        ///
        /// WARUM EIN ZWEITES MAL
        /// ---------------------
        /// Weil <c>ShowcaseStation.Sleep</c> die Buehne abschaltet. Unity
        /// baut eine Articulation-Hierarchie dabei im Physikmotor ab und
        /// beim Einschalten neu auf, und der Neuaufbau weiss nichts mehr von
        /// <c>immovable</c>, von der Lage, die <c>TeleportRoot</c> gesetzt
        /// hatte, und von den genullten Geschwindigkeiten.
        ///
        /// Sichtbar wurde das als Versatz zwischen Modell und Skelett, der
        /// genau dann entstand, wenn man einen Stand verliess und wiederkam.
        ///
        /// Der zuletzt befohlene Winkelsatz wird mitgesetzt: Sonst steht das
        /// Modell bis zum naechsten Takt in der Nulllage, und bei einem
        /// angehaltenen Stand kaeme dieser Takt nie.
        /// </summary>
        public void Follow()
        {
            if (objekt == null) return;

            // ZURUECK AUF DIE BUEHNE
            // ----------------------
            // Befund vom 13.11.: Der Roboter von Stand 13 stand am Podest
            // von Stand 14. Ein Stand wird nach dem Bauen noch auf seinen
            // Platz sortiert, und eine Articulation-Wurzel bleibt dabei in
            // der Welt stehen: Ihre Lage gehoert dem Physikmotor, nicht
            // der Hierarchie. Anchor nagelte sie dann dort fest, wo sie
            // stand, also am alten Platz. Hier wird sie erst an ihre Stelle
            // im Modell zurueckgesetzt.
            objekt.transform.localPosition = Vector3.zero;
            objekt.transform.localRotation = Quaternion.identity;
            foreach (KeyValuePair<Transform, Pose> w in wurzelLagen)
            {
                if (w.Key == null || w.Key == objekt.transform) continue;
                w.Key.SetPositionAndRotation(
                    objekt.transform.TransformPoint(w.Value.position),
                    objekt.transform.rotation * w.Value.rotation);
            }

            ShowcaseRobots.Anchor(objekt);
            if (letzteWinkel != null) Set(letzteWinkel);
        }

        private float[] letzteWinkel;

        // --- Anzeige jenseits der Gelenkgrenzen ---------------------------

        /// <summary>
        /// Stellt die Gelenke auch dort, wo die Grenzen des Modells es nicht
        /// erlauben. Nur zum Zeigen einer unfahrbaren Haltung.
        ///
        /// WARUM SET DAS NICHT KANN
        /// ------------------------
        /// <c>ArticulationJointActuator.SetPosition</c> klemmt auf die
        /// Grenzen im <c>xDrive</c>, und der Physikmotor haelt das Gelenk
        /// ebenfalls dort. Hier werden deshalb nur die Grenzen der
        /// betroffenen Gelenke dieses einen Modells geweitet, die alten
        /// gemerkt, und <see cref="RestoreLimits"/> stellt sie wieder her.
        /// Andere Antriebsarten bleiben unberuehrt und klemmen wie bisher.
        /// </summary>
        public void SetBeyondLimits(float[] qBogen)
        {
            if (qBogen == null) return;

            int n = Mathf.Min(JointCount, qBogen.Length);
            for (int i = 0; i < n; i++)
            {
                if (!(Actuator(i) is ArticulationJointActuator a)) continue;
                if (a.Body == null || a.Kind != JointKind.Revolute || !a.HasLimits) continue;

                ArticulationDrive antrieb = a.Body.xDrive;
                if (!gemerkteGrenzen.TryGetValue(a.Body, out Vector2 alt))
                {
                    alt = new Vector2(antrieb.lowerLimit, antrieb.upperLimit);
                    gemerkteGrenzen[a.Body] = alt;
                }

                // Ein Grad Luft, damit das Gelenk nicht am Rand haengt.
                float grad = qBogen[i] * Mathf.Rad2Deg;
                antrieb.lowerLimit = Mathf.Min(alt.x, grad - 1f);
                antrieb.upperLimit = Mathf.Max(alt.y, grad + 1f);
                a.Body.xDrive = antrieb;
            }
            Set(qBogen);
        }

        /// <summary>Stellt die Grenzen wieder her, die <see cref="SetBeyondLimits"/> geweitet hat.</summary>
        public void RestoreLimits()
        {
            if (gemerkteGrenzen.Count == 0) return;
            foreach (KeyValuePair<ArticulationBody, Vector2> e in gemerkteGrenzen)
            {
                if (e.Key == null) continue;
                ArticulationDrive antrieb = e.Key.xDrive;
                antrieb.lowerLimit = e.Value.x;
                antrieb.upperLimit = e.Value.y;
                e.Key.xDrive = antrieb;
            }
            gemerkteGrenzen.Clear();
        }

        private readonly Dictionary<ArticulationBody, Vector2> gemerkteGrenzen =
            new Dictionary<ArticulationBody, Vector2>();

        /// <summary>
        /// Faerbt das Modell als "nicht fahrbar": alles durchscheinend rot,
        /// die Glieder hinter den Gelenken mit gesetztem Eintrag in
        /// <paramref name="verletzt"/> kraeftig rot. Null stellt die
        /// eigenen Materialien wieder her.
        ///
        /// Die Materialien werden einmal angelegt und die Originale einmal
        /// gemerkt; neu belegt wird nur, wenn sich die Markierung aendert.
        /// </summary>
        public void MarkNotDrivable(bool[] verletzt)
        {
            if (objekt == null) return;

            string schluessel = Schluessel(verletzt);
            if (schluessel == markierung) return;
            markierung = schluessel;

            if (verletzt == null)
            {
                foreach (KeyValuePair<Renderer, Material[]> e in originalMaterialien)
                    if (e.Key != null) e.Key.sharedMaterials = e.Value;
                return;
            }

            if (warnFlaeche == null)
                warnFlaeche = Kinematics.Visuals.VisualMaterial.Translucent(
                    new Color(1f, 0.35f, 0.30f, 0.40f));
            if (warnGlied == null)
                warnGlied = Kinematics.Visuals.VisualMaterial.Unlit(
                    new Color(1f, 0.12f, 0.08f, 1f));
            if (warnFlaeche == null || warnGlied == null) return;

            foreach (Renderer r in objekt.GetComponentsInChildren<Renderer>(true))
            {
                if (!originalMaterialien.ContainsKey(r))
                    originalMaterialien[r] = r.sharedMaterials;

                int gelenk = GelenkVon(r.transform);
                Material m = gelenk >= 0 && gelenk < verletzt.Length && verletzt[gelenk]
                    ? warnGlied : warnFlaeche;

                var neu = new Material[originalMaterialien[r].Length];
                for (int k = 0; k < neu.Length; k++) neu[k] = m;
                r.sharedMaterials = neu;
            }
        }

        private static string Schluessel(bool[] verletzt)
        {
            if (verletzt == null) return "";
            var zeichen = new char[verletzt.Length + 1];
            zeichen[0] = '!';
            for (int i = 0; i < verletzt.Length; i++) zeichen[i + 1] = verletzt[i] ? '1' : '0';
            return new string(zeichen);
        }

        /// <summary>
        /// Das Kettengelenk, dessen Glied diesen Renderer traegt: das erste
        /// Gelenk, dessen Transform auf dem Weg nach oben liegt, sonst -1.
        /// </summary>
        private int GelenkVon(Transform t)
        {
            for (Transform u = t; u != null && u != objekt.transform; u = u.parent)
                for (int i = 0; i < JointCount; i++)
                {
                    IJointActuator a = Actuator(i);
                    if (a != null && a.Transform == u) return i;
                }
            return -1;
        }

        private readonly Dictionary<Renderer, Material[]> originalMaterialien =
            new Dictionary<Renderer, Material[]>();
        private Material warnFlaeche, warnGlied;
        private string markierung = "";
    }
}
