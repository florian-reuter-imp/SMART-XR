using SmartXR.Showcase;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace SmartXR.Showcase.Integration
{
    /// <summary>
    /// Macht das gelbe Ziel am Stand Rueckwaertstransformation greifbar.
    ///
    /// Die Schau kennt XRI nicht und gibt das Ziel ueber
    /// <see cref="IkTargetHook"/> heraus; diese Schicht kennt XRI und haengt
    /// Koerper und Griff an. Greifen haelt die Bahn an, das Ziel folgt der
    /// Hand in Lage und Drehung, und der Stand loest dafuer. Loslassen laesst
    /// es stehen; "Play" spielt die Bahn weiter.
    ///
    /// Die Drehung wird mitgenommen (<c>trackRotation</c>), denn genau sie
    /// zeigt, was die Achsen 4 bis 6 tun: Dreht man das Ziel auf der
    /// Stelle, bleibt das Handgelenk fast, wo es ist, und nur die Hand dreht.
    /// </summary>
    public sealed class IkTargetGrab : MonoBehaviour
    {
        private IkTargetHook haken;
        private XRGrabInteractable griff;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Anmelden()
        {
            IkTargetHook.Created -= Anbauen;
            IkTargetHook.Created += Anbauen;
        }

        private static void Anbauen(IkTargetHook haken)
        {
            if (haken?.Target == null) return;
            GameObject ziel = haken.Target.gameObject;
            if (ziel.GetComponent<IkTargetGrab>() != null) return;

            // Erst der Koerper, dann der Griff: XRGrabInteractable legt sich
            // sonst einen Rigidbody mit Schwerkraft an und stellt ihn beim
            // Loslassen wieder her (siehe ShowcaseIntegration, Wegpunkte).
            Rigidbody koerper = ziel.GetComponent<Rigidbody>();
            if (koerper == null) koerper = ziel.AddComponent<Rigidbody>();
            koerper.useGravity = false;
            koerper.isKinematic = true;

            XRGrabInteractable g = ziel.GetComponent<XRGrabInteractable>();
            if (g == null) g = ziel.AddComponent<XRGrabInteractable>();
            // Ein Bedienelement, kein Gegenstand: sofort mitziehen, nicht werfen,
            // und dort festhalten, wo man zugepackt hat.
            g.movementType = XRBaseInteractable.MovementType.Instantaneous;
            g.throwOnDetach = false;
            g.useDynamicAttach = true;
            g.trackPosition = true;
            g.trackRotation = true;

            var komponente = ziel.AddComponent<IkTargetGrab>();
            komponente.haken = haken;
            komponente.griff = g;
            g.selectEntered.AddListener(komponente.Gegriffen);
            g.selectExited.AddListener(komponente.Losgelassen);
        }

        private void Gegriffen(SelectEnterEventArgs _) => haken?.Grab();

        private void Losgelassen(SelectExitEventArgs _) => haken?.Release();

        // Kein eigenes Sperren mehr: Ein schlafender Stand ist ein inaktiver
        // Baustein (SmartXR.Blocks.FeatureBlock auf der Wurzel), der die
        // Collider seiner Buehne abschaltet, und der globale Filter am
        // Interaction Manager laesst Hover und Auswahl nicht zu.

        private void OnDestroy()
        {
            if (griff == null) return;
            griff.selectEntered.RemoveListener(Gegriffen);
            griff.selectExited.RemoveListener(Losgelassen);
        }
    }
}
