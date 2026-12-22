using NUnit.Framework;
using SmartXR.Kinematics.Visuals;
using UnityEngine;

namespace SmartXR.Kinematics.Tests
{
    /// <summary>
    /// Die globale Einstellung "Rahmen im Vordergrund": Vorgabe an, und der
    /// Schalter stellt auch Materialien um, die es schon gibt.
    /// </summary>
    public class RahmenImVordergrundTests
    {
        [TearDown]
        public void Zurueck() => VisualMaterial.SetFramesInFront(true);

        [Test]
        public void VorgabeIstImVordergrund()
        {
            Assert.IsTrue(VisualMaterial.FramesInFront);
            Material m = VisualMaterial.Overlay(Color.red);
            if (m == null || !m.HasProperty("_ZTest"))
                Assert.Ignore("Obenauf-Shader nicht da.");
            Assert.AreEqual(VisualMaterial.ZTestAlways, m.GetFloat("_ZTest"));
            Object.DestroyImmediate(m);
        }

        [Test]
        public void SchalterStelltVorhandeneMaterialienUm()
        {
            Material m = VisualMaterial.Overlay(Color.green);
            if (m == null || !m.HasProperty("_ZTest"))
                Assert.Ignore("Obenauf-Shader nicht da.");

            bool gemeldet = false;
            void Hoeren(bool vorn) => gemeldet = !vorn;
            VisualMaterial.FramesInFrontChanged += Hoeren;
            try
            {
                VisualMaterial.SetFramesInFront(false);
                Assert.AreEqual(VisualMaterial.ZTestLessEqual, m.GetFloat("_ZTest"));
                Assert.IsTrue(gemeldet, "Wer zuhoert, erfaehrt die Aenderung.");

                // Ein neues Material folgt der aktuellen Einstellung.
                Material neu = VisualMaterial.Overlay(Color.blue);
                Assert.AreEqual(VisualMaterial.ZTestLessEqual, neu.GetFloat("_ZTest"));

                VisualMaterial.SetFramesInFront(true);
                Assert.AreEqual(VisualMaterial.ZTestAlways, m.GetFloat("_ZTest"));
                Assert.AreEqual(VisualMaterial.ZTestAlways, neu.GetFloat("_ZTest"));
                Object.DestroyImmediate(neu);
            }
            finally
            {
                VisualMaterial.FramesInFrontChanged -= Hoeren;
                Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void SchriftWechseltDenShader()
        {
            Shader oben = Shader.Find(VisualMaterial.TextOverlayShaderName);
            Shader gewoehnlich = Shader.Find("TextMeshPro/Distance Field");
            if (oben == null || gewoehnlich == null)
                Assert.Ignore("TextMeshPro-Shader nicht da.");

            var basis = new Material(gewoehnlich);
            Material m = VisualMaterial.TextOverlay(basis);
            Assert.AreSame(oben, m.shader, "Vorgabe: obenauf.");

            VisualMaterial.SetFramesInFront(false);
            Assert.AreSame(gewoehnlich, m.shader, "Verdeckt: der Shader der Vorlage.");

            VisualMaterial.SetFramesInFront(true);
            Assert.AreSame(oben, m.shader);
            Object.DestroyImmediate(m);
            Object.DestroyImmediate(basis);
        }

        [Test]
        public void PosenbildAchsenFolgenDerEinstellung()
        {
            PoseGlyph g = PoseGlyph.Create(null, PoseGlyph.GlyphStyle.Solid, 0.1f);
            try
            {
                Renderer achse = null;
                foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                    if (r.sharedMaterial != null && r.sharedMaterial.HasProperty("_ZTest")) achse = r;
                if (achse == null) Assert.Ignore("Obenauf-Shader nicht da.");

                VisualMaterial.SetFramesInFront(false);
                Assert.AreEqual(VisualMaterial.ZTestLessEqual, achse.sharedMaterial.GetFloat("_ZTest"));
            }
            finally
            {
                Object.DestroyImmediate(g.gameObject);
            }
        }
    }
}
