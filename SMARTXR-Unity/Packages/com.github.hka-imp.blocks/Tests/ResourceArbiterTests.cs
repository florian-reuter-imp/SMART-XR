using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Blocks.Tests
{
    /// <summary>
    /// Der Vermittler ohne Szene: Ansprueche, Politiken, Uebergabe mit
    /// Zeitgrenze, zaehlbare Kapazitaet, Zuruecksetzen.
    /// </summary>
    public class ResourceArbiterTests
    {
        private static readonly ResourceKey Arm = ResourceKey.RosArm("127.0.0.1:10000", "");
        private float jetzt;

        [SetUp]
        public void Leeren()
        {
            ResourceArbiter.Reset();
            jetzt = 100f;
            ResourceArbiter.Clock = () => jetzt;
        }

        [TearDown]
        public void Aufraeumen() => ResourceArbiter.Reset();

        /// <summary>Eine Uebergabe, die ihre Rueckrufe erst auf Zuruf gibt.</summary>
        private sealed class Uebergabe : IResourceHandover
        {
            public readonly List<string> Log = new List<string>();
            public Action Done;
            public Action Ready;
            public bool Sofort;
            public float TimeoutSeconds { get; set; } = 2f;

            public void Release(IResourceOwner from, Action done)
            {
                Log.Add("release " + from.DisplayName);
                if (Sofort) done(); else Done = done;
            }

            public void Acquire(IResourceOwner to, Action ready)
            {
                Log.Add("acquire " + to.DisplayName);
                if (Sofort) ready(); else Ready = ready;
            }
        }

        [Test]
        public void AnspruchAufFreieRessourceWirdErteilt()
        {
            var a = new NamedOwner("A");
            Claim c = ResourceArbiter.Request(a, Arm);
            Assert.AreEqual(ClaimState.Granted, c.State);
            Assert.IsTrue(ResourceArbiter.Holds(a, Arm));
            Assert.AreSame(a, ResourceArbiter.OwnerOf(Arm));
        }

        [Test]
        public void ZweiterEntziehtDemErstenInDerRichtigenReihenfolge()
        {
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            var log = new List<string>();
            ResourceArbiter.OwnerChanged += (k, alt, neu) =>
                log.Add($"owner {alt?.DisplayName ?? "-"}>{neu?.DisplayName ?? "-"}");

            Claim ca = ResourceArbiter.Request(a, Arm);
            ca.Revoked += _ => log.Add("A revoked");
            Claim cb = ResourceArbiter.Request(b, Arm);
            cb.Granted += _ => log.Add("B granted (late)");

            Assert.AreEqual(ClaimState.Revoked, ca.State);
            Assert.AreEqual(ClaimState.Granted, cb.State);
            Assert.IsFalse(ResourceArbiter.Holds(a, Arm));
            CollectionAssert.AreEqual(new[] { "owner ->A", "A revoked", "owner A>-", "owner ->B" }, log);
        }

        [Test]
        public void EntzogenerBekommtDieRessourceZurueck()
        {
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            Claim ca = ResourceArbiter.Request(a, Arm);
            Claim cb = ResourceArbiter.Request(b, Arm);
            Assert.AreEqual(ClaimState.Revoked, ca.State);

            cb.Release();
            Assert.AreEqual(ClaimState.Released, cb.State);
            Assert.AreEqual(ClaimState.Granted, ca.State);
        }

        [Test]
        public void ReleaseAllGibtAlleSchluesselFrei()
        {
            var a = new NamedOwner("A");
            Claim c1 = ResourceArbiter.Request(a, Arm);
            Claim c2 = ResourceArbiter.Request(a, ResourceKey.HandLeft);
            ResourceArbiter.ReleaseAll(a);
            Assert.AreEqual(ClaimState.Released, c1.State);
            Assert.AreEqual(ClaimState.Released, c2.State);
            Assert.IsNull(ResourceArbiter.OwnerOf(Arm));
            Assert.IsNull(ResourceArbiter.OwnerOf(ResourceKey.HandLeft));
        }

        [Test]
        public void ZweiterRequestDesselbenBesitzersErsetztNicht()
        {
            var a = new NamedOwner("A");
            Claim c1 = ResourceArbiter.Request(a, Arm);
            Claim c2 = ResourceArbiter.Request(a, Arm, priority: 3);
            Assert.AreSame(c1, c2);
            Assert.AreEqual(3, c1.Priority);
            Assert.AreEqual(1, ResourceArbiter.Holders(Arm).Count);
        }

        [Test]
        public void TouchMachtDenWartendenZumBesitzer()
        {
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            Claim ca = ResourceArbiter.Request(a, Arm);
            ResourceArbiter.Request(b, Arm);
            Assert.AreSame(b, ResourceArbiter.OwnerOf(Arm));
            ResourceArbiter.Touch(a);
            Assert.AreSame(a, ResourceArbiter.OwnerOf(Arm));
            Assert.AreEqual(ClaimState.Granted, ca.State);
        }

        [Test]
        public void UebergabeWartetAufDoneUndReady()
        {
            var u = new Uebergabe();
            ResourceArbiter.RegisterHandover(Arm, u);
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");

            Claim ca = ResourceArbiter.Request(a, Arm);
            Assert.AreEqual(ClaimState.Pending, ca.State, "Erteilt erst nach Acquire.");
            u.Ready();
            Assert.AreEqual(ClaimState.Granted, ca.State);

            Claim cb = ResourceArbiter.Request(b, Arm);
            Assert.AreEqual(ClaimState.Revoked, ca.State, "Entzogen sofort, damit A nicht mehr sendet.");
            Assert.AreEqual(ClaimState.Pending, cb.State);
            Assert.IsTrue(ResourceArbiter.IsHandingOver(Arm));

            u.Done();
            Assert.AreEqual(ClaimState.Pending, cb.State, "Nach Release kommt noch Acquire.");
            Assert.AreSame(b, ResourceArbiter.Incoming(Arm));
            u.Ready();
            Assert.AreEqual(ClaimState.Granted, cb.State);
            Assert.IsFalse(ResourceArbiter.IsHandingOver(Arm));
            CollectionAssert.AreEqual(new[] { "acquire A", "release A", "acquire B" }, u.Log);
        }

        [Test]
        public void ZeitgrenzeErteiltTrotzdem()
        {
            var u = new Uebergabe { TimeoutSeconds = 2f };
            ResourceArbiter.RegisterHandover(Arm, u);
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, Arm);

            jetzt += 1f;
            ResourceArbiter.Tick();
            Assert.AreEqual(ClaimState.Pending, ca.State);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("timed out"));
            jetzt += 1.5f;
            ResourceArbiter.Tick();
            Assert.AreEqual(ClaimState.Granted, ca.State);

            // Ein verspaeteter Rueckruf aendert nichts mehr.
            u.Ready();
            Assert.AreEqual(ClaimState.Granted, ca.State);
        }

        [Test]
        public void FreigabeOhneNachfolgerRuftRelease()
        {
            var u = new Uebergabe { Sofort = true };
            ResourceArbiter.RegisterHandover(Arm, u);
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, Arm);
            ca.Release();
            CollectionAssert.AreEqual(new[] { "acquire A", "release A" }, u.Log);
        }

        [Test]
        public void ZaehlbareKapazitaet()
        {
            ResourceArbiter.SetCapacity(ResourceKey.Layers, 2);
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            var c = new NamedOwner("C");
            Claim ca = ResourceArbiter.Request(a, ResourceKey.Layers);
            Claim cb = ResourceArbiter.Request(b, ResourceKey.Layers);
            Assert.IsTrue(ca.IsGranted && cb.IsGranted);

            Claim cc = ResourceArbiter.Request(c, ResourceKey.Layers);
            Assert.IsTrue(cc.IsGranted, "Juengster gewinnt.");
            Assert.AreEqual(ClaimState.Revoked, ca.State, "Der aelteste weicht.");
            Assert.IsTrue(cb.IsGranted);

            // Zwei auf einmal verdraengen zwei.
            var d = new NamedOwner("D");
            Claim cd = ResourceArbiter.Request(d, ResourceKey.Layers, amount: 2);
            Assert.IsTrue(cd.IsGranted);
            Assert.AreEqual(1, ResourceArbiter.Holders(ResourceKey.Layers).Count);

            // Mehr als die Kapazitaet wartet fuer immer.
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("capacity"));
            Claim zuviel = ResourceArbiter.Request(new NamedOwner("E"), ResourceKey.Layers, amount: 3);
            Assert.AreEqual(ClaimState.Pending, zuviel.State);
        }

        [Test]
        public void PrioritaetVerdraengtNurNachOben()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            var hoch = new NamedOwner("hoch");
            var tief = new NamedOwner("tief");
            Claim ch = ResourceArbiter.Request(hoch, Arm, priority: 5);
            Claim ct = ResourceArbiter.Request(tief, Arm, priority: 1);
            Assert.IsTrue(ch.IsGranted);
            Assert.AreEqual(ClaimState.Pending, ct.State);

            // Gleiche Prioritaet: der juengere gewinnt.
            var gleich = new NamedOwner("gleich");
            Claim cg = ResourceArbiter.Request(gleich, Arm, priority: 5);
            Assert.IsTrue(cg.IsGranted);
            Assert.AreEqual(ClaimState.Revoked, ch.State);
        }

        [Test]
        public void UebernehmenSchlaegtDenHalter()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            ResourceArbiter.Request(a, Arm, priority: 7);
            Claim cb = ResourceArbiter.Request(b, Arm);
            Assert.AreEqual(ClaimState.Pending, cb.State);
            cb = ResourceArbiter.TakeOver(b, Arm);
            Assert.IsTrue(cb.IsGranted);
            Assert.AreEqual(8, cb.Priority);
        }

        [Test]
        public void PolitikDieNichtErteiltEntziehtHalter()
        {
            var a = new NamedOwner("A");
            Claim ca = ResourceArbiter.Request(a, Arm);
            Assert.IsTrue(ca.IsGranted);
            ResourceArbiter.Policy = new NurEiner(null);
            Assert.AreEqual(ClaimState.Revoked, ca.State);
            ResourceArbiter.Policy = new NurEiner(a);
            Assert.IsTrue(ca.IsGranted);
        }

        private sealed class NurEiner : IArbiterPolicy
        {
            private readonly IResourceOwner erlaubt;
            public NurEiner(IResourceOwner erlaubt) => this.erlaubt = erlaubt;
            public bool MayPreempt(Claim candidate, Claim current) => candidate.Sequence > current.Sequence;
            public bool MayGrant(Claim candidate) => candidate.Owner == erlaubt;
        }

        [Test]
        public void AnspruchImEreignisWirdAbgearbeitet()
        {
            var a = new NamedOwner("A");
            var b = new NamedOwner("B");
            Claim cb = null;
            Claim ca = ResourceArbiter.Request(a, Arm);
            ca.Revoked += _ => cb = ResourceArbiter.Request(b, ResourceKey.HandLeft);
            ResourceArbiter.Request(new NamedOwner("C"), Arm);
            Assert.NotNull(cb);
            Assert.IsTrue(cb.IsGranted);
        }

        [Test]
        public void AbmeldenBeendetLaufendeUebergabe()
        {
            var u = new Uebergabe();
            ResourceArbiter.RegisterHandover(Arm, u);
            Claim ca = ResourceArbiter.Request(new NamedOwner("A"), Arm);
            Assert.AreEqual(ClaimState.Pending, ca.State);
            ResourceArbiter.UnregisterHandover(Arm, u);
            Assert.IsTrue(ca.IsGranted);
        }

        [Test]
        public void FreigabeWaehrendAcquireBeendetDieUebergabe()
        {
            var u = new Uebergabe();
            ResourceArbiter.RegisterHandover(Arm, u);
            Claim ca = ResourceArbiter.Request(new NamedOwner("A"), Arm);
            Assert.IsTrue(ResourceArbiter.IsHandingOver(Arm));
            ca.Release();
            Assert.IsFalse(ResourceArbiter.IsHandingOver(Arm));
            Claim cb = ResourceArbiter.Request(new NamedOwner("B"), Arm);
            CollectionAssert.AreEqual(new[] { "acquire A", "acquire B" }, u.Log);
            u.Ready();
            Assert.IsTrue(cb.IsGranted);
        }

        [Test]
        public void HostLegtSichSelbstAn()
        {
            Assert.IsFalse(ResourceArbiter.HasHost);
            ResourceArbiter.Request(new NamedOwner("A"), Arm);
            Assert.IsTrue(ResourceArbiter.HasHost);
            // FindObjectsByType sieht HideAndDontSave nicht, diese Suche schon.
            Assert.Greater(Resources.FindObjectsOfTypeAll<ArbiterHost>().Length, 0);
        }

        [Test]
        public void ZuruecksetzenLeertAlles()
        {
            ResourceArbiter.Policy = new PriorityPolicy();
            ResourceArbiter.SetCapacity(ResourceKey.Layers, 4);
            ResourceArbiter.Request(new NamedOwner("A"), Arm);
            ResourceArbiter.OwnerChanged += (k, a, b) => Assert.Fail("Ereignis nach Reset");

            ResourceArbiter.Reset();

            Assert.IsNull(ResourceArbiter.OwnerOf(Arm));
            Assert.IsInstanceOf<LastClaimWins>(ResourceArbiter.Policy);
            Assert.AreEqual(1, ResourceArbiter.Capacity(ResourceKey.Layers));
            Assert.IsFalse(ResourceArbiter.HasHost);
            ResourceArbiter.Request(new NamedOwner("B"), Arm);
        }

        [Test]
        public void SchluesselVergleich()
        {
            Assert.AreEqual(ResourceKey.RosArm("h:1", "/a"), new ResourceKey("ros.arm", "h:1|/a"));
            Assert.AreNotEqual(ResourceKey.RosArm("h:1", "/a"), ResourceKey.RosArm("h:2", "/a"));
            Assert.AreEqual(default(ResourceKey), new ResourceKey("", ""));
            Assert.AreEqual("setting:framesInFront", ResourceKey.Setting("framesInFront").ToString());
        }
    }
}
