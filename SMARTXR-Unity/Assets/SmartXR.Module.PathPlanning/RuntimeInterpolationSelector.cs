using UnityEngine;

using SmartXR.Kinematics.Drives;
public class RuntimeInterpolationSelector : MonoBehaviour
{
    [SerializeField] private IkTarget currentTarget;
    [SerializeField] private GameObject interpolationCanvas;

    public IkTarget CurrentTarget => currentTarget;

    public void SetCurrentTarget(IkTarget target)
    {
        currentTarget = target;

        if (currentTarget != null)
        {
            Debug.Log("Selected IkTarget: " + currentTarget.name);
            ShowCanvas();
        }
    }

    public void ClearCurrentTarget()
    {
        currentTarget = null;
        HideCanvas();
    }

    public void SetLinear()
    {
        if (currentTarget == null)
        {
            Debug.LogWarning("No IkTarget selected.");
            return;
        }

        currentTarget.InterpolationToTarget = IkTarget.InterpolationMode.Linear;
        Debug.Log("Interpolation set to Linear for " + currentTarget.name);
        HideCanvas();
    }

    public void SetPointToPoint()
    {
        if (currentTarget == null)
        {
            Debug.LogWarning("No IkTarget selected.");
            return;
        }

        currentTarget.InterpolationToTarget = IkTarget.InterpolationMode.PointToPoint;
        Debug.Log("Interpolation set to PointToPoint for " + currentTarget.name);
        HideCanvas();
    }

    private void ShowCanvas()
    {
        if (interpolationCanvas != null)
            interpolationCanvas.SetActive(true);
    }

    private void HideCanvas()
    {
        if (interpolationCanvas != null)
            interpolationCanvas.SetActive(false);
    }
}