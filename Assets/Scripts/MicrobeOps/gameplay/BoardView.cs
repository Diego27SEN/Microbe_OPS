using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MicrobeOps.Core;
using UnityEngine;

// Solo dibuja. Un BoardView por tablero.
// Capas (Order in Layer): fondo -10, organismo 0, casilla tapada 1, hit/miss 2.
public class BoardView : MonoBehaviour
{
    public Gridmanager grid;
    public GameObject hitPrefab;      // marcador de impacto
    public GameObject missPrefab;     // marcador de agua
    public GameObject organismPrefab; // trozo de organismo (una por casilla)
    public GameObject revealPrefab;   // marcador de "casilla revelada" (eventos, opcional)

    [Header("Casillas tapadas (niebla)")]
    public GameObject coverPrefab;    // cuadrado opaco 1x1
    public Color coverColorA = new Color(0.55f, 0.15f, 0.20f, 1f);
    public Color coverColorB = new Color(0.62f, 0.20f, 0.26f, 1f);
    public float coverPadding = 0.04f;
    public float popDuration = 0.18f; // lo que tarda en romperse la casilla

    private readonly Dictionary<Vector2Int, GameObject> covers = new Dictionary<Vector2Int, GameObject>();
    private readonly Dictionary<Vector2Int, GameObject> discoveredArtwork = new Dictionary<Vector2Int, GameObject>();
    private readonly HashSet<string> revealed = new HashSet<string>();
    // T5: el Core identifica cada organismo por su Def.Id; así redibujar uno no deja piezas viejas.
    private readonly Dictionary<string, List<GameObject>> ownObjects = new Dictionary<string, List<GameObject>>();
    private readonly List<GameObject> previewObjects = new List<GameObject>();
    private bool coversBuilt;
    private bool ownVisible;
    private static readonly Dictionary<string, Sprite> artwork = new Dictionary<string, Sprite>();
    private static Sprite square;

    private void Start()
    {
        EnsureCovers();
        DrawGrid();
    }

    private static Sprite Square
    {
        get
        {
            if (square == null)
            {
                var white = Texture2D.whiteTexture;
                square = Sprite.Create(white, new Rect(0, 0, white.width, white.height),
                    new Vector2(0.5f, 0.5f), white.width);
            }
            return square;
        }
    }

    private void DrawGrid()
    {
        if (grid == null) return;
        var bottom = grid.BottomLeft;
        float width = grid.cols * grid.cellSize;
        float height = grid.rows * grid.cellSize;
        const float thickness = 0.015f;
        for (int x = 0; x <= grid.cols; x++)
            DrawGridLine(bottom + new Vector3(x * grid.cellSize, height / 2f), new Vector3(thickness, height, 1f));
        for (int y = 0; y <= grid.rows; y++)
            DrawGridLine(bottom + new Vector3(width / 2f, y * grid.cellSize), new Vector3(width, thickness, 1f));
    }

    private void DrawGridLine(Vector3 center, Vector3 size)
    {
        var line = new GameObject("Línea de cuadrícula");
        line.transform.position = center;
        line.transform.localScale = size;
        line.transform.SetParent(transform, true);
        var renderer = line.AddComponent<SpriteRenderer>();
        renderer.sprite = Square;
        renderer.sortingOrder = -1;
        renderer.color = new Color(0.74f, 0.87f, 0.95f, 0.31f);
    }

    // ---------- Niebla ----------

    private void EnsureCovers()
    {
        if (coversBuilt) return;
        coversBuilt = true;
        if (coverPrefab == null || grid == null) return;

        float size = grid.cellSize - coverPadding;
        for (int x = 0; x < grid.cols; x++)
            for (int y = 0; y < grid.rows; y++)
            {
                var c = new Vector2Int(x, y);
                var go = Spawn(coverPrefab, c);
                go.transform.localScale = new Vector3(size, size, 1f);

                var sr = go.GetComponent<SpriteRenderer>();
                if (sr != null)
                {
                    sr.color = (x + y) % 2 == 0 ? coverColorA : coverColorB;
                    sr.sortingOrder = 1;
                }

                go.SetActive(!ownVisible);
                covers[c] = go;
            }
    }

    // Rompe la casilla tapada y deja ver lo que hay debajo
    public void RevealCell(Vector2Int c)
    {
        EnsureCovers();
        if (!covers.TryGetValue(c, out var go)) return;
        covers.Remove(c);
        if (go != null) StartCoroutine(Pop(go));
    }

    private IEnumerator Pop(GameObject go)
    {
        Vector3 start = go.transform.localScale;
        float t = 0f;
        while (t < popDuration && go != null)
        {
            t += Time.deltaTime;
            go.transform.localScale = Vector3.Lerp(start, Vector3.zero, t / popDuration);
            yield return null;
        }
        if (go != null) Destroy(go);
    }

    // ---------- Disparos ----------

    public void ShowShot(Vector2Int c, ShotKind r, bool playSound = true, OrganismDef hitOrganism = null)
    {
        RevealCell(c);
        bool hit = r != ShotKind.Miss;
        bool showDiscovered = hit && !ownVisible && ShowDiscoveredArtwork(c, hitOrganism);
        var marker = Spawn(r == ShotKind.Miss ? missPrefab : hitPrefab, c);
        if (marker != null && hit && (ownVisible || showDiscovered))
        {
            marker.transform.position += new Vector3(0.34f, 0.34f) * grid.cellSize;
            marker.transform.localScale *= 0.25f;
        }
        if (playSound && marker != null) StartCoroutine(AnimateMarker(marker.transform));
        if (playSound) SoundManager.Play(r == ShotKind.Miss ? SoundManager.Cue.Miss : SoundManager.Cue.Hit);
    }

    private static IEnumerator AnimateMarker(Transform marker)
    {
        Vector3 restingScale = marker.localScale;
        for (float time = 0f; time < 0.22f && marker != null; time += Time.unscaledDeltaTime)
        {
            float progress = time / 0.22f;
            float arrival = Mathf.SmoothStep(0.55f, 1f, progress);
            marker.localScale = restingScale * (arrival + 0.32f * Mathf.Sin(Mathf.PI * progress));
            yield return null;
        }
        if (marker != null) marker.localScale = restingScale;
    }

    // Revela un organismo completo (cuando lo hunden)
    public void ShowOrganism(PlacedOrganism o)
    {
        if (o?.Def == null || !revealed.Add(o.Def.Id)) return;
        foreach (var c in o.Cells())
        {
            var cell = new Vector2Int(c.X, c.Y);
            RevealCell(cell);
            ShowDiscoveredArtwork(cell, o.Def);
        }
    }

    private bool ShowDiscoveredArtwork(Vector2Int cell, OrganismDef organism)
    {
        if (organism == null) return false;
        if (discoveredArtwork.ContainsKey(cell)) return true;
        var sprite = GetArtwork(organism.Id);
        if (sprite == null) return false;

        var go = new GameObject(organism.Name + " descubierto");
        go.transform.position = grid.CellToWorld(cell);
        float scale = 0.76f * grid.cellSize / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
        go.transform.localScale = new Vector3(scale, scale, 1f);
        go.transform.SetParent(transform, true);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = 2;
        go.SetActive(!ownVisible);
        discoveredArtwork.Add(cell, go);
        return true;
    }

    // ---------- Organismos propios ----------

    // Dibuja los organismos PROPIOS (se pueden ocultar con SetOwnVisible)
    // También sirve para redibujar un organismo después de moverlo.
    public void ShowOwn(PlacedOrganism o)
    {
        if (o?.Def == null) return;
        string id = o.Def.Id;

        if (ownObjects.TryGetValue(id, out var old))
            foreach (var go in old)
                if (go != null) Destroy(go);

        var list = new List<GameObject>();
        var sprite = GetArtwork(id);
        foreach (var c in o.Cells())
        {
            var go = Spawn(organismPrefab, new Vector2Int(c.X, c.Y));
            if (go == null) continue;
            if (go.TryGetComponent<SpriteRenderer>(out var tile))
            {
                tile.sprite = Square;
                go.transform.localScale = Vector3.one * (grid.cellSize * 0.91f);
                tile.color = o.Def.Side == Side.WhiteCells
                    ? new Color(0.26f, 0.84f, 1f, 0.29f)
                    : new Color(0.95f, 0.43f, 0.66f, 0.29f);
            }
            go.SetActive(ownVisible);
            list.Add(go);
        }
        if (sprite != null) list.Add(SpawnArtwork(o, sprite));
        ownObjects[id] = list;
    }

    private static Sprite GetArtwork(string id)
    {
        if (artwork.TryGetValue(id, out var sprite)) return sprite;
        var texture = Resources.Load<Texture2D>("Organisms/" + id);
        if (texture == null) return null;
        texture.filterMode = FilterMode.Point;
        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f);
        artwork.Add(id, sprite);
        return sprite;
    }

    private GameObject SpawnArtwork(PlacedOrganism organism, Sprite sprite)
    {
        var shape = organism.Def.Shape;
        var first = new Vector2(shape.Min(c => c.X), shape.Min(c => c.Y));
        var last = new Vector2(shape.Max(c => c.X), shape.Max(c => c.Y));
        var rotation = Quaternion.Euler(0f, 0f, organism.Rotation * 90f);
        var center = grid.CellToWorld(new Vector2Int(organism.Origin.X, organism.Origin.Y));
        var footprint = (last - first + Vector2.one) * grid.cellSize;
        float scale = 0.91f * Mathf.Min(footprint.x / sprite.bounds.size.x, footprint.y / sprite.bounds.size.y);

        var go = new GameObject(organism.Def.Name);
        go.transform.SetPositionAndRotation(center + rotation * ((Vector3)((first + last) * 0.5f) * grid.cellSize), rotation);
        go.transform.localScale = new Vector3(scale, scale, 1f);
        go.transform.SetParent(transform, true);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = 1;
        go.SetActive(ownVisible);
        return go;
    }

    // Borra los organismos propios dibujados (para volver a colocarlos al randomizar)
    public void ClearOwn()
    {
        foreach (var list in ownObjects.Values)
            foreach (var go in list)
                if (go != null) Destroy(go);
        ownObjects.Clear();
    }

    // ---------- Vista previa (para reubicar) ----------

    public void SetPreview(IEnumerable<Vector2Int> cells, Color color)
    {
        ClearPreview();
        var prefab = revealPrefab != null ? revealPrefab : coverPrefab;
        if (prefab == null || grid == null) return;

        float size = grid.cellSize - coverPadding;
        foreach (var c in cells)
        {
            var go = Spawn(prefab, c);
            go.transform.localScale = new Vector3(size, size, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = color;
                sr.sortingOrder = 3;
            }
            previewObjects.Add(go);
        }
    }

    public void ClearPreview()
    {
        foreach (var go in previewObjects)
            if (go != null) Destroy(go);
        previewObjects.Clear();
    }

    // Visible: se ven tus organismos y se quita la niebla. Oculto: vuelve la niebla.
    public void SetOwnVisible(bool visible)
    {
        EnsureCovers();
        ownVisible = visible;
        foreach (var list in ownObjects.Values)
            foreach (var go in list)
                if (go != null) go.SetActive(visible);
        foreach (var cover in covers.Values)
            if (cover != null) cover.SetActive(!visible);
        foreach (var piece in discoveredArtwork.Values)
            if (piece != null) piece.SetActive(!visible);
    }

    public void ShowReveal(Vector2Int c) => Spawn(revealPrefab, c);

    private GameObject Spawn(GameObject prefab, Vector2Int c)
    {
        if (prefab == null) return null;
        return Instantiate(prefab, grid.CellToWorld(c), Quaternion.identity, transform);
    }
}
