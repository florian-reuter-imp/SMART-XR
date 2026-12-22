using System.Text;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using SmartXR.Showcase;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Leitet die OPW-Kennwerte aus dem <b>Modell</b> ab und vergleicht sie mit
/// denen, mit denen die Schau rechnet.
///
/// WOZU
/// ----
/// Florian am 09.11.: „die kr10 sind da, aber sie landen auf anderen
/// punkten, als die strichroboter ... vlt an deren homeposition oder
/// achsdrehrichtungen". Genau diese zwei Dinge sind
/// <see cref="OpwParameters.offsets"/> und
/// <see cref="OpwParameters.signCorrections"/>, und in der Schau stehen sie
/// auf null beziehungsweise eins.
///
/// Statt sie aus einem Papier zu uebernehmen, werden sie hier aus dem
/// gelieferten Modell <b>abgeleitet</b>: <see cref="OpwFromChain"/> kann das,
/// und es meldet gleich mit, wie weit Kette und Modell noch auseinander
/// liegen. Das ist die Zahl, auf die es ankommt.
/// </summary>
public static class SmartXrOpwProbe
{
    [MenuItem("SMART-XR/Showcase/Derive OPW parameters from the model")]
    public static void Ableiten()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject vorbild = ShowcaseRobots.Template("kr10r1100sixx");
        if (vorbild == null)
        {
            Debug.LogError("[OPW-Probe] Modell 'kr10r1100sixx' nicht gefunden.");
            return;
        }

        GameObject modell = Object.Instantiate(vorbild);
        modell.name = "KR10 zum Ableiten";

        var b = new StringBuilder("[OPW-Probe]\n");

        var antriebe = RobotChainBuilder.FindActuators(modell.transform, JointBackend.Auto);
        b.AppendLine($"  Antriebe gefunden: {antriebe.Count}");
        for (int i = 0; i < antriebe.Count; i++)
        {
            b.AppendLine($"    {i}: {antriebe[i].Name,-10} Achse im eigenen Rahmen "
                         + $"{antriebe[i].AxisInOwnFrame}  "
                         + $"Grenzen {antriebe[i].Lower * Mathf.Rad2Deg:F0}"
                         + $"..{antriebe[i].Upper * Mathf.Rad2Deg:F0} Grad");
        }

        Transform tcp = RobotChainBuilder.FindTcp(modell.transform, antriebe);
        b.AppendLine($"  Werkzeugpunkt: {(tcp != null ? tcp.name : "nicht gefunden")}");

        if (!RobotChainBuilder.TryBuild(antriebe, tcp,
                                       out RobotChainBuilder.Result ergebnis,
                                       out string problem))
        {
            b.AppendLine($"  <color=#ff8080>Keine Kette: {problem}</color>");
            Debug.Log(b.ToString());
            return;
        }

        SerialChain kette = ergebnis.Chain;
        b.AppendLine($"  Kette: {kette.Dof} Gelenke, Basis '{ergebnis.Base?.name}'");

        OpwDerivation d = OpwFromChain.Derive(kette);
        OpwParameters p = d.Parameters;

        b.AppendLine();
        b.AppendLine("  Abgeleitet aus dem Modell:");
        b.AppendLine($"    a1 = {p.a1:F4}   a2 = {p.a2:F4}   b  = {p.b:F4}");
        b.AppendLine($"    c1 = {p.c1:F4}   c2 = {p.c2:F4}   c3 = {p.c3:F4}   c4 = {p.c4:F4}");
        b.AppendLine($"    signCorrections = {{ {Reihe(p.signCorrections, "F0")} }}");
        b.AppendLine($"    offsets (rad)   = {{ {Reihe(p.offsets, "F6")} }}");
        b.AppendLine($"    offsets (Grad)  = {{ {ReiheGrad(p.offsets)} }}");
        b.AppendLine($"    Restfehler: {d.MaxPositionError * 1000f:F2} mm, "
                     + $"{d.MaxOrientationErrorDegrees:F2} Grad");
        b.AppendLine($"    Urteil: {d.Verdict}");
        foreach (string f in d.Findings) b.AppendLine($"      - {f}");

        b.AppendLine();
        b.AppendLine("  Womit die Schau heute rechnet:");
        b.AppendLine("    a1 = 0.0250   a2 = -0.0350   b  = 0.0000");
        b.AppendLine("    c1 = 0.4000   c2 = 0.5600   c3 = 0.5150   c4 = 0.0800");
        b.AppendLine("    signCorrections = { 1, 1, 1, 1, 1, 1 }  (Vorgabe)");
        b.AppendLine("    offsets         = { 0, 0, 0, 0, 0, 0 }  (Vorgabe)");

        // DIE EIGENTLICHE FRAGE
        // ---------------------
        // Beide Parametersaetze sind in sich stimmig. Was nicht stimmt, ist
        // die Zuordnung: Welchen Winkel muss das Modell bekommen, wenn die
        // Schau q gerechnet hat? Das wird hier gemessen, nicht hergeleitet.
        // WO SITZT DIE KETTE IM MODELL
        // ----------------------------
        // Die Lücke in meiner Messung vom 09.11.: Ich habe beide Ketten in
        // ihrem eigenen Rahmen verglichen. Ein Versatz zwischen Modellwurzel
        // und Kettenrahmen fällt dabei heraus -- in der Szene aber nicht,
        // denn dort haengt das Modell an der Buehne und das Skelett wird aus
        // der Buehne gezeichnet.
        b.AppendLine();
        b.AppendLine("  Kettenrahmen im Modell:");
        b.AppendLine($"    Modellwurzel '{modell.name}' Weltlage "
                     + $"{modell.transform.position}, {modell.transform.rotation.eulerAngles}");
        if (ergebnis.Base != null)
        {
            Vector3 lokalP = modell.transform.InverseTransformPoint(ergebnis.Base.position);
            Quaternion lokalR = Quaternion.Inverse(modell.transform.rotation)
                                * ergebnis.Base.rotation;
            b.AppendLine($"    Kettenrahmen '{ergebnis.Base.name}' relativ zur Wurzel: "
                         + $"{lokalP}, Euler {lokalR.eulerAngles}");
            b.AppendLine($"    Ist das die Identitaet? "
                         + $"{(lokalP.magnitude < 1e-4f && Quaternion.Angle(lokalR, Quaternion.identity) < 0.01f ? "ja" : "NEIN -- genau das fehlte")}");
        }
        if (tcp != null)
        {
            Vector3 tcpLokal = modell.transform.InverseTransformPoint(tcp.position);
            b.AppendLine($"    Werkzeugpunkt '{tcp.name}' relativ zur Wurzel: {tcpLokal}");
        }

        b.AppendLine();
        b.AppendLine(Zuordnungsprobe(kette, ergebnis, d));

        // Die Gegenrechnung: Liegen alle acht Loesungen auf demselben Punkt?
        b.AppendLine();
        b.AppendLine(Zweigprobe("mit den abgeleiteten Kennwerten", p));
        b.Append(Zweigprobe("mit den heutigen Kennwerten", Heute()));

        Debug.Log(b.ToString());
    }

    /// <summary>
    /// Vergleicht die Kette der Schau mit der Kette des Modells, Winkel fuer
    /// Winkel, und meldet den Abstand der Werkzeugpunkte.
    ///
    /// Gerechnet wird rein mathematisch ueber <see cref="SerialChain.Frames"/>:
    /// kein Physikschritt, keine Articulation Bodies, also auch im
    /// Stapelbetrieb belastbar.
    ///
    /// Die Zuordnung ist <c>q_modell = (q_schau - offset) / sign</c>, mit den
    /// Werten, die <see cref="OpwFromChain"/> aus dem Modell abgeleitet hat.
    /// Stimmt sie, liegen beide Werkzeugpunkte uebereinander.
    /// </summary>
    private static string Zuordnungsprobe(SerialChain modellKette,
                                          RobotChainBuilder.Result ergebnis,
                                          OpwDerivation d)
    {
        // Jetzt mit den abgeleiteten Kennwerten, so wie die Schau seit dem
        // 09.11. rechnet: eine Quelle fuer beide.
        var schauKette = OpwChain.Build(d.Parameters);
        var b = new StringBuilder();
        b.AppendLine("  Deckungsprobe: abgeleitete Kette gegen Modellkette");
        b.AppendLine("    (Die Spaltennamen sagen, wer die Basis bekommt. Dass ich");
        b.AppendLine("     sie am 09.11. verwechselt habe, war der Grund fuer eine");
        b.AppendLine("     falsche Schlussfolgerung -- deshalb stehen sie jetzt hier.)");

        var zufall = new System.Random(4711);
        float groesstOhne = 0f, groesstMit = 0f;

        var qSchau = new float[6];
        var qModellOhne = new float[6];
        var qModellMit = new float[6];

        for (int versuch = 0; versuch < 6; versuch++)
        {
            for (int i = 0; i < 6; i++)
            {
                // Bescheidene Winkel: Es geht um die Zuordnung, nicht um
                // Grenzen.
                qSchau[i] = (float)(zufall.NextDouble() - 0.5) * 1.2f;
                qModellOhne[i] = qSchau[i];
                qModellMit[i] = qSchau[i];   // dieselben Winkel, eine Quelle
            }

            // Die abgeleitete Kette rechnet im OPW-Rahmen; d.Base setzt sie
            // in den Rahmen des Modells. Genau das tut ShowcaseChain jetzt
            // auch, ueber ShowcaseChain.Roboterrahmen.
            Pose schau = schauKette.Frames(qSchau, d.Base, null);
            Pose ohne = modellKette.Frames(qModellOhne, Pose.identity, null);
            Pose mit = modellKette.Frames(qModellMit, d.Base, null);

            float fOhne = Vector3.Distance(schau.position, ohne.position);
            float fMit = Vector3.Distance(schau.position, mit.position);
            groesstOhne = Mathf.Max(groesstOhne, fOhne);
            groesstMit = Mathf.Max(groesstMit, fMit);

            b.AppendLine($"    {versuch}: Kette MIT Basis gegen Modell ohne {fOhne * 1000f,8:F1} mm, "
                         + $"beide MIT Basis {fMit * 1000f,8:F1} mm");
        }

        b.AppendLine($"    Kette mit Basis gegen Modell ohne: {groesstOhne * 1000f:F1} mm "
                     + $"({(groesstOhne < 0.002f ? "DAS IST DIE RICHTIGE PAARUNG" : "")})");
        b.AppendLine($"    beide mit Basis (falsch, doppelt): {groesstMit * 1000f:F1} mm "
                     + $"({(groesstMit < 0.002f ? "STIMMT" : "stimmt noch nicht")})");
        b.AppendLine($"    Modellbasis: '{ergebnis.Base?.name}'");

        // Und derselbe Vergleich fuer den geschlossenen Loeser: Braucht
        // OpwRobot.Forward den Base/Tool-Rahmen, oder rechnet es schon im
        // Rahmen des Modells? Das entscheidet, was der Mantel tun muss.
        var loeser = new OpwRobot(d.Parameters);
        float ohneRahmen = 0f, mitBase = 0f, mitBeiden = 0f;
        for (int versuch = 0; versuch < 6; versuch++)
        {
            for (int i = 0; i < 6; i++)
                qSchau[i] = (float)(zufall.NextDouble() - 0.5) * 1.2f;

            Pose modell = modellKette.Frames(qSchau, Pose.identity, null);
            Pose rein = loeser.Forward(qSchau);
            Pose mitB = SerialChain.Compose(d.Base, rein.position, rein.rotation);
            Pose mitBT = SerialChain.Compose(mitB, d.Tool.position, d.Tool.rotation);

            ohneRahmen = Mathf.Max(ohneRahmen, Vector3.Distance(rein.position, modell.position));
            mitBase = Mathf.Max(mitBase, Vector3.Distance(mitB.position, modell.position));
            mitBeiden = Mathf.Max(mitBeiden, Vector3.Distance(mitBT.position, modell.position));
        }
        b.AppendLine();
        b.AppendLine("  Loeserprobe: OpwRobot.Forward gegen die Modellkette");
        b.AppendLine($"    roh:              {ohneRahmen * 1000f,8:F1} mm");
        b.AppendLine($"    mit Base:         {mitBase * 1000f,8:F1} mm");
        b.AppendLine($"    mit Base und Tool:{mitBeiden * 1000f,8:F1} mm");

        return b.ToString();
    }

    private static float Offset(OpwDerivation d, int i)
        => d.Parameters.offsets != null && i < d.Parameters.offsets.Length
           ? d.Parameters.offsets[i] : 0f;

    private static float Richtung(OpwDerivation d, int i)
        => d.Parameters.signCorrections != null && i < d.Parameters.signCorrections.Length
           && d.Parameters.signCorrections[i] != 0f
           ? d.Parameters.signCorrections[i] : 1f;

    /// <summary>
    /// Prueft, ob die acht Konfigurationen denselben Werkzeugpunkt treffen:
    /// Rueckwaerts rechnen, dann jede Loesung vorwaerts zuruueck, und den
    /// Abstand zum Ziel messen.
    ///
    /// Das ist die Probe, die Florians Beobachtung nachgeht: „insbesondere
    /// waren die 8 branches nicht am selben punkt."
    /// </summary>
    private static string Zweigprobe(string titel, OpwParameters p)
    {
        var roboter = new OpwRobot(p);
        var ziel = new Pose(new Vector3(0.6f, 0.1f, 0.7f),
                            Quaternion.Euler(10f, 25f, 170f));
        var loesungen = new IkSolution[8];
        int treffer = roboter.SolveAll(ziel, loesungen);

        var b = new StringBuilder($"  Zweigprobe {titel}:\n");
        b.AppendLine($"    Ziel {ziel.position}, {treffer} Loesungen gerechnet");

        float groesster = 0f;
        for (int i = 0; i < 8; i++)
        {
            if (!loesungen[i].Reachable)
            {
                b.AppendLine($"    {i}: nicht erreichbar ({loesungen[i].Note})");
                continue;
            }
            Pose zurueck = roboter.Forward(loesungen[i].Joints);
            float fehler = Vector3.Distance(zurueck.position, ziel.position);
            groesster = Mathf.Max(groesster, fehler);
            b.AppendLine($"    {i}: Abweichung {fehler * 1000f:F3} mm");
        }
        b.AppendLine($"    groesste Abweichung: {groesster * 1000f:F3} mm "
                     + $"({(groesster < 1e-4f ? "stimmig" : "AUSEINANDER")})");
        return b.ToString();
    }

    private static OpwParameters Heute() => new OpwParameters
    {
        a1 = 0.025f, a2 = -0.035f, b = 0f,
        c1 = 0.4f, c2 = 0.56f, c3 = 0.515f, c4 = 0.08f
    };

    private static string Reihe(float[] w, string format)
        => w == null ? "null" : string.Join(", ", System.Array.ConvertAll(w, x => x.ToString(format)));

    private static string ReiheGrad(float[] w)
        => w == null ? "null"
           : string.Join(", ", System.Array.ConvertAll(w, x => (x * Mathf.Rad2Deg).ToString("F1")));

    public static void AbleitenUndBeenden() => Ableiten();
}
