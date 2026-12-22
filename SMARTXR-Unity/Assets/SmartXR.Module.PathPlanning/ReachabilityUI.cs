using System.Reflection;
using UnityEngine;

using SmartXR.Kinematics.Drives;
[RequireComponent(typeof(CanvasGroup))]
public class ReachabilityUI : MonoBehaviour
{
    [Header("References")]
    public Transform uiRoot;          // z.B. dein Canvas-Transform
    public Component ikTarget;        // SmartXR IkTarget
    public Camera playerCamera;

    [Header("Billboard")]
    public bool yawOnly = true;

    [Header("Behavior")]
    public float debounceSeconds = 0.1f;

    [Tooltip("For debugging: forces the UI visible regardless of Reachable.")]
    public bool forceShow = false;

    [Header("Optional Fallback (only if Reachable cannot be read)")]
    public bool useLogFallback = false;
    public string notReachableToken = "is not reachable";
    public float clearAfterSeconds = 0.6f;

    private CanvasGroup cg;

    // Reflection cache
    private PropertyInfo reachableProp;
    private FieldInfo reachableField;

    // Debounce
    private bool lastReachable = true;
    private float lastChangeTime;

    // Fallback state
    private float lastNotReachableTime = -999f;
    private string targetNameCached;

    private void Awake()
    {
        cg = GetComponent<CanvasGroup>();
        if (uiRoot == null) uiRoot = transform;
        if (playerCamera == null) playerCamera = Camera.main;

        // Keep object active; only hide via alpha
        SetVisible(false);

        // Cache target name for optional fallback
        if (ikTarget != null) targetNameCached = ikTarget.gameObject.name;

        CacheReachableMember();
    }

    private void OnEnable()
    {
        if (useLogFallback)
            Application.logMessageReceived += OnLog;
    }

    private void OnDisable()
    {
        if (useLogFallback)
            Application.logMessageReceived -= OnLog;
    }

    private void Update()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera != null) FaceCamera();

        bool reachable;
        bool hasReachable = TryReadReachable(out reachable);

        bool shouldShow;

        if (hasReachable)
        {
            // Debounce against rapid toggling
            if (reachable != lastReachable)
            {
                lastReachable = reachable;
                lastChangeTime = Time.unscaledTime;
            }

            shouldShow = (!reachable) && (Time.unscaledTime - lastChangeTime >= debounceSeconds);
        }
        else if (useLogFallback)
        {
            shouldShow = (Time.unscaledTime - lastNotReachableTime) <= clearAfterSeconds;
        }
        else
        {
            // If we cannot read Reachable and no fallback is used: do nothing (hide)
            shouldShow = false;
        }

        SetVisible(forceShow || shouldShow);
    }

    private void SetVisible(bool on)
    {
        cg.alpha = on ? 1f : 0f;
        cg.interactable = false;
        cg.blocksRaycasts = false;
    }

    private void FaceCamera()
    {
        Transform t = uiRoot != null ? uiRoot : transform;

        Vector3 camPos = playerCamera.transform.position;
        Vector3 dir = t.position - camPos;

        if (yawOnly)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return;
            t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
        else
        {
            if (dir.sqrMagnitude < 1e-6f) return;
            t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }
    }

    private void CacheReachableMember()
    {
        if (ikTarget == null) return;

        var t = ikTarget.GetType();

        reachableProp = t.GetProperty("Reachable", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?? t.GetProperty("reachable", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (reachableProp == null)
        {
            reachableField = t.GetField("Reachable", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? t.GetField("reachable", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }

    private bool TryReadReachable(out bool reachable)
    {
        reachable = true;

        if (ikTarget == null) return false;

        // If IkTarget got assigned after Awake, recache once
        if (reachableProp == null && reachableField == null)
            CacheReachableMember();

        if (reachableProp != null)
        {
            object v = reachableProp.GetValue(ikTarget);
            if (v is bool b) { reachable = b; return true; }
        }

        if (reachableField != null)
        {
            object v = reachableField.GetValue(ikTarget);
            if (v is bool b) { reachable = b; return true; }
        }

        return false;
    }

    private void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception) return;
        if (string.IsNullOrEmpty(condition)) return;
        if (!condition.Contains(notReachableToken)) return;

        // Only react if the message belongs to our IkTarget
        if (!string.IsNullOrEmpty(targetNameCached) && condition.Contains(targetNameCached))
            lastNotReachableTime = Time.unscaledTime;
    }
}
