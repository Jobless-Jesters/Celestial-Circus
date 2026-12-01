using UnityEngine;

// Thin highlight that rides along the top of a tightrope. Copies the positions the rope already
// computed each frame; the rope's own renderer, collider and colours are left alone.
[RequireComponent(typeof(LineRenderer))]
public class RopeHighlight : MonoBehaviour
{
    [SerializeField] private LineRenderer rope;
    [SerializeField] private float lift = 0.12f;

    private LineRenderer line;
    private Vector3[] points = new Vector3[0];

    private void Awake() { line = GetComponent<LineRenderer>(); }

    private void LateUpdate()
    {
        if (rope == null) return;
        int n = rope.positionCount;
        if (points.Length != n) { points = new Vector3[n]; line.positionCount = n; }
        rope.GetPositions(points);
        for (int i = 0; i < n; i++) points[i].y += lift;
        line.SetPositions(points);
    }
}
