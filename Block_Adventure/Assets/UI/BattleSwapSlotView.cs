using UnityEngine;
using UnityEngine.UI;

public sealed class BattleSwapSlotView
{
    static readonly Color Gold = new(0.79f, 0.63f, 0.40f);
    static Sprite _lockSprite;
    static Sprite _holdKey;
    static Sprite _pocketKey;

    readonly RectTransform _root;
    readonly RectTransform _mini;
    readonly Image _lock;
    readonly Text _state;
    readonly Text _action;
    readonly Image _statePlate;
    readonly Image _key;
    readonly TooltipTarget _tip;
    readonly string _label;
    readonly string _instruction;
    string _shape;
    int _color;

    public Vector3 Position { set => _root.position = value; }

    public BattleSwapSlotView(Transform parent, bool pocket)
    {
        _label = pocket ? "아이템 주머니" : "홀드";
        _instruction = pocket ? "놓으면 소모" : "보관·교체";
        var accent = pocket ? new Color(0.88f, 0.68f, 0.78f) : new Color(0.69f, 0.81f, 0.88f);
        var panelColor = pocket ? new Color(0.15f, 0.09f, 0.15f) : new Color(0.08f, 0.13f, 0.17f);
        var root = UIBuilder.NewUI(pocket ? "PocketSlot" : "HoldSlot", parent,
            typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        _root = (RectTransform)root.transform;
        const float pixels = 180f;
        _root.sizeDelta = Vector2.one * pixels;
        _root.localScale = Vector3.one * (Tuning.SwapSlotSize / pixels);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        canvas.sortingOrder = 6;

        var edge = UIBuilder.Image(_root, "Frame", accent);
        _tip = edge.gameObject.AddComponent<TooltipTarget>();
        var surface = UIBuilder.Image(edge.transform, "Surface", panelColor);
        UIBuilder.SetAnchors(surface.rectTransform, Vector2.one * 0.022f, Vector2.one * 0.978f);
        surface.raycastTarget = false;

        var content = UIBuilder.NewUI("Contents", _root, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<CanvasGroup>();
        content.blocksRaycasts = false;
        var header = UIBuilder.Image(content.transform, "Header", Color.Lerp(panelColor, accent, 0.19f));
        UIBuilder.SetAnchors(header.rectTransform, new Vector2(0.022f, 0.72f), new Vector2(0.978f, 0.978f));
        _key = UIBuilder.Image(header.transform, "Keycap", Color.white);
        _key.sprite = pocket ? (_pocketKey ??= CreateKeycap("V")) : (_holdKey ??= CreateKeycap("C"));
        _key.preserveAspect = true;
        UIBuilder.SetAnchors(_key.rectTransform, new Vector2(0.038f, 0.03f), new Vector2(0.31f, 0.97f));

        var title = UIBuilder.Text(header.transform, "Label", _label, pocket ? 20 : 27, accent, TextAnchor.MiddleLeft);
        title.font = UIFont.Bold;
        title.resizeTextForBestFit = pocket;
        title.resizeTextMinSize = 16;
        title.resizeTextMaxSize = 20;
        UIBuilder.SetAnchors(title.rectTransform, new Vector2(0.35f, 0f), new Vector2(0.98f, 1f));

        _mini = UIBuilder.FindOrCreateRect(content.transform, "Block", new Vector2(0.04f, 0.19f), new Vector2(0.96f, 0.72f));
        _lock = UIBuilder.Image(content.transform, "Padlock", Color.white);
        _lock.sprite = GetLockSprite();
        _lock.preserveAspect = true;
        UIBuilder.SetAnchors(_lock.rectTransform, new Vector2(0.27f, 0.24f), new Vector2(0.73f, 0.68f));

        _action = UIBuilder.Text(content.transform, "Action", _instruction, 20, accent, TextAnchor.MiddleLeft);
        _action.verticalOverflow = VerticalWrapMode.Overflow;
        UIBuilder.SetAnchors(_action.rectTransform, new Vector2(0.07f, 0.034f), new Vector2(0.68f, 0.18f));
        _statePlate = UIBuilder.Image(content.transform, "StatePlate", Color.Lerp(panelColor, accent, 0.28f));
        UIBuilder.SetAnchors(_statePlate.rectTransform, new Vector2(0.69f, 0.036f), new Vector2(0.94f, 0.18f));
        _state = UIBuilder.Text(content.transform, "State", "", 19, Color.white, TextAnchor.MiddleCenter);
        _state.verticalOverflow = VerticalWrapMode.Overflow;
        UIBuilder.SetAnchors(_state.rectTransform, new Vector2(0.69f, 0.036f), new Vector2(0.94f, 0.18f));
    }

    public void Show(string shape, int color, bool locked, bool used, string state = null)
    {
        _lock.gameObject.SetActive(locked);
        _mini.gameObject.SetActive(!locked);
        _key.color = used || locked ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
        _action.text = locked ? "유물 필요" : _instruction;
        _state.text = state ?? "";
        _statePlate.gameObject.SetActive(!string.IsNullOrEmpty(state));

        if (shape != _shape || color != _color)
        {
            foreach (Transform child in _mini)
            {
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
            if (shape != null) ShapeMiniView.Build(_mini, shape, color, 0.95f, showIcons: true);
            _shape = shape;
            _color = color;
        }

        _tip.title = !locked && shape != null ? $"{_label} · {BlockColors.Name(color)}" : _label;
        _tip.body = locked ? "예비주머니 유물이 있어야 홀드를 쓸 수 있습니다."
            : shape != null ? BlockColors.Desc(color) : "";
    }

    static Sprite CreateKeycap(string key)
    {
        const int size = 25;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        var brass = new Color32(204, 151, 64, 255);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x);
                int dy = Mathf.Min(y, size - 1 - y);
                int edge = Mathf.Min(Mathf.Min(dx, dy), dx + dy - 4);
                Color32 shade;
                if (edge < 0)
                    shade = new Color32(0, 0, 0, 0);
                else if (edge == 0)
                    shade = new Color32(14, 16, 23, 255);
                else if (edge == 1)
                    shade = y > size / 2 ? brass : new Color32(111, 73, 37, 255);
                else if (edge <= 3)
                    shade = new Color32(28, 31, 40, 255);
                else if (edge == 4)
                    shade = y > size / 2 ? new Color32(90, 104, 117, 255) : new Color32(41, 49, 61, 255);
                else
                    shade = new Color32(46, 55, 66, 255);
                texture.SetPixel(x, y, shade);
            }
        }

        string[] glyph = key == "C"
            ? new[] { ".###.", "##..#", "##...", "##...", "##..#", ".###." }
            : new[] { "##.##", "##.##", "##.##", ".###.", ".###.", "..#.." };
        for (int y = 0; y < glyph.Length; y++)
            for (int x = 0; x < glyph[y].Length; x++)
                if (glyph[y][x] == '#')
                    for (int row = 0; row < 2; row++)
                        for (int col = 0; col < 2; col++)
                            texture.SetPixel(7 + x * 2 + col, 17 - y * 2 - row, brass);

        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        sprite.name = $"{key} Keycap";
        return sprite;
    }

    static Sprite GetLockSprite()
    {
        if (_lockSprite != null) return _lockSprite;
        string[] rows =
        {
            "....#####....",
            "...#+++++#...",
            "..#+#...#+#..",
            "..#+#...#+#..",
            "..#+#...#+#..",
            ".###########.",
            "#+++++++++++#",
            "#++++###++++#",
            "#++++###++++#",
            "#+++++#+++++#",
            "#+++++#+++++#",
            "#+++++++++++#",
            ".###########."
        };
        int size = rows.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, size - 1 - y, rows[y][x] switch
                {
                    '+' => Gold,
                    '#' => new Color(0.34f, 0.23f, 0.16f),
                    _ => Color.clear
                });
        texture.Apply(false, true);
        _lockSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        return _lockSprite;
    }
}
