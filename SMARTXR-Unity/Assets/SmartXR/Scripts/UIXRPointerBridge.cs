using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

// Bridges XR rays to UI Toolkit pointer events for world-space UIDocuments.
public class UIXRPointerBridge : MonoBehaviour
{
    [Tooltip("The UIDocument to target. If unset, the script will try to find one at runtime.")]
    public UnityEngine.UIElements.UIDocument uiDocument;

    [Tooltip("Transform used as ray origin (typically controller). Raycast goes along its forward axis.")]
    public Transform rayOrigin;

    [Tooltip("Input Action for the select/trigger (use an InputActionReference bound to controller trigger).")]
    public InputActionReference selectAction;

    [Tooltip("Physics layers to hit for UI panels (include the panel's BoxCollider layer).")]
    public LayerMask hitLayer = ~0;

    [Tooltip("Max distance for the raycast")]
    public float maxDistance = 10f;

    [Tooltip("If the controller is within this distance to the panel collider, treat it as a direct touch (meters).")]
    public float touchDistance = 0.06f;

    // internal state
    bool isPressed = false;
    VisualElement root => uiDocument?.rootVisualElement;
    BoxCollider panelCollider;

    int pointerId = 1;
    Vector2 lastPanelPos = Vector2.zero;

    void OnEnable()
    {
        if (uiDocument == null)
            uiDocument = FindObjectOfType<UIDocument>();

        if (uiDocument != null)
        {
            var go = uiDocument.gameObject;
            panelCollider = go.GetComponent<BoxCollider>();
        }

        if (selectAction != null && selectAction.action != null)
            selectAction.action.Enable();
    }

    void TryAutoAssign()
    {
        if (uiDocument == null)
        {
            uiDocument = FindObjectOfType<UIDocument>();
            if (uiDocument != null)
                panelCollider = uiDocument.gameObject.GetComponent<BoxCollider>();
        }

        if (rayOrigin == null)
        {
            // Try to find an ActionBasedController first (XR Interaction Toolkit)
            var abc = FindObjectOfType<ActionBasedController>();
            if (abc != null)
            {
                rayOrigin = abc.transform;

                // try to pull its select/activate InputActionReference via reflection (safe names)
                var t = abc.GetType();
                var propNames = new string[] { "selectAction", "activateAction", "uiPressAction" };
                foreach (var pn in propNames)
                {
                    var prop = t.GetProperty(pn);
                    if (prop != null)
                    {
                        var val = prop.GetValue(abc) as InputActionReference;
                        if (val != null)
                        {
                            selectAction = val;
                            break;
                        }
                    }
                }
            }
        }

        if (rayOrigin == null)
        {
            // fallback: find transforms with 'controller' or 'hand' in the name
            var all = FindObjectsOfType<Transform>();
            foreach (var tr in all)
            {
                string n = tr.name.ToLowerInvariant();
                if (n.Contains("controller") || n.Contains("hand") || n.Contains("xrcontroller") || n.Contains("right") || n.Contains("left"))
                {
                    rayOrigin = tr;
                    break;
                }
            }
        }

        if (selectAction == null)
        {
            // try to find any InputActionReference holder in scene (ActionBasedController checked above)
            var inputRefs = FindObjectsOfType<MonoBehaviour>();
            foreach (var mb in inputRefs)
            {
                var t = mb.GetType();
                var prop = t.GetProperty("selectAction");
                if (prop != null)
                {
                    var val = prop.GetValue(mb) as InputActionReference;
                    if (val != null)
                    {
                        selectAction = val;
                        break;
                    }
                }
            }
        }

        if (selectAction != null && selectAction.action != null)
            selectAction.action.Enable();
    }

    void OnDisable()
    {
        if (selectAction != null && selectAction.action != null)
            selectAction.action.Disable();
    }

    void Update()
    {
        if (rayOrigin == null || uiDocument == null || root == null || panelCollider == null)
            return;

        // read select/trigger
        bool selectNow = false;
        if (selectAction != null && selectAction.action != null)
        {
            float v = selectAction.action.ReadValue<float>();
            selectNow = v > 0.5f;
        }

        // raycast (include trigger colliders). If no ray hit, we'll check proximity to the panel and
        // treat a close controller as a direct touch.
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        bool didHit = Physics.Raycast(ray, out RaycastHit hit, maxDistance, hitLayer, QueryTriggerInteraction.Collide);
        Vector3 hitPoint = default;
        bool haveHitPoint = false;

        if (didHit && hit.collider == panelCollider)
        {
            hitPoint = hit.point;
            haveHitPoint = true;
        }
        else
        {
            // If ray didn't hit the panel, consider proximity touch: closest point on the panel to the controller.
            Vector3 closest = panelCollider.ClosestPoint(rayOrigin.position);
            float dist = Vector3.Distance(closest, rayOrigin.position);
            if (dist <= touchDistance)
            {
                hitPoint = closest;
                haveHitPoint = true;
            }
        }

        if (haveHitPoint)
        {
            // convert hit.point to local panel coordinates
            Vector3 local = panelCollider.transform.InverseTransformPoint(hitPoint);
            Vector3 size = Vector3.Scale(panelCollider.size, panelCollider.transform.lossyScale);

            // normalized coordinates (0..1)
            float nx = (local.x / size.x) + 0.5f;
            float ny = (local.y / size.y) + 0.5f;

            // UI Toolkit uses top-left origin for visual coordinates where y increases downwards.
            float px = Mathf.Clamp01(nx) * root.layout.width;
            float py = Mathf.Clamp01(1f - ny) * root.layout.height;

            Vector2 panelPos = new Vector2(px, py);

            // synthesize PointerMove: create pooled event then populate fields
            var move = PointerMoveEvent.GetPooled();
            SetEventField(move, "position", panelPos);
            SetEventField(move, "localPosition", panelPos);
            SetEventField(move, "pointerId", pointerId);
            root.SendEvent(move);

            // handle press/release transitions
            if (selectNow && !isPressed)
            {
                isPressed = true;
                var down = PointerDownEvent.GetPooled();
                SetEventField(down, "position", panelPos);
                SetEventField(down, "localPosition", panelPos);
                SetEventField(down, "pointerId", pointerId);
                SetEventField(down, "button", 0);
                root.SendEvent(down);
            }
            else if (!selectNow && isPressed)
            {
                isPressed = false;
                var up = PointerUpEvent.GetPooled();
                SetEventField(up, "position", panelPos);
                SetEventField(up, "localPosition", panelPos);
                SetEventField(up, "pointerId", pointerId);
                SetEventField(up, "button", 0);
                root.SendEvent(up);
            }

            lastPanelPos = panelPos;
        }
        else
        {
            // no hit, if pressed we should still release
            if (!selectNow && isPressed)
            {
                isPressed = false;
                // use last known panel position for release
                var up = PointerUpEvent.GetPooled();
                SetEventField(up, "position", lastPanelPos);
                SetEventField(up, "localPosition", lastPanelPos);
                SetEventField(up, "pointerId", pointerId);
                SetEventField(up, "button", 0);
                root.SendEvent(up);
            }
        }
    }

    void SetEventField(object evt, string fieldName, object value)
    {
        if (evt == null) return;
        var t = evt.GetType();
        var prop = t.GetProperty(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (prop != null)
        {
            var set = prop.GetSetMethod(true);
            if (set != null)
            {
                try { set.Invoke(evt, new object[] { value }); return; } catch { }
            }
        }

        // fallback: try field
        var fld = t.GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        if (fld != null)
        {
            try { fld.SetValue(evt, value); } catch { }
        }
    }
}
