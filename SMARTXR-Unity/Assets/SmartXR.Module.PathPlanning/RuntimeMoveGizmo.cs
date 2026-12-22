using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.EventSystems;

using SmartXR.Kinematics.Drives;
using SmartXR.Input;

public class RuntimeMoveGizmo : MonoBehaviour
{
    // Desktop input comes from the "Bahnbau" map in SmartXR.inputactions:
    // Ziehen (left mouse button), Bezugssystem (Num .) and Abwaehlen (Esc).
    // The map runs alongside the other contexts because it shares no key with
    // them (docs/Tastenbelegung.md). XR input stays in ReadXRPress below.
    private void OnEnable() => InputContext.EnterParallel(this, "Bahnbau");
    private void OnDisable() => InputContext.Exit(this);

    private static bool Pressed(string action) =>
        InputContext.Pressed("Bahnbau", action);

    [Header("Setup")]
    public Camera cam;

    [Tooltip("Layer(s) for selectable targets. The target must have a Collider and a RuntimeSelectable component.")]
    public LayerMask selectableMask;

    [Tooltip("Layer for gizmo handles (translate + rotate).")]
    public LayerMask gizmoHandleMask;

    [Header("Translate Handles (assign in Inspector)")]
    public Transform xHandle;
    public Transform yHandle;
    public Transform zHandle;

    [Header("Rotate Handles (assign in Inspector)")]
    public Transform xRotateHandle;
    public Transform yRotateHandle;
    public Transform zRotateHandle;

    [Header("Visual")]
    public bool useLocalSpace = false;      // Local vs. global axes
    public float gizmoScale = 0.12f;        // Scales with camera distance
    public bool showRotateRings = true;     // show rotation rings in desktop

    [Header("Robot Drive (optional)")]
    [Tooltip("Assign Rotopath -> IkPath component here. If not assigned, the gizmo still moves targets, but the robot will not follow.")]
    public Component ikPathComponent;

    [Header("Preview Drive")]
    [Tooltip("If enabled, robot drives once to the selected target after releasing the drag.")]
    public bool driveOnRelease = true;

    [Tooltip("If enabled, robot drives once to the selected target when deselecting.")]
    public bool driveOnDeselect = true;

    [Tooltip("Do not override an active IkPath playback.")]
    public bool blockDriveWhilePathIsActive = true;

    [Tooltip("Optional safety cleanup to avoid accumulating IkPath Drive subscriptions.")]
    public bool cleanupBeforePreviewDrive = true;

    [Tooltip("Minimum seconds between preview drives.")]
    public float previewDriveCooldown = 0.05f;

    [Header("Legacy Live Drive (NOT recommended)")]
    [Tooltip("If enabled, DriveToTarget(IkTarget) will be called while dragging (can be unstable depending on IkPath implementation).")]
    public bool driveWhileDragging = false;

    [Tooltip("How often to call DriveToTarget while dragging (Hz).")]
    public float driveRateHz = 20f;

    [Header("Desktop Input")]
    public bool enableDesktopInput = true;

    [Header("XR Input")]
    [Tooltip("Optional: XRRayInteractor used as pointer (recommended).")]
    public XRRayInteractor xrRayInteractor;

    [Tooltip("Optional override for ray origin (if you want a specific transform). If empty, xrRayInteractor.rayOriginTransform is used.")]
    public Transform xrRayOriginOverride;

    [Tooltip("Enable XR input via controller buttons.")]
    public bool enableXRInput = true;

    [Tooltip("Which hand/controller to read the press from.")]
    public XRNode xrNode = XRNode.RightHand;

    public enum XRPressButton
    {
        TriggerButton,
        GripButton,
        PrimaryButton,
        SecondaryButton
    }

    [Tooltip("Which button is used as 'mouse left button' in XR.")]
    public XRPressButton xrPressButton = XRPressButton.TriggerButton;

    private Transform selected;

    private enum Axis { None, X, Y, Z }
    private Axis activeAxis = Axis.None;

    private enum Operation { None, Translate, Rotate }
    private Operation activeOp = Operation.None;

    // Translation drag
    private Plane dragPlane;
    private Vector3 startHitPoint;
    private Vector3 startTargetPos;
    private Vector3 axisWorld;

    // Rotation drag
    private Plane rotPlane;
    private Vector3 rotPivot;
    private Vector3 rotStartVec;
    private Quaternion startTargetRot;

    // Reflection cache
    private MethodInfo driveToTargetMI;

    // Press state (merged desktop + XR)
    private bool prevPress;
    private bool currPress;

    // Drag tracking
    private bool movedDuringDrag;
    private float nextLiveDriveTime;
    private float nextPreviewTime;

    private void Awake()
    {
        if (cam == null) cam = Camera.main;
        SetGizmoVisible(false);
    }

    private void Update()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        UpdatePressState();

        // Follow selection (position + scale, rotation depends on local/global)
        if (selected != null)
        {
            transform.position = selected.position;
            transform.rotation = useLocalSpace ? selected.rotation : Quaternion.identity;

            float d = Vector3.Distance(cam.transform.position, transform.position);
            transform.localScale = Vector3.one * (d * gizmoScale);
        }

        // Press down: try handles first, otherwise select target
        if (IsPressDown())
        {
            if (TryBeginDragOnHandle())
            {
                movedDuringDrag = false;
                return;
            }

            TrySelectTarget();
        }

        // Drag
        if (IsPressHeld() && selected != null && activeAxis != Axis.None && activeOp != Operation.None)
        {
            if (activeOp == Operation.Translate) DragAlongAxis();
            else if (activeOp == Operation.Rotate) DragRotateAroundAxis();
        }

        // Release (end drag)
        if (IsPressUp())
        {
            if (selected != null)
                RefreshReachability(selected);

            if (driveOnRelease && movedDuringDrag)
                PreviewDriveSelectedOnce();

            movedDuringDrag = false;
            activeAxis = Axis.None;
            activeOp = Operation.None;
        }

        // Toggle local/global (desktop)
        if (enableDesktopInput && Pressed("Bezugssystem"))
            useLocalSpace = !useLocalSpace;

        // Deselect (desktop)
        if (enableDesktopInput && Pressed("Abwaehlen"))
            Deselect();
    }

    // ---------------- Pointer / Ray ----------------

    private Ray GetPointerRay()
    {
        // Prefer XR ray if enabled and configured
        if (enableXRInput)
        {
            Transform origin = xrRayOriginOverride;

            if (origin == null && xrRayInteractor != null)
                origin = xrRayInteractor.rayOriginTransform;

            if (origin != null)
                return new Ray(origin.position, origin.forward);
        }

        // Fallback to desktop camera ray.
        // Neues Input-System, siehe RunTimeIKTargetPrefabSpawner: ohne Maus
        // bleibt der Blick der Kamera als Strahl.
        var maus = UnityEngine.InputSystem.Mouse.current;
        return maus != null
            ? cam.ScreenPointToRay(maus.position.ReadValue())
            : new Ray(cam.transform.position, cam.transform.forward);
    }

    // ---------------- Selection / Drag ----------------

    private bool TryBeginDragOnHandle()
    {
        if (selected == null) return false;

        Ray ray = GetPointerRay();
        if (!Physics.Raycast(ray, out RaycastHit hit, 500f, gizmoHandleMask)) return false;

        // Decide operation + axis by hit transform
        if (hit.transform == xHandle) { activeOp = Operation.Translate; activeAxis = Axis.X; }
        else if (hit.transform == yHandle) { activeOp = Operation.Translate; activeAxis = Axis.Y; }
        else if (hit.transform == zHandle) { activeOp = Operation.Translate; activeAxis = Axis.Z; }
        else if (hit.transform == xRotateHandle) { activeOp = Operation.Rotate; activeAxis = Axis.X; }
        else if (hit.transform == yRotateHandle) { activeOp = Operation.Rotate; activeAxis = Axis.Y; }
        else if (hit.transform == zRotateHandle) { activeOp = Operation.Rotate; activeAxis = Axis.Z; }
        else return false;

        // Cache axis in world space (freeze for the drag)
        axisWorld = activeAxis switch
        {
            Axis.X => transform.right,
            Axis.Y => transform.up,
            Axis.Z => transform.forward,
            _ => Vector3.right
        };

        if (activeOp == Operation.Translate)
        {
            startTargetPos = selected.position;

            // Plane that contains the axis and is stable relative to the camera
            Vector3 planeNormal = Vector3.Cross(axisWorld, Vector3.Cross(cam.transform.forward, axisWorld));
            if (planeNormal.sqrMagnitude < 1e-6f) planeNormal = cam.transform.up;

            dragPlane = new Plane(planeNormal.normalized, startTargetPos);

            if (dragPlane.Raycast(ray, out float enter))
                startHitPoint = ray.GetPoint(enter);

            return true;
        }
        else // Rotate
        {
            rotPivot = selected.position;
            startTargetRot = selected.rotation;

            // Plane perpendicular to axis through pivot
            rotPlane = new Plane(axisWorld.normalized, rotPivot);

            // Use ray-plane intersection for stable start vector (not collider surface)
            if (!rotPlane.Raycast(ray, out float enter)) return false;

            Vector3 p = ray.GetPoint(enter);
            Vector3 v = p - rotPivot;
            v = Vector3.ProjectOnPlane(v, axisWorld); // ensure perpendicular
            if (v.sqrMagnitude < 1e-6f) return false;

            rotStartVec = v.normalized;
            return true;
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

        robotIK.GetType().GetField("Solution", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            ?.SetValue(robotIK, target.Solution);

        // SMART-XR: nur pruefen, nicht fahren (CheckReachable statt SolveIK).
        if (robotIK is IkSolver solver) solver.CheckReachable(target);
        else solveIkMethod.Invoke(robotIK, new object[] { target });
    }


    private void DragAlongAxis()
    {
        Ray ray = GetPointerRay();
        if (!dragPlane.Raycast(ray, out float enter)) return;

        Vector3 currentHitPoint = ray.GetPoint(enter);
        Vector3 delta = currentHitPoint - startHitPoint;

        float moveAmount = Vector3.Dot(delta, axisWorld);
        selected.position = startTargetPos + axisWorld * moveAmount;

        movedDuringDrag = true;

        // Optional legacy live drive (not recommended)
        LiveDriveIfEnabled();
    }

    private void DragRotateAroundAxis()
    {
        Ray ray = GetPointerRay();
        if (!rotPlane.Raycast(ray, out float enter)) return;

        Vector3 p = ray.GetPoint(enter);
        Vector3 v = p - rotPivot;
        v = Vector3.ProjectOnPlane(v, axisWorld);
        if (v.sqrMagnitude < 1e-6f) return;

        Vector3 currVec = v.normalized;
        float angleDeg = Vector3.SignedAngle(rotStartVec, currVec, axisWorld);

        Quaternion delta = Quaternion.AngleAxis(angleDeg, axisWorld);
        selected.rotation = delta * startTargetRot;

        movedDuringDrag = true;

        // Optional legacy live drive (not recommended)
        LiveDriveIfEnabled();
    }

    private void TrySelectTarget()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        Ray ray = GetPointerRay();
        RaycastHit hit;

        // XR ray hit (if available)
        if (enableXRInput && xrRayInteractor != null)
        {
            if (xrRayInteractor.TryGetCurrent3DRaycastHit(out hit))
            {
                var sel = hit.transform.GetComponentInParent<RuntimeSelectable>();
                if (sel != null)
                {
                    selected = sel.transform;
                    movedDuringDrag = false;
                    SetGizmoVisible(true);
                    sel.Select();
                    return;
                }
            }
        }

        // Desktop / fallback
        if (Physics.Raycast(ray, out hit, 500f, selectableMask))
        {
            var sel = hit.transform.GetComponentInParent<RuntimeSelectable>();
            if (sel != null)
            {
                selected = sel.transform;
                movedDuringDrag = false;
                SetGizmoVisible(true);
                sel.Select();
                return;
            }
        }

        Deselect();
    }

    private void Deselect()
    {
        if (driveOnDeselect && selected != null)
        {
            PreviewDriveTransformOnce(selected);
        }

        var runtimeSelectable = selected != null ? selected.GetComponent<RuntimeSelectable>() : null;
        if (runtimeSelectable != null)
            runtimeSelectable.Deselect();

        selected = null;
        movedDuringDrag = false;
        activeAxis = Axis.None;
        activeOp = Operation.None;
        SetGizmoVisible(false);
    }

    public void SetSelectedExternal(Transform t, bool showGizmo = false)
    {
        selected = t;
        movedDuringDrag = false;
        activeAxis = Axis.None;
        activeOp = Operation.None;
        SetGizmoVisible(showGizmo);
    }

    public void ClearSelectedExternal(Transform t)
    {
        if (selected == t)
        {
            selected = null;
            movedDuringDrag = false;
            activeAxis = Axis.None;
            activeOp = Operation.None;
            SetGizmoVisible(false);
        }
    }

    public void SetIKPathComponent(Component newIkPath)
    {
        ikPathComponent = newIkPath;

        // Important: force reflection cache rebuild for the new IkPath instance/type
        driveToTargetMI = null;

        // Also reset preview timing to allow immediate preview drive after swap
        nextPreviewTime = 0f;
        nextLiveDriveTime = 0f;
    }

    public void ForceDeselect()
    {
        selected = null;
        movedDuringDrag = false;
        activeAxis = Axis.None;
        activeOp = Operation.None;
        SetGizmoVisible(false);
    }


    private void SetGizmoVisible(bool on)
    {
        if (xHandle) xHandle.gameObject.SetActive(on);
        if (yHandle) yHandle.gameObject.SetActive(on);
        if (zHandle) zHandle.gameObject.SetActive(on);

        bool rotOn = on && showRotateRings;
        if (xRotateHandle) xRotateHandle.gameObject.SetActive(rotOn);
        if (yRotateHandle) yRotateHandle.gameObject.SetActive(rotOn);
        if (zRotateHandle) zRotateHandle.gameObject.SetActive(rotOn);
    }

    // ---------------- Preview / Live Drive ----------------

    private void PreviewDriveSelectedOnce()
    {
        if (selected == null) return;
        PreviewDriveTransformOnce(selected);
    }

    private void PreviewDriveTransformOnce(Transform t)
    {
        if (t == null || ikPathComponent == null) return;

        if (blockDriveWhilePathIsActive && IsIKPathActive())
            return;

        if (Time.unscaledTime < nextPreviewTime)
            return;

        nextPreviewTime = Time.unscaledTime + Mathf.Max(0.001f, previewDriveCooldown);

        CacheDriveMethodIfNeeded();
        if (driveToTargetMI == null) return;

        var ikTargetComp = FindIKTargetComponent(t);
        if (ikTargetComp == null) return;

        if (cleanupBeforePreviewDrive)
            CleanupIKPathDriveSubscriptions();

        driveToTargetMI.Invoke(ikPathComponent, new object[] { ikTargetComp });
    }

    private void LiveDriveIfEnabled()
    {
        if (!driveWhileDragging) return;
        if (ikPathComponent == null || selected == null) return;

        if (blockDriveWhilePathIsActive && IsIKPathActive())
            return;

        float dt = 1f / Mathf.Max(1f, driveRateHz);
        if (Time.unscaledTime < nextLiveDriveTime) return;
        nextLiveDriveTime = Time.unscaledTime + dt;

        CacheDriveMethodIfNeeded();
        if (driveToTargetMI == null) return;

        var ikTargetComp = FindIKTargetComponent(selected);
        if (ikTargetComp == null) return;

        if (cleanupBeforePreviewDrive)
            CleanupIKPathDriveSubscriptions();

        driveToTargetMI.Invoke(ikPathComponent, new object[] { ikTargetComp });
    }

    private bool IsIKPathActive()
    {
        if (ikPathComponent == null) return false;

        var t = ikPathComponent.GetType();

        var f = t.GetField("PathIsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null && f.FieldType == typeof(bool))
            return (bool)f.GetValue(ikPathComponent);

        var p = t.GetProperty("PathIsActive", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.PropertyType == typeof(bool) && p.CanRead)
            return (bool)p.GetValue(ikPathComponent);

        return false;
    }

    private void CleanupIKPathDriveSubscriptions()
    {
        if (ikPathComponent == null) return;

        // Clear IkPath.drivesatposition list (private)
        var pathType = ikPathComponent.GetType();
        var drivesField = pathType.GetField("drivesatposition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (drivesField?.GetValue(ikPathComponent) is IList drivesList)
            drivesList.Clear();

        // Remove IkPath.DriveOnOnAtPosition from all IkSolver drives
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
                // Ignore: event signature mismatch in some implementations
            }
        }
    }

    private object GetRobotIKFromPath()
    {
        if (ikPathComponent == null) return null;

        var t = ikPathComponent.GetType();

        var f = t.GetField("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) return f.GetValue(ikPathComponent);

        var p = t.GetProperty("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.CanRead) return p.GetValue(ikPathComponent);

        return null;
    }

    private void CacheDriveMethodIfNeeded()
    {
        if (driveToTargetMI != null) return;
        if (ikPathComponent == null) return;

        var t = ikPathComponent.GetType();

        foreach (var mi in t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (mi.Name != "DriveToTarget") continue;

            var p = mi.GetParameters();
            if (p.Length == 1 && p[0].ParameterType.Name == "IkTarget")
            {
                driveToTargetMI = mi;
                break;
            }
        }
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

    // ---------------- Input Merge (Desktop + XR) ----------------

    private void UpdatePressState()
    {
        prevPress = currPress;

        bool desktop = false;
        if (enableDesktopInput)
            desktop = InputContext.Held("Bahnbau", "Ziehen");

        bool xr = false;
        if (enableXRInput)
            xr = ReadXRPress();

        currPress = desktop || xr;
    }

    private bool IsPressDown() => currPress && !prevPress;
    private bool IsPressHeld() => currPress;
    private bool IsPressUp() => !currPress && prevPress;

    private bool ReadXRPress()
    {
        var device = InputDevices.GetDeviceAtXRNode(xrNode);
        if (!device.isValid) return false;

        bool pressed = false;

        switch (xrPressButton)
        {
            case XRPressButton.TriggerButton:
                device.TryGetFeatureValue(CommonUsages.triggerButton, out pressed);
                return pressed;

            case XRPressButton.GripButton:
                device.TryGetFeatureValue(CommonUsages.gripButton, out pressed);
                return pressed;

            case XRPressButton.PrimaryButton:
                device.TryGetFeatureValue(CommonUsages.primaryButton, out pressed);
                return pressed;

            case XRPressButton.SecondaryButton:
                device.TryGetFeatureValue(CommonUsages.secondaryButton, out pressed);
                return pressed;
        }

        return false;
    }
}
