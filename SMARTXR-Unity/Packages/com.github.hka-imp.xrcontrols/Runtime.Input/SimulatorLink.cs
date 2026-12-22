using UnityEngine;

namespace SmartXR.Input
{
    /// <summary>
    /// Verweis auf das Simulator-Prefab fuer den Desktop-Player.
    ///
    /// Im Editor findet <see cref="SimulatorBootstrap"/> das Prefab ueber die
    /// AssetDatabase, im Player gibt es die nicht. Beim Bauen fuer Windows,
    /// Linux oder macOS legt <see cref="SimulatorLinkBuild"/> deshalb fuer
    /// die Dauer des Builds ein solches Objekt unter Resources an und
    /// entfernt es danach wieder. Fehlt das Prefab im Projekt (XRI-Beispiel
    /// nicht importiert), gibt es keinen Verweis und im Player keinen
    /// Simulator; die Schau laeuft dann mit der Ersatzkamera.
    /// </summary>
    public sealed class SimulatorLink : ScriptableObject
    {
        public const string ResourceName = "SmartXrSimulatorLink";

        public GameObject Prefab;
    }

#if UNITY_EDITOR
    /// <summary>Legt den Verweis fuer Desktop-Builds an und raeumt ihn danach weg.</summary>
    internal sealed class SimulatorLinkBuild :
        UnityEditor.Build.IPreprocessBuildWithReport,
        UnityEditor.Build.IPostprocessBuildWithReport
    {
        private const string Ordner = "Assets/SmartXR.Generated/Resources";
        private static string Pfad => Ordner + "/" + SimulatorLink.ResourceName + ".asset";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            Aufraeumen();
            var gruppe = report.summary.platformGroup;
            if (gruppe != UnityEditor.BuildTargetGroup.Standalone) return;

            GameObject prefab = SimulatorBootstrap.EditorPrefab();
            if (prefab == null)
            {
                Debug.LogWarning("[SmartXR.Input] XR Interaction Simulator sample not "
                                 + "imported: the desktop player gets no simulator.");
                return;
            }

            System.IO.Directory.CreateDirectory(Ordner);
            var link = ScriptableObject.CreateInstance<SimulatorLink>();
            link.Prefab = prefab;
            UnityEditor.AssetDatabase.CreateAsset(link, Pfad);
            UnityEditor.AssetDatabase.SaveAssets();
            Debug.Log("[SmartXR.Input] Simulator included in the desktop player.");
        }

        public void OnPostprocessBuild(UnityEditor.Build.Reporting.BuildReport report) => Aufraeumen();

        private static void Aufraeumen()
        {
            if (UnityEditor.AssetDatabase.LoadAssetAtPath<SimulatorLink>(Pfad) != null)
                UnityEditor.AssetDatabase.DeleteAsset(Pfad);
            if (UnityEditor.AssetDatabase.IsValidFolder("Assets/SmartXR.Generated"))
                UnityEditor.AssetDatabase.DeleteAsset("Assets/SmartXR.Generated");
        }
    }
#endif
}
