using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

using SmartXR.Kinematics.Drives;
public class RuntimeIKTargetPrefabSpawner : MonoBehaviour
{
    [Header("Required")]
    [SerializeField] private GameObject targetPrefab;     // Your predefined prefab (EventCube/Target)
    [SerializeField] private Component ikPathComponent;   // Assign Rotopath -> IkPath component (optional but recommended)

    [Header("Spawn / Registration")]
    [SerializeField] private bool parentUnderIKPath = true;
    [SerializeField] private bool registerToIKPath = true;     // Registers IkTarget into IkPath.Path if prefab contains IkTarget
    [SerializeField] private bool spawnAtTCPIfNoTargets = true;

    [Header("Spawn Offset")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0.03f, 0f, 0.03f);
    [SerializeField] private bool applyOffsetWhenSpawningAtLastTarget = true;

    [Header("Auto Select (optional)")]
    [SerializeField] private RuntimeMoveGizmo moveGizmo;
    [SerializeField] private bool autoSelectSpawnedTarget = true;
    [SerializeField] private bool showGizmoOnAutoSelect = true;
    [SerializeField] private bool autoSelectInVR = false;

    [Header("Networking")]
    [SerializeField] private bool generateNetworkObjectId = true;

    [Header("Raycast (optional)")]
    [SerializeField] private Camera desktopCamera;
    [SerializeField] private LayerMask raycastMask = ~0;
    [SerializeField] private XRRayInteractor xrRayInteractor;

    [Header("UI (optional)")]
    [SerializeField] private GameObject uiCanvasRoot;
    [SerializeField] private bool hideUIWhilePathActive = true;

    private Coroutine pathUiRoutine;

    [SerializeField] private RuntimeInterpolationSelector runtimeInterpolationSelector;

    //[Header("Keybinds")]
    //[SerializeField] private KeyCode spawnAtTcpKey = KeyCode.T;
    //[SerializeField] private KeyCode spawnAtRayHitKey = KeyCode.R;
    //[SerializeField] private KeyCode startPathKey = KeyCode.P;
    //[SerializeField] private KeyCode toggleLoopPathKey = KeyCode.O;

    private void Awake()
    {
        if (desktopCamera == null) desktopCamera = Camera.main;
        if (moveGizmo == null) moveGizmo = FindFirstObjectByType<RuntimeMoveGizmo>();

        if(moveGizmo != null && ikPathComponent != null)
            moveGizmo.SetIKPathComponent(ikPathComponent);
    }

    private void Update()
    {
        //if (Input.GetKeyDown(spawnAtTcpKey))
        //    SpawnAtTcpOrLast();

        //if (Input.GetKeyDown(spawnAtRayHitKey))
        //    SpawnAtRayHit();

        //if (Input.GetKeyDown(startPathKey))
        //    StartPathNowSafe();

        //if (Input.GetKeyDown(toggleLoopPathKey))
        //    ToggleBoolOnIKPath("loopPath", "LoopPath");
    }

    public void SpawnTarget()
    {
        SpawnAtTcpOrLast();
    }

    public void toggleStart()
    {
        StartPathNowSafe();
    }

    public void toggleLoop()
    {
        ToggleBoolOnIKPath("loopPath", "LoopPath");
    }

    public GameObject SpawnAtTcpOrLast()
    {
        var go = SpawnPrefabBase();
        if (go == null) return null;

        var last = GetLastTargetGameObject();
        if (last != null)
        {
            go.transform.SetPositionAndRotation(last.transform.position, last.transform.rotation);

            if (applyOffsetWhenSpawningAtLastTarget)
                go.transform.position += spawnOffset;
        }
        else if (spawnAtTCPIfNoTargets && TryGetTcpPose(out var pos, out var rot))
        {
            go.transform.SetPositionAndRotation(pos, rot);
        }

        PostSpawn(go);
        return go;
    }

    public GameObject SpawnAtRayHit()
    {
        var go = SpawnPrefabBase();
        if (go == null) return null;

        if (TryGetRayHit(out var hitPoint, out var hitNormal))
        {
            // Small lift along normal to avoid spawning inside surfaces
            go.transform.position = hitPoint + hitNormal * 0.01f;
        }

        // Use sensible rotation (TCP or last target)
        var last = GetLastTargetGameObject();
        if (last != null)
        {
            go.transform.rotation = last.transform.rotation;
        }
        else if (TryGetTcpPose(out _, out var tcpRot))
        {
            go.transform.rotation = tcpRot;
        }

        PostSpawn(go);
        return go;
    }

    public void StartPathNowSafe()
    {
        if (ikPathComponent == null)
            return;

        if (!AreAllTargetsReachable())
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Path was not started because at least one target is not reachable.");
            return;
        }

        if (ikPathComponent is MonoBehaviour mb)
            mb.CancelInvoke("CheckNextTarget");

        RemoveIKPathOnAtPositionSubscriptions();

        var t = ikPathComponent.GetType();
        var drivesField = t.GetField("drivesatposition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (drivesField?.GetValue(ikPathComponent) is IList list)
            list.Clear();

        var currField = t.GetField("CurrentTarget", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (currField != null)
            currField.SetValue(ikPathComponent, null);

        var mi = t.GetMethod("startPath", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mi != null)
            mi.Invoke(ikPathComponent, null);
        else
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Could not find IkPath.startPath() method.");

        if (hideUIWhilePathActive)
            BeginHideUIUntilPathFinished();
    }

    private void RemoveIKPathOnAtPositionSubscriptions()
    {
        if (ikPathComponent == null) return;

        var pathType = ikPathComponent.GetType();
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

    private GameObject SpawnPrefabBase()
    {
        if (targetPrefab == null)
        {
            Debug.LogError("[RuntimeIKTargetPrefabSpawner] targetPrefab is not assigned.");
            return null;
        }

        Transform parent = null;
        if (parentUnderIKPath && ikPathComponent != null)
            parent = ikPathComponent.transform;

        var go = Instantiate(targetPrefab, parent);
        go.name = $"{targetPrefab.name}_{DateTime.Now:HHmmss}";
        return go;
    }

    private void PostSpawn(GameObject go)
    {
        if (generateNetworkObjectId)
            EnsureNetworkObjectId(go);

        if (registerToIKPath)
            RegisterIfPossible(go);

        SetupRuntimeSelectable(go);

        foreach (var xrGrab in go.GetComponentsInChildren<XRGrabSelect>(true))
        {
            xrGrab.SetIKPathComponent(ikPathComponent);
        }

        AutoSelect(go);

        StartCoroutine(RefreshReachabilityNextFrame(go));
    }

    private void SetupRuntimeSelectable(GameObject go)
    {
        if (go == null)
            return;

        var ikTargetComp = FindComponentByTypeName(go.transform, "IkTarget");
        if (ikTargetComp == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Spawned prefab has no IkTarget for runtime selection.");
            return;
        }

        var selectable = go.GetComponent<RuntimeSelectable>();
        if (selectable == null)
            selectable = go.AddComponent<RuntimeSelectable>();

        selectable.Initialize(runtimeInterpolationSelector);

        if (ikTargetComp is IkTarget ikTarget)
        {
            ikTarget.InterpolationToTarget = IkTarget.InterpolationMode.PointToPoint;
        }
    }

    private bool IsXRActive()
    {
        return XRSettings.isDeviceActive;
    }
    private void AutoSelect(GameObject go)
    {
        if (!autoSelectSpawnedTarget || go == null)
            return;

        if (IsXRActive() && !autoSelectInVR)
            return;

        if (moveGizmo == null)
            moveGizmo = FindFirstObjectByType<RuntimeMoveGizmo>();

        if (moveGizmo == null)
            return;

        var selectable = go.GetComponent<RuntimeSelectable>();
        if (selectable == null)
            selectable = go.AddComponent<RuntimeSelectable>();

        moveGizmo.SetSelectedExternal(go.transform, showGizmoOnAutoSelect);

        selectable.Select();
    }

    private void EnsureNetworkObjectId(GameObject go)
    {
        var netObj = FindComponentByTypeName(go.transform, "NetworkObject");
        if (netObj == null) return;

        var t = netObj.GetType();

        var mi =
            t.GetMethod("GenerateObjectID", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            t.GetMethod("GenerateObjectId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            t.GetMethod("GenerateId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (mi != null && mi.GetParameters().Length == 0)
        {
            mi.Invoke(netObj, null);
            return;
        }

        string current = TryGetStringMember(netObj, "ObjectId", "ObjectID", "objectId", "objectID");
        if (!string.IsNullOrWhiteSpace(current)) return;

        string newId = Guid.NewGuid().ToString("N");
        if (TrySetStringMember(netObj, newId, "ObjectId", "ObjectID", "objectId", "objectID"))
            return;

        Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] NetworkObject found but could not set ObjectId (no compatible field/property/method).");
    }

    private void RegisterIfPossible(GameObject go)
    {
        if (ikPathComponent == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] IkPath component not assigned; cannot register to path.");
            return;
        }

        var ikTargetComp = FindComponentByTypeName(go.transform, "IkTarget");
        if (ikTargetComp == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Spawned prefab has no IkTarget component; skipping IkPath registration.");
            return;
        }

        var robotIK = GetRobotIKFromPath();
        if (robotIK != null)
            SetMemberIfExists(ikTargetComp, "RobotIK", robotIK);

        AddToPathList(ikTargetComp);
    }

    /// <summary>
    /// Removes the given spawned target from IkPath.Path and destroys the GameObject.
    /// </summary>
    public bool DeleteTarget(GameObject targetGo)
    {
        if (targetGo == null) return false;

        // Try to find IkTarget on the object to remove it from IkPath.Path
        var ikTargetComp = FindComponentByTypeName(targetGo.transform, "IkTarget");

        bool removed = false;

        if (ikTargetComp != null)
            removed = RemoveFromPathList(ikTargetComp);

        // Safety: remove null entries (e.g., destroyed objects)
        CleanupNullEntriesInPathList();

        Destroy(targetGo);
        return removed;
    }

    private bool RemoveFromPathList(Component ikTargetComp)
    {
        if (ikPathComponent == null || ikTargetComp == null) return false;

        object pathObj = GetPathObject();
        if (pathObj is IList list)
        {
            // If it's a List-like structure, Remove shifts entries up (desired behavior)
            if (list.Contains(ikTargetComp))
            {
                list.Remove(ikTargetComp);
                return true;
            }
        }
        else
        {
            Debug.LogError("[RuntimeIKTargetPrefabSpawner] Could not access IkPath.Path as IList (remove).");
        }

        return false;
    }

    private IEnumerator RefreshReachabilityNextFrame(GameObject go)
    {
        yield return null;

        if (go == null || ikPathComponent == null)
            yield break;

        var robotIK = GetRobotIKFromPath();
        if (robotIK == null)
            yield break;

        var ikTargetComp = FindComponentByTypeName(go.transform, "IkTarget");
        if (ikTargetComp is not IkTarget target)
            yield break;

        var solveIkMethod = robotIK.GetType().GetMethod(
            "SolveIK",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
        );

        if (solveIkMethod == null)
            yield break;

        robotIK.Solution = target.Solution;
        // SMART-XR: nur pruefen, nicht fahren (CheckReachable statt SolveIK).
        robotIK.CheckReachable(target);
    }

    public void CleanupNullEntriesInPathList()
    {
        if (ikPathComponent == null) return;

        object pathObj = GetPathObject();
        if (pathObj is IList list)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null)
                    list.RemoveAt(i);
            }
        }
    }

    private object GetPathObject()
    {
        if (ikPathComponent == null) return null;

        var t = ikPathComponent.GetType();

        var f = t.GetField("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) return f.GetValue(ikPathComponent);

        var p = t.GetProperty("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null) return p.GetValue(ikPathComponent);

        return null;
    }


    private void ToggleBoolOnIKPath(params string[] possibleNames)
    {
        if (ikPathComponent == null) return;

        var t = ikPathComponent.GetType();

        foreach (var name in possibleNames)
        {
            var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null && f.FieldType == typeof(bool))
            {
                bool current = (bool)f.GetValue(ikPathComponent);
                f.SetValue(ikPathComponent, !current);
                Debug.Log($"[IkPath] {name} = {!current}");
                return;
            }

            var p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.PropertyType == typeof(bool) && p.CanRead && p.CanWrite)
            {
                bool current = (bool)p.GetValue(ikPathComponent);
                p.SetValue(ikPathComponent, !current);
                Debug.Log($"[IkPath] {name} = {!current}");
                return;
            }
        }

        Debug.LogWarning($"[IkPath] Bool member not found: {string.Join(", ", possibleNames)}");
    }

    private void AddToPathList(Component ikTargetComp)
    {
        if (ikPathComponent == null) return;

        var t = ikPathComponent.GetType();

        object pathObj = null;
        var f = t.GetField("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) pathObj = f.GetValue(ikPathComponent);

        if (pathObj == null)
        {
            var p = t.GetProperty("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null) pathObj = p.GetValue(ikPathComponent);
        }

        if (pathObj is IList list)
        {
            if (!list.Contains(ikTargetComp))
                list.Add(ikTargetComp);
        }
        else
        {
            Debug.LogError("[RuntimeIKTargetPrefabSpawner] Could not access IkPath.Path as IList.");
        }
    }

    private GameObject GetLastTargetGameObject()
    {
        if (ikPathComponent == null) return null;

        var t = ikPathComponent.GetType();

        object pathObj = null;
        var f = t.GetField("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) pathObj = f.GetValue(ikPathComponent);

        if (pathObj == null)
        {
            var p = t.GetProperty("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null) pathObj = p.GetValue(ikPathComponent);
        }

        if (pathObj is IList list && list.Count > 0)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var e = list[i];
                if (e is Component c && c != null)
                    return c.gameObject;
            }
        }

        return null;
    }

    private bool TryGetRayHit(out Vector3 point, out Vector3 normal)
    {
        point = default;
        normal = Vector3.up;

        if (xrRayInteractor != null && xrRayInteractor.TryGetCurrent3DRaycastHit(out RaycastHit hit))
        {
            point = hit.point;
            normal = hit.normal;
            return true;
        }

        // Neues Input-System: UnityEngine.Input ist hier nicht mehr zulaessig,
        // weil das Projekt ohne realvirtual Starter auf "New only" steht und
        // die alte API dann wirft. Mouse.current ist null, wenn keine Maus da
        // ist -- in der Brille der Normalfall.
        var maus = UnityEngine.InputSystem.Mouse.current;
        if (desktopCamera != null && maus != null)
        {
            var ray = desktopCamera.ScreenPointToRay(maus.position.ReadValue());
            if (Physics.Raycast(ray, out var hit2, 200f, raycastMask))
            {
                point = hit2.point;
                normal = hit2.normal;
                return true;
            }
        }

        return false;
    }

    private bool TryGetTcpPose(out Vector3 pos, out Quaternion rot)
    {
        pos = default;
        rot = Quaternion.identity;

        var robotIK = GetRobotIKFromPath();
        if (robotIK == null) return false;

        var rt = robotIK.GetType();
        var miPos = rt.GetMethod("GetTCPPosGlobal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var miRot = rt.GetMethod("GetTCPRotGlobal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (miPos == null || miRot == null) return false;

        pos = (Vector3)miPos.Invoke(robotIK, null);
        rot = (Quaternion)miRot.Invoke(robotIK, null);
        return true;
    }

    private IkSolver GetRobotIKFromPath()
    {
        if (ikPathComponent == null)
            return null;

        var t = ikPathComponent.GetType();

        var f = t.GetField("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null)
            return f.GetValue(ikPathComponent) as IkSolver;

        var p = t.GetProperty("RobotIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.CanRead)
            return p.GetValue(ikPathComponent) as IkSolver;

        return null;
    }

    private static Component FindComponentByTypeName(Transform root, string typeName)
    {
        foreach (var c in root.GetComponentsInChildren<Component>(true))
            if (c != null && c.GetType().Name == typeName)
                return c;
        return null;
    }

    private static void SetMemberIfExists(Component comp, string memberName, object value)
    {
        var t = comp.GetType();

        var f = t.GetField(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (f != null) { f.SetValue(comp, value); return; }

        var p = t.GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (p != null && p.CanWrite) p.SetValue(comp, value);
    }

    private static string TryGetStringMember(Component comp, params string[] names)
    {
        var t = comp.GetType();
        foreach (var n in names)
        {
            var f = t.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null && f.FieldType == typeof(string))
                return (string)f.GetValue(comp);

            var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.PropertyType == typeof(string) && p.CanRead)
                return (string)p.GetValue(comp);
        }
        return null;
    }

    private static bool TrySetStringMember(Component comp, string value, params string[] names)
    {
        var t = comp.GetType();
        foreach (var n in names)
        {
            var f = t.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f != null && f.FieldType == typeof(string))
            {
                f.SetValue(comp, value);
                return true;
            }

            var p = t.GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (p != null && p.PropertyType == typeof(string) && p.CanWrite)
            {
                p.SetValue(comp, value);
                return true;
            }
        }
        return false;
    }

    private void BeginHideUIUntilPathFinished()
    {
        if (uiCanvasRoot == null) return;

        // Hide immediately
        uiCanvasRoot.SetActive(false);

        // Restart watcher if already running
        if (pathUiRoutine != null)
            StopCoroutine(pathUiRoutine);

        pathUiRoutine = StartCoroutine(WaitForPathEndThenShowUI());
    }

    private IEnumerator WaitForPathEndThenShowUI()
    {
        // Small delay to ensure IkPath has updated its state
        yield return null;

        // Wait until IkPath reports playback ended
        while (IsIKPathActive())
            yield return null;

        if (uiCanvasRoot != null)
            uiCanvasRoot.SetActive(true);

        pathUiRoutine = null;
    }

    private bool IsIKPathActive()
    {
        if (ikPathComponent == null) return false;

        var t = ikPathComponent.GetType();

        var f = t.GetField("PathIsActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (f != null && f.FieldType == typeof(bool))
            return (bool)f.GetValue(ikPathComponent);

        var p = t.GetProperty("PathIsActive", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (p != null && p.PropertyType == typeof(bool) && p.CanRead)
            return (bool)p.GetValue(ikPathComponent);

        return false;
    }
    public void SetIKPathComponent(Component newIkPath)
    {
        if (pathUiRoutine != null)
        {
            StopCoroutine(pathUiRoutine);
            pathUiRoutine = null;
        }

        ikPathComponent = newIkPath;

        if (moveGizmo == null)
            moveGizmo = FindFirstObjectByType<RuntimeMoveGizmo>();

        if (moveGizmo != null)
        {
            moveGizmo.ForceDeselect();
            moveGizmo.SetIKPathComponent(newIkPath);
        }
    }


    public void ClearPathAndDestroyTargets()
    {
        if (pathUiRoutine != null)
        {
            StopCoroutine(pathUiRoutine);
            pathUiRoutine = null;
        }

        if (moveGizmo != null)
            moveGizmo.ForceDeselect();

        if (ikPathComponent == null) return;

        // Stop old path processing defensively
        if (ikPathComponent is MonoBehaviour mb)
        {
            mb.CancelInvoke();
            mb.StopAllCoroutines();
        }

        RemoveIKPathOnAtPositionSubscriptions();

        // Clear drives/current target like you already do in StartPathNowSafe()
        var t = ikPathComponent.GetType();

        var drivesField = t.GetField("drivesatposition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (drivesField?.GetValue(ikPathComponent) is IList drivesList)
            drivesList.Clear();

        var currentField = t.GetField("CurrentTarget", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (currentField != null)
            currentField.SetValue(ikPathComponent, null);

        // Destroy targets in Path list + clear list
        object pathObj = GetPathObject();
        if (pathObj is IList pathList)
        {
            for (int i = pathList.Count - 1; i >= 0; i--)
            {
                if (pathList[i] is Component c && c != null)
                    Destroy(c.gameObject);

                pathList.RemoveAt(i);
            }
        }
    }

    private bool AreAllTargetsReachable()
    {
        if (ikPathComponent == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] IkPath component is missing.");
            return false;
        }

        var robotIK = GetRobotIKFromPath();
        if (robotIK == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] IkSolver could not be found.");
            return false;
        }

        var pathField = ikPathComponent.GetType().GetField("Path", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (pathField == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Could not access IkPath.Path.");
            return false;
        }

        if (pathField.GetValue(ikPathComponent) is not IEnumerable targets)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] IkPath.Path is empty or invalid.");
            return false;
        }

        var solveIkMethod = robotIK.GetType().GetMethod("SolveIK", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (solveIkMethod == null)
        {
            Debug.LogWarning("[RuntimeIKTargetPrefabSpawner] Could not find IkSolver.SolveIK(IkTarget).");
            return false;
        }

        bool allReachable = true;
        int index = 0;

        foreach (var entry in targets)
        {
            index++;

            if (entry == null)
            {
                Debug.LogWarning($"[RuntimeIKTargetPrefabSpawner] Target #{index} is null.");
                allReachable = false;
                continue;
            }

            if (entry is not IkTarget target)
            {
                Debug.LogWarning($"[RuntimeIKTargetPrefabSpawner] Entry #{index} is not an IkTarget.");
                allReachable = false;
                continue;
            }

            robotIK.Solution = target.Solution;
            // SMART-XR: nur pruefen, nicht fahren. Vorher lief der Roboter
            // bei dieser Pruefung auf jeden Punkt zu (CheckReachable statt SolveIK).
            robotIK.CheckReachable(target);

            if (!target.Reachable)
            {
                Debug.LogWarning($"[RuntimeIKTargetPrefabSpawner] Path start blocked. Target '{target.name}' is not reachable.");
                allReachable = false;
            }
        }

        return allReachable;
    }

}
