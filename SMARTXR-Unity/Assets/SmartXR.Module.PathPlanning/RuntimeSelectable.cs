using UnityEngine;

using SmartXR.Kinematics.Drives;
public class RuntimeSelectable : MonoBehaviour
{
    [SerializeField] private RuntimeInterpolationSelector interpolationSelector;
    [SerializeField] private IkTarget ikTarget;

    private void Awake()
    {
        CacheReferences();
    }

    public void Initialize(RuntimeInterpolationSelector selector)
    {
        interpolationSelector = selector;
        CacheReferences();
    }

    private void CacheReferences()
    {
        if (ikTarget == null)
            ikTarget = GetComponent<IkTarget>();

        if (ikTarget == null)
            ikTarget = GetComponentInChildren<IkTarget>(true);

        if (interpolationSelector == null)
            interpolationSelector = FindFirstObjectByType<RuntimeInterpolationSelector>();
    }

    public void Select()
    {
        Debug.Log("Select called on: " + gameObject.name);

        if (interpolationSelector == null)
        {
            Debug.LogWarning("RuntimeInterpolationSelector not found.");
            return;
        }

        if (ikTarget == null)
        {
            Debug.LogWarning("No IkTarget found on selectable object: " + gameObject.name);
            return;
        }

        interpolationSelector.SetCurrentTarget(ikTarget);
    }

    public void Deselect()
    {
        if (interpolationSelector == null)
            return;

        interpolationSelector.ClearCurrentTarget();
    }

    private void OnMouseDown()
    {
        Select();
    }
}