using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using SmartXR.Kinematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace SmartXR.Showcase.Tests
{
    /// <summary>
    /// Misst den Arbeitsraum des Standes mit dem echten Modell: Symmetrie
    /// gegenueber der Armebene, Innenloch, Kosten je Strahl.
    ///
    /// Schreibt auf und prueft nur Grobes. Befund aus der Brille: Die
    /// Aussenschale sah deutlich unsymmetrisch aus, und das Innenloch fehlte.
    /// </summary>
    public class ArbeitsraumProbeTests
    {
        private GameObject schau;
        private WorkspaceStationHook haken;

        private void Fangen(WorkspaceStationHook h) => haken = h;

        [TearDown]
        public void Aufraeumen()
        {
            WorkspaceStationHook.Created -= Fangen;
            if (schau != null) Object.Destroy(schau);
            ShowcaseChain.ResetFrames();
        }

        [UnityTest]
        public IEnumerator SymmetrieUndInnenlochMitDemEchtenModell()
        {
            WorkspaceStationHook.Created += Fangen;
            schau = new GameObject("SMART-XR Schau");
            schau.AddComponent<FeatureShowcase>();
            for (int i = 0; i < 5; i++) yield return null;

            Assert.IsNotNull(haken, "Der Stand Arbeitsraum hat seinen Haken nicht gemeldet.");

            IRobotKinematics k = haken.Kinematics;
            EnvelopeSettings e = haken.Settings;
            var b = new StringBuilder();

            b.AppendLine($"SolverBase {ShowcaseChain.SolverBase.position:F4} "
                         + $"{ShowcaseChain.SolverBase.rotation.eulerAngles:F2}");
            b.AppendLine($"ToolFrame  {ShowcaseChain.ToolFrame.position:F4} "
                         + $"{ShowcaseChain.ToolFrame.rotation.eulerAngles:F2}");

            Pose null0 = k.Forward(new float[6]);
            b.AppendLine($"Forward(0) {null0.position:F4}");

            // Achse 1: senkrecht durch SolverBase? Zwei Stellungen, die nur
            // in A1 abweichen, liegen auf einem Kreis um die Achse.
            var q = new float[] { 0f, -1.2f, 1.0f, 0f, 0.5f, 0f };
            Pose pa = k.Forward(q);
            q[0] = 1.0f;
            Pose pb = k.Forward(q);
            q[0] = -1.0f;
            Pose pc = k.Forward(q);
            b.AppendLine($"A1-Probe: {pa.position:F4} {pb.position:F4} {pc.position:F4}  "
                         + $"Hoehen gleich: {Mathf.Abs(pa.position.y - pb.position.y) < 1e-4f}");

            // Armebene: Richtung des Arms bei A1 = 0, waagerecht.
            Vector3 armRichtung = pa.position;
            armRichtung.y = 0f;
            armRichtung.Normalize();
            Vector3 normale = Vector3.Cross(Vector3.up, armRichtung).normalized;
            float azimutArm = Mathf.Atan2(armRichtung.z, armRichtung.x) * Mathf.Rad2Deg;
            b.AppendLine($"Armebene bei A1 = 0: Azimut {azimutArm:F2} Grad (x zu z)");

            Vector3 Spiegeln(Vector3 v) => v - 2f * Vector3.Dot(v, normale) * normale;

            // Hohlraum ueber den Haken, wie Punkte und Flaeche ihn finden
            Vector3? mitte = haken.InnerCenter(e);
            b.AppendLine(mitte.HasValue
                ? $"Hohlraum: Mitte {mitte.Value:F3}"
                : "Hohlraum: keiner auf der Achse 1");

            // Kosten je Strahl
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            Vector3[] probe = ReachabilityEnvelope.GridDirections(16, 8);
            foreach (Vector3 d in probe)
            {
                ReachabilityEnvelope.OuterRadius(k, d, e);
                if (mitte.HasValue) haken.InnerBoundary(mitte.Value, d, e);
            }
            uhr.Stop();
            b.AppendLine($"Kosten: {uhr.Elapsed.TotalMilliseconds / probe.Length:F2} ms je Strahl "
                         + "(aussen + innen, Lesart erreichbar)");
            yield return null;

            // Varianten
            EnvelopeSettings einzeln = e;
            einzeln.Orientations = new[] { Quaternion.identity };
            EnvelopeSettings ohneGrenzen = e;
            ohneGrenzen.JointFilter = null;
            EnvelopeSettings geschickt = e;
            geschickt.Kind = ReachabilityKind.Dexterous;

            EnvelopeSettings gespiegelt = e;
            gespiegelt.Orientations = new Quaternion[e.Orientations.Length];
            // Spiegelbild einer Drehung an der Ebene: S R S. Das ist wieder
            // eine echte Drehung (Determinante +1).
            Matrix4x4 sm = Matrix4x4.identity;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    sm[r, c] = (r == c ? 1f : 0f) - 2f * normale[r] * normale[c];
            for (int i = 0; i < e.Orientations.Length; i++)
            {
                Matrix4x4 rm = Matrix4x4.Rotate(e.Orientations[i]);
                Matrix4x4 srs = sm * rm * sm;
                gespiegelt.Orientations[i] = srs.rotation;
            }

            float standAbweichung =
                Vergleichen(b, "Stand (Ausrichtungen, Grenzen, erreichbar)", k, e, null, Spiegeln, 32, 16);
            yield return null;
            Vergleichen(b, "Spiegel mit gespiegelten Ausrichtungen", k, e, gespiegelt, Spiegeln, 32, 16);
            yield return null;
            Vergleichen(b, "Eine Ausrichtung", k, einzeln, null, Spiegeln, 32, 16);
            yield return null;
            Vergleichen(b, "Ohne Achsgrenzen", k, ohneGrenzen, null, Spiegeln, 16, 8);
            yield return null;
            float geschicktAbweichung =
                Vergleichen(b, "Geschickt", k, geschickt, null, Spiegeln, 16, 8);
            yield return null;

            // Innenloch
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(32, 16);
            int mitLoch = 0, minErreichbar = 0;
            foreach (Vector3 d in dirs)
            {
                if (ReachabilityEnvelope.IsReachable(k, d * e.MinRadius, e)) minErreichbar++;
                if (mitte.HasValue && haken.InnerBoundary(mitte.Value, d, e) > 0f) mitLoch++;
            }
            b.AppendLine($"Hohlraumgrenze: {mitLoch} von {dirs.Length} Richtungen; "
                         + $"vom Fuss aus ist MinRadius {e.MinRadius:F2} m erreichbar in "
                         + $"{minErreichbar}.");

            // Geschickt: kein Hohlraum auf der Achse 1, die innere Grenze
            // kommt von aussen. Befund vorher: "no hollow found", keine
            // orangen Punkte.
            Assert.IsTrue(haken.InnerFromOuter(geschickt),
                "Geschickt muss die innere Grenze von aussen suchen.");
            int innenGeschickt = 0, aussenGeschickt = 0;
            foreach (Vector3 d in ReachabilityEnvelope.GridDirections(16, 8))
            {
                float aussen = ReachabilityEnvelope.OuterRadius(k, d, geschickt);
                if (aussen <= 0f) continue;
                aussenGeschickt++;
                if (ReachabilityEnvelope.InnerRadiusFromOuter(k, d, aussen, geschickt) > 0f)
                    innenGeschickt++;
            }
            b.AppendLine($"Geschickt von aussen: innere Grenze auf {innenGeschickt} von "
                         + $"{aussenGeschickt} Strahlen mit aeusserer Grenze.");
            Assert.Greater(innenGeschickt, 0, "Geschickt ohne innere Grenze.");

            var profile = new Dictionary<string, Vector3>
            {
                { "oben", Vector3.up }, { "unten", Vector3.down },
                { "Arm", armRichtung }, { "gegen Arm", -armRichtung },
                { "seitlich +", normale }, { "seitlich -", -normale },
                { "Arm 45 oben", (armRichtung + Vector3.up).normalized },
            };
            foreach (KeyValuePair<string, Vector3> p in profile)
            {
                var z = new StringBuilder();
                for (int i = 0; i <= 16; i++)
                {
                    float r = 0.1f * i;
                    z.Append(ReachabilityEnvelope.IsReachable(k, p.Value * r, e) ? '#' : '.');
                }
                b.AppendLine($"  Profil {p.Key,-12} 0.0..1.6 m: {z}");
            }

            Debug.Log("[Arbeitsraum] " + b);

            // Die Einstellungen des Standes muessen spiegelbildlich sein, in
            // beiden Lesarten, und der Hohlraum muss gefunden werden.
            Assert.Less(standAbweichung, 0.005f, "Aussenschale nicht spiegelbildlich.");
            Assert.Less(geschicktAbweichung, 0.005f, "Geschickt nicht spiegelbildlich.");
            Assert.IsTrue(mitte.HasValue, "Kein Hohlraum auf der Achse 1.");
            Assert.Greater(mitLoch, 0, "Keine Hohlraumgrenze gefunden.");
        }

        private static float Vergleichen(StringBuilder b, string titel, IRobotKinematics k,
                                        EnvelopeSettings e, EnvelopeSettings? spiegelEinstellung,
                                        System.Func<Vector3, Vector3> spiegeln, int m, int p)
        {
            EnvelopeSettings s2 = spiegelEinstellung ?? e;
            Vector3[] dirs = ReachabilityEnvelope.GridDirections(m, p);
            float groesste = 0f, summe = 0f;
            int ueber5cm = 0;
            var liste = new List<(float diff, Vector3 d, float r1, float r2)>();

            foreach (Vector3 d in dirs)
            {
                float r1 = ReachabilityEnvelope.OuterRadius(k, d, e);
                float r2 = ReachabilityEnvelope.OuterRadius(k, spiegeln(d), s2);
                float diff = Mathf.Abs(r1 - r2);
                summe += diff;
                if (diff > 0.05f) ueber5cm++;
                if (diff > groesste) groesste = diff;
                liste.Add((diff, d, r1, r2));
            }

            liste.Sort((x, y) => y.diff.CompareTo(x.diff));
            b.AppendLine($"{titel}, {m} x {p}: groesste Abweichung {groesste * 1000f:F0} mm, "
                         + $"Mittel {summe / dirs.Length * 1000f:F1} mm, "
                         + $"{ueber5cm} Strahlen ueber 5 cm.");
            for (int i = 0; i < Mathf.Min(6, liste.Count); i++)
            {
                Vector3 d = liste[i].d;
                float az = Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg;
                float el = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
                b.AppendLine($"    Azimut {az,7:F1}  Hoehe {el,6:F1}:  {liste[i].r1:F3} m "
                             + $"gegen gespiegelt {liste[i].r2:F3} m");
            }
            return groesste;
        }
    }
}
