using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Ros.LiveTests
{
    /// <summary>
    /// Der Stand "Behavior trees" faehrt in Unity den SO-101, ohne ROS.
    ///
    /// Liegt in dieser Assembly, weil sie die Schau schon kennt; anders als
    /// <see cref="RosStaendeLiveTests"/> braucht er keinen Container und
    /// laeuft in jedem Durchgang.
    /// </summary>
    public class BehaviorTreeStandSo101Tests
    {
        private GameObject schau;
        private GameObject betrachter;

        // Grenzen aus so101_base.xacro, Gelenk 1 bis 5.
        private static readonly float[] Unten = { -1.91986f, -1.74533f, -1.74533f, -1.65806f, -2.79253f };
        private static readonly float[] Oben = { 1.91986f, 1.74533f, 1.5708f, 1.65806f, 2.79253f };

        [TearDown]
        public void Aufraeumen()
        {
            if (schau != null) Object.Destroy(schau);
            if (betrachter != null) Object.Destroy(betrachter);
        }

        [UnityTest]
        public IEnumerator UnityLaufFaehrtDenSo101()
        {
            LogAssert.ignoreFailingMessages = true;
            yield return ShowcaseRobots.Load();
            if (ShowcaseRobots.Template("SO101Articulation") == null)
                Assert.Ignore("SO101Articulation not included.");

            betrachter = new GameObject("Betrachter", typeof(Camera));
            betrachter.tag = "MainCamera";
            schau = new GameObject("SMART-XR Schau");
            var fs = schau.AddComponent<FeatureShowcase>();
            yield return null;

            ShowcaseStation stand = null;
            foreach (ShowcaseStation s in fs.Stations)
                if (s.Title == "Behavior trees") stand = s;
            Assert.IsNotNull(stand);

            // Ein SO-101 auf der Buehne, kein KR 10.
            int so101 = 0, kr10 = 0;
            foreach (Transform t in stand.Stage.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("SO101")) so101++;
                if (t.name.StartsWith("kr10")) kr10++;
            }
            Assert.Greater(so101, 0, "No SO-101 on the Behavior trees stand.");
            Assert.AreEqual(0, kr10, "The KR 10 is still on the stand.");

            betrachter.transform.position = stand.Root.position;
            var vorher = Gelenke(stand);
            float bis = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < bis) yield return null;
            var nachher = Gelenke(stand);

            float max = 0f;
            for (int i = 0; i < vorher.Count && i < nachher.Count; i++)
                max = Mathf.Max(max, Mathf.Abs(nachher[i] - vorher[i]));
            Debug.Log($"[BT SO-101] Unity-Lauf: groesste Gelenkaenderung {max:F3} rad; {stand.ReadoutText}");
            Assert.Greater(max, 0.1f, "The local runner does not move the SO-101.");
        }

        [Test]
        public void BaumFaehrtFuenfGelenkeInDenGrenzen()
        {
            var typ = System.Type.GetType(
                "SmartXR.BehaviorTrees.Showcase.BehaviorTreeStation, SmartXR.BehaviorTrees.Showcase");
            if (typ == null) Assert.Ignore("Behavior tree showcase assembly not compiled.");

            // Ueber das XML, damit dieser Test das Modul nicht referenzieren muss.
            object unity = typ.GetMethod("BuildTree").Invoke(null, new object[] { false });
            object ros = typ.GetMethod("BuildTree").Invoke(null, new object[] { true });
            string xmlUnity = (string)unity.GetType().GetMethod("ToXml").Invoke(unity, new object[] { false });
            string xmlRos = (string)ros.GetType().GetMethod("ToXml").Invoke(ros, new object[] { false });
            Assert.AreEqual(xmlRos, xmlUnity, "Unity and ROS run the same tree.");

            int bewegungen = 0;
            foreach (System.Text.RegularExpressions.Match m in
                     System.Text.RegularExpressions.Regex.Matches(xmlUnity, "joints=\"([^\"]+)\""))
            {
                bewegungen++;
                string[] teile = m.Groups[1].Value.Split(';');
                Assert.AreEqual(5, teile.Length, m.Value);
                for (int i = 0; i < 5; i++)
                {
                    float q = float.Parse(teile[i], CultureInfo.InvariantCulture);
                    Assert.That(q, Is.InRange(Unten[i], Oben[i]), $"{m.Value}, joint {i + 1}");
                }
            }
            Assert.AreEqual(3, bewegungen);
        }

        private static List<float> Gelenke(ShowcaseStation stand)
        {
            var q = new List<float>();
            foreach (ArticulationBody b in stand.Stage.GetComponentsInChildren<ArticulationBody>(true))
                if (b.jointType == ArticulationJointType.RevoluteJoint && b.dofCount > 0)
                    q.Add(b.jointPosition[0]);
            return q;
        }
    }
}
