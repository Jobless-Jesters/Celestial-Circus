using UnityEngine;

// Thin highlight that rides along the top of a tightrope. Copies the positions the rope already
// computed each frame; the rope's own renderer, collider and colours are left alone.
[RequireComponent(typeof(LineRenderer))]
public class RopeHighlight : MonoBehaviour
{
    [SerializeField] private LineRenderer rope;
    [SerializeField] private float lift = 0.12f;

    private LineRenderer line;
    private Tightrope2 tightrope;
    private float restWidth;
    private Vector3[] points = new Vector3[0];

    private void Awake()
    {
        line = GetComponent<LineRenderer>();
        tightrope = GetComponentInParent<Tightrope2>();
        restWidth = line.widthMultiplier;
    }

    private void LateUpdate()
    {
        if (rope == null) return;
        // Step aside while charging so the rope's own charge colours and flashing stay fully readable
        bool charging = tightrope != null && tightrope.tightropeTimer > 0f;
        line.widthMultiplier = Mathf.MoveTowards(line.widthMultiplier, charging ? 0f : restWidth, restWidth * 8f * Time.deltaTime);
        int n = rope.positionCount;
        if (points.Length != n) { points = new Vector3[n]; line.positionCount = n; }
        rope.GetPositions(points);
        for (int i = 0; i < n; i++) points[i].y += lift;
        line.SetPositions(points);
    }
}
