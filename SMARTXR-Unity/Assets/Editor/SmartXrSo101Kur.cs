using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Holt dem SO-101 seine Netzverweise zurueck.
///
/// WAS KAPUTT WAR
/// --------------
/// Gemessen am 11.11., nachdem Florian zweimal gemeldet hatte "so101 ist
/// nicht da" und "Bibliothek. nur kr10 laedt". Ein Play-Modus-Test hat es
/// dann gezeigt: Alle 25 Renderer des Modells waren vorhanden, aktiv und mit
/// Material versehen -- und ihr <c>MeshFilter.sharedMesh</c> war
/// <b>null</b>.
///
/// Die Ursache steht im Prefab selbst. <c>SO101Articulation.prefab</c> setzt
/// seinen dreizehn verschachtelten Netzprefabs die Eigenschaft
/// <c>m_Mesh</c> per Ueberschreibung auf <c>objectReference: {fileID: 0}</c>,
/// also auf nichts. Die Netzprefabs tragen ihre Netze; das aeussere Prefab
/// loescht sie wieder weg.
///
/// So etwas entsteht beim Speichern eines Prefabs, dessen Netze zu diesem
/// Zeitpunkt noch Laufzeitobjekte waren: Der URDF-Importer baut die Netze
/// erst, und was noch kein Asset ist, kann Unity nur als null aufschreiben.
///
/// WARUM ALS WERKZEUG UND NICHT ALS TEXTAENDERUNG
/// ---------------------------------------------
/// Weil Prefab-Dateien von Hand zu aendern hier schon einmal 486 Zeilen
/// gekostet hat, wo drei gemeint waren. <c>RevertPropertyOverride</c> nimmt
/// genau den einen Eintrag heraus und laesst alles andere in Ruhe, und Unity
/// schreibt die Datei selbst.
/// </summary>
public static class SmartXrSo101Kur
{
    private const string Pfad =
        "Packages/com.github.hka-imp.robotmodels/Runtime/Resources/roboter/"
        + "SO101Articulation.prefab";

    [MenuItem("SMART-XR/Kur/SO-101: Netzverweise zurueckholen")]
    public static void Netzverweise()
    {
        var bericht = new StringBuilder();
        bericht.AppendLine($"SO-101-Kur an {Pfad}");

        GameObject wurzel = PrefabUtility.LoadPrefabContents(Pfad);
        if (wurzel == null)
        {
            Debug.LogError($"[SO-101-Kur] {Pfad} laesst sich nicht laden.");
            return;
        }

        try
        {
            int netzeVorher = 0, netzeNachher = 0, geholt = 0;
            int colliderVorher = 0, colliderNachher = 0, colliderGeholt = 0;

            foreach (MeshFilter mf in wurzel.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null) { netzeVorher++; continue; }

                var so = new SerializedObject(mf);
                SerializedProperty p = so.FindProperty("m_Mesh");
                if (p == null) continue;

                // Jeder fuer sich in try: Nicht jeder MeshFilter gehoert zu
                // einer verschachtelten Instanz, und wo es keine
                // Ueberschreibung gibt, wirft Unity. Das soll den Rest nicht
                // mitnehmen.
                try
                {
                    PrefabUtility.RevertPropertyOverride(p, InteractionMode.AutomatedAction);
                }
                catch (System.Exception e)
                {
                    bericht.AppendLine($"  kein Revert moeglich: {mf.name} "
                                       + $"({e.GetType().Name})");
                }

                if (mf.sharedMesh != null)
                {
                    geholt++;
                    bericht.AppendLine($"  Netz zurueck: {mf.name} -> "
                                       + $"{mf.sharedMesh.name}, "
                                       + $"{mf.sharedMesh.vertexCount} Ecken");
                }
                else
                {
                    bericht.AppendLine($"  <color=#ffb86b>bleibt leer: {mf.name}"
                                       + "</color>");
                }
            }

            foreach (MeshCollider mc in wurzel.GetComponentsInChildren<MeshCollider>(true))
            {
                if (mc.sharedMesh != null) { colliderVorher++; continue; }

                // Die Collider gehoeren dem aeusseren Prefab selbst und sind
                // keine Ueberschreibungen: Da gibt es nichts zurueckzunehmen,
                // und Unity wirft, wenn man es versucht. Sie bekommen das Netz
                // ihres Geschwisters, denn beim URDF-Import sind Sichtnetz und
                // Kollisionsnetz dasselbe Netz.
                var mf = mc.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    mc.sharedMesh = mf.sharedMesh;
                    colliderGeholt++;
                }
            }

            foreach (MeshFilter mf in wurzel.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) netzeNachher++;
            foreach (MeshCollider mc in wurzel.GetComponentsInChildren<MeshCollider>(true))
                if (mc.sharedMesh != null) colliderNachher++;

            bericht.AppendLine($"  Sichtnetze: {netzeVorher} -> {netzeNachher} "
                               + $"({geholt} zurueckgeholt)");
            bericht.AppendLine($"  Kollisionsnetze: {colliderVorher} -> "
                               + $"{colliderNachher} ({colliderGeholt} zurueckgeholt)");

            if (geholt == 0 && colliderGeholt == 0)
            {
                bericht.AppendLine("  Nichts zu tun, das Prefab wird nicht "
                                   + "angefasst.");
                Debug.Log("[SO-101-Kur] " + bericht);
                return;
            }

            PrefabUtility.SaveAsPrefabAsset(wurzel, Pfad, out bool erfolg);
            bericht.AppendLine(erfolg ? "  Prefab gespeichert."
                                      : "  <color=#ff8080>Speichern fehlgeschlagen.</color>");
            Debug.Log("[SO-101-Kur] " + bericht);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(wurzel);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    /// <summary>
    /// Sagt nur, was los ist, ohne etwas zu aendern. Fuer den Stapelbetrieb.
    /// </summary>
    [MenuItem("SMART-XR/Kur/SO-101: Netzverweise pruefen")]
    public static void Pruefen()
    {
        GameObject vorbild = AssetDatabase.LoadAssetAtPath<GameObject>(Pfad);
        if (vorbild == null)
        {
            Debug.LogError($"[SO-101-Kur] {Pfad} nicht gefunden.");
            return;
        }

        var leer = new List<string>();
        int gut = 0;
        foreach (MeshFilter mf in vorbild.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh != null) gut++;
            else leer.Add(mf.name);
        }

        Debug.Log($"[SO-101-Kur] {gut} MeshFilter mit Netz, {leer.Count} ohne."
                  + (leer.Count > 0 ? "  Ohne: " + string.Join(", ", leer) : ""));
    }
}
