using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public sealed class MapView
{
    const float MapZoom = 1.7f;
    static readonly Vector2 NodeSize = new Vector2(0.078125f, 0.138889f);
    Vector2 _extent;

    static Vector2 MapPosition(Vector2 position) =>
        new Vector2(position.x / UIScale.Reference.x, position.y / UIScale.Reference.y) * MapZoom;

    Vector2 NodeAnchor(Vector2 position)
    {
        Vector2 point = MapPosition(position);
        return Vector2.one * 0.5f + new Vector2(point.x / _extent.x, point.y / _extent.y);
    }

    readonly RectTransform _panel;
    readonly System.Action<MapNode> _onNodeClicked;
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

    // 현재 노드(진행 위치)가 뷰포트 중앙에 오도록 스크롤. 시작 전이면 START(레이어0).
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

        var go = UIBuilder.NewUI("MapContent", _panel, typeof(RectTransform));
        _content = (RectTransform)go.transform;
        Vector2 max = Vector2.zero;
        foreach (var node in state.nodes)
        {
            Vector2 position = MapPosition(node.uiPosition);
            max = Vector2.Max(max, new Vector2(Mathf.Abs(position.x), Mathf.Abs(position.y)));
        }
        _extent = max * 2f + NodeSize + new Vector2(0.125f, 0.222222f);
        Vector2 viewport = _panel.anchorMax - _panel.anchorMin;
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

        go.GetComponent<Image>().color = GetNodeColor(node.type, isAvailable, isCompleted);

        Button btn = go.GetComponent<Button>();
        btn.interactable = isAvailable;
        if (isAvailable)
            btn.onClick.AddListener(() => _onNodeClicked(node));

        CreateLabel(go.transform, GetNodeLabel(node.type));
    }

    void CreateLabel(Transform parent, string text)
    {
        GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        labelGo.transform.SetParent(parent, false);
        Text label = labelGo.GetComponent<Text>();
        label.text = text;
        label.alignment = TextAnchor.MiddleCenter;
        label.fontSize = 40;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.color = Color.white;
        label.font = UIFont.Regular;
        UIBuilder.Stretch(label.rectTransform);
        labelGo.AddComponent<SingleLineLabel>();
    }

    Color GetNodeColor(NodeType type, bool available, bool completed)
    {
        if (completed) return new Color(0.3f, 0.3f, 0.3f, 1f);
        if (!available) return new Color(0.4f, 0.4f, 0.4f, 0.7f);

        switch (type)
        {
            case NodeType.Start: return new Color(0.8f, 0.8f, 0.8f);
            case NodeType.Battle: return new Color(0.7f, 0.3f, 0.3f);
            case NodeType.Elite: return new Color(0.5f, 0.1f, 0.6f);
            case NodeType.Shop: return new Color(0.85f, 0.7f, 0.2f);
            case NodeType.Boss: return new Color(0.3f, 0.05f, 0.05f);
            case NodeType.Rest: return new Color(0.3f, 0.6f, 0.4f);
            case NodeType.Event: return new Color(0.25f, 0.5f, 0.7f);
            default: return Color.white;
        }
    }

    string GetNodeLabel(NodeType type)
    {
        switch (type)
        {
            case NodeType.Start: return "START";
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
