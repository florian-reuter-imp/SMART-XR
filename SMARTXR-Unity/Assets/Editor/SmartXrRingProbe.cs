using SmartXR.Showcase;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Misst den Ring: Wo steht jeder Stand, und wohin schaut seine Tafel?
///
/// Florian am 09.11.: „alle staende zeigen nach aussen/der text ist von
/// aussen lesbar." Die Rechnung sagt das Gegenteil, also wird gemessen und
/// nicht gestritten.
///
/// <see cref="ShowcaseStation"/> baut reine GameObjects und braucht keinen
/// Play-Modus, deshalb geht das im Stapelbetrieb.
/// </summary>
public static class SmartXrRingProbe
{
    [MenuItem("SMART-XR/Showcase/Measure the ring")]
    public static void Vermessen()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var wurzel = new GameObject("Ringprobe").transform;
        var zeilen = new System.Text.StringBuilder();
        zeilen.AppendLine($"[Ringprobe] Plaetze={ShowcaseStation.Slots}  "
                          + $"Radius={ShowcaseStation.Radius:F2} m  "
                          + $"Abstand={ShowcaseStation.Spacing} m");
        zeilen.AppendLine();
        zeilen.AppendLine("Nr  Standort            Tafel               Tafel-Vorderseite   zur Mitte?");

        for (int i = 0; i < 13; i++)
        {
            var stand = new ShowcaseStation(wurzel, i, $"Stand {i}", "Probe");
            Transform tafel = stand.Root.Find("Tafel");
            if (tafel == null)
            {
                zeilen.AppendLine($"{i,2}  Tafel nicht gefunden");
                continue;
            }

            Vector3 zurMitte = -tafel.position;
            zurMitte.y = 0f;
            zurMitte.Normalize();

            Vector3 vorne = tafel.forward;
            float d = Vector3.Dot(vorne, zurMitte);

            zeilen.AppendLine(
                $"{i,2}  {Kurz(stand.Root.position)}  {Kurz(tafel.position)}  "
                + $"{Kurz(vorne)}  {(d > 0.5f ? "INNEN" : d < -0.5f ? "AUSSEN" : "quer")}"
                + $"  (dot {d:+0.00;-0.00})");
        }

        // Die neue Anordnung pruefen: Sieht die Tafel den Betrachter an, der
        // zwischen Tafel und Bedienfeld steht? Und bleibt der Inhalt sichtbar?
        var pruef = new ShowcaseStation(wurzel, 0, "Schraegprobe", "Probe");
        pruef.AddButton("Probe", () => { });
        Transform pt = pruef.Root.Find("Tafel");
        Transform pf = pruef.Root.Find("Bedienfeld");
        if (pt != null && pf != null)
        {
            // Betrachter 1,6 m vor dem Stand, also zur Mitte hin.
            Vector3 auge = pruef.Root.TransformPoint(new Vector3(0f, 1.6f, -1.6f));
            Vector3 zumAuge = (auge - pt.position).normalized;
            float dot = Vector3.Dot(pt.forward, zumAuge);
            float winkel = Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)) * Mathf.Rad2Deg;

            // PanelBreite steht in Canvas-Einheiten (800), nicht in Metern.
            // ShowcaseStation uebergibt PanelBreite * EinheitProMeter an
            // Flaeche, also 0,80 m. Genau diese Rechnung hier auch.
            float breiteMeter = ShowcaseStyle.PanelWidth * ShowcaseStyle.UnitsPerMeter;
            float oeffnung = Vector3.Distance(pt.position, pf.position)
                             - breiteMeter * Mathf.Cos(TafelSchraegeRad());

            zeilen.AppendLine();
            zeilen.AppendLine("Schraegprobe, Betrachter 1,6 m vor dem Stand:");
            zeilen.AppendLine($"  Tafel      {Kurz(pt.position)}  Abstand zum Auge "
                              + $"{Vector3.Distance(pt.position, auge):F2} m");
            zeilen.AppendLine($"  Bedienfeld {Kurz(pf.position)}  Abstand zum Auge "
                              + $"{Vector3.Distance(pf.position, auge):F2} m");
            zeilen.AppendLine($"  Inhalt     {Kurz(pruef.Stage.position)}  Abstand zum Auge "
                              + $"{Vector3.Distance(pruef.Stage.position, auge):F2} m");
            zeilen.AppendLine($"  Tafel sieht das Auge an: {winkel:F1} Grad daneben "
                              + $"({(winkel < 20f ? "gut" : winkel < 40f ? "brauchbar" : "zu schraeg")})");
            zeilen.AppendLine($"  Oeffnung zwischen den Flaechen: {oeffnung:F2} m "
                              + $"({(oeffnung > 0.3f ? "Inhalt sichtbar" : "zu eng")})");
        }

        // Dasselbe fuer das Bedienfeld, falls eines angelegt wurde.
        var mitKnopf = new ShowcaseStation(wurzel, 0, "Mit Knopf", "Probe");
        mitKnopf.AddButton("Probe", () => { });
        Transform feld = mitKnopf.Root.Find("Bedienfeld");
        if (feld != null)
        {
            Vector3 zurMitte = -feld.position; zurMitte.y = 0f; zurMitte.Normalize();
            float d = Vector3.Dot(feld.forward, zurMitte);
            zeilen.AppendLine();
            zeilen.AppendLine($"Bedienfeld: {Kurz(feld.position)} Vorderseite {Kurz(feld.forward)}"
                              + $" -> {(d > 0.5f ? "INNEN" : "AUSSEN")} (dot {d:+0.00;-0.00})");
        }

        Debug.Log(zeilen.ToString());
    }

    private static float TafelSchraegeRad()
        => ShowcaseStation.BoardTilt * Mathf.Deg2Rad;

    private static string Kurz(Vector3 v) => $"({v.x,6:F2},{v.y,5:F2},{v.z,6:F2})";

    public static void VermessenUndBeenden() => Vermessen();
}
