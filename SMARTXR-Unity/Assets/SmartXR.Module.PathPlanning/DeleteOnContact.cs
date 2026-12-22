using UnityEngine;

/// <summary>
/// Deletes the target when it touches a configured delete zone (by tag or layer).
/// Attach this to the spawned target prefab.
/// </summary>
public class DeleteOnContact : MonoBehaviour
{
    [Header("Delete Zone Filter")]
    [SerializeField] private string deleteZoneTag = "DeleteZone";
    [SerializeField] private LayerMask deleteZoneLayers = 0; // optional

    [Header("Reference (optional)")]
    [SerializeField] private RuntimeIKTargetPrefabSpawner spawner;

    private void Awake()
    {
        // Fallback: find spawner in scene if not assigned
        if (spawner == null)
            spawner = FindFirstObjectByType<RuntimeIKTargetPrefabSpawner>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (ShouldDelete(other.gameObject))
            TryDeleteSelf();
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (ShouldDelete(collision.gameObject))
            TryDeleteSelf();
    }

    private bool ShouldDelete(GameObject other)
    {
        if (!string.IsNullOrEmpty(deleteZoneTag) && other.CompareTag(deleteZoneTag))
            return true;

        if (deleteZoneLayers.value != 0)
        {
            int otherLayerMask = 1 << other.layer;
            if ((deleteZoneLayers.value & otherLayerMask) != 0)
                return true;
        }

        return false;
    }

    private void TryDeleteSelf()
    {
        if (spawner == null)
        {
            // As a last resort, just destroy (but then the path list might keep a null reference)
            Destroy(gameObject);
            return;
        }

        spawner.DeleteTarget(gameObject);
    }
}
