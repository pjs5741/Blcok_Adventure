using UnityEngine;
using UnityEngine.UI;

//--- 2026-06-29 호버 툴팁. 어디서든 TooltipUI.Instance.ShowTip(제목, 본문) / HideTip() 호출.
// 자체 ScreenSpaceOverlay 캔버스(최상위)에 자동크기 패널을 만들고 마우스를 따라다닌다. 최초 호출 시 지연 생성.
public class TooltipUI : MonoBehaviour
{
    static TooltipUI _instance;
    public static TooltipUI Instance
    {
        get
        {
            if (_instance == null)
            {
                var go = new GameObject("TooltipUI");
                _instance = go.AddComponent<TooltipUI>();
            }
            return _instance;
        }
    }

    RectTransform _panel;
    Vector2 _lastCanvasSize;
    Canvas _canvas;
    Text _title, _body;
    bool _visible;
    RectTransform _keywordAnchor;
    int _keywordFrame = -1;

    void Awake()
    {
        if (_instance != null && _instance != this) { Destroy(gameObject); return; }
        _instance = this;
        Build();
        HideTip();
    }

    void Build()
    {
        var font = UIFont.Regular;

        var canvasGO = new GameObject("TooltipCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;   // 항상 최상위
        UIScale.Configure(canvasGO.GetComponent<CanvasScaler>());   //--- 2026-07-03 해상도 스케일 통일
        _canvas = canvas;

        var panelGO = UIBuilder.NewUI("Panel", canvasGO.transform, typeof(RectTransform), typeof(Image));
        _panel = (RectTransform)panelGO.transform;
        UIBuilder.SetRect(_panel, new Vector2(0f, 1f), new Vector2(0.3125f, 0.3f), Vector2.up);
        var bg = panelGO.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.06f, 0.09f, 0.96f);
        bg.raycastTarget = false;

        _title = NewText("Title", panelGO.transform, font, 48, FontStyle.Bold, new Color(0.97f, 0.86f, 0.5f));
        _body = NewText("Body", panelGO.transform, font, 40, FontStyle.Normal, new Color(0.9f, 0.9f, 0.9f));
        UIBuilder.SetAnchors(_title.rectTransform, new Vector2(0.047f, 0.7f), new Vector2(0.953f, 0.94f));
        UIBuilder.SetAnchors(_body.rectTransform, new Vector2(0.047f, 0.06f), new Vector2(0.953f, 0.66f));
    }

    void LayoutContent()
    {
        _panel.ForceUpdateRectTransforms();
        // 내용에 필요한 줄 수로 높이를 정하되, 결과는 캔버스 높이의 비율이다.
        float titleHeight = _title.preferredHeight / UIScale.Reference.y;
        float bodyHeight = _body.preferredHeight / UIScale.Reference.y;
        float height = Mathf.Clamp(titleHeight + bodyHeight + 0.055f, 0.12f, 0.7f);
        UIBuilder.SetRect(_panel, Vector2.up, new Vector2(0.3125f, height), Vector2.up);
        float titleBottom = 1f - 0.02f / height - titleHeight / height;
        UIBuilder.SetAnchors(_title.rectTransform, new Vector2(0.047f, titleBottom), new Vector2(0.953f, 1f - 0.02f / height));
        UIBuilder.SetAnchors(_body.rectTransform, new Vector2(0.047f, 0.02f / height), new Vector2(0.953f, titleBottom - 0.015f / height));
        _lastCanvasSize = ((RectTransform)_canvas.transform).rect.size;
    }

    Text NewText(string name, Transform parent, Font font, int size, FontStyle style, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font; t.fontSize = size; t.fontStyle = style; t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = 16;
        t.resizeTextMaxSize = size;
        t.raycastTarget = false;
        return t;
    }

    public void ShowTip(string title, string body)
    {
        if (_keywordFrame >= 0) return;
        ShowContent(title, body);
        PositionAtMouse();
    }

    public void ShowKeyword(RectTransform card, string title, string body)
    {
        _keywordAnchor = card;
        _keywordFrame = Time.frameCount;
        ShowContent(title, body);
        PositionBesideCard();
    }

    void ShowContent(string title, string body)
    {
        if (_panel == null) return;
        _title.text = title;
        _body.text = body;
        _visible = true;
        _panel.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        LayoutContent();
    }

    public void HideTip()
    {
        _keywordAnchor = null;
        _keywordFrame = -1;
        _visible = false;
        if (_panel != null) _panel.gameObject.SetActive(false);
    }

    // 인스턴스가 이미 있을 때만 숨김 (종료/비활성 중 새 인스턴스 생성 방지)
    public static void HideIfShown()
    {
        if (_instance != null) _instance.HideTip();
    }

    public static void HideHover()
    {
        if (_instance != null && _instance._keywordFrame < 0) _instance.HideTip();
    }

    void LateUpdate()
    {
        if (!_visible) return;
        if (_lastCanvasSize != ((RectTransform)_canvas.transform).rect.size) LayoutContent();
        if (_keywordFrame < 0)
        {
            PositionAtMouse();
            return;
        }
        if (_keywordAnchor == null || !_keywordAnchor.gameObject.activeInHierarchy
            || (Time.frameCount != _keywordFrame && Input.GetMouseButtonDown(0)))
        {
            HideTip();
            return;
        }
        PositionBesideCard();
    }

    void PositionBesideCard()
    {
        var parentCanvas = _keywordAnchor.GetComponentInParent<Canvas>();
        Camera camera = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? parentCanvas.worldCamera : null;
        Vector2 left = RectTransformUtility.WorldToScreenPoint(camera,
            _keywordAnchor.TransformPoint(new Vector3(_keywordAnchor.rect.xMin, _keywordAnchor.rect.yMax)));
        Vector2 right = RectTransformUtility.WorldToScreenPoint(camera,
            _keywordAnchor.TransformPoint(new Vector3(_keywordAnchor.rect.xMax, _keywordAnchor.rect.yMax)));
        Vector2 size = _panel.anchorMax - _panel.anchorMin;
        const float gap = 0.012f;
        float x = right.x / Screen.width + gap;
        if (x + size.x > 1f) x = left.x / Screen.width - size.x - gap;
        var position = new Vector2(Mathf.Clamp(x, 0f, 1f - size.x), Mathf.Clamp(right.y / Screen.height, size.y, 1f));
        UIBuilder.SetRect(_panel, position, size, Vector2.up);
    }

    void PositionAtMouse()
    {
        Vector2 mouse = new Vector2(Input.mousePosition.x / Mathf.Max(1, Screen.width),
            Input.mousePosition.y / Mathf.Max(1, Screen.height));
        Vector2 size = _panel.anchorMax - _panel.anchorMin;
        Vector2 position = mouse + new Vector2(0.0083f, -0.0148f);
        position.x = Mathf.Clamp(position.x, 0f, 1f - size.x);
        position.y = Mathf.Clamp(position.y, size.y, 1f);
        UIBuilder.SetRect(_panel, position, size, Vector2.up);
    }
}
