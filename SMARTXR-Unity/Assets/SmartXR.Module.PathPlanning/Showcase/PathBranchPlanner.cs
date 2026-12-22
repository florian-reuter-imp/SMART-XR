using System.Collections.Generic;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Drives;
using SmartXR.Kinematics.Visuals;
using TMPro;
using UnityEngine;

namespace SmartXR.PathPlanning.Showcase
{
    /// <summary>
    /// Legt fuer jeden Bahnpunkt fest, in welchem Zweig der geschlossenen
    /// Loesung der Roboter ihn anfaehrt, und zeigt, welche Strecken sich
    /// linear fahren lassen.
    ///
    /// WORUM ES GEHT
    /// -------------
    /// Ein Sechsachser erreicht dieselbe Werkzeugpose in bis zu acht
    /// Stellungen: Schulter vorne oder hinten, Ellbogen oben oder unten,
    /// Handgelenk durchgeschlagen oder nicht. Liegen zwei Bahnpunkte im
    /// selben Zweig, kann der Werkzeugpunkt auf der Geraden zwischen ihnen
    /// bleiben. Wechselt der Zweig, muss der Arm umkonfigurieren, und das
    /// geht nur Punkt-zu-Punkt. Vorher war das unsichtbar: Der numerische
    /// Loeser nahm, was in der Naehe der aktuellen Stellung lag, und ob eine
    /// lineare Strecke ging, sah man erst beim Fahren.
    ///
    /// WAS HIER PASSIERT
    /// -----------------
    /// Je Bild, solange die Bahn steht: Fuer jeden Punkt alle acht Zweige
    /// ueber <see cref="IkSolver.SolveBranches"/> (ohne den Roboter zu
    /// bewegen), dann die Wahl. Hat jemand mit "Next branch" einen Zweig
    /// gewaehlt, bleibt er, solange er besteht. Sonst nimmt der Punkt den
    /// Zweig des Vorgaengers, und wenn es den hier nicht gibt, den mit dem
    /// kuerzesten Gelenkweg (<see cref="OpwBranches.SelectDefault"/>). Der
    /// Vorgaenger des ersten Punktes ist die aktuelle Stellung.
    ///
    /// Die Wahl steht danach in <see cref="IkTarget.Branch"/>, und
    /// <see cref="IkSolver.SolveIK"/> faehrt genau diesen Zweig. Ob die
    /// Strecke linear gehen darf, steht in <see cref="IkTarget.LinearAllowed"/>;
    /// <see cref="IkPath"/> faellt sonst auf Punkt-zu-Punkt zurueck.
    ///
    /// Waehrend die Bahn faehrt, wird nicht neu geplant: Der Vorgaenger des
    /// ersten Punktes ist die aktuelle Stellung, und die aendert sich dann
    /// mit jedem Bild.
    /// </summary>
    public sealed class PathBranchPlanner : MonoBehaviour
    {
        public IkPath Path;
        public IkSolver Solver;

        /// <summary>Zwischenpunkte, an denen eine Gerade im Zweig geprueft wird.</summary>
        public int LinearSamples = 8;

        public float LineWidth = 0.006f;
        public float SegmentLabelSize = 0.28f;

        public static readonly Color LinColor = new Color(0.35f, 0.9f, 0.45f);
        public static readonly Color PtpColor = new Color(1f, 0.6f, 0.2f);
        public static readonly Color UnknownColor = new Color(0.6f, 0.6f, 0.65f);
        public static readonly Color UnreachableColor = new Color(1f, 0.35f, 0.35f);

        /// <summary>Was zu einem Bahnpunkt feststeht.</summary>
        public sealed class PointInfo
        {
            public readonly float[][] Branches = new float[OpwBranches.Count][];
            public int Reachable;
            public int Selected = -1;
            public bool Chosen;

            /// <summary>Die Strecke vom Vorgaenger zu diesem Punkt.</summary>
            public OpwBranches.Segment Incoming = OpwBranches.Segment.Unknown;
        }

        private readonly List<PointInfo> infos = new List<PointInfo>();
        private readonly HashSet<IkTarget> gewaehlt = new HashSet<IkTarget>();
        private OpwBranches.Segment schleife = OpwBranches.Segment.Unknown;

        private readonly List<LineRenderer> linien = new List<LineRenderer>();
        private readonly List<TextMeshPro> streckenSchilder = new List<TextMeshPro>();
        private readonly Dictionary<Color, Material> materialien = new Dictionary<Color, Material>();

        /// <summary>Gibt es fuer diesen Roboter die geschlossene Loesung?</summary>
        public bool ClosedForm { get; private set; }

        public PointInfo Info(int i) => i >= 0 && i < infos.Count ? infos[i] : null;

        /// <summary>Vergisst alle Wahl, etwa wenn der Roboter neu gebaut wird.</summary>
        public void Clear()
        {
            infos.Clear();
            gewaehlt.Clear();
            Path = null;
            Solver = null;
            ClosedForm = false;
            Zeichnen();
        }

        /// <summary>Haelt einen Zweig als ausdruecklich gewaehlt fest, etwa beim Wiederherstellen.</summary>
        public void Choose(IkTarget ziel, int zweig)
        {
            if (ziel == null || zweig < 0) return;
            ziel.Branch = zweig;
            gewaehlt.Add(ziel);
        }

        public bool IsChosen(IkTarget ziel) => ziel != null && gewaehlt.Contains(ziel);

        private void LateUpdate()
        {
            if (Path != null && !Path.PathIsActive) Replan();
            Zeichnen();
        }

        /// <summary>Rechnet Zweige, Wahl und Strecken fuer die ganze Bahn neu.</summary>
        public void Replan()
        {
            if (Path == null || Solver == null) { infos.Clear(); return; }

            ClosedForm = Solver.HasClosedForm;
            List<IkTarget> punkte = Path.Path;
            while (infos.Count < punkte.Count) infos.Add(new PointInfo());
            while (infos.Count > punkte.Count) infos.RemoveAt(infos.Count - 1);

            // Vergessen, was nicht mehr in der Bahn ist.
            gewaehlt.RemoveWhere(z => z == null || !punkte.Contains(z));

            float[] jetztQ = Solver.CurrentJoints();
            int jetztZweig = ClosedForm ? Solver.CurrentBranch() : -1;
            var jetztPose = new Pose(Solver.GetTCPPosGlobal(), Solver.GetTCPRotGlobal());

            int vorZweig = jetztZweig;
            float[] vorQ = jetztQ;
            Pose vorPose = jetztPose;
            int ersterGueltig = -1, letzterGueltig = -1;

            for (int i = 0; i < punkte.Count; i++)
            {
                IkTarget ziel = punkte[i];
                PointInfo info = infos[i];
                info.Selected = -1;
                info.Reachable = 0;
                info.Chosen = false;
                info.Incoming = OpwBranches.Segment.Unknown;
                for (int b = 0; b < info.Branches.Length; b++) info.Branches[b] = null;
                if (ziel == null) continue;

                var pose = new Pose(ziel.transform.position, ziel.transform.rotation);

                if (!ClosedForm)
                {
                    // Ohne geschlossene Loesung gibt es keine Zweige: Die
                    // Bahn faehrt wie bisher, und die Schilder sagen das.
                    ziel.Branch = -1;
                    ziel.LinearAllowed = true;
                    continue;
                }

                info.Reachable = Mathf.Max(0, Solver.SolveBranches(pose, info.Branches, vorQ));

                int wahl;
                if (gewaehlt.Contains(ziel) && OpwBranches.IsReachable(info.Branches, ziel.Branch))
                {
                    wahl = ziel.Branch;
                    info.Chosen = true;
                }
                else
                {
                    gewaehlt.Remove(ziel);
                    wahl = OpwBranches.SelectDefault(info.Branches, vorZweig, vorQ);
                }

                info.Selected = wahl;
                ziel.Branch = wahl;
                ziel.Reachable = info.Reachable > 0;

                info.Incoming = Strecke(vorPose, vorZweig, vorQ, pose, wahl);
                ziel.LinearAllowed = info.Incoming != OpwBranches.Segment.PtpOnly;

                if (wahl >= 0)
                {
                    vorZweig = wahl;
                    vorQ = info.Branches[wahl];
                    vorPose = pose;
                    if (ersterGueltig < 0) ersterGueltig = i;
                    letzterGueltig = i;
                }
            }

            // Schleife: vom letzten zurueck zum ersten. Der erste Punkt wird
            // dann zweimal angefahren, einmal aus der Startstellung und dann
            // vom letzten aus. Linear darf er nur, wenn beides geht.
            schleife = OpwBranches.Segment.Unknown;
            if (Path.LoopPath && ersterGueltig >= 0 && letzterGueltig > ersterGueltig)
            {
                IkTarget a = punkte[letzterGueltig], z = punkte[ersterGueltig];
                PointInfo ia = infos[letzterGueltig], iz = infos[ersterGueltig];
                schleife = Strecke(new Pose(a.transform.position, a.transform.rotation),
                                   ia.Selected, ia.Branches[ia.Selected],
                                   new Pose(z.transform.position, z.transform.rotation), iz.Selected);
                if (schleife == OpwBranches.Segment.PtpOnly) z.LinearAllowed = false;
            }
        }

        private OpwBranches.Segment Strecke(Pose von, int vonZweig, float[] vonQ, Pose nach, int nachZweig)
        {
            bool gerade = vonZweig >= 0 && vonZweig == nachZweig
                          && Solver.LinearStaysInBranch(von, nach, nachZweig, vonQ, LinearSamples);
            return OpwBranches.Classify(vonZweig, nachZweig, gerade);
        }

        /// <summary>
        /// Schaltet den Punkt auf den naechsten Zweig, der ihn erreicht, und
        /// gibt eine Meldung fuer die Tafel zurueck.
        /// </summary>
        public string NextBranch(int index)
        {
            if (Path == null || Solver == null) return "<color=#ff8080>No robot.</color>";
            Replan();
            if (!ClosedForm)
                return "<color=#ffb86b>This robot has no closed-form solution, so "
                       + "there are no branches to choose from.</color>";

            PointInfo info = Info(index);
            IkTarget ziel = index >= 0 && index < Path.Path.Count ? Path.Path[index] : null;
            if (info == null || ziel == null) return "<color=#ffb86b>Add a point first.</color>";
            if (info.Reachable == 0)
                return $"<color=#ff8080>Point {index + 1} is not reachable in any branch.</color>";
            if (info.Reachable == 1)
                return $"Point {index + 1} is reached in one branch only: "
                       + $"{OpwBranches.Id(info.Selected)}, {OpwBranches.Name(info.Selected)}.";

            int neu = OpwBranches.NextReachable(info.Branches, info.Selected);
            Choose(ziel, neu);
            Replan();
            return $"Point {index + 1}: <b>{OpwBranches.Id(neu)}</b>, {OpwBranches.Name(neu)}. "
                   + $"{info.Reachable} of {OpwBranches.Count} branches reach it. "
                   + "Points after it follow if they can.";
        }

        /// <summary>Text fuer das Schild am Punkt, ohne Nummer und Bewegungsart.</summary>
        public string LabelFor(int i)
        {
            PointInfo info = Info(i);
            if (info == null) return null;
            if (!ClosedForm) return "no closed-form branches";
            if (info.Reachable == 0 || info.Selected < 0)
                return "<color=#ff8080>not reachable, 0 of 8 branches</color>";

            int b = info.Selected;
            return $"{OpwBranches.Id(b)}{(info.Chosen ? " (chosen)" : "")}, "
                   + $"{info.Reachable} of {OpwBranches.Count} branches\n"
                   + (OpwBranches.ShoulderBack(b) ? "shoulder back" : "shoulder front")
                   + (OpwBranches.ElbowDown(b) ? " / elbow down\n" : " / elbow up\n")
                   + (OpwBranches.WristFlipped(b) ? "wrist flipped" : "wrist not flipped");
        }

        // --- Zeichnen ---------------------------------------------------------

        private void Zeichnen()
        {
            int n = Path != null ? Path.Path.Count : 0;
            int strecke = 0;
            Camera kamera = Camera.main;

            int vor = -1;
            for (int i = 0; i < n && i < infos.Count; i++)
            {
                if (Path.Path[i] == null) continue;
                if (vor >= 0)
                    Linie(strecke++, Path.Path[vor].transform.position,
                            Path.Path[i].transform.position, infos[i], infos[i].Incoming,
                            Path.Path[i], kamera);
                vor = i;
            }

            if (Path != null && Path.LoopPath && schleife != OpwBranches.Segment.Unknown)
            {
                int erster = -1;
                for (int i = 0; i < n; i++) if (Path.Path[i] != null) { erster = i; break; }
                if (erster >= 0 && vor > erster)
                    Linie(strecke++, Path.Path[vor].transform.position,
                            Path.Path[erster].transform.position, infos[erster], schleife,
                            Path.Path[erster], kamera);
            }

            for (int i = strecke; i < linien.Count; i++)
            {
                linien[i].enabled = false;
                streckenSchilder[i].gameObject.SetActive(false);
            }
        }

        private void Linie(int k, Vector3 von, Vector3 nach, PointInfo info,
                             OpwBranches.Segment art, IkTarget ziel, Camera kamera)
        {
            while (linien.Count <= k) Neu();

            Color farbe;
            string text;
            if (!ClosedForm) { farbe = UnknownColor; text = ""; }
            else if (info.Reachable == 0) { farbe = UnreachableColor; text = "target not reachable"; }
            else if (art == OpwBranches.Segment.LinPossible) { farbe = LinColor; text = "LIN possible"; }
            else if (art == OpwBranches.Segment.PtpOnly)
            {
                farbe = PtpColor;
                text = ziel != null && ziel.InterpolationToTarget == IkTarget.InterpolationMode.Linear
                    ? "PTP only (LIN runs as PTP)"
                    : "PTP only";
            }
            else { farbe = UnknownColor; text = OpwBranches.Describe(art); }

            LineRenderer lr = linien[k];
            lr.enabled = true;
            lr.SetPosition(0, von);
            lr.SetPosition(1, nach);
            lr.startWidth = lr.endWidth = LineWidth;
            lr.sharedMaterial = MaterialFuer(farbe);

            TextMeshPro schild = streckenSchilder[k];
            schild.gameObject.SetActive(!string.IsNullOrEmpty(text));
            schild.text = text;
            schild.color = farbe;
            schild.transform.position = Vector3.Lerp(von, nach, 0.5f) + Vector3.up * 0.03f;
            if (kamera != null)
                schild.transform.rotation = Quaternion.LookRotation(
                    schild.transform.position - kamera.transform.position);
        }

        private void Neu()
        {
            var go = new GameObject("Bahnstrecke " + linien.Count);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 2;
            lr.startColor = lr.endColor = Color.white;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            linien.Add(lr);

            var sgo = new GameObject("Streckenschild " + streckenSchilder.Count);
            sgo.transform.SetParent(transform, false);
            TextMeshPro schild = sgo.AddComponent<TextMeshPro>();
            schild.fontSize = SegmentLabelSize;
            schild.alignment = TextAlignmentOptions.Bottom;
            schild.rectTransform.pivot = new Vector2(0.5f, 0f);
            schild.rectTransform.sizeDelta = new Vector2(2f, 0.05f);
            schild.enableWordWrapping = false;
            Shader oben = VisualMaterial.FindNamed(VisualMaterial.TextOverlayShaderName);
            if (oben != null && schild.fontSharedMaterial != null)
                schild.fontSharedMaterial = new Material(schild.fontSharedMaterial) { shader = oben };
            streckenSchilder.Add(schild);
        }

        /// <summary>
        /// Ein Material je Farbe: URP/Unlit liest keine Vertexfarben, also
        /// traegt das Material die Farbe (siehe FrameDrawer).
        /// </summary>
        private Material MaterialFuer(Color farbe)
        {
            if (materialien.TryGetValue(farbe, out Material m) && m != null) return m;
            m = VisualMaterial.Unlit(farbe);
            materialien[farbe] = m;
            return m;
        }
    }
}
