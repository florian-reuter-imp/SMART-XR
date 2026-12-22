using System.Collections;
using NUnit.Framework;
using SmartXR.Blocks.Xri;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Der globale Eingabefilter am Interaction Manager: Ein Interactable unter
    /// einem inaktiven Baustein ist nicht waehlbar, ein gehaltenes wird beim
    /// Deaktivieren losgelassen, Interactables ohne Baustein bleiben
    /// unberuehrt, und eine beanspruchte Hand gilt nur fuer ihren Halter.
    /// Ohne Rig: ein Interaktor, der immer "Auswahl gedrueckt" meldet.
    /// </summary>
    public class EingabefilterTests
    {
        private sealed class Hand : XRBaseInteractor
        {
            public override bool isSelectActive => true;
        }

        private GameObject manager;
        private GameObject baustein;
        private GameObject handObjekt;
        private GameObject frei;
        private XRInteractionManager im;

        [SetUp]
        public void Anlegen()
        {
            ResourceArbiter.Reset();
            manager = new GameObject("Manager");
            im = manager.AddComponent<XRInteractionManager>();
            BlockInteractionFilter.Install();
        }

        [TearDown]
        public void Aufraeumen()
        {
            foreach (GameObject g in new[] { baustein, handObjekt, frei, manager })
                if (g != null) Object.Destroy(g);
            ResourceArbiter.Reset();
        }

        private Hand NeueHand(InteractorHandedness seite)
        {
            handObjekt = new GameObject("Hand " + seite);
            Hand h = handObjekt.AddComponent<Hand>();
            h.handedness = seite;
            h.interactionManager = im;
            return h;
        }

        private XRGrabInteractable Griff(Transform eltern, string name)
        {
            var g = new GameObject(name, typeof(SphereCollider));
            if (eltern != null) g.transform.SetParent(eltern, false);
            var rb = g.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var grab = g.AddComponent<XRGrabInteractable>();
            grab.interactionManager = im;
            return grab;
        }

        [UnityTest]
        public IEnumerator FilterHaengtAmManager()
        {
            yield return null;
            Assert.IsTrue(BlockInteractionFilter.IsInstalled(im));
            var liste = new System.Collections.Generic.List<UnityEngine.XR.Interaction.Toolkit.Filtering.IXRSelectFilter>();
            im.selectFilters.GetAll(liste);
            CollectionAssert.Contains(liste, BlockInteractionFilter.Instance);
            Assert.AreEqual(0, BlockInteractionFilter.Install(), "Kein zweites Mal.");
        }

        [UnityTest]
        public IEnumerator InaktivNichtWaehlbarGehaltenesWirdLosgelassen()
        {
            baustein = new GameObject("Baustein");
            ButtonActivation knopf = baustein.AddComponent<ButtonActivation>();
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            XRGrabInteractable griff = Griff(baustein.transform, "Griff");
            Hand hand = NeueHand(InteractorHandedness.Right);
            yield return null;

            Assert.AreEqual(BlockState.Inactive, b.State);
            Assert.IsFalse(BlockInteractionFilter.Allowed(hand, griff));
            Assert.IsFalse(im.IsSelectPossible(hand, griff), "Inaktiver Baustein: nicht waehlbar.");
            Assert.IsFalse(im.IsHoverPossible(hand, griff), "Auch kein Hover.");

            knopf.TurnOn();
            Assert.IsTrue(BlockInteractionFilter.Allowed(hand, griff));
            im.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)griff);
            yield return null;
            yield return null;
            Assert.IsTrue(griff.isSelected, "Aktiv: gehalten.");

            knopf.TurnOff();
            yield return null;
            yield return null;
            Assert.IsFalse(griff.isSelected, "Deaktiviert: losgelassen.");
        }

        [UnityTest]
        public IEnumerator OhneBausteinUnberuehrt()
        {
            XRGrabInteractable griff = Griff(null, "Frei");
            frei = griff.gameObject;
            Hand hand = NeueHand(InteractorHandedness.Left);
            yield return null;
            Assert.IsTrue(BlockInteractionFilter.Allowed(hand, griff));

            // Auch unter einem inaktiven Baustein, aber ausgenommen.
            baustein = new GameObject("Baustein");
            baustein.AddComponent<ButtonActivation>();
            baustein.AddComponent<FeatureBlock>();
            var aus = new GameObject("Ausnahme", typeof(BlockInputExempt));
            aus.transform.SetParent(baustein.transform);
            XRGrabInteractable knopf = Griff(aus.transform, "Take over");
            yield return null;
            Assert.IsTrue(BlockInteractionFilter.Allowed(hand, knopf));
        }

        [UnityTest]
        public IEnumerator HandAnspruchGiltNurFuerDieseHand()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            var fremd = new NamedOwner("Teacher");
            Claim lehrer = ResourceArbiter.Request(fremd, ResourceKey.HandRight, priority: 5);

            baustein = new GameObject("Baustein");
            FeatureBlock b = baustein.AddComponent<FeatureBlock>();
            b.AddNeed(ResourceRequest.OptionalOf(ResourceKey.HandRight));
            XRGrabInteractable griff = Griff(baustein.transform, "Griff");
            Hand rechts = NeueHand(InteractorHandedness.Right);
            GameObject linksObjekt = new GameObject("Links");
            Hand links = linksObjekt.AddComponent<Hand>();
            links.handedness = InteractorHandedness.Left;
            links.interactionManager = im;
            yield return null;

            Assert.AreEqual(BlockState.Degraded, b.State, "Rechte Hand fehlt: eingeschraenkt.");
            Assert.IsFalse(BlockInteractionFilter.Allowed(rechts, griff), "Rechts haelt der Lehrer.");
            Assert.IsTrue(BlockInteractionFilter.Allowed(links, griff), "Links ist nicht beansprucht.");

            lehrer.Release();
            Assert.AreEqual(BlockState.Active, b.State);
            Assert.IsTrue(BlockInteractionFilter.Allowed(rechts, griff));
            Object.Destroy(linksObjekt);
        }

        [UnityTest]
        public IEnumerator ZuletztAngefasstBekommtDieHand()
        {
            baustein = new GameObject("A");
            FeatureBlock a = baustein.AddComponent<FeatureBlock>();
            a.AddNeed(ResourceRequest.OptionalOf(ResourceKey.HandRight));
            XRGrabInteractable griffA = Griff(baustein.transform, "Griff A");
            frei = new GameObject("B");
            FeatureBlock b = frei.AddComponent<FeatureBlock>();
            b.AddNeed(ResourceRequest.OptionalOf(ResourceKey.HandRight));
            Griff(frei.transform, "Griff B");
            Hand rechts = NeueHand(InteractorHandedness.Right);
            yield return null;

            Assert.AreSame(b, ResourceArbiter.OwnerOf(ResourceKey.HandRight), "Der juengste haelt die Hand.");
            Assert.IsFalse(BlockInteractionFilter.Allowed(rechts, griffA));
            Assert.IsTrue(BlockInteractionFilter.Instance.Process((IXRSelectInteractor)rechts, (IXRSelectInteractable)griffA),
                          "Zugreifen ist Anfassen: A bekommt die Hand.");
            Assert.AreSame(a, ResourceArbiter.OwnerOf(ResourceKey.HandRight));
            Assert.AreEqual(BlockState.Degraded, b.State);
        }
    }
}
