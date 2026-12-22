using System.Linq;
using SmartXR.RobotImport;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bringt importierte Robotermodelle auf einen Stand, auf dem sie stehen
/// bleiben, statt davonzufliegen.
///
/// WAS DER URDF-IMPORTER OFFEN LAESST
/// ----------------------------------
/// Er haengt einen Articulation Body an jedes Glied, das ueber ein
/// <b>Gelenk</b> angebunden ist. Das Wurzelglied hat kein Gelenk und bekommt
/// deshalb keinen Koerper. Beim KR 10 heisst es <c>base_link</c>, und
/// darunter haengen zwei Glieder mit Koerper: <c>base</c> (fest) und
/// <c>link_1</c> (drehend).
///
/// Damit hat das Modell <b>zwei unabhaengige Articulation-Wurzeln</b>. Beide
/// sind beweglich, beide haben Schwerkraft, und der ganze Arm haengt an der
/// zweiten. Er fliegt also los, sobald die Physik laeuft, und der Fuss bleibt
/// stehen: Florian am 09.11., „seine base nicht mit seinen links verbunden zu
/// sein scheint".
///
/// WARUM AM PREFAB UND NICHT NUR ZUR LAUFZEIT
/// ------------------------------------------
/// <see cref="SmartXR.Showcase.ShowcaseRobots.Anchor"/> raeumt das beim
/// Aufstellen auf, und das muss es auch: Modelle, die ein Nutzer selbst holt,
/// haben dieselbe Bauform. Aber ein mitgeliefertes Modell soll schon im
/// Projektfenster richtig sein, nicht erst im Play-Modus. Wer es in eine
/// eigene Szene zieht, soll keinen fliegenden Roboter bekommen.
///
/// SEIT DEM 13.11. AUCH DIE BIBLIOTHEK
/// -----------------------------------
/// Bis dahin nur die beiden Resources-Ordner; die Prefabs unter
/// <c>Assets/Robots/Prefabs</c> blieben mit zwei Wurzeln liegen (vermutlich
/// der PhysX-Fehler an Stand 10). Die Arbeit selbst steckt jetzt in
/// <see cref="RobotLibraryAnchor"/> im Importwerkzeug, damit Import und
/// Kur dieselbe Regel anwenden.
/// </summary>
public static class SmartXrRoboterKur
{
    private static readonly string[] Folder =
        RobotLibraryBatch.ResourceFolders
            .Concat(new[] { RobotLibraryOptions.DefaultPrefabOut })
            .ToArray();

    [MenuItem("SMART-XR/Roboter/Modelle verankerbar machen")]
    public static void Verankerbar() => Lauf();

    /// <returns>Zahl der Modelle, die sich nicht verankern liessen.</returns>
    private static int Lauf()
    {
        int schlecht = RobotLibraryBatch.AnchorFolders(Folder, out string bericht);
        Debug.Log(bericht.Replace("[RobotImport] anchoring", "[Roboterkur]"));
        return schlecht;
    }

    /// <summary>
    /// Einstieg fuer den Stapelbetrieb. Beendet Unity selbst: 0 wenn alles
    /// verankert ist, 1 wenn ein Modell sich nicht verankern liess. Deshalb
    /// ohne <c>-quit</c> aufrufen.
    /// </summary>
    public static void VerankerbarUndBeenden()
    {
        int code = 1;
        try { code = Lauf() > 0 ? 1 : 0; }
        catch (System.Exception e) { Debug.LogError("[Roboterkur] " + e); }
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}
