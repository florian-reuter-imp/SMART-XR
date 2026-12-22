using UnityEngine;

public class GroundClamp : MonoBehaviour
{
    [Tooltip("Minimum height above world Y=0 (or your ground plane).")]
    public float minY = 0.0f;

    [Tooltip("Optional offset, e.g. sphere radius so it rests ON the floor.")]
    public float yOffset = 0.05f;

    void LateUpdate()
    {
        var p = transform.position;
        float floorY = minY + yOffset;
        if (p.y < floorY)
        {
            p.y = floorY;
            transform.position = p;
        }
    }
}
