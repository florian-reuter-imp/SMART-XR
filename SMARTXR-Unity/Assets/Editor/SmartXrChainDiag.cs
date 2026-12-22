using System.Text;
using SmartXR.Kinematics.Drives;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Sagt, was der allgemeine Rechenweg in einer Szene vorfindet: welche
/// Gelenke erkannt werden, welcher Werkzeugpunkt gewaehlt wird und wie die
/// Hierarchie aussieht.
///
/// Dafuer gebaut, weil die Kette im ersten Versuch leer blieb -- die
/// Visualisierung zeigte auf 'base', die Gelenke hingen daneben unter
/// 'base_link'. Wenn ein Roboter aus der Bibliothek keine Kette ergibt,
/// faengt die Suche hier an.
///
/// WAS AM 20.10. ENTKOPPELT WURDE
/// ------------------------------
/// Diese Datei hatte drei Bindungen, die sie nicht haben durfte. Sie liegt
/// in <c>Assets/Editor/</c> und damit ohne eigenes asmdef in
/// <c>Assembly-CSharp-Editor</c> -- jeder harte Verweis von hier reisst
/// nicht nur dieses Werkzeug mit, sondern die ganze Standard-Editor-Assembly
/// und alles, was sonst darin liegt.
///
/// 1. <c>realvirtual.Drive</c> wurde direkt abgefragt. Ohne das Paket
///    kompilierte die Datei nicht. Jetzt laeuft die Erkennung ueber
///    <see cref="RobotChainBuilder.Wrap"/> und damit ueber die eigene
///    Abstraktion: Was ein Gelenk antreibt, weiss die Antriebsschicht --
///    eine Diagnose muss die Bauart nicht kennen.
/// 2. Eine Szene aus <c>00-work-here</c> wurde fest verdrahtet geoeffnet.
///    Der Ordner loest sich in Module auf, und dann zeigte der Pfad ins
///    Leere. Jetzt wird die offene Szene untersucht.
/// 3. <c>IKBranchVisualizer</c> aus demselben Ordner diente als Einstieg.
///    Jetzt ist es die Auswahl im Editor, sonst ein
///    <see cref="IkSolver"/> in der Szene.
/// </summary>
public static class SmartXrChainDiag
{
    private const int MaxZeilen = 60;
    private const int MaxGelenke = 12;

    [MenuItem("Tools/SMART-XR/Kette untersuchen")]
    public static void Run()
    {
        var sb = new StringBuilder("Kettendiagnose\n");

        Transform root = Einstieg(sb);
        if (root == null)
        {
            Debug.Log(sb.ToString());
            return;
        }

        sb.AppendLine("Wurzel: " + root.name);
        sb.AppendLine("Resolve(Auto): " + RobotChainBuilder.Resolve(root, JointBackend.Auto));

        BerichteArticulationBodies(root, sb);
        BerichteAntriebe(root, sb);
        BerichteVerdrahtung(root, sb);

        sb.AppendLine("\nHierarchie ab " + root.root.name + ":");
        Dump(root.root, 0, sb, 0);

        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// Woran die Diagnose ansetzt: die Auswahl im Editor, sonst ein
    /// IkSolver in der offenen Szene. Beides ohne festen Pfad -- das
    /// Werkzeug soll da arbeiten, wo der Benutzer gerade steht.
    /// </summary>
    private static Transform Einstieg(StringBuilder sb)
    {
        if (Selection.activeTransform != null)
        {
            sb.AppendLine("Einstieg: Auswahl im Editor.");
            return Selection.activeTransform;
        }

        var solver = Object.FindAnyObjectByType<IkSolver>();
        if (solver != null)
        {
            sb.AppendLine("Einstieg: IkSolver in der Szene.");
            return solver.transform;
        }

        sb.AppendLine("Nichts gefunden, woran sich ansetzen laesst. "
                      + "Entweder einen Roboter in der Hierarchie auswaehlen "
                      + "oder eine Szene mit einem IkSolver oeffnen.");
        return null;
    }

    private static void BerichteArticulationBodies(Transform root, StringBuilder sb)
    {
        var bodies = root.GetComponentsInChildren<ArticulationBody>(true);
        sb.AppendLine($"ArticulationBodies unter der Wurzel: {bodies.Length}");

        int gelenke = 0;
        foreach (ArticulationBody b in bodies)
        {
            bool istGelenk = ArticulationJointActuator.IsJoint(b);
            if (istGelenk) gelenke++;
            if (gelenke < MaxGelenke)
            {
                sb.AppendLine($"  {b.name,-28} type={b.jointType} isJoint={istGelenk} "
                              + $"enabled={b.enabled} "
                              + $"xDrive=({b.xDrive.lowerLimit:F1}..{b.xDrive.upperLimit:F1})");
            }
        }

        sb.AppendLine($"als Gelenk erkannt: {gelenke}");
    }

    private static void BerichteAntriebe(Transform root, StringBuilder sb)
    {
        var ueberBodies = RobotChainBuilder.FindActuators(root, JointBackend.ArticulationBodies);
        var ueberDrives = RobotChainBuilder.FindActuators(root, JointBackend.Drives);

        sb.AppendLine("FindActuators(ArticulationBodies): " + ueberBodies.Count);
        sb.AppendLine("FindActuators(Drives): " + ueberDrives.Count);

        // Den Weg nehmen, der ueberhaupt etwas findet. Vorher stand hier
        // immer ArticulationBodies -- an einem Roboter mit Drives meldete
        // die Diagnose dann "keine Gelenke", obwohl der Roboter fuhr.
        var acts = ueberBodies.Count >= ueberDrives.Count ? ueberBodies : ueberDrives;
        Transform tcp = RobotChainBuilder.FindTcp(root, acts);
        sb.AppendLine("FindTcp: " + (tcp != null ? tcp.name : "null"));

        if (acts.Count == 0)
        {
            sb.AppendLine("TryBuild: keine Gelenke");
            return;
        }

        if (RobotChainBuilder.TryBuild(acts, tcp, out var res, out string problem))
            sb.AppendLine($"TryBuild ok: Dof={res.Chain.Dof}, Basis={res.Base.name}");
        else
            sb.AppendLine("TryBuild: " + problem);
    }

    /// <summary>
    /// Was ein IkSolver in der Szene selbst verdrahtet hat -- das ist oft
    /// der Unterschied zwischen "die Suche findet nichts" und "die Suche
    /// findet etwas anderes als eingetragen ist".
    /// </summary>
    private static void BerichteVerdrahtung(Transform root, StringBuilder sb)
    {
        var solver = root.GetComponentInParent<IkSolver>()
                     ?? root.GetComponentInChildren<IkSolver>(true);
        if (solver == null)
        {
            sb.AppendLine("\nKein IkSolver an dieser Wurzel -- nichts verdrahtet.");
            return;
        }

        sb.AppendLine($"\nVerdrahtet an {solver.name}: Axis={solver.Axis.Length}, "
                      + $"TCP={(solver.TCP != null ? solver.TCP.name : "null")}");

        for (int i = 0; i < solver.Axis.Length && i < MaxGelenke; i++)
        {
            Component c = solver.Axis[i];
            IJointActuator a = c != null ? RobotChainBuilder.Wrap(c) : null;
            sb.AppendLine($"  [{i}] {(c != null ? c.name : "-")}"
                          + (a != null ? $"  -> {a.GetType().Name}, q={a.Position:F3}" : "  -> kein Gelenk"));
        }
    }

    private static int Dump(Transform t, int depth, StringBuilder sb, int printed)
    {
        if (printed > MaxZeilen) return printed;

        var ab = t.GetComponent<ArticulationBody>();
        string marken = Marken(t, ab);

        if (!string.IsNullOrEmpty(marken) || depth < 3)
        {
            sb.AppendLine(new string(' ', depth * 2) + t.name + marken);
            printed++;
        }

        for (int i = 0; i < t.childCount; i++)
            printed = Dump(t.GetChild(i), depth + 1, sb, printed);

        return printed;
    }

    /// <summary>
    /// Was an diesem Transform haengt, in der Sprache der eigenen
    /// Abstraktion. <see cref="RobotChainBuilder.Wrap"/> liefert fuer jede
    /// Komponente, die ein Gelenk antreibt, einen
    /// <see cref="IJointActuator"/> -- gleichgueltig, ob dahinter ein
    /// Articulation Body oder ein Fremdantrieb steckt. Damit braucht diese
    /// Datei keinen einzigen Fremdtyp zu nennen.
    /// </summary>
    private static string Marken(Transform t, ArticulationBody ab)
    {
        var sb = new StringBuilder();

        if (ab != null) sb.Append(" [AB " + ab.jointType + "]");

        foreach (Component c in t.GetComponents<Component>())
        {
            if (c == null || c is ArticulationBody) continue;

            IJointActuator a = RobotChainBuilder.Wrap(c);
            if (a == null) continue;

            sb.Append($" [{c.GetType().Name} q={a.Position:F2}]");
        }

        return sb.ToString();
    }
}
