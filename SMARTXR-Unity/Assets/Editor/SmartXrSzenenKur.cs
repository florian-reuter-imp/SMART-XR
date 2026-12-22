using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Raeumt in Szenen und Prefabs die Dinge auf, die erst auf dem Geraet
/// auffallen.
///
/// WARUM EIN EDITOR-WERKZEUG UND KEIN SKRIPT AUF DEN DATEIEN
/// ---------------------------------------------------------
/// Weil der Versuch, eine Komponente durch Schneiden im YAML zu entfernen,
/// am 20.10. 486 Zeilen statt drei geloescht hat. Eine Prefab-Datei ist
/// kein Text, den man zeilenweise bearbeitet: Sie haelt Verweise zwischen
/// Objekten, Listen von Komponenten und Eintraege fuer Dinge, die an einer
/// verschachtelten Instanz hinzugefuegt wurden.
///
/// Unitys eigene API kennt diese Zusammenhaenge. Dieses Werkzeug benutzt
/// sie und beschreibt vorher, was es tun wuerde.
/// </summary>
public static class SmartXrSzenenKur
{
    // --- 1: Testskripte aus Produktionsobjekten -----------------------------

    /// <summary>
    /// Entfernt <c>TestSensorCount</c> aus Prefabs.
    ///
    /// Die Klasse liegt in <c>realvirtual.tests</c>, und diese Assembly steht
    /// unter <c>defineConstraints: ["UNITY_INCLUDE_TESTS"]</c>. Im normalen
    /// Player-Build ist das Symbol nicht gesetzt, die Assembly existiert dort
    /// also nicht, und die Komponente wird zum fehlenden Skript. Im Editor
    /// faellt das nie auf.
    ///
    /// Sie zu entfernen kostet nichts: Sie vergleicht einen Sensorzaehler mit
    /// einem Sollwert und wird nur von realvirtuals eigenem Testlaeufer
    /// aufgerufen. realvirtual schreibt selbst in den Inspektor, sie sei
    /// „just for internal realvirtual.io Development and Test automation".
    /// </summary>
    [MenuItem("SMART-XR/Kur/Testskripte aus Prefabs entfernen")]
    public static void TestskripteEntfernen()
    {
        string[] pfade =
        {
            "Assets/00-work-here/Kevin/ZellenTest.prefab",
            "Assets/00-work-here/Kevin/Zelle2.prefab",
            "Assets/00-work-here/Florian/DemoSceneAsPrefab.prefab",
        };

        var bericht = new StringBuilder("[Kur] Testskripte:\n");
        int gesamt = 0;

        foreach (string pfad in pfade)
        {
            GameObject wurzel = PrefabUtility.LoadPrefabContents(pfad);
            if (wurzel == null)
            {
                bericht.AppendLine($"  {pfad}: nicht gefunden");
                continue;
            }

            int entfernt = 0;
            foreach (Component c in wurzel.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                if (c.GetType().FullName != "realvirtual.TestSensorCount") continue;
                Object.DestroyImmediate(c, true);
                entfernt++;
            }

            if (entfernt > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(wurzel, pfad);
                gesamt += entfernt;
            }
            PrefabUtility.UnloadPrefabContents(wurzel);
            bericht.AppendLine($"  {System.IO.Path.GetFileName(pfad)}: {entfernt} entfernt");
        }

        bericht.Append($"  zusammen {gesamt}");
        Debug.Log(bericht.ToString());
        AssetDatabase.SaveAssets();
    }

    // --- 2: Weltflaechen vermessen ------------------------------------------

    /// <summary>
    /// Misst alle Flaechen der geoeffneten Szene und meldet, welche aus dem
    /// Rahmen fallen. Veraendert nichts.
    ///
    /// Gemessen wird in Metern: <c>sizeDelta</c> mal <c>lossyScale</c>. Was
    /// dabei herauskommt, ist das, was ein Mensch in der Brille sieht -- und
    /// nicht die Zahl, die im Inspektor steht.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Weltflaechen vermessen")]
    public static void FlaechenVermessen()
    {
        var bericht = new StringBuilder();
        bericht.AppendLine($"[Kur] Flaechen in '{SceneManager.GetActiveScene().name}':");

        foreach (Canvas c in Object.FindObjectsByType<Canvas>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.renderMode != RenderMode.WorldSpace)
            {
                bericht.AppendLine($"  {Pfad(c.transform)}: <b>{c.renderMode}</b> "
                                   + "-- in VR nicht sichtbar");
                continue;
            }

            var rt = (RectTransform)c.transform;
            Vector3 s = rt.lossyScale;
            float breite = rt.sizeDelta.x * s.x;
            float hoehe = rt.sizeDelta.y * s.y;

            string hinweis = "";
            if (breite > 2f || hoehe > 2f) hinweis = "  << zu gross";
            else if (breite < 0.2f && hoehe < 0.2f) hinweis = "  << sehr klein";

            bericht.AppendLine($"  {Pfad(c.transform)}: {breite:F2} x {hoehe:F2} m{hinweis}");
        }

        bericht.AppendLine("  Richtwert: Panel 0,5 bis 1 m, Schrift ~5 cm, Knoepfe 5 bis 10 cm.");
        Debug.Log(bericht.ToString());
    }

    // --- 3: Schriftgroessen vermessen ----------------------------------------

    /// <summary>
    /// Rechnet die Schriftgroessen der geoeffneten Szene in Zentimeter um.
    ///
    /// Eine Schriftgroesse allein sagt nichts: Erst zusammen mit der Skala
    /// der Flaeche ergibt sie eine Hoehe in der Welt. Genau das ist der
    /// Grund, warum Schrift in VR mal riesig und mal unlesbar ist, obwohl
    /// ueberall dieselbe Zahl im Inspektor steht.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Schriftgroessen vermessen")]
    public static void SchriftVermessen()
    {
        var bericht = new StringBuilder();
        bericht.AppendLine($"[Kur] Schrift in '{SceneManager.GetActiveScene().name}' (Zentimeter):");

        var zaehler = new Dictionary<string, int>();
        foreach (TMP_Text t in Object.FindObjectsByType<TMP_Text>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            float cm = t.fontSize * t.transform.lossyScale.y * 100f;
            string schluessel = $"{cm:F1} cm";
            zaehler.TryGetValue(schluessel, out int n);
            zaehler[schluessel] = n + 1;
        }

        foreach (KeyValuePair<string, int> e in zaehler)
            bericht.AppendLine($"  {e.Key}: {e.Value} Textfelder");

        if (zaehler.Count == 0) bericht.AppendLine("  keine Textfelder gefunden");
        bericht.AppendLine("  Richtwert: etwa 5 cm.");
        Debug.Log(bericht.ToString());
    }

    // --- 4: Weltflaechen auf Mass bringen -------------------------------------

    /// <summary>Zielbreite einer Bedienflaeche in Metern.</summary>
    private const float Zielbreite = 0.8f;

    /// <summary>Ab dieser Breite gilt eine Flaeche als entgleist.</summary>
    private const float Schwelle = 2.0f;

    /// <summary>
    /// Bringt entgleiste Weltflaechen auf ein brauchbares Mass, indem
    /// <b>nur die Skala</b> geaendert wird.
    ///
    /// WARUM NUR DIE SKALA
    /// -------------------
    /// Weil das Innenleben dann unberuehrt bleibt. Wer <c>sizeDelta</c>
    /// aendert, verschiebt jedes Kind nach seinen Ankern neu und zerlegt das
    /// Layout. Wer die Skala aendert, verkleinert die ganze Flaeche samt
    /// Inhalt massstaeblich -- Schrift, Knoepfe und Abstaende behalten ihr
    /// Verhaeltnis und werden im selben Zug mitgezogen.
    ///
    /// WAS AUSGELASSEN WIRD, UND WARUM
    /// -------------------------------
    /// <b>MatrixDisplayPanel:</b> Diese Tafeln stellen ihre Groesse in
    /// <c>Awake</c> selbst ein (<c>localScale = worldWidthMeters /
    /// PanelWidth</c>). Was in der Szene steht, ist belanglos; drei Tafeln in
    /// Szene 3 mit vermeintlich 100 x 100 m sind zur Laufzeit 0,5 m breit.
    /// Sie hier anzufassen waere Arbeit an einem Wert, den niemand liest.
    ///
    /// <b>realvirtual:</b> Deren eigene Oberflaechen gehoeren nicht uns. Sie
    /// sind fuer den Schreibtisch gedacht, und ob sie in VR erscheinen
    /// sollen, ist eine Entscheidung ueber die Szene und nicht ueber eine
    /// Zahl.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Weltflaechen auf Mass bringen")]
    public static void FlaechenNormalisieren()
    {
        var bericht = new StringBuilder();
        bericht.AppendLine($"[Kur] Flaechen anpassen in "
                           + $"'{SceneManager.GetActiveScene().name}':");
        int geaendert = 0;

        foreach (Canvas c in Object.FindObjectsByType<Canvas>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.renderMode != RenderMode.WorldSpace) continue;

            string pfad = Pfad(c.transform);
            var rt = (RectTransform)c.transform;
            float breite = rt.sizeDelta.x * rt.lossyScale.x;
            if (breite <= Schwelle) continue;

            if (c.GetComponent<SmartXR.Kinematics.Labels.MatrixDisplayPanel>() != null)
            {
                bericht.AppendLine($"  uebersprungen (misst sich selbst): {pfad}");
                continue;
            }

            if (pfad.Contains("realvirtual"))
            {
                bericht.AppendLine($"  uebersprungen (fremde Oberflaeche): {pfad}");
                continue;
            }

            float faktor = Zielbreite / breite;
            Undo.RecordObject(rt, "Weltflaeche auf Mass bringen");
            rt.localScale *= faktor;

            float neu = rt.sizeDelta.x * rt.lossyScale.x;
            float neuH = rt.sizeDelta.y * rt.lossyScale.y;
            bericht.AppendLine($"  {pfad}: {breite:F2} m -> {neu:F2} x {neuH:F2} m");
            EditorUtility.SetDirty(rt);
            geaendert++;
        }

        bericht.Append($"  {geaendert} angepasst");
        Debug.Log(bericht.ToString());

        if (geaendert > 0)
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }

    /// <summary>Bringt die drei Endszenen auf Mass und speichert sie.</summary>
    public static void AlleSzenenNormalisieren()
    {
        string[] szenen =
        {
            "Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity",
        };

        foreach (string s in szenen)
        {
            Scene szene = EditorSceneManager.OpenScene(s, OpenSceneMode.Single);
            FlaechenNormalisieren();
            EditorSceneManager.SaveScene(szene);
        }
        AssetDatabase.SaveAssets();
    }

    private static string Pfad(Transform t)
    {
        var teile = new List<string>();
        while (t != null) { teile.Insert(0, t.name); t = t.parent; }
        return string.Join("/", teile);
    }

    // --- Stapelbetrieb --------------------------------------------------------

    /// <summary>Misst alle drei Endszenen, ohne etwas zu veraendern.</summary>
    public static void AlleSzenenVermessen()
    {
        string[] szenen =
        {
           "Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity",
        };

        foreach (string s in szenen)
        {
            EditorSceneManager.OpenScene(s, OpenSceneMode.Single);
            FlaechenVermessen();
            SchriftVermessen();
        }
    }

    /// <summary>Entfernt die Testskripte im Stapelbetrieb.</summary>
    public static void TestskripteEntfernenStapel()
    {
        TestskripteEntfernen();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    // --- 6: Vendor-Testobjekte aus den Lehrszenen ---------------------------

    /// <summary>
    /// Entfernt Instanzen von Testprefabs, die aus einem Fremdpaket stammen.
    ///
    /// Die Kur unter Punkt 1 hat <c>TestSensorCount</c> aus drei Prefabs im
    /// Projekt entfernt. In Szene 2 steht aber eine Instanz von
    /// <c>Packages/io.realvirtual.starter/Tests/TestingWithSensor.prefab</c>,
    /// und an dem Prefab ist nichts zu reparieren: Es liegt im Fremdpaket,
    /// das beim Einrichten geholt wird. Jede Aenderung daran waere beim
    /// naechsten Mal wieder weg.
    ///
    /// Also muss die Instanz aus der Szene. Sie gehoert ohnehin nicht dort
    /// hin: Ein Testaufbau des Herstellers in einer Lehrszene erzeugt auf dem
    /// Geraet garantiert ein fehlendes Skript, weil die Test-Assembly unter
    /// <c>UNITY_INCLUDE_TESTS</c> steht und im Player-Build nicht existiert.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Vendor-Testobjekte aus Szenen entfernen")]
    public static void VendorTestobjekteEntfernen()
    {
        // Prefabpfade, deren Instanzen in keiner Lehrszene stehen sollen.
        string[] unerwuenscht =
        {
            "Packages/io.realvirtual.starter/Tests/TestingWithSensor.prefab",
        };

        string[] szenen =
        {
           "Packages/com.github.hka-imp.showcase/Scenes/FeatureShowcase.unity",
        };

        var bericht = new StringBuilder();
        bericht.AppendLine("[Kur] Vendor-Testobjekte:");
        int gesamt = 0;

        foreach (string pfad in szenen)
        {
            Scene szene = EditorSceneManager.OpenScene(pfad, OpenSceneMode.Single);

            var weg = new List<GameObject>();
            foreach (GameObject wurzel in szene.GetRootGameObjects())
                Suchen(wurzel, unerwuenscht, weg);

            foreach (GameObject go in weg)
            {
                bericht.AppendLine($"  {System.IO.Path.GetFileName(pfad)}: '{Pfad(go.transform)}' entfernt");
                Object.DestroyImmediate(go);
                gesamt++;
            }

            if (weg.Count > 0)
            {
                EditorSceneManager.MarkSceneDirty(szene);
                EditorSceneManager.SaveScene(szene);
            }
        }

        bericht.Append($"  zusammen {gesamt}");
        Debug.Log(bericht.ToString());
    }

    /// <summary>
    /// Sammelt Objekte, die Wurzel einer Instanz eines unerwuenschten
    /// Prefabs sind. Nur die Wurzel: Wer ein Kind entfernt, hinterlaesst eine
    /// Instanz mit einer Luecke, und Unity schreibt das als Ueberschreibung
    /// in die Szene statt das Problem zu beseitigen.
    /// </summary>
    private static void Suchen(GameObject go, string[] unerwuenscht, List<GameObject> hinein)
    {
        if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
        {
            string quelle = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            foreach (string u in unerwuenscht)
            {
                if (quelle != u) continue;
                hinein.Add(go);
                return;   // Kinder nicht weiter absuchen: Die Wurzel geht ohnehin
            }
        }
        foreach (Transform kind in go.transform)
            Suchen(kind.gameObject, unerwuenscht, hinein);
    }

    // --- 7: Das XR-Rig in die Mitte des Rings -------------------------------

    /// <summary>
    /// Stellt das XR-Rig der Schauszene in die Mitte des Rings.
    ///
    /// Bis zum 27.10. standen die Staende in einer Reihe und das Rig davor,
    /// bei z = -2. Auf dem Ring gibt es diesen Platz nicht mehr: Er liegt
    /// zwischen der Mitte und Stand 0, also im Weg.
    ///
    /// WARUM NICHT DIE SZENE NEU ANLEGEN
    /// ---------------------------------
    /// Weil in ihr inzwischen mehr steht als Rig und Schau, unter anderem die
    /// ROS-Verbindung. <c>SmartXrShowcaseBuilder.Create</c> wuerde die Szene
    /// von vorn aufsetzen und das mitnehmen. Nachziehen heisst nachziehen.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Showcase rig to the ring centre")]
    public static void SchauRigInDieMitte()
    {
        const string pfad = "Assets/SmartXR.Showcase/FeatureShowcase.unity";
        Scene szene = EditorSceneManager.OpenScene(pfad, OpenSceneMode.Single);

        int bewegt = 0;
        foreach (GameObject wurzel in szene.GetRootGameObjects())
        {
            // Erkannt wird das Rig an seiner Kamera und nicht am Namen: Den
            // Namen kann jeder aendern, und dann zieht die Kur stumm nichts
            // mehr nach.
            //
            // Die Kamera muss an einem Kind haengen und nicht am Objekt
            // selbst. Das unterscheidet ein Rig von einer blanken Kamera, und
            // eine blanke Kamera darf hier nicht bewegt werden: Sie traegt
            // ihre Augenhoehe selbst, waehrend das Rig sie vom Kopf bekommt.
            if (wurzel.GetComponent<Camera>() != null) continue;
            if (wurzel.GetComponentInChildren<Camera>() == null) continue;
            if (wurzel.transform.position == Vector3.zero) continue;

            Debug.Log($"[Kur] '{wurzel.name}' von {wurzel.transform.position} "
                      + "in die Ringmitte gestellt.");
            wurzel.transform.position = Vector3.zero;
            bewegt++;
        }

        if (bewegt > 0)
        {
            EditorSceneManager.MarkSceneDirty(szene);
            EditorSceneManager.SaveScene(szene);
        }
        Debug.Log($"[Kur] Showcase rig: {bewegt} Objekt(e) bewegt.");
    }

    // --- 8: Fremde Volume-Komponenten ---------------------------------------

    /// <summary>
    /// Entfernt Volume-Komponenten aus Fremdpaketen aus allen Volume
    /// Profiles des Projekts.
    ///
    /// WARUM DAS NOETIG IST
    /// --------------------
    /// realvirtual schreibt beim Oeffnen des Projekts eine
    /// <c>CustomVolumeComponent</c> in <c>DefaultVolumeProfile.asset</c>,
    /// eine Unschaerfe mit 0,05. Das ist genau das Profil, auf dem alle vier
    /// Szenen laufen, denn keine hat eine eigene <c>Volume</c>-Komponente.
    ///
    /// Ohne realvirtual im Projekt ist der Eintrag ein <b>fehlendes Skript in
    /// den Renderereinstellungen</b>, in einem Asset, das jeder Build laedt.
    /// Fuer die Veroeffentlichung muss er also raus.
    ///
    /// Erkannt wird am <b>Namensraum</b> und nicht an einer festen Liste:
    /// Was aus einem Fremdpaket in unsere Renderereinstellungen schreibt,
    /// soll auffallen, auch wenn es nicht realvirtual ist. Unitys eigene
    /// Komponenten bleiben unberuehrt.
    /// </summary>
    [MenuItem("SMART-XR/Kur/Fremde Volume-Komponenten entfernen")]
    public static void FremdeVolumeKomponentenEntfernen()
    {
        // Namensraeume, die in einem Volume Profile dieses Projekts nichts zu
        // suchen haben.
        string[] fremd = { "realvirtual" };

        var bericht = new StringBuilder();
        bericht.AppendLine("[Kur] Fremde Volume-Komponenten:");
        int gesamt = 0;

        foreach (string guid in AssetDatabase.FindAssets("t:VolumeProfile"))
        {
            string pfad = AssetDatabase.GUIDToAssetPath(guid);
            if (!pfad.StartsWith("Assets/")) continue;

            var profil = AssetDatabase.LoadAssetAtPath<VolumeProfile>(pfad);
            if (profil == null || profil.components == null) continue;

            var weg = new List<VolumeComponent>();
            foreach (VolumeComponent k in profil.components)
            {
                if (k == null) continue;
                string typ = k.GetType().FullName ?? "";
                foreach (string f in fremd)
                {
                    if (!typ.StartsWith(f, System.StringComparison.OrdinalIgnoreCase)) continue;
                    weg.Add(k);
                    break;
                }
            }

            foreach (VolumeComponent k in weg)
            {
                bericht.AppendLine($"  {pfad}: {k.GetType().FullName} entfernt");
                profil.components.Remove(k);
                Object.DestroyImmediate(k, allowDestroyingAssets: true);
                gesamt++;
            }

            if (weg.Count > 0)
            {
                EditorUtility.SetDirty(profil);
                AssetDatabase.SaveAssetIfDirty(profil);
            }
        }

        bericht.Append($"  zusammen {gesamt}");
        Debug.Log(bericht.ToString());
    }
}

