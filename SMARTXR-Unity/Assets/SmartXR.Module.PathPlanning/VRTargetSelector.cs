using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class VRTargetSelector : MonoBehaviour
{
    [SerializeField] private RuntimeSelectable runtimeSelectable;
    [SerializeField] private XRBaseInteractable xrInteractable;
    [SerializeField] private bool deselectOnRelease = false;

    private void Awake()
    {
        if (runtimeSelectable == null)
            runtimeSelectable = GetComponent<RuntimeSelectable>();

        if (xrInteractable == null)
            xrInteractable = GetComponent<XRBaseInteractable>();

        if (runtimeSelectable == null)
            Debug.LogWarning("VRTargetSelector: RuntimeSelectable not found on " + gameObject.name);

        if (xrInteractable == null)
            Debug.LogWarning("VRTargetSelector: XRBaseInteractable not found on " + gameObject.name);
    }

    private void OnEnable()
    {
        if (xrInteractable != null)
        {
            xrInteractable.selectEntered.AddListener(OnSelectEntered);
            xrInteractable.selectExited.AddListener(OnSelectExited);
        }
    }

    private void OnDisable()
    {
        if (xrInteractable != null)
        {
            xrInteractable.selectEntered.RemoveListener(OnSelectEntered);
            xrInteractable.selectExited.RemoveListener(OnSelectExited);
        }
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        if (runtimeSelectable != null)
            runtimeSelectable.Select();
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (!deselectOnRelease)
            return;

        if (runtimeSelectable != null)
            runtimeSelectable.Deselect();
    }
}