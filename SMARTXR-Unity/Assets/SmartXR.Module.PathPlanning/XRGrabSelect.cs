using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

using SmartXR.Kinematics.Drives;
[RequireComponent(typeof(XRGrabInteractable))]
public class XRGrabSelect : MonoBehaviour
{
    [Header("Gizmo")]
    [Tooltip("Optional. If null, it will auto-find the RuntimeMoveGizmo in the scene.")]
    public RuntimeMoveGizmo gizmo;

    [Tooltip("If true, the RuntimeMoveGizmo will be shown while the object is grabbed.")]
    public bool showGizmoWhileGrabbed = false;

    [Header("IK Preview Drive (VR)")]
    [Tooltip("Assign your IkPath component here (recommended). If null, it will try to find one in the scene by type name.")]
    [SerializeField] private Component ikPathComponent;

    [Tooltip("If true, the robot will drive to this target once when the grab is released.")]
    [SerializeField] private bool previewDriveOnRelease = true;

    [Tooltip("Do not interfere if IkPath playback is active.")]
    [SerializeField] private bool blockWhilePathIsActive = true;

    [Tooltip("Cleanup IkPath OnAtPosition subscriptions before preview driving (prevents accumulation / NullReference in IkPath.cs:313).")]
    [SerializeField] private bool cleanupBeforePreviewDrive = true;

    [Tooltip("Minimum seconds between preview drives.")]
    [SerializeField] private float cooldownSeconds = 0.05f;

    [Header("Reachability UI (optional)")]
    [Tooltip("If true, ReachabilityUI will be disabled while the object is grabbed.")]
    [SerializeField] private bool hideReachabilityUIWhileGrabbed = true;

    private XRGrabInteractable grab;
    private MonoBehaviour reachabilityUI;
    private MethodInfo driveToTargetMI;
    private float nextAllowedTime;

    private void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();

        if (gizmo == null)
            gizmo = UnityEngine.Object.FindFirstObjectByType<RuntimeMoveGizmo>(); // Unity 2022+

        // ReachabilityUI is optional; we locate it by type name to avoid hard dependency
        reachabilityUI = FindComponentByTypeNameInChildren<MonoBehaviour>(transform, "ReachabilityUI");

        if (ikPathComponent == null)
        {
            // Best-effort: find IkPath in the scene by type name
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb != null && mb.GetType().Name == "IkPath")
                {
                    ikPathComponent = mb;
                    break;
                }
            }
        }
    }

    private void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
        grab.selectExited.AddListener(OnRelease);
    }

    private void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
        grab.selectExited.RemoveListener(OnRelease);
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        if (hideReachabilityUIWhileGrabbed && reachabilityUI != null)
            reachabilityUI.enabled = false;

        if (gizmo != null)
            gizmo.SetSelectedExternal(transform, showGizmoWhileGrabbed);
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        if (gizmo != null)
            gizmo.ClearSelectedExternal(transform);

        if (hideReachabilityUIWhileGrabbed && reachabilityUI != null)
            reachabilityUI.enabled = true;

        RefreshReachability(transform);    

        if (previewDriveOnRelease)
            PreviewDriveOnce();
    }

    private void PreviewDriveOnce()
    {
        if (ikPathComponent == null) return;

        if (blockWhilePathIsActive && IsIKPathActive())
            return;

        if (Time.unscaledTime < nextAllowedTime)
            return;

        nextAllowedTime = Time.unscaledTime + Mathf.Max(0.001f, cooldownSeconds);

        CacheDriveMethodIfNeeded();
        if (driveToTargetMI == null) return;

        var ikTargetComp = FindIKTargetComponent(transform);
        if (ikTargetComp == null) return;

        if (cleanupBeforePreviewDrive)
            CleanupIKPathDriveSubscriptions();

        driveToTargetMI.Invoke(ikPathComponent, new object[] { ikTargetComp });
    }

    private bool IsIKPathActive()
    {
        var t = ikPathComponent.GetType();

        var f = t.GetField("PathIsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null && f.FieldType == typeof(bool))
            return (bool)f.GetValue(ikPathComponent);

        var p = t.GetProperty("PathIsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.PropertyType == typeof(bool) && p.CanRead)
            return (bool)p.GetValue(ikPathComponent);

        return false;
    }

    private void CacheDriveMethodIfNeeded()
    {
        if (driveToTargetMI != null) return;

        var t = ikPathComponent.GetType();
        foreach (var mi in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (mi.Name != "DriveToTarget") continue;

            var p = mi.GetParameters();
            if (p.Length == 1 && p[0].ParameterType.Name == "IkTarget")
            {
                driveToTargetMI = mi;
                return;
            }
        }
    }

    private void CleanupIKPathDriveSubscriptions()
    {
        if (ikPathComponent == null) return;

        var pathType = ikPathComponent.GetType();

        // Clear IkPath.drivesatposition (private list)
        var drivesField = pathType.GetField("drivesatposition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (drivesField?.GetValue(ikPathComponent) is IList drivesList)
            drivesList.Clear();

        // Remove IkPath.DriveOnOnAtPosition handler from all IkSolver drives
        var miHandler = pathType.GetMethod("DriveOnOnAtPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (miHandler == null) return;

        var robotIK = GetRobotIKFromPath();
        if (robotIK == null) return;

        var robotType = robotIK.GetType();
        var axisField = robotType.GetField("Axis", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var axisProp = robotType.GetProperty("Axis", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        object axisObj = axisField != null ? axisField.GetValue(robotIK) : axisProp?.GetValue(robotIK);
        if (axisObj is not IEnumerable axisEnumerable) return;

        foreach (var drive in axisEnumerable)
        {
            if (drive == null) continue;

            var evt = drive.GetType().GetEvent("OnAtPosition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (evt == null) continue;

            try
            {
                var del = Delegate.CreateDelegate(evt.EventHandlerType, ikPathComponent, miHandler);
                evt.RemoveEventHandler(drive, del);
            }
            catch
            {
                // Ignore: some drive implementations may not match delegate type exactly
            }
        }
    }

    private void RefreshReachability(Transform targetTransform)
    {
        if (targetTransform == null || ikPathComponent == null)
            return;

        var robotIK = GetRobotIKFromPath();
        if (robotIK == null)
            return;

        var solveIkMethod = robotIK.GetType().GetMethod(
            "SolveIK",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        );

        if (solveIkMethod == null)
            return;

        var ikTargetComp = FindIKTargetComponent(targetTransform);
        if (ikTargetComp is not IkTarget target)
            return;

        var solutionField = robotIK.GetType().GetField(
            "Solution",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        );

        if (solutionField != null)
            solutionField.SetValue(robotIK, target.Solution);

        // SMART-XR: nur pruefen, nicht fahren (CheckReachable statt SolveIK).
        if (robotIK is IkSolver solver) solver.CheckReachable(target);
        else solveIkMethod.Invoke(robotIK, new object[] { target });
    }
    private object GetRobotIKFromPath()
    {
        var t = ikPathComponent.GetType();

        var f = t.GetField("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) return f.GetValue(ikPathComponent);

        var p = t.GetProperty("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.CanRead) return p.GetValue(ikPathComponent);

        return null;
    }

    private static Component FindIKTargetComponent(Transform tr)
    {
        foreach (var c in tr.GetComponents<Component>())
            if (c != null && c.GetType().Name == "IkTarget")
                return c;

        foreach (var c in tr.GetComponentsInParent<Component>())
            if (c != null && c.GetType().Name == "IkTarget")
                return c;

        foreach (var c in tr.GetComponentsInChildren<Component>(true))
            if (c != null && c.GetType().Name == "IkTarget")
                return c;

        return null;
    }

    private static T FindComponentByTypeNameInChildren<T>(Transform root, string typeName) where T : Component
    {
        foreach (var c in root.GetComponentsInChildren<T>(true))
            if (c != null && c.GetType().Name == typeName)
                return c;
        return null;
    }

    public void SetIKPathComponent(Component newIkPath)
    {
        ikPathComponent = newIkPath;
        driveToTargetMI = null;
        nextAllowedTime = 0f;
    }
    }
