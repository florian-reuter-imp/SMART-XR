using System.Collections.Generic;
using SmartXR.Kinematics.Visuals;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartXR.Workspace
{
    /// <summary>
    /// Zeigt <see cref="WorkspaceShells"/> als Objekte: aeussere Schale gruen,
    /// Innenloch orange, beide durchscheinend mit Gitterlinien, dazu eine
    /// aufgeschnittene Fassung mit kraeftiger Schnittkante.
    ///
    /// WIE ES LESBAR BLEIBT
    /// --------------------
    /// Die Schalen schreiben keine Tiefe (VisualMaterial.Translucent) und
    /// koennen deshalb mit nichts Deckendem flimmern, weder mit dem Roboter
    /// noch mit Punkten, die genau auf ihnen liegen. Beide Seiten werden
    /// gezeichnet, man sieht also auch hinein.
    ///
    /// Aufgeschnitten bleibt die Haelfte mit z &gt;= 0 stehen (siehe
    /// <see cref="WorkspaceHullMesh.KeepsColumn"/>). Wer davor auf der
    /// -z-Seite steht, sieht in die Schalen hinein und auf die Kante in der
    /// Ebene z = 0, die Seitenansicht aus dem Datenblatt.
    ///
    /// Beide Fassungen werden einmal gebaut und nur umgeschaltet: Schalten
    /// kostet nichts, das Netz wird nie neu gerechnet.
    /// </summary>
    public sealed class WorkspaceShellView
    {
        public static readonly Color OuterColor = new Color(0.55f, 0.9f, 0.6f, 0.16f);
        public static readonly Color OuterLineColor = new Color(0.55f, 0.9f, 0.6f, 0.45f);
        public static readonly Color InnerColor = new Color(1f, 0.6f, 0.3f, 0.28f);
        public static readonly Color InnerLineColor = new Color(1f, 0.6f, 0.3f, 0.6f);
        public static readonly Color OuterEdgeColor = new Color(0.55f, 0.9f, 0.6f, 1f);
        public static readonly Color InnerEdgeColor = new Color(1f, 0.38f, 0.2f, 1f);

        /// <summary>Breite der Schnittkante in Metern.</summary>
        public const float EdgeWidth = 0.008f;

        public GameObject Root { get; private set; }
        public WorkspaceShells Shells { get; }

        private GameObject ganz;
        private GameObject geschnitten;
        private readonly List<Object> erzeugt = new List<Object>();

        private WorkspaceShellView(WorkspaceShells shells) => Shells = shells;

        /// <summary>
        /// Baut die Objekte unter <paramref name="parent"/>, im Rahmen des
        /// Kettenfusses. Sichtbar, ganz.
        /// </summary>
        public static WorkspaceShellView Create(WorkspaceShells shells, Transform parent)
        {
            if (shells == null) throw new System.ArgumentNullException(nameof(shells));
            var v = new WorkspaceShellView(shells);
            try
            {
                v.Aufbauen(parent);
            }
            catch
            {
                v.Dispose();
                throw;
            }
            v.Show(true, false);
            return v;
        }

        /// <summary>Blendet ein oder aus und waehlt ganz oder aufgeschnitten.</summary>
        public void Show(bool visible, bool cut)
        {
            if (Root == null) return;
            Root.SetActive(visible);
            if (ganz != null) ganz.SetActive(!cut);
            if (geschnitten != null) geschnitten.SetActive(cut);
        }

        /// <summary>Raeumt Objekte, Netze und Materialien weg.</summary>
        public void Dispose()
        {
            foreach (Object o in erzeugt)
                if (o != null) Object.Destroy(o);
            erzeugt.Clear();
            if (Root != null) Object.Destroy(Root);
            Root = null;
        }

        private void Aufbauen(Transform parent)
        {
            Root = new GameObject("Workspace shells");
            Root.transform.SetParent(parent, false);
            ganz = new GameObject("Whole");
            ganz.transform.SetParent(Root.transform, false);
            geschnitten = new GameObject("Cut open");
            geschnitten.transform.SetParent(Root.transform, false);

            Material aussenM = Merken(VisualMaterial.Translucent(OuterColor));
            Material aussenG = Merken(VisualMaterial.Translucent(OuterLineColor));
            Material innenM = Merken(VisualMaterial.Translucent(InnerColor));
            Material innenG = Merken(VisualMaterial.Translucent(InnerLineColor));
            Material aussenK = Merken(VisualMaterial.Unlit(OuterEdgeColor));
            Material innenK = Merken(VisualMaterial.Unlit(InnerEdgeColor));

            // Die Innenschale kommt in der Reihenfolge vor der aeusseren,
            // damit diese ueber sie gemischt wird.
            if (innenM != null) innenM.renderQueue = (int)RenderQueue.Transparent - 2;
            if (innenG != null) innenG.renderQueue = (int)RenderQueue.Transparent - 1;

            WorkspaceShells s = Shells;
            int m = s.Meridians, p = s.Parallels;
            Vector3 mitte = s.InnerCenter;

            // Gitterlinien hoechstens etwa 16 x 16, auch bei feinem Gitter:
            // Sonst wird aus der Form ein Filz.
            int spaltenSchritt = Mathf.Max(1, m / 16);
            int zeilenSchritt = Mathf.Max(1, p / 16);

            foreach (bool schnitt in new[] { false, true })
            {
                Transform ziel = schnitt ? geschnitten.transform : ganz.transform;

                Teil(ziel, "Outer shell",
                     WorkspaceHullMesh.BuildShell(s.Directions, s.Outer, m, p, true, false, schnitt),
                     aussenM);
                Teil(ziel, "Outer lines",
                     WorkspaceHullMesh.BuildWireframe(s.Directions, s.Outer, m, p, schnitt,
                                                      spaltenSchritt, null, zeilenSchritt),
                     aussenG);
                Teil(ziel, "Inner shell",
                     WorkspaceHullMesh.BuildShell(s.Directions, s.Inner, m, p, true, true, schnitt,
                                                  null, mitte),
                     innenM);
                Teil(ziel, "Inner lines",
                     WorkspaceHullMesh.BuildWireframe(s.Directions, s.Inner, m, p, schnitt,
                                                      spaltenSchritt, null, zeilenSchritt, mitte),
                     innenG);

                if (schnitt)
                {
                    Kante(ziel, "Section outer",
                          WorkspaceHullMesh.SectionPolylines(s.Directions, s.Outer, m, p, true, false),
                          aussenK);
                    Kante(ziel, "Section inner",
                          WorkspaceHullMesh.SectionPolylines(s.Directions, s.Inner, m, p, true, true,
                                                             mitte),
                          innenK);
                }
            }
        }

        private Material Merken(Material m)
        {
            if (m != null) erzeugt.Add(m);
            return m;
        }

        private void Teil(Transform eltern, string name, Mesh netz, Material m)
        {
            if (netz == null) return;
            erzeugt.Add(netz);

            // Ein leeres Netz braucht keinen Renderer.
            if (netz.GetIndexCount(0) == 0) return;

            var go = new GameObject(name);
            go.transform.SetParent(eltern, false);
            go.AddComponent<MeshFilter>().sharedMesh = netz;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static void Kante(Transform eltern, string name, List<Vector3[]> zuege, Material m)
        {
            if (m == null || zuege == null) return;
            for (int k = 0; k < zuege.Count; k++)
            {
                var linie = new GameObject($"{name} {k}").AddComponent<LineRenderer>();
                linie.transform.SetParent(eltern, false);
                linie.useWorldSpace = false;
                linie.positionCount = zuege[k].Length;
                linie.SetPositions(zuege[k]);
                linie.startWidth = EdgeWidth;
                linie.endWidth = EdgeWidth;
                linie.sharedMaterial = m;
                linie.startColor = Color.white;
                linie.endColor = Color.white;
                linie.shadowCastingMode = ShadowCastingMode.Off;
                linie.receiveShadows = false;
            }
        }
    }
}
