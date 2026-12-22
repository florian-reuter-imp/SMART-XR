using System.Collections.Generic;
using NUnit.Framework;
using SmartXR.Kinematics;
using SmartXR.Kinematics.Labels;
using UnityEngine;

namespace SmartXR.ForwardKinematics.Tests
{
    /// <summary>
    /// Belegt den Stand "URDF versus DH" am KR 10 R1100 sixx.
    ///
    /// WARUM DIESER TEST
    /// -----------------
    /// Befund aus der Brille vom 24.11.: *"urdf und dh flange weichen ab"*.
    /// Die Frage war, ob das ein Rechenfehler ist oder nur das Bild. Dieser
    /// Test rechnet den Flansch beider Beschreibungen ueber mehrere
    /// Stellungen und verlangt weniger als 1 mm und 0,1 Grad. Er zeigt
    /// ausserdem, dass der letzte DH-Rahmen <b>nicht</b> der Flansch ist:
    /// Dazwischen liegt eine feste Werkzeugtransformation von 80 mm, und
    /// die gehoert ins Bild, sonst sieht man zwei verschiedene Rahmen.
    /// </summary>
    public class ConventionViewTests
    {
        private sealed class FakeState : MonoBehaviour, IKinematicState
        {
            public SerialChain TheChain;
            public float[] TheValues = new float[0];
            public Pose TheBasis = Pose.identity;

            public SerialChain Chain => TheChain;
            public float[] JointValues => TheValues;
            public Pose Base => TheBasis;
            public bool IsReady => true;
        }

        private const float H = 0.7071068f;

        private readonly List<GameObject> _angelegt = new List<GameObject>();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject go in _angelegt)
                if (go != null) Object.DestroyImmediate(go);
            _angelegt.Clear();
        }

        /// <summary>
        /// Die Kette des KR 10, wie der Controller sie aus dem Prefab liest
        /// (Unity-Rechnung). Werte wie in <c>RealFrameTests.Kr10</c>; der
        /// Werkzeugpunkt ist tool0, im URDF rpy 0 90 0 hinter dem Flansch,
        /// in Unity Rx(90). Achse 1 zeigt real nach unten (0 0 -1), daher
        /// d1 = -400 mm.
        /// </summary>
        private static SerialChain Kr10()
        {
            ChainJoint G(string name, Vector3 lage, Quaternion anker) => new ChainJoint
            {
                Name = name, Kind = JointKind.Revolute,
                OriginPosition = lage, OriginRotation = Quaternion.identity,
                Axis = (anker * Vector3.right).normalized,
                Lower = -3f, Upper = 3f,
            };

            return new SerialChain
            {
                Joints = new[]
                {
                    G("joint_a1", new Vector3(0f, 0.4f, 0f), new Quaternion(0f, 0f, H, H)),
                    G("joint_a2", new Vector3(0f, 0f, 0.025f), Quaternion.identity),
                    G("joint_a3", new Vector3(0f, 0f, 0.56f), Quaternion.identity),
                    G("joint_a4", new Vector3(0f, 0.035f, 0f), new Quaternion(0f, -H, 0f, H)),
                    G("joint_a5", new Vector3(0f, 0f, 0.515f), Quaternion.identity),
                    G("joint_a6", new Vector3(0f, 0f, 0.08f), new Quaternion(0f, -H, 0f, H)),
                },
                TcpPosition = Vector3.zero,
                TcpRotation = new Quaternion(H, 0f, 0f, H),
            };
        }

        private (ConventionView ansicht, FakeState quelle) Aufbauen(Pose basis)
        {
            var go = new GameObject("Pruefstand Konventionen");
            _angelegt.Add(go);

            var quelle = go.AddComponent<FakeState>();
            quelle.TheChain = Kr10();
            quelle.TheValues = new float[6];
            quelle.TheBasis = basis;

            var feld = go.AddComponent<ForwardKinematicsField>();
            feld.Source = quelle;
            feld.Rebind();

            go.AddComponent<FrameDrawer>();
            var ansicht = go.AddComponent<ConventionView>();
            ansicht.Field = feld;
            ansicht.CreatePanel = false;
            return (ansicht, quelle);
        }

        private static readonly float[][] Stellungen =
        {
            new float[6],
            new[] { 0.3f, -0.4f, 0.7f, 0.2f, -0.6f, 1.1f },
            new[] { -1.2f, 0.5f, -0.9f, 2.0f, 0.8f, -1.5f },
            new[] { 0.9f, -1.1f, 0.4f, -2.2f, 1.3f, 0.6f },
            new[] { -0.4f, 0.2f, 1.4f, 0.0f, -1.4f, -2.7f },
        };

        [Test]
        public void UrdfUndDhLiefernDenselbenFlansch()
        {
            var basis = new Pose(new Vector3(1.5f, 0.2f, -3f), Quaternion.Euler(0f, 37f, 0f));
            var (ansicht, quelle) = Aufbauen(basis);

            foreach (float[] q in Stellungen)
            {
                quelle.TheValues = (float[])q.Clone();
                ansicht.Measure();

                Assert.IsTrue(ansicht.HasModel, "Der KR 10 muss geschlossen ableitbar sein. "
                                                + ansicht.Verdict);
                Assert.IsNotNull(ansicht.Dh, "Ohne DH-Tabelle gibt es nichts zu vergleichen.");
                Assert.Less(ansicht.FlangeDistance * 1000f, 1f,
                    $"Flanschabstand bei q = ({string.Join(", ", q)}).");
                Assert.Less(ansicht.FlangeAngle, 0.1f,
                    $"Flanschwinkel bei q = ({string.Join(", ", q)}).");
            }
        }

        [Test]
        public void DerLetzteDhRahmenIstNichtDerFlansch()
        {
            // Die Ursache des Befunds: Zwischen Rahmen DH 6 und dem
            // URDF-Flansch (tool0) liegt eine feste Transformation. Wer nur
            // DH 6 neben den Flansch stellt, sieht zwei Rahmen, die nicht
            // aufeinanderliegen, obwohl die Rechnung stimmt.
            var (ansicht, _) = Aufbauen(Pose.identity);
            ansicht.Measure();

            Assert.IsNotNull(ansicht.Dh);
            Pose werkzeug = ansicht.Dh.Tool;
            Assert.Greater(werkzeug.position.magnitude, 0.05f,
                "DH 6 sitzt im Handgelenk, der Flansch 80 mm dahinter.");
            Assert.Greater(Quaternion.Angle(werkzeug.rotation, Quaternion.identity), 45f,
                "Auch die Achsen liegen am Flansch anders als in DH 6.");

            // Und d1 ist negativ, wie auf der Tafel erklaert.
            Assert.Less(ansicht.Dh.Rows[0].D, 0f);
        }
    }
}
