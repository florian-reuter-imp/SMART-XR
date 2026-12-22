using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Der Baustein ohne Play Mode: Aktivierung, Zustandsfolge, Inhalt,
    /// Eingabesperre. Im Edit Mode laeuft kein OnEnable, deshalb rufen die
    /// Tests <see cref="FeatureBlock.Refresh"/> selbst; die Ereignisse der
    /// Ansprueche kommen trotzdem.
    /// </summary>
    public class FeatureBlockTests
    {
        private static readonly ResourceKey A = new ResourceKey("test", "a");
        private static readonly ResourceKey B = new ResourceKey("test", "b");
        private readonly List<GameObject> weg = new List<GameObject>();

        [SetUp]
        public void Leeren() => ResourceArbiter.Reset();

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject g in weg) if (g != null) Object.DestroyImmediate(g);
            weg.Clear();
            ResourceArbiter.Reset();
        }

        private GameObject Neu(string name)
        {
            var g = new GameObject(name);
            weg.Add(g);
            return g;
        }

        private sealed class Zaehler : BlockContent
        {
            public readonly List<string> Log = new List<string>();
            public override void OnBlockActivated(FeatureBlock b) => Log.Add("an");
            public override void OnBlockDeactivated(FeatureBlock b) => Log.Add("aus");
            public override void OnResourceGranted(FeatureBlock b, ResourceKey k) => Log.Add("+" + k.Qualifier);
            public override void OnResourceRevoked(FeatureBlock b, ResourceKey k) => Log.Add("-" + k.Qualifier);
        }

        [Test]
        public void OhneAktivierungImmerAn()
        {
            FeatureBlock b = Neu("Baustein").AddComponent<FeatureBlock>();
            b.Refresh();
            Assert.AreEqual(BlockState.Active, b.State);
            Assert.IsNull(b.Activation);
            Assert.IsFalse(b.InputLocked);
        }

        [Test]
        public void AktivierungEntferntWirdImmerAn()
        {
            GameObject g = Neu("Baustein");
            ButtonActivation knopf = g.AddComponent<ButtonActivation>();
            FeatureBlock b = g.AddComponent<FeatureBlock>();
            b.Refresh();
            Assert.AreEqual(BlockState.Inactive, b.State, "Knopf aus: inaktiv.");

            knopf.TurnOn();
            b.Refresh();
            Assert.AreEqual(BlockState.Active, b.State);
            knopf.TurnOff();
            b.Refresh();
            Assert.AreEqual(BlockState.Inactive, b.State);

            Object.DestroyImmediate(knopf);
            b.Refresh();
            Assert.AreEqual(BlockState.Active, b.State, "Ohne Aktivierung gilt immer an.");
        }

        [Test]
        public void ZustandsfolgeInaktivWartendAktivEingeschraenkt()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            var fremd = new NamedOwner("Other");
            Claim haelt = ResourceArbiter.Request(fremd, A, priority: 5);
            Assert.IsTrue(haelt.IsGranted);

            GameObject g = Neu("Baustein");
            ButtonActivation knopf = g.AddComponent<ButtonActivation>();
            FeatureBlock b = g.AddComponent<FeatureBlock>();
            Zaehler inhalt = Neu("Inhalt").AddComponent<Zaehler>();
            inhalt.transform.SetParent(g.transform);
            b.Needs.Add(ResourceRequest.Required(A));
            b.Needs.Add(ResourceRequest.OptionalOf(B));
            var folge = new List<BlockState>();
            b.StateChanged += (x, alt) => folge.Add(x.State);

            b.Refresh();
            Assert.AreEqual(BlockState.Inactive, b.State);

            knopf.TurnOn();
            b.Refresh();
            Assert.AreEqual(BlockState.Waiting, b.State);
            StringAssert.Contains("in use by Other", b.BusyText);
            Assert.IsTrue(b.InputLocked, "Wartend ist die Eingabe gesperrt.");

            haelt.Release();
            Assert.AreEqual(BlockState.Active, b.State, "Nach der Freigabe bekommt der Baustein A.");
            Assert.IsTrue(b.Holds(A) && b.Holds(B));

            ResourceArbiter.Request(fremd, B, priority: 5);
            Assert.AreEqual(BlockState.Degraded, b.State, "B entzogen: eingeschraenkt.");

            knopf.TurnOff();
            b.Refresh();
            Assert.AreEqual(BlockState.Inactive, b.State);
            Assert.IsFalse(ResourceArbiter.Holds(b, A), "Inaktiv haelt nichts.");

            CollectionAssert.AreEqual(new[]
            {
                BlockState.Waiting, BlockState.Active, BlockState.Degraded, BlockState.Inactive
            }, folge);
            CollectionAssert.AreEqual(new[] { "+b", "+a", "an", "-b", "aus", "-a" }, inhalt.Log,
                                      string.Join(" ", inhalt.Log));
        }

        [Test]
        public void TakeOverHoltDenAnspruch()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            var fremd = new NamedOwner("Other");
            ResourceArbiter.Request(fremd, A, priority: 3);
            FeatureBlock b = Neu("Baustein").AddComponent<FeatureBlock>();
            b.Needs.Add(ResourceRequest.Required(A));
            b.Refresh();
            Assert.AreEqual(BlockState.Waiting, b.State);
            b.TakeOver();
            Assert.AreEqual(BlockState.Active, b.State);
            Assert.AreSame(b, ResourceArbiter.OwnerOf(A));
        }

        [Test]
        public void InaktivSperrtColliderUndCanvas()
        {
            GameObject g = Neu("Baustein");
            ButtonActivation knopf = g.AddComponent<ButtonActivation>();
            FeatureBlock b = g.AddComponent<FeatureBlock>();

            var griff = new GameObject("Griff", typeof(BoxCollider));
            griff.transform.SetParent(g.transform);
            var ausnahme = new GameObject("Ausnahme", typeof(SphereCollider), typeof(BlockInputExempt));
            ausnahme.transform.SetParent(g.transform);
            var tafel = new GameObject("Tafel", typeof(Canvas));
            tafel.transform.SetParent(g.transform);
            var koerper = new GameObject("Koerper", typeof(Rigidbody), typeof(BoxCollider));
            koerper.transform.SetParent(g.transform);
            koerper.GetComponent<Rigidbody>().isKinematic = false;

            // Ein verschachtelter Baustein sperrt selbst.
            GameObject innen = new GameObject("Innen", typeof(BoxCollider));
            innen.transform.SetParent(g.transform);
            FeatureBlock b2 = innen.AddComponent<FeatureBlock>();

            b.Refresh();
            b2.Refresh();
            Assert.AreEqual(BlockState.Inactive, b.State);
            Assert.IsFalse(griff.GetComponent<Collider>().enabled, "Griff gesperrt.");
            Assert.IsTrue(ausnahme.GetComponent<Collider>().enabled, "Ausnahme bleibt.");
            Assert.IsTrue(koerper.GetComponent<Collider>().enabled, "Physikkoerper bleibt.");
            Assert.IsTrue(innen.GetComponent<Collider>().enabled, "Verschachtelter Baustein ist aktiv.");
            CanvasGroup gruppe = tafel.GetComponent<CanvasGroup>();
            Assert.IsNotNull(gruppe);
            Assert.IsFalse(gruppe.interactable);
            Assert.IsFalse(gruppe.blocksRaycasts);

            knopf.TurnOn();
            b.Refresh();
            Assert.IsTrue(griff.GetComponent<Collider>().enabled, "Aktiv: Griff wieder an.");
            Assert.IsTrue(gruppe.interactable && gruppe.blocksRaycasts);
        }

        [Test]
        public void ZoneMisstKastenUndKugel()
        {
            GameObject g = Neu("Zone");
            var kasten = g.AddComponent<BoxCollider>();
            kasten.size = new Vector3(2f, 1f, 2f);
            kasten.isTrigger = true;
            ZoneActivation z = g.AddComponent<ZoneActivation>();
            z.Zone = kasten;
            Assert.IsTrue(z.Contains(new Vector3(0.9f, 5f, -0.9f)), "Hoehe zaehlt nicht.");
            Assert.IsFalse(z.Contains(new Vector3(1.1f, 0f, 0f)));
            z.IgnoreHeight = false;
            Assert.IsFalse(z.Contains(new Vector3(0f, 5f, 0f)));
        }
    }
}
