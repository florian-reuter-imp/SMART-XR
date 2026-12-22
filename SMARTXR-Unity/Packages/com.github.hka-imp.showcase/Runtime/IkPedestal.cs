using System;
using System.Reflection;
using SmartXR.Blocks;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Showcase
{
    /// <summary>
    /// Das IK-Podest als Baustein: ein Sechsachser auf einem Podest, ein
    /// greifbares Ziel, und der Arm folgt ihm live ueber die geschlossene
    /// Rueckwaertsrechnung (OPW). Laeuft ohne Schau, in jeder Szene, als
    /// Prefab (<c>IkPedestal.prefab</c>, gebaut von
    /// <c>SmartXR.Showcase.Editor.ShowcasePrefabs.BuildIkPedestal</c>).
    ///
    /// WAS AUS STAND 1 KOMMT
    /// ---------------------
    /// Dieselbe Kette (KR 10, aus dem Modell abgeleitet, sonst die Masse der
    /// Schau), dieselben Gelenkgrenzen, dieselbe Wahl der Loesung: innerhalb
    /// der Grenzen, unter denen die naechste zur vorigen, und ausserhalb des
    /// Erreichbaren die naechste Haltung des numerischen Loesers. Was fehlt,
    /// ist die Vorfuehrbahn, die Schrittanzeige und die Tafel; das bleibt
    /// Stand 1 der Schau, der (noch) nicht auf dieses Podest umgestellt ist.
    ///
    /// DUENN IM PREFAB
    /// ---------------
    /// Das Prefab traegt nur Wurzel, <see cref="FeatureBlock"/> und diese
    /// Komponente. Skelett, Ziel, Podest und Griff entstehen in
    /// <see cref="Start"/>; das Robotermodell wird zur Laufzeit geladen
    /// (<see cref="ShowcaseModel.Place"/>), wenn es beiliegt, und sonst
    /// bleibt das Skelett allein. So enthaelt das Prefab keine Verweise, die
    /// beim Verschieben brechen.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("SMART-XR/Showcase/IK pedestal")]
    public sealed class IkPedestal : BlockContent
    {
        [Tooltip("Load the robot model at runtime if it is there. The skeleton is shown either way.")]
        public bool ShowModel = true;

        [Tooltip("Height of the robot base above the floor, in metres.")]
        public float BaseHeight = ShowcaseStation.ContentHeight;

        [Tooltip("Make the target grabbable with the XR Interaction Toolkit, if it is in the project.")]
        public bool Grabbable = true;

        /// <summary>Wo der Fuss des Roboters steht; Ursprung auf <see cref="BaseHeight"/>.</summary>
        public Transform Stage { get; private set; }

        /// <summary>Das Ziel, dem der Arm folgt. Greifbar, wenn XRI da ist.</summary>
        public Transform Target { get; private set; }

        /// <summary>Das gezeichnete Skelett.</summary>
        public ShowcaseChain Arm { get; private set; }

        /// <summary>Das Modell, oder null ohne Modell.</summary>
        public ShowcaseModel Model { get; private set; }

        /// <summary>Abstand Ziel zu Werkzeugpunkt nach dem letzten Folgen, in Metern.</summary>
        public float LastError { get; private set; } = float.PositiveInfinity;

        /// <summary>Ob die letzte Haltung eine exakte Loesung innerhalb der Grenzen war.</summary>
        public bool LastExact { get; private set; }

        /// <summary>Wie oft der Arm dem Ziel gefolgt ist. Fuer Tests.</summary>
        public int FollowCount { get; private set; }

        /// <summary>Ob <see cref="Start"/> schon gebaut hat.</summary>
        public bool Built => Arm != null;

        private SerialChain kette;
        private OpwRobot opw;
        private IRobotKinematics roboter;
        private readonly IkSolution[] loesungen = new IkSolution[8];
        private float[] letzteQ;
        private bool letzteGueltig;
        private NumericIkSolver naeherungsLoeser;
        private float[] naeherung;
        private PoseGlyph flanschGeist;

        private void Start() => Build();

        /// <summary>Baut Kette, Skelett, Ziel und Podest. Mehrfach aufrufbar, baut nur einmal.</summary>
        public void Build()
        {
            if (Built) return;

            OpwParameters kennwerte = FeatureShowcase.KennwerteAusDemModell();
            kette = OpwChain.Build(kennwerte);
            for (int i = 0; i < kette.Dof; i++)
            {
                ChainJoint j = kette.Joints[i];
                j.Lower = FeatureShowcase.Kr10UntereGrenzen[i];
                j.Upper = FeatureShowcase.Kr10ObereGrenzen[i];
                kette.Joints[i] = j;
            }
            opw = new OpwRobot(kennwerte);
            roboter = new FeatureShowcase.RahmenKinematik(opw);
            letzteQ = new float[kette.Dof];
            naeherung = new float[kette.Dof];
            naeherungsLoeser = new NumericIkSolver { MaxIterations = 40, LocalRestarts = 1, Restarts = 0 };

            Boden();

            Stage = new GameObject("Buehne").transform;
            Stage.SetParent(transform, false);
            Stage.localPosition = new Vector3(0f, BaseHeight, 0f);

            Arm = new ShowcaseChain(Stage, kette, new Color(0.45f, 0.95f, 0.62f));
            if (ShowModel) Model = ShowcaseModel.Place(Stage, FeatureShowcase.Sechsachser);

            Arm.SetRadians(new float[kette.Dof]);
            Vector3 anfahrt = PoseGlyph.ApproachFrom(Arm.ModelTcp,
                Arm.JointFrame[Mathf.Max(0, kette.Dof - 2)].position);
            Target = new GameObject("Ziel").transform;
            Target.SetParent(Stage, false);
            PoseGlyph.Create(Target, PoseGlyph.GlyphStyle.Solid, 0.16f, anfahrt,
                             grabCollider: true, ballColor: new Color(1f, 0.78f, 0.25f),
                             ballDiameter: 0.09f);
            flanschGeist = PoseGlyph.Create(Stage, PoseGlyph.GlyphStyle.Ghost, 0.16f, anfahrt,
                                            name: "Flansch-Geist");
            ResetTarget();
            if (Grabbable) Greifbar(Target.gameObject);
            Follow();
        }

        /// <summary>Setzt das Ziel auf eine bequem erreichbare Pose vor dem Roboter.</summary>
        public void ResetTarget()
        {
            if (Target == null) return;
            var ort = new Vector3(0.72f, 0.55f, 0f);
            Vector3 blick = Vector3.Slerp(Vector3.right, Vector3.down, 0.6f).normalized;
            Target.SetPositionAndRotation(Stage.TransformPoint(ort),
                                          Stage.rotation * Quaternion.LookRotation(blick, Vector3.up));
        }

        public override void OnBlockActivated(FeatureBlock block)
        {
            // Wie an jedem Stand: Nach einer Pause der Articulation das Modell
            // auf das Skelett ziehen.
            if (Model != null) Model.Follow();
        }

        private void Update()
        {
            if (!Built) return;
            FeatureBlock b = Block;
            if (b != null && !b.IsActive) return;
            Follow();
        }

        /// <summary>Der Arm folgt dem Ziel, einmal. Ruft das Update je Bild.</summary>
        public void Follow()
        {
            if (!Built) return;
            FollowCount++;

            // Die Pose aus der Weltlage relativ zur Buehne, nicht aus der
            // lokalen Lage: XRGrabInteractable haengt das Gegriffene aus.
            var poseUnity = new Pose(Stage.InverseTransformPoint(Target.position),
                                     Quaternion.Inverse(Stage.rotation) * Target.rotation);
            Pose poseRoboter = ShowcaseChain.UnityPoseToRobot(poseUnity);
            Pose zielWelt = SerialChain.Compose(Arm.Base, poseRoboter.position, poseRoboter.rotation);

            int treffer = roboter.SolveAll(poseUnity, loesungen);
            int gewaehlt = -1;
            float beste = float.MaxValue;
            for (int i = 0; i < treffer; i++)
            {
                if (!loesungen[i].Reachable) continue;
                if (!FeatureShowcase.AufGrenzenBringen(loesungen[i].Joints)) continue;
                float weg = letzteGueltig ? FeatureShowcase.Gelenkweg(letzteQ, loesungen[i].Joints) : 0f;
                if (weg < beste) { beste = weg; gewaehlt = i; }
            }

            if (gewaehlt >= 0)
            {
                float[] q = loesungen[gewaehlt].Joints;
                for (int i = 0; i < letzteQ.Length && i < q.Length; i++) letzteQ[i] = q[i];
                letzteGueltig = true;
                LastExact = true;
            }
            else
            {
                // Live folgen, auch ohne exakte Loesung: die naechste Haltung
                // innerhalb der Grenzen, ausgehend von der letzten.
                naeherungsLoeser.Solve(kette, Arm.Base, zielWelt, letzteQ, naeherung);
                for (int i = 0; i < letzteQ.Length && i < naeherung.Length; i++) letzteQ[i] = naeherung[i];
                letzteGueltig = true;
                LastExact = false;
            }

            Arm.SetRadians(letzteQ);
            if (Model != null) Model.Set(Arm.QRadians);
            Pose flansch = Arm.ModelTcp;
            flanschGeist.transform.SetPositionAndRotation(flansch.position, flansch.rotation);
            LastError = Vector3.Distance(zielWelt.position, Arm.Tcp.position);
        }

        private void Boden()
        {
            GameObject teller = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            teller.name = "Bodenmarke";
            Destroy(teller.GetComponent<Collider>());
            teller.transform.SetParent(transform, false);
            teller.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            teller.transform.localScale = new Vector3(1.6f, 0.01f, 1.6f);
            teller.GetComponent<MeshRenderer>().sharedMaterial =
                VisualMaterial.Unlit(new Color(0.18f, 0.2f, 0.25f, 1f));

            GameObject sockel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            sockel.name = "Roboterpodest";
            Destroy(sockel.GetComponent<Collider>());
            sockel.transform.SetParent(transform, false);
            sockel.transform.localPosition = new Vector3(0f, BaseHeight * 0.5f, 0f);
            sockel.transform.localScale = new Vector3(0.55f, BaseHeight * 0.5f, 0.55f);
            sockel.GetComponent<MeshRenderer>().sharedMaterial =
                VisualMaterial.Unlit(new Color(0.28f, 0.31f, 0.37f, 1f));
        }

        /// <summary>
        /// Haengt einen Griff der XR Interaction Toolkit an, ueber Reflexion:
        /// Dieses Paket referenziert XRI nicht (siehe ShowcaseStyle.XriType).
        /// Ohne XRI bleibt das Ziel ein Objekt, das man im Editor zieht.
        /// </summary>
        private static void Greifbar(GameObject ziel)
        {
            Type griffTyp = ShowcaseStyle.XriType(
                "UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable");
            if (griffTyp == null) return;

            // Erst der Koerper, dann der Griff: XRGrabInteractable legt sich
            // sonst einen Rigidbody mit Schwerkraft an.
            Rigidbody koerper = ziel.GetComponent<Rigidbody>();
            if (koerper == null) koerper = ziel.AddComponent<Rigidbody>();
            koerper.useGravity = false;
            koerper.isKinematic = true;

            Component g = ziel.GetComponent(griffTyp);
            if (g == null) g = ziel.AddComponent(griffTyp);
            Setzen(g, "movementType", "Instantaneous");
            Setzen(g, "throwOnDetach", false);
            Setzen(g, "useDynamicAttach", true);
            Setzen(g, "trackPosition", true);
            Setzen(g, "trackRotation", true);
        }

        private static void Setzen(Component c, string name, object wert)
        {
            PropertyInfo p = c.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (p == null || !p.CanWrite) return;
            try
            {
                if (p.PropertyType.IsEnum && wert is string s) wert = Enum.Parse(p.PropertyType, s);
                p.SetValue(c, wert);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[IkPedestal] Could not set {name}: {ex.Message}");
            }
        }
    }
}
