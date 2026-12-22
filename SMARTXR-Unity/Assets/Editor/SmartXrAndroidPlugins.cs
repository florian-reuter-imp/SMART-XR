using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

/// <summary>
/// Haelt die Windows-Bibliotheken des URDF-Importers aus dem Android-Build.
///
/// Befund vom 16.11.: Der APK-Build brach mit "Cannot include plugin
/// ... AssimpNet/Native/win/x86/assimp.dll ... since plugin with the same
/// name and architecture was already added" ab. Der Importer (v0.5.2) legt
/// assimp.dll fuer x86 und x86_64 bei, beide ohne Plattformeinschraenkung,
/// und auf Android haben beide die Architektur "None". Gebraucht wird
/// keine davon: Die Laufzeit des Importers gibt es auf Android ohnehin
/// nicht.
///
/// Das Paket liegt im PackageCache und ist schreibgeschuetzt; seine
/// Importeinstellungen lassen sich nicht dauerhaft aendern. Deshalb wird hier
/// nur fuer den Build entschieden, ob die Datei mitkommt.
/// </summary>
[InitializeOnLoad]
public sealed class SmartXrAndroidPlugins : IPreprocessBuildWithReport
{
    static SmartXrAndroidPlugins() => Regeln();

    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) => Regeln();

    private static void Regeln()
    {
        foreach (PluginImporter p in PluginImporter.GetAllImporters())
        {
            if (p == null || p.assetPath == null) continue;
            string pfad = p.assetPath.Replace('\\', '/');

            // Quellcode, aus dem Roboter einmal importiert wurden (etwa
            // kuka_experimental mit seinem ROS-Treiber in C++). IL2CPP
            // uebersetzt .cpp-Dateien unter Assets als native Plugins mit und
            // scheiterte am 16.11. an deren fehlenden ROS-Headern. Sie
            // gehoeren in keinen Build.
            if (pfad.Contains("/SmartXR.Showcase.Robots/Quellen/"))
            {
                p.SetIncludeInBuildDelegate(_ => false);
                continue;
            }

            if (!pfad.Contains("urdf-importer") || !pfad.Contains("/Native/")) continue;

            p.SetIncludeInBuildDelegate(_ =>
                EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android);
        }
    }
}
