using System.IO;
using System.Linq;
using Unity.Robotics.UrdfImporter;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Probe: Laesst sich ein URDF ohne Handgriffe im Editor importieren?
///
/// Nur zum Pruefen des Weges aus docs/Roboter-holen.md. Benutzt
/// <c>CreateRuntime</c>, den synchronen Importweg des Pakets, weil der
/// Editorweg eine Koroutine ist und im Stapelbetrieb nicht durchlaeuft.
/// </summary>
public static class SmartXrUrdfImportProbe
{
    private const string Urdf =
        "Assets/SmartXR.Showcase.Robots/Quellen/kuka_experimental/" +
        "kuka_kr10_support/kr10r1100sixx.urdf";

    [MenuItem("SMART-XR/Roboter/URDF-Import pruefen")]
    public static void Pruefen()
    {
        string voll = Path.GetFullPath(Urdf);
        if (!File.Exists(voll))
        {
            Debug.LogError("[URDF-Probe] Datei fehlt: " + voll);
            return;
        }

        ImportSettings einstellungen = ImportSettings.DefaultSettings();
        einstellungen.chosenAxis = ImportSettings.axisType.yAxis;
        einstellungen.convexMethod = ImportSettings.convexDecomposer.unity;

        GameObject roboter = UrdfRobotExtensions.CreateRuntime(voll, einstellungen);

        if (roboter == null)
        {
            Debug.LogError("[URDF-Probe] Der Importer hat nichts geliefert.");
            return;
        }

        ArticulationBody[] koerper =
            roboter.GetComponentsInChildren<ArticulationBody>(true);
        int gelenke = koerper.Count(
            k => k.jointType == ArticulationJointType.RevoluteJoint ||
                 k.jointType == ArticulationJointType.PrismaticJoint);
        MeshFilter[] netze = roboter.GetComponentsInChildren<MeshFilter>(true);
        int mitNetz = netze.Count(m => m.sharedMesh != null);

        Debug.Log($"[URDF-Probe] '{roboter.name}' importiert.\n"
                  + $"  Articulation Bodies: {koerper.Length}\n"
                  + $"  davon Gelenke:       {gelenke}\n"
                  + $"  MeshFilter:          {netze.Length}, mit Netz: {mitNetz}\n"
                  + $"  Kinder insgesamt:    {roboter.GetComponentsInChildren<Transform>(true).Length}");

        if (mitNetz == 0)
            Debug.LogWarning("[URDF-Probe] Kein einziges Netz geladen. Liegen die "
                             + "STL-Dateien dort, wohin package:// zeigt?");
    }

    /// <summary>Einstieg fuer den Stapelbetrieb.</summary>
    public static void PruefenUndBeenden()
    {
        Pruefen();
        AssetDatabase.SaveAssets();
    }
}
