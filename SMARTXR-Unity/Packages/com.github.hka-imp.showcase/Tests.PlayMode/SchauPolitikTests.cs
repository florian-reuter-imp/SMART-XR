using System.Collections;
using NUnit.Framework;
using SmartXR.Blocks;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Die Politik der Schau ohne Container: Der wache Stand bekommt den Arm,
    /// der schlafende nichts, und ein Wechsel entzieht dem vorigen. Mit einer
    /// Ersatz-Uebergabe, die mitschreibt, statt eines ROS-Dienstes.
    /// </summary>
    public class SchauPolitikTests
    {
        private static readonly ResourceKey Arm = ResourceKey.RosArm("127.0.0.1:10000", "");
        private GameObject wurzel;
        private ShowcaseStation elf;
        private ShowcaseStation vierzehn;

        private sealed class Mitschrift : IResourceHandover
        {
            public readonly System.Collections.Generic.List<string> Log = new System.Collections.Generic.List<string>();
            public float TimeoutSeconds => 2f;
            public void Release(IResourceOwner from, System.Action done) { Log.Add("release " + from.DisplayName); done(); }
            public void Acquire(IResourceOwner to, System.Action ready) { Log.Add("acquire " + to.DisplayName); ready(); }
        }

        [SetUp]
        public void Aufbauen()
        {
            ResourceArbiter.Reset();
            wurzel = new GameObject("Schau");
            elf = new ShowcaseStation(wurzel.transform, 11, "ROS interface", "");
            vierzehn = new ShowcaseStation(wurzel.transform, 14, "Behavior trees", "");
            elf.Sleep();
            vierzehn.Sleep();
            ResourceArbiter.Policy = new ShowcasePolicy(s => s == elf || s == vierzehn);
        }

        [TearDown]
        public void Abbauen()
        {
            Object.Destroy(wurzel);
            ResourceArbiter.Reset();
        }

        // Wie FeatureShowcase.Update beim Wechsel.
        private static void Wechsel(ShowcaseStation von, ShowcaseStation nach)
        {
            if (von != null)
            {
                von.Sleep();
                ResourceArbiter.ReleaseAll(von);
            }
            if (nach != null) nach.Wake();
            ResourceArbiter.Reevaluate();
        }

        [Test]
        public void SchlafenderStandBekommtNichts()
        {
            Claim c = ResourceArbiter.Request(vierzehn, Arm);
            Assert.AreEqual(ClaimState.Pending, c.State);
            vierzehn.Wake();
            ResourceArbiter.Reevaluate();
            Assert.IsTrue(c.IsGranted, "Awake: granted.");
            vierzehn.Sleep();
            ResourceArbiter.Reevaluate();
            Assert.AreEqual(ClaimState.Revoked, c.State, "Asleep: revoked even without ReleaseAll.");
        }

        [Test]
        public void WechselVierzehnNachElfUndZurueck()
        {
            var u = new Mitschrift();
            ResourceArbiter.RegisterHandover(Arm, u);

            Wechsel(null, vierzehn);
            Claim c14 = ResourceArbiter.Request(vierzehn, Arm);
            Assert.IsTrue(c14.IsGranted);

            Wechsel(vierzehn, elf);
            Claim c11 = ResourceArbiter.Request(elf, Arm);
            Assert.AreEqual(ClaimState.Released, c14.State, "14 lost the arm when it went to sleep.");
            Assert.IsTrue(c11.IsGranted);
            Assert.AreSame(elf, ResourceArbiter.OwnerOf(Arm));

            Wechsel(elf, vierzehn);
            c14 = ResourceArbiter.Request(vierzehn, Arm);
            Assert.AreEqual(ClaimState.Released, c11.State);
            Assert.IsTrue(c14.IsGranted);

            CollectionAssert.AreEqual(new[]
            {
                "acquire Behavior trees", "release Behavior trees",
                "acquire ROS interface", "release ROS interface",
                "acquire Behavior trees",
            }, u.Log);
        }

        [Test]
        public void WacherStandVerdraengtFremdenBesitzer()
        {
            var fremd = new NamedOwner("Course panel");
            Claim cf = ResourceArbiter.Request(fremd, Arm);
            Assert.IsTrue(cf.IsGranted, "Outside the stations: last claim wins.");

            elf.Wake();
            Claim c11 = ResourceArbiter.Request(elf, Arm);
            Assert.IsTrue(c11.IsGranted, "The awake station gets everything.");
            Assert.AreEqual(ClaimState.Revoked, cf.State);

            // Gleiche Prioritaet: der fremde kommt nicht zurueck.
            ResourceArbiter.Touch(fremd);
            Assert.IsTrue(c11.IsGranted);

            // Hoehere Prioritaet schon, und "Take over" holt ihn wieder.
            cf = ResourceArbiter.TakeOver(fremd, Arm);
            Assert.IsTrue(cf.IsGranted);
            Assert.AreEqual(ClaimState.Revoked, c11.State);
            c11 = ResourceArbiter.TakeOver(elf, Arm);
            Assert.IsTrue(c11.IsGranted);
        }

        [UnityTest]
        public IEnumerator BelegtFeldMitKnopf()
        {
            elf.Wake();
            Assert.AreEqual("", elf.BusyText);
            bool gedrueckt = false;
            elf.ShowBusy("ROS arm in use by Course panel.", () => gedrueckt = true);
            yield return null;
            Assert.AreEqual("ROS arm in use by Course panel.", elf.BusyText);
            Assert.NotNull(elf.TakeOverButton);
            Assert.IsTrue(elf.TakeOverButton.gameObject.activeInHierarchy);
            elf.TakeOverButton.onClick.Invoke();
            Assert.IsTrue(gedrueckt);
            elf.ShowBusy("", null);
            Assert.AreEqual("", elf.BusyText);
        }
    }
}
