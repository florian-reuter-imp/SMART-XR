using System.IO;
using UnityEditor;
using UnityEngine;

namespace SmartXR.Workspace.Editor
{
    /// <summary>
    /// Knopf zum Backen, dazu die Kosten vorher und das Ergebnis hinterher.
    ///
    /// WARUM DIE KOSTEN VOR DEM KNOPF STEHEN
    /// -------------------------------------
    /// Die Vorgaben sehen harmlos aus, und ein Kegel aus Ausrichtungen
    /// vervielfacht die Rechnung: 48 x 24 Richtungen mal 35 Radien sind
    /// 40 000 Aufrufe, mit einem Kegel aus 100 Ausrichtungen sind es vier
    /// Millionen. Wer das erst merkt, wenn Unity minutenlang steht, hat die
    /// Zahl zu spaet gesehen.
    /// </summary>
    [CustomEditor(typeof(WorkspaceHullBaker))]
    public class WorkspaceHullBakerEditor : UnityEditor.Editor
    {
        /// <summary>
        /// Ab hier wird gewarnt. Grob gerechnet schafft die geschlossene
        /// Loesung einige hunderttausend Aufrufe je Sekunde; eine Million ist
        /// also noch erträglich, zehn Millionen nicht mehr.
        /// </summary>
        private const long WarnThreshold = 2_000_000;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var baker = (WorkspaceHullBaker)target;

            EditorGUILayout.Space();

            long cost = baker.EstimatedSolveCount;
            string costText = $"Geschaetzter Aufwand: {cost:N0} Rueckwaertstransformationen";

            if (cost >= WarnThreshold)
            {
                EditorGUILayout.HelpBox(
                    costText + ".\nDas dauert und blockiert den Editor. Weniger "
                    + "Spalten, weniger Zeilen oder einen engeren Kegel waehlen.",
                    MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox(costText + ".", MessageType.None);
            }

            EditorGUILayout.Space();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Backen"))
                {
                    Undo.RecordObject(baker, "Arbeitsraumhuelle backen");
                    baker.Bake();
                    EditorUtility.SetDirty(baker);
                }

                using (new EditorGUI.DisabledScope(baker.Result == null))
                {
                    if (GUILayout.Button("Als Datei speichern"))
                        SaveMesh(baker);
                }
            }

            if (!string.IsNullOrEmpty(baker.Report))
            {
                EditorGUILayout.Space();

                // Hinweise und Warnungen aus dem Bericht so anzeigen, wie sie
                // gemeint sind -- eine Warnung in grauem Kleingedruckten
                // liest niemand.
                MessageType kind = baker.Report.Contains("WARNUNG")
                    ? MessageType.Warning
                    : baker.Report.Contains("HINWEIS") ? MessageType.Info : MessageType.None;

                EditorGUILayout.HelpBox(baker.Report, kind);
            }
        }

        /// <summary>
        /// Legt das Netz als Datei ab. Ohne das lebt es nur im Szenenspeicher
        /// und ist nach dem naechsten Laden weg.
        /// </summary>
        private static void SaveMesh(WorkspaceHullBaker baker)
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Arbeitsraumhuelle speichern",
                "Arbeitsraumhuelle", "asset",
                "Wohin das gebackene Netz gehoert.");

            if (string.IsNullOrEmpty(path)) return;

            // Ein Netz, das schon als Datei vorliegt, wird ueberschrieben
            // statt ein zweites Mal angelegt -- sonst sammeln sich
            // Arbeitsraumhuelle 1, 2, 3 an.
            Mesh copy = Object.Instantiate(baker.Result);
            copy.name = Path.GetFileNameWithoutExtension(path);

            AssetDatabase.CreateAsset(copy, path);
            AssetDatabase.SaveAssets();

            var filter = baker.Target != null
                ? baker.Target
                : baker.GetComponent<MeshFilter>();
            if (filter != null)
            {
                Undo.RecordObject(filter, "Huelle zuweisen");
                filter.sharedMesh = copy;
            }

            EditorGUIUtility.PingObject(copy);
            Debug.Log($"[{nameof(WorkspaceHullBaker)}] Huelle gespeichert: {path}", copy);
        }
    }
}
