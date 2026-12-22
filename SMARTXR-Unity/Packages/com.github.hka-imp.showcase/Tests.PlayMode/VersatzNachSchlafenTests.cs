using System.Collections;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Laeuft das Modell aus dem Tritt, wenn sein Stand einmal geschlafen hat?
    ///
    /// WARUM DIESER TEST UEBERHAUPT ENTSTANDEN IST
    /// ------------------------------------------
    /// Nach dem ersten Versuch war es nicht behoben: Entfernen und wieder
    /// Annaehern brachte Skelett und Roboter weiterhin auseinander.
    ///
    /// Zu Recht beanstandet. Eine Ursache war vermutet -- <c>Sleep</c>
    /// schaltet die Buehne ab, Unity baut die Articulation neu auf -- und die
    /// Abhilfe gleich eingebaut, ohne sie je auslaufen zu lassen. Das ist
    /// geraten und nicht gemessen, und ein zweiter Versuch derselben Art
    /// waere wieder geraten.
    ///
    /// Dieser Test geht den Weg, den ein Betrachter geht: Stand wecken, fahren,
    /// schlafen legen, wieder wecken, fahren. Und er sagt nicht nur, <b>ob</b>
    /// es auseinanderlaeuft, sondern <b>wie weit</b> und <b>wo</b>.
    /// </summary>
    public class VersatzNachSchlafenTests
    {
        private const string Sechsachser = "kr10r1100sixx";
        private const float Schranke = 0.001f;

        private GameObject wurzel;

        [TearDown]
        public void Aufraeumen()
        {
            if (wurzel != null) Object.Destroy(wurzel);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator ModellBleibtNachSchlafenBeimSkelett()
        {
            OpwDerivation d = ShowcaseRobots.DeriveParameters(Sechsachser);
            if (d == null || !d.Usable)
            {
                Assert.Ignore($"Ohne brauchbare Ableitung aus '{Sechsachser}' "
                              + "gibt es nichts zu vergleichen.");
                yield break;
            }

            ShowcaseChain.RobotFrame = d.Base;
            ShowcaseChain.SolverBase = d.Base;
            ShowcaseChain.ToolFrame = d.Tool;

            // Ein Stand wie in der Schau, verschoben und verdreht: Ein Fehler
            // im Rahmen faellt im Ursprung nicht auf.
            wurzel = new GameObject("Schauwurzel");
            wurzel.transform.position = new Vector3(2f, 0f, -3f);
            wurzel.transform.rotation = Quaternion.Euler(0f, 54f, 0f);

            var stand = new ShowcaseStation(wurzel.transform, 0, "Prueffeld",
                                            "Nur zum Messen.");

            SerialChain kette = OpwChain.Build(d.Parameters);
            var skelett = new ShowcaseChain(stand.Stage, kette, Color.white);
            ShowcaseModel modell = ShowcaseModel.Place(stand.Stage, Sechsachser);
            Assert.IsNotNull(modell, "Modell liess sich nicht aufstellen.");

            // Genau die Verdrahtung, die die Schau anlegt.
            stand.OnWake(modell.Follow);

            var q = new[] { 0.4f, -0.6f, 0.5f, 0.3f, -0.7f, 0.2f };
            var bericht = new StringBuilder();

            // --- erster Durchgang: wach ------------------------------------
            stand.Wake();
            Messen(skelett, modell, q, bericht, "gleich nach dem Wecken");
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            float vorher = Messen(skelett, modell, q, bericht, "eingeschwungen");

            // --- schlafen legen -------------------------------------------
            stand.Sleep();
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();

            // --- und wieder wecken ----------------------------------------
            stand.Wake();
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            float nachher = Messen(skelett, modell, q, bericht, "nach dem Aufwachen");

            // Und noch einmal, weil ein Fehler, der sich mit jedem Zyklus
            // aufsummiert, ein anderer ist als einer, der einmal auftritt.
            for (int runde = 2; runde <= 3; runde++)
            {
                stand.Sleep();
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                stand.Wake();
                for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
                nachher = Messen(skelett, modell, q, bericht,
                                 $"nach Zyklus {runde}");
            }

            Debug.Log("[Versatz] " + bericht);

            Assert.LessOrEqual(nachher, Schranke,
                $"Nach dem Schlafen liegen Modell und Skelett {nachher * 1000f:F1} mm "
                + $"auseinander (vorher {vorher * 1000f:F1} mm).\n" + bericht);
        }

        /// <summary>
        /// Treibt beide mit demselben Winkelsatz und schreibt auf, wo sie
        /// stehen. Verglichen wird der Werkzeugpunkt und zusaetzlich die Lage
        /// der Modellwurzel: Verschiebt sich die Wurzel, ist es der
        /// Physikmotor; bleibt sie und wandert nur das Werkzeug, sind es die
        /// Gelenke.
        /// </summary>
        private static float Messen(ShowcaseChain skelett, ShowcaseModel modell,
                                    float[] q, StringBuilder bericht, string wann)
        {
            skelett.SetRadians(q);
            modell.Set(q);

            Vector3 tcpS = skelett.Tcp.position;
            Vector3 tcpM = modell.ToolPoint;
            float abstand = Vector3.Distance(tcpS, tcpM);

            bericht.AppendLine(
                $"  {wann,-22} Werkzeug Skelett {tcpS}  Modell {tcpM}  "
                + $"Abstand {abstand * 1000f:F2} mm   "
                + $"Wurzel {modell.RootPose.position}");

            for (int i = 0; i < modell.JointCount && i < q.Length; i++)
            {
                SmartXR.Kinematics.Drives.IJointActuator a = modell.Actuator(i);
                if (a == null) continue;
                bericht.AppendLine(
                    $"      Achse {i + 1}: befohlen {q[i]:F4}, gelesen {a.Position:F4} rad, "
                    + $"Abweichung {(a.Position - q[i]) * Mathf.Rad2Deg:F3} Grad");
            }
            return abstand;
        }
    }
}
