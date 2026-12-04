using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Draws a lit highlight along the walkable top of a platform or tilemap, plus a soft contact shadow
// behind it. Geometry is read from the existing collider / tiles, so it always matches what the player
// can stand on. Purely visual: it never writes to colliders, tiles or sprites.
[ExecuteAlways]
[DisallowMultipleComponent]
public class TopEdgeLight : MonoBehaviour
{
    [SerializeField] private Material edgeMaterial;
    [SerializeField] private Material shadowMaterial;
    [SerializeField] private Color rimColor = new Color(0.56f, 0.65f, 0.85f, 0.55f);
    [SerializeField] private Color shadowColor = new Color(0.01f, 0.015f, 0.05f, 0.5f);
    [Header("World units")]
    [SerializeField] private float rimThickness = 0.14f;
    [SerializeField] private float washDepth = 1.1f;
    [SerializeField, Range(0f, 1f)] private float washStrength = 0.28f;
    [SerializeField] private float shadowDepth = 1.6f;
    [Tooltip("Filler tiles that should stay invisible against the dark")]
    [SerializeField] private string[] ignoreSprites = { "black_tile" };
    [Header("Form shading (tilemaps only)")]
    [SerializeField, Range(0f, 1f)] private float undersideShade = 0f;
    [SerializeField] private float undersideDepth = 1.8f;
    [SerializeField, Range(0f, 1f)] private float interiorShade = 0f;
    [SerializeField, Range(0f, 1f)] private float sideShade = 0f;
    [Tooltip("-1 key light from the left, 1 from the right, 0 from both")]
    [SerializeField, Range(-1, 1)] private int keyFrom = 0;
    [Header("Sorting")]
    [SerializeField] private string edgeLayer = "Platforms";
    [SerializeField] private int edgeOrder = 2;
    [SerializeField] private string shadowLayer = "DecorBack";
    [SerializeField] private int shadowOrder = 20;

    private static readonly RaycastHit2D[] hits = new RaycastHit2D[16];
    private readonly List<GameObject> built = new List<GameObject>();
    private readonly List<Vector3> verts = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<int> tris = new List<int>();

    private bool started;

    // First build waits for Start so colliders are registered
    private void Start() { started = true; Rebuild(); }
    private void OnEnable() { if (started) Rebuild(); }
    private void OnDisable() { Clear(); }

    public void Rebuild()
    {
        Clear();
        if (edgeMaterial == null) return;
        var tops = new List<Vector3>();     // x0, x1, y  (world)
        var bottoms = new List<Vector3>();
        Collect(tops, bottoms);
        if (tops.Count == 0) return;

        foreach (Vector3 t in tops)
        {
            // thin bright rim with tapered ends, then a wide faint wash falling down the face
            float taper = Mathf.Min(0.35f, (t.y - t.x) * 0.2f);
            Color full = rimColor, none = rimColor; none.a = 0f;
            Strip(t.x, t.y, t.z, t.z - rimThickness * 0.5f, full, full, taper);
            Strip(t.x, t.y, t.z - rimThickness * 0.5f, t.z - rimThickness, full, none, taper);
            Color wash = rimColor; wash.a *= washStrength;
            if (washDepth > 0f) Strip(t.x, t.y, t.z - rimThickness * 0.5f, t.z - washDepth, wash, none, taper);
        }
        var tiles = GetComponent<Tilemap>();
        if (tiles != null) SideRims(tiles);
        Emit("TopEdge (generated)", edgeMaterial, edgeLayer, edgeOrder);

        if (shadowMaterial == null) return;
        if (tiles != null) FormShade(tiles);
        Emit("FormShade (generated)", shadowMaterial, edgeLayer, edgeOrder - 1);

        if (shadowDepth <= 0f) return;
        foreach (Vector3 b in bottoms)
        {
            Color none = shadowColor; none.a = 0f;
            Strip(b.x, b.y, b.z, b.z - shadowDepth * 0.45f, shadowColor, shadowColor * new Color(1, 1, 1, 0.35f), 0.5f);
            Strip(b.x, b.y, b.z - shadowDepth * 0.45f, b.z - shadowDepth, shadowColor * new Color(1, 1, 1, 0.35f), none, 0.5f);
        }
        Emit("ContactShadow (generated)", shadowMaterial, shadowLayer, shadowOrder);
    }

    private void Collect(List<Vector3> tops, List<Vector3> bottoms)
    {
        var map = GetComponent<Tilemap>();
        if (map != null) { CollectTiles(map, tops, bottoms); return; }

        var box = GetComponent<BoxCollider2D>();
        if (box == null) return;
        Vector2 c = box.offset, h = box.size * 0.5f;
        Vector3 a = transform.TransformPoint(c + new Vector2(-h.x, h.y));
        Vector3 b = transform.TransformPoint(c + new Vector2(h.x, h.y));
        if (Mathf.Abs(a.y - b.y) > 0.05f) return; // rotated pieces are not walkable tops
        Vector3 d = transform.TransformPoint(c + new Vector2(0, -h.y));
        float x0 = Mathf.Min(a.x, b.x), x1 = Mathf.Max(a.x, b.x);
        tops.Add(new Vector3(x0, x1, Mathf.Max(a.y, d.y)));
        bottoms.Add(new Vector3(x0, x1, Mathf.Min(a.y, d.y)));
    }

    private void CollectTiles(Tilemap map, List<Vector3> tops, List<Vector3> bottoms)
    {
        BoundsInt r = map.cellBounds;
        for (int y = r.yMin; y < r.yMax; y++)
        {
            Run(map, r, y, 1, tops);
            Run(map, r, y, -1, bottoms);
        }
    }

    // Merge neighbouring exposed cells at the same height into one horizontal run
    private void Run(Tilemap map, BoundsInt r, int y, int side, List<Vector3> into)
    {
        bool running = false;
        float x0 = 0f, x1 = 0f, height = 0f;
        for (int x = r.xMin; x <= r.xMax; x++)
        {
            var cell = new Vector3Int(x, y, 0);
            bool open = x < r.xMax && Lit(map, cell) && !map.HasTile(new Vector3Int(x, y + side, 0));
            float a = 0f, b = 0f, h = 0f;
            if (open) Surface(map, cell, side, out a, out b, out h);
            bool joins = open && running && Mathf.Abs(h - height) < 0.02f;
            if (running && !joins) { into.Add(new Vector3(x0, x1, height)); running = false; }
            if (!open) continue;
            if (!running) { x0 = a; height = h; running = true; }
            x1 = b;
        }
    }

    private bool Lit(Tilemap map, Vector3Int cell)
    {
        Sprite s = map.GetSprite(cell);
        return s != null && System.Array.IndexOf(ignoreSprites, s.name) < 0;
    }

    // Full-cell blocks only; planks and other thin pieces are left alone
    private bool Block(Tilemap map, int x, int y)
    {
        var cell = new Vector3Int(x, y, 0);
        Sprite s = map.GetSprite(cell);
        return s != null && Lit(map, cell) && Mathf.Abs(s.bounds.center.y) < 0.1f && s.bounds.size.y > 0.9f;
    }

    // Thin light on the vertical faces that point at the key light
    private void SideRims(Tilemap map)
    {
        if (sideShade <= 0f) return;
        Color rim = rimColor, none = rimColor; rim.a *= 0.3f; none.a = 0f;
        BoundsInt r = map.cellBounds;
        for (int y = r.yMin; y < r.yMax; y++)
        for (int x = r.xMin; x < r.xMax; x++)
        {
            if (!Block(map, x, y)) continue;
            Vector3 a = map.CellToWorld(new Vector3Int(x, y, 0)), b = map.CellToWorld(new Vector3Int(x + 1, y + 1, 0));
            if (keyFrom <= 0 && !Block(map, x - 1, y)) Quad(a.x, a.x + 0.5f, b.y, a.y, rim, none, none, rim);
            if (keyFrom >= 0 && !Block(map, x + 1, y)) Quad(b.x - 0.5f, b.x, b.y, a.y, none, rim, rim, none);
        }
    }

    // Darkens undersides, faces turned from the key light, and the inside of large masses
    private void FormShade(Tilemap map)
    {
        if (undersideShade <= 0f && interiorShade <= 0f && sideShade <= 0f) return;
        BoundsInt r = map.cellBounds;
        int w = r.size.x, h = r.size.y;
        var depth = new int[w + 2, h + 2];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) depth[x + 1, y + 1] = Block(map, r.xMin + x, r.yMin + y) ? 9 : 0;
        for (int pass = 0; pass < 4; pass++)
            for (int y = 1; y <= h; y++) for (int x = 1; x <= w; x++)
            {
                if (depth[x, y] == 0) continue;
                int m = 9;
                for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) m = Mathf.Min(m, depth[x + i, y + j]);
                depth[x, y] = Mathf.Min(depth[x, y], m + 1);
            }

        Color none = shadowColor; none.a = 0f;
        for (int y = 1; y <= h; y++) for (int x = 1; x <= w; x++)
        {
            if (depth[x, y] == 0) continue;
            int cx = r.xMin + x - 1, cy = r.yMin + y - 1;
            Vector3 a = map.CellToWorld(new Vector3Int(cx, cy, 0)), b = map.CellToWorld(new Vector3Int(cx + 1, cy + 1, 0));
            if (interiorShade > 0f)
                Quad(a.x, b.x, b.y, a.y, Corner(depth, x - 1, y), Corner(depth, x, y), Corner(depth, x, y - 1), Corner(depth, x - 1, y - 1));
            if (undersideShade > 0f && depth[x, y - 1] == 0)
            {
                Color dark = shadowColor; dark.a = undersideShade;
                Quad(a.x, b.x, a.y + undersideDepth, a.y, none, none, dark, dark);
            }
            if (sideShade > 0f && keyFrom != 0)
            {
                Color dark = shadowColor; dark.a = sideShade;
                if (keyFrom < 0 && depth[x + 1, y] == 0) Quad(b.x - 2.2f, b.x, b.y, a.y, none, dark, dark, none);
                if (keyFrom > 0 && depth[x - 1, y] == 0) Quad(a.x, a.x + 2.2f, b.y, a.y, dark, none, none, dark);
            }
        }
    }

    // Shade at the corner shared by cells (x,y), (x+1,y), (x,y+1), (x+1,y+1)
    private Color Corner(int[,] depth, int x, int y)
    {
        int m = Mathf.Min(Mathf.Min(depth[x, y], depth[x + 1, y]), Mathf.Min(depth[x, y + 1], depth[x + 1, y + 1]));
        Color c = shadowColor;
        c.a = interiorShade * Mathf.Clamp01(m / 2.5f);
        return c;
    }

    // Tile outlines are generated by Unity and not exposed on the sprite, so measure the real collider
    // surface with a read-only raycast. Thin planks then get their edge where the player actually stands.
    private static void Surface(Tilemap map, Vector3Int cell, int side, out float x0, out float x1, out float height)
    {
        Vector3 min = map.CellToWorld(cell), max = map.CellToWorld(cell + new Vector3Int(1, 1, 0));
        x0 = min.x; x1 = max.x;
        height = side > 0 ? max.y : min.y;
        float size = max.y - min.y;
        var origin = new Vector2((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f + side * size * 0.9f);
        int n = Physics2D.RaycastNonAlloc(origin, new Vector2(0f, -side), hits, size * 1.4f, 1 << map.gameObject.layer);
        float best = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            if (hits[i].collider.gameObject != map.gameObject || hits[i].distance >= best) continue;
            best = hits[i].distance;
            height = hits[i].point.y;
        }
    }

    private void Strip(float x0, float x1, float yTop, float yBottom, Color top, Color bottom, float taper)
    {
        Color clearTop = top, clearBottom = bottom; clearTop.a = 0f; clearBottom.a = 0f;
        float m0 = x0 + taper, m1 = x1 - taper;
        Quad(x0, m0, yTop, yBottom, clearTop, top, bottom, clearBottom);
        Quad(m0, m1, yTop, yBottom, top, top, bottom, bottom);
        Quad(m1, x1, yTop, yBottom, top, clearTop, clearBottom, bottom);
    }

    private void Quad(float xa, float xb, float yt, float yb, Color tl, Color tr, Color br, Color bl)
    {
        int i = verts.Count;
        verts.Add(new Vector3(xa, yt)); verts.Add(new Vector3(xb, yt)); verts.Add(new Vector3(xb, yb)); verts.Add(new Vector3(xa, yb));
        colors.Add(tl); colors.Add(tr); colors.Add(br); colors.Add(bl);
        tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
    }

    private void Emit(string label, Material material, string layer, int order)
    {
        if (verts.Count == 0) return;
        var go = new GameObject(label) { hideFlags = HideFlags.HideAndDontSave };
        go.transform.SetParent(transform, false);
        // Vertices are in world units relative to this object, so undo the parent's scale and rotation
        Matrix4x4 toLocal = transform.worldToLocalMatrix;
        float z = transform.position.z;
        for (int i = 0; i < verts.Count; i++) verts[i] = toLocal.MultiplyPoint3x4(new Vector3(verts[i].x, verts[i].y, z - 0.01f));
        var mesh = new Mesh { name = label, hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(verts); mesh.SetColors(colors); mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.sortingLayerName = layer;
        mr.sortingOrder = order;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        built.Add(go);
        verts.Clear(); colors.Clear(); tris.Clear();
    }

    private void Clear()
    {
        foreach (GameObject go in built)
        {
            if (go == null) continue;
            Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) { Destroy(mesh); Destroy(go); }
            else { DestroyImmediate(mesh); DestroyImmediate(go); }
        }
        built.Clear(); verts.Clear(); colors.Clear(); tris.Clear();
    }
}
