using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public sealed class MapView
{
    const float MapZoom = 1.7f;
    static readonly Vector2 NodeSize = new Vector2(0.078125f, 0.138889f);
    Vector2 _extent;
    float _verticalPositionScale;

    static Vector2 MapPosition(Vector2 position) =>
        new Vector2(position.x / UIScale.Reference.x, position.y / UIScale.Reference.y) * MapZoom;

    Vector2 NodeAnchor(Vector2 position)
    {
        Vector2 point = MapPosition(position);
        return Vector2.one * 0.5f + new Vector2(point.x / _extent.x, point.y * _verticalPositionScale / _extent.y);
    }

    readonly RectTransform _panel;
    readonly System.Action<MapNode> _onNodeClicked;
    readonly Dictionary<NodeType, Sprite> _nodeIcons = new Dictionary<NodeType, Sprite>();
    RectTransform _content;

    public MapView(RectTransform panel, System.Action<MapNode> onNodeClicked)
    {
        _panel = panel;
        _onNodeClicked = onNodeClicked;
    }

    public void Build(MapState state)
    {
        if (_panel == null) { Debug.LogError("MapPanel 못 찾음"); return; }

        var content = EnsureMapContent(state);
        foreach (Transform child in content) Object.Destroy(child.gameObject);

        var available = new HashSet<int>(state.GetAvailableNextNodes());

        // 연결선을 먼저 그려 노드 뒤에 배치한다.
        foreach (var node in state.nodes)
            foreach (int nextId in node.nextNodeIds)
            {
                var next = state.GetNode(nextId);
                if (next == null) continue;
                CreateEdge(node.uiPosition, next.uiPosition, node.id == state.currentNodeId);
            }

        foreach (var node in state.nodes)
            CreateNodeButton(node, available.Contains(node.id), state.completedNodeIds.Contains(node.id));

        ScrollToCurrent(state);
    }

    // 현재 노드(진행 위치)가 뷰포트 중앙에 오도록 스크롤. 시작 전이면 첫 전투(레이어0).
    void ScrollToCurrent(MapState state)
    {
        var scroll = _panel.GetComponent<ScrollRect>();
        if (scroll == null || _content == null) return;

        MapNode target = state.GetNode(state.currentNodeId);
        if (target == null) target = state.nodes.Find(n => n.layer == 0);
        if (target == null) return;

        Canvas.ForceUpdateCanvases();
        Vector2 anchor = NodeAnchor(target.uiPosition);
        scroll.horizontalNormalizedPosition = CenteredScrollPosition(anchor.x, _content.rect.width, _panel.rect.width, 0f);
        scroll.verticalNormalizedPosition = CenteredScrollPosition(anchor.y, _content.rect.height, _panel.rect.height, 0.5f);
    }

    static float CenteredScrollPosition(float position, float contentSize, float viewportSize, float fallback)
    {
        float scrollableSize = contentSize - viewportSize;
        if (scrollableSize <= 1f) return fallback;
        float contentPosition = position * contentSize;
        return Mathf.Clamp01((contentPosition - viewportSize * 0.5f) / scrollableSize);
    }

    RectTransform EnsureMapContent(MapState state)
    {
        if (_content != null) return _content;

        var scroll = _panel.GetComponent<ScrollRect>() ?? _panel.gameObject.AddComponent<ScrollRect>();
        if (_panel.GetComponent<RectMask2D>() == null) _panel.gameObject.AddComponent<RectMask2D>();
        if (_panel.GetComponent<Graphic>() == null)
        {
            var dragSurface = _panel.gameObject.AddComponent<Image>();
            dragSurface.color = Color.clear;
            dragSurface.canvasRenderer.cullTransparentMesh = false;
        }

        var go = UIBuilder.NewUI("MapContent", _panel, typeof(RectTransform));
        _content = (RectTransform)go.transform;
        Vector2 max = Vector2.zero;
        foreach (var node in state.nodes)
        {
            Vector2 position = MapPosition(node.uiPosition);
            max = Vector2.Max(max, new Vector2(Mathf.Abs(position.x), Mathf.Abs(position.y)));
        }
        Vector2 viewport = _panel.anchorMax - _panel.anchorMin;
        const float verticalPadding = 0.04f;
        float verticalSpan = 2f * max.y;
        _verticalPositionScale = Mathf.Clamp((viewport.y - NodeSize.y - verticalPadding) / Mathf.Max(verticalSpan, 0.01f), 0.8f, 1f);
        _extent = new Vector2(2f * max.x + NodeSize.x + 0.125f,
            Mathf.Max(viewport.y, verticalSpan * _verticalPositionScale + NodeSize.y + verticalPadding));
        Vector2 contentSize = new Vector2(_extent.x / Mathf.Max(viewport.x, 0.01f),
            _extent.y / Mathf.Max(viewport.y, 0.01f));
        UIBuilder.SetRect(_content, Vector2.one * 0.5f, contentSize, Vector2.one * 0.5f);

        scroll.content = _content;
        scroll.viewport = _panel;
        scroll.horizontal = true;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        return _content;
    }

    void CreateEdge(Vector2 from, Vector2 to, bool highlight)
    {
        var go = UIBuilder.NewUI("Edge", _content, typeof(RectTransform), typeof(AnchorLine));
        UIBuilder.Stretch((RectTransform)go.transform);
        var line = go.GetComponent<AnchorLine>();
        line.color = highlight ? new Color(1f, 0.85f, 0.3f, 0.95f) : new Color(0.5f, 0.5f, 0.55f, 0.5f);
        line.SetEndpoints(NodeAnchor(from), NodeAnchor(to), highlight ? 0.011f : 0.0065f);
    }

    void CreateNodeButton(MapNode node, bool isAvailable, bool isCompleted)
    {
        var go = UIBuilder.NewUI($"Node_{node.id}", _content, typeof(RectTransform), typeof(Image), typeof(Button));

        RectTransform rt = go.GetComponent<RectTransform>();
        UIBuilder.SetRect(rt, NodeAnchor(node.uiPosition),
            new Vector2(NodeSize.x / _extent.x, NodeSize.y / _extent.y), Vector2.one * 0.5f);

        Button btn = go.GetComponent<Button>();
        btn.interactable = isAvailable;
        if (isAvailable)
            btn.onClick.AddListener(() => _onNodeClicked(node));

        var displayType = node.type == NodeType.Start ? NodeType.Battle : node.type;
        if (!_nodeIcons.TryGetValue(displayType, out Sprite sprite))
        {
            sprite = Resources.Load<Sprite>($"MapNodes/{displayType}");
            _nodeIcons.Add(displayType, sprite);
        }

        var hitArea = go.GetComponent<Image>();
        hitArea.color = sprite != null ? Color.clear : new Color(0.12f, 0.16f, 0.2f, 0.95f);
        hitArea.canvasRenderer.cullTransparentMesh = false;

        Color labelColor = isAvailable ? new Color(1f, 0.88f, 0.56f)
            : isCompleted ? new Color(0.66f, 0.72f, 0.76f) : new Color(0.83f, 0.87f, 0.92f);
        var label = UIBuilder.Text(rt, "Label", node.mirrorGuardian ? "거울 보스" : GetNodeLabel(displayType), 29, labelColor, TextAnchor.MiddleCenter);
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.gameObject.AddComponent<Shadow>().effectColor = new Color(0.02f, 0.03f, 0.05f, 1f);
        if (sprite != null)
        {
            Color tint = isAvailable ? Color.white
                : isCompleted ? new Color(0.48f, 0.54f, 0.60f) : new Color(0.70f, 0.74f, 0.80f);
            var icon = UIBuilder.Image(rt, "Icon", tint);
            icon.transform.SetAsFirstSibling();
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIBuilder.SetAnchors(icon.rectTransform, new Vector2(0.06f, 0.23f), new Vector2(0.94f, 0.98f));
            if (isAvailable)
            {
                var outline = icon.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.73f, 0.3f, 0.72f);
                outline.effectDistance = new Vector2(2f, 2f);
            }

            btn.targetGraphic = icon;
            var colors = btn.colors;
            colors.highlightedColor = new Color(1f, 0.94f, 0.75f);
            colors.disabledColor = Color.white;
            btn.colors = colors;
            UIBuilder.SetAnchors(label.rectTransform, Vector2.zero, new Vector2(1f, 0.23f));
        }
        label.gameObject.AddComponent<SingleLineLabel>().maxFontSize = 29;
    }

    string GetNodeLabel(NodeType type)
    {
        switch (type)
        {
            case NodeType.Battle: return "전투";
            case NodeType.Elite: return "엘리트";
            case NodeType.Shop: return "상점";
            case NodeType.Boss: return "보스";
            case NodeType.Rest: return "휴식";
            case NodeType.Event: return "이벤트";
            default: return "?";
        }
    }

    public void ShowEmote(string from, int nodeId)
    {
        if (_content == null) return;
        var target = _content.Find($"Node_{nodeId}");
        if (target == null) return;
        var label = UIBuilder.Text(target, "Emote", $"{from} 여기!", 30, new Color(1f, 0.9f, 0.4f), TextAnchor.MiddleCenter);
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        var rect = label.rectTransform;
        UIBuilder.SetRect(rect, new Vector2(0.5f, 1.0533f),
            new Vector2(1.3333f, 0.2933f), new Vector2(0.5f, 0f));
        Object.Destroy(label.gameObject, 2.5f);
    }

}
