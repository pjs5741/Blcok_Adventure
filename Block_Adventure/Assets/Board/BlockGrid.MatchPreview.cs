using System.Collections.Generic;
using UnityEngine;

public partial class BlockGrid
{
    readonly List<(Transform left, Transform right)> _linePreviewMarkers = new List<(Transform left, Transform right)>();
    readonly List<SpriteRenderer> _colorPreviewEdges = new List<SpriteRenderer>();
    static Sprite _matchPreviewSprite;
    Transform _matchPreviewOwner;
    readonly List<SpriteRenderer> _lineCutPreviews = new();

    public void ShowMatchPreview(Transform piece)
    {
        _matchPreviewOwner = piece;
        HideLineCutPreview();
        if (IsBlind || IsBusy)
        {
            HideUnusedMatchMarkers(0, 0);
            return;
        }

        if (TryGetLineCut(piece, out var cut)) ShowLineCutPreview(cut);

        var projection = ProjectPlacement(piece);
        var colorMatches = GetColorMatchBlocks(projection);
        int lineCount = 0, edgeCount = 0;
        for (int y = 0; y < data.height; y++)
        {
            if (IsLineClearable(projection, y)) ShowLinePreviewMarker(lineCount++, y);
            for (int x = 0; x < data.width; x++)
            {
                if (IsReflectionColumn(x)) continue;
                Transform block = projection[x, y];
                if (block == null || !colorMatches.Contains(block)) continue;

                int color = GetColorID(block);
                foreach (Vector2Int direction in MatchDirections)
                {
                    int nx = x + direction.x, ny = y + direction.y;
                    if (IsValidIndex(nx, ny) && !IsReflectionColumn(nx))
                    {
                        Transform neighbor = projection[nx, ny];
                        if (neighbor != null && colorMatches.Contains(neighbor) && GetColorID(neighbor) == color)
                            continue;
                    }
                    ShowColorPreviewEdge(edgeCount++, new Vector2(x, y), direction, color);
                }
            }
        }
        HideUnusedMatchMarkers(lineCount, edgeCount);
    }

    public void ClearMatchPreview(Transform piece)
    {
        if (_matchPreviewOwner != piece) return;
        _matchPreviewOwner = null;
        HideLineCutPreview();
        HideUnusedMatchMarkers(0, 0);
    }

    void ShowLineCutPreview((bool vertical, int first, int last) cut)
    {
        int visibleWidth = IsMirrored ? MirrorStart : data.width;
        int marker = 0;
        for (int lane = cut.first; lane <= cut.last; lane++)
        {
            if (cut.vertical && IsReflectionColumn(lane)) continue;
            if (marker == _lineCutPreviews.Count)
            {
                var preview = CreateMatchPreviewBar(transform, $"LineCutPreview_{marker}");
                var color = BlockColors.Get(BlockColors.LineCutter);
                color.a = 0.42f;
                preview.color = color;
                _lineCutPreviews.Add(preview);
            }

            var beam = _lineCutPreviews[marker++];
            beam.transform.position = cut.vertical
                ? new Vector3(lane, (data.height - 1) * 0.5f, -0.15f)
                : new Vector3((visibleWidth - 1) * 0.5f, lane, -0.15f);
            beam.transform.localScale = cut.vertical
                ? new Vector3(0.78f, data.height, 1f)
                : new Vector3(visibleWidth, 0.78f, 1f);
            beam.gameObject.SetActive(true);
        }
    }

    void HideLineCutPreview()
    {
        foreach (var beam in _lineCutPreviews)
            beam.gameObject.SetActive(false);
    }

    Transform[,] ProjectPlacement(Transform piece)
    {
        var projection = (Transform[,])data.gridArray.Clone();
        foreach (Transform cell in piece)
        {
            int x = Mathf.RoundToInt(cell.position.x);
            int y = Mathf.RoundToInt(cell.position.y);
            if (IsValidIndex(x, y)) projection[x, y] = cell;
        }

        // Locking a bomb clears its neighbors before either match is checked.
        foreach (Vector2Int cell in GetBombBlastCells(projection, out _))
            projection[cell.x, cell.y] = null;
        return projection;
    }

    void ShowLinePreviewMarker(int index, int row)
    {
        if (index == _linePreviewMarkers.Count)
            _linePreviewMarkers.Add((CreateLinePreviewMarker("LinePreviewLeft"), CreateLinePreviewMarker("LinePreviewRight")));

        var markers = _linePreviewMarkers[index];
        markers.left.position = new Vector3(-0.79f, row, -0.15f);
        markers.right.position = new Vector3(data.width - 0.21f, row, -0.15f);
        markers.left.gameObject.SetActive(true);
        markers.right.gameObject.SetActive(!IsMirrored);
    }

    void ShowColorPreviewEdge(int index, Vector2 cell, Vector2Int direction, int color)
    {
        if (index == _colorPreviewEdges.Count)
            _colorPreviewEdges.Add(CreateMatchPreviewBar(transform, "ColorPreviewEdge"));

        var edge = _colorPreviewEdges[index];
        bool atMirrorSeam = IsReflectionColumn((int)cell.x + 1);
        float offset = atMirrorSeam && direction == Vector2Int.right ? 0.43f : 0.49f;
        Vector2 position = cell + (Vector2)direction * offset;
        edge.transform.position = new Vector3(position.x, position.y, -0.16f);
        float width = atMirrorSeam ? 0.98f : 1.07f;
        edge.transform.localScale = direction.x == 0 ? new Vector3(width, 0.12f, 1f) : new Vector3(0.12f, 1.07f, 1f);
        // Give the white sword blocks a cool edge so the outline is visible against their fill.
        edge.color = color == BlockColors.MinEffect ? new Color(0.42f, 0.86f, 1f)
            : Color.Lerp(BlockColors.Get(color), Color.white, 0.57f);
        edge.gameObject.SetActive(true);
    }

    void HideUnusedMatchMarkers(int lineCount, int edgeCount)
    {
        for (int i = lineCount; i < _linePreviewMarkers.Count; i++)
        {
            var markers = _linePreviewMarkers[i];
            markers.left.gameObject.SetActive(false);
            markers.right.gameObject.SetActive(false);
        }
        for (int i = edgeCount; i < _colorPreviewEdges.Count; i++)
            _colorPreviewEdges[i].gameObject.SetActive(false);
    }

    Transform CreateLinePreviewMarker(string name)
    {
        var marker = new GameObject(name).transform;
        marker.SetParent(transform, false);
        AddGoldBar(marker, Vector2.zero, new Vector2(0.17f, 0.74f));
        AddGoldBar(marker, new Vector2(0, 0.34f), new Vector2(0.34f, 0.11f));
        AddGoldBar(marker, new Vector2(0, -0.34f), new Vector2(0.34f, 0.11f));
        return marker;
    }

    static void AddGoldBar(Transform parent, Vector2 position, Vector2 size)
    {
        var renderer = CreateMatchPreviewBar(parent, "Gold");
        renderer.transform.localPosition = position;
        renderer.transform.localScale = new Vector3(size.x, size.y, 1f);
        renderer.color = new Color(1f, 0.84f, 0.43f);
    }

    static SpriteRenderer CreateMatchPreviewBar(Transform parent, string name)
    {
        if (_matchPreviewSprite == null)
            _matchPreviewSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one / 2f, 1f);

        var bar = new GameObject(name, typeof(SpriteRenderer));
        bar.transform.SetParent(parent, false);
        var renderer = bar.GetComponent<SpriteRenderer>();
        renderer.sprite = _matchPreviewSprite;
        renderer.sortingOrder = 12;
        return renderer;
    }
}
