using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public sealed class MonsterBestiaryView : MonoBehaviour
{
    static readonly Color Ink = new Color(0.20f, 0.12f, 0.075f);
    static readonly Color FadedInk = new Color(0.37f, 0.23f, 0.15f);
    static readonly Color ButtonColor = new Color(0.25f, 0.15f, 0.10f);
    static readonly Color Selected = new Color(0.43f, 0.29f, 0.15f);
    static MonsterBestiaryView _instance;

    MonsterProfile[] _profiles;
    readonly List<Button> _patterns = new List<Button>();
    readonly List<Button> _pages = new List<Button>();
    Image _portrait;
    Text _monsterName, _discovery, _patternName, _description, _counterplay;
    RectTransform _patternRow;
    GameObject _mirrorExample;

    public static void Open()
    {
        if (_instance != null) return;
        var root = new GameObject("MonsterBestiary", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        UIScale.Configure(root.GetComponent<CanvasScaler>());
        _instance = root.AddComponent<MonsterBestiaryView>();
        _instance.Build();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape) && !GameSettingsUI.IsOpen) Close();
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    void Close() => Destroy(gameObject);

    void Build()
    {
        var shade = UIBuilder.Image(transform, "Backdrop", new Color(0.014f, 0.018f, 0.026f, 0.94f));
        var area = UIBuilder.NewUI("BookArea", shade.transform, typeof(RectTransform));
        UIBuilder.SetAnchors((RectTransform)area.transform, new Vector2(0.03f, 0.07f), new Vector2(0.97f, 0.98f));
        var art = UIBuilder.Image(area.transform, "Book", Color.white);
        var frame = art.rectTransform;
        art.sprite = Resources.Load<Sprite>("Bestiary/open-book");
        art.raycastTarget = false;
        var aspect = art.gameObject.AddComponent<AspectRatioFitter>();
        aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspect.aspectRatio = art.sprite != null ? art.sprite.rect.width / art.sprite.rect.height : 1.5f;

        Label(frame, "Heading", "몬스터 도감", 43, FadedInk, TextAnchor.MiddleCenter, .115f, .78f, .455f, .867f, bold: true);
        _monsterName = Label(frame, "MonsterName", "", 50, Ink, TextAnchor.MiddleCenter, .112f, .67f, .45f, .775f, bold: true);
        _portrait = UIBuilder.Image(frame, "Portrait", Color.white);
        _portrait.preserveAspect = true;
        _portrait.raycastTarget = false;
        UIBuilder.SetAnchors(_portrait.rectTransform, new Vector2(.158f, .28f), new Vector2(.40f, .66f));
        _discovery = Label(frame, "Discovery", "", 27, FadedInk, TextAnchor.MiddleCenter, .125f, .17f, .44f, .27f);

        _patternName = Label(frame, "PatternName", "", 43, Ink, TextAnchor.MiddleLeft, .552f, .76f, .877f, .857f, bold: true);
        _description = Label(frame, "Description", "", 28, Ink, TextAnchor.UpperLeft, .553f, .59f, .878f, .74f);
        _counterplay = Label(frame, "Counterplay", "", 26, FadedInk, TextAnchor.UpperLeft, .553f, .43f, .878f, .58f);
        _mirrorExample = BuildMirrorExample(frame);
        _patternRow = (RectTransform)UIBuilder.NewUI("Patterns", frame, typeof(RectTransform)).transform;
        UIBuilder.SetAnchors(_patternRow, new Vector2(.55f, .115f), new Vector2(.884f, .197f));

        var close = MakeButton(frame, "CloseBestiary", "닫기", 23, Close);
        UIBuilder.SetAnchors((RectTransform)close.transform, new Vector2(.845f, .866f), new Vector2(.907f, .923f));

        _profiles = MonsterRegistry.GetBestiaryProfiles();
        int firstSeen = System.Array.FindIndex(_profiles, profile => MonsterBestiary.HasEncountered(profile.codexId));
        var pageBar = (RectTransform)UIBuilder.NewUI("Pages", shade.transform, typeof(RectTransform)).transform;
        UIBuilder.SetAnchors(pageBar, new Vector2(.21f, .024f), new Vector2(.79f, .085f));
        for (int i = 0; i < _profiles.Length; i++)
        {
            int index = i;
            var profile = _profiles[index];
            var button = MakeButton(pageBar, "Page_" + profile.codexId,
                MonsterBestiary.HasEncountered(profile.codexId) ? profile.name : "?", 24, () => ShowPage(index));
            float width = 1f / _profiles.Length;
            UIBuilder.SetAnchors((RectTransform)button.transform, new Vector2(i * width + .006f, 0f),
                new Vector2((i + 1) * width - .006f, 1f));
            _pages.Add(button);
        }
        ShowPage(Mathf.Max(0, firstSeen));
    }

    void ShowPage(int index)
    {
        for (int i = 0; i < _pages.Count; i++)
            _pages[i].GetComponent<Image>().color = i == index ? Selected : ButtonColor;
        foreach (var button in _patterns)
        {
            button.gameObject.SetActive(false);
            Destroy(button.gameObject);
        }
        _patterns.Clear();

        var profile = _profiles[index];
        bool seen = MonsterBestiary.HasEncountered(profile.codexId);
        _monsterName.text = seen ? profile.name : "미발견";
        _portrait.sprite = seen ? Resources.Load<Sprite>("Bestiary/" + (profile.leavesResidue ? "zombie" : profile.codexId)) : null;
        _portrait.color = profile.leavesResidue ? profile.tint : Color.white;
        _portrait.enabled = _portrait.sprite != null;

        var intents = MonsterBestiary.PatternsFor(profile);
        var observed = intents.FindAll(intent => MonsterBestiary.HasObserved(profile.codexId, intent));
        _discovery.text = seen ? $"관찰한 패턴 {observed.Count} / {intents.Count}" : "전투에서 만나면 기록돼요";
        if (seen && profile.leavesResidue) _discovery.text = "표시된 블록은 처치 전에 지우면 잔해가 남지 않는다";
        if (observed.Count == 0)
        {
            _patternName.text = "관찰 기록";
            _description.text = "전투에서 몬스터가 사용한 패턴이 여기에 기록돼요.";
            _counterplay.text = "";
            _mirrorExample.SetActive(false);
            return;
        }

        float slotWidth = 1f / Mathf.Max(7, observed.Count);
        for (int i = 0; i < observed.Count; i++)
        {
            MonsterIntent intent = observed[i];
            int selected = i;
            var button = MakeButton(_patternRow, "Intent_" + intent, null, 0, () => ShowPattern(intent, selected));
            UIBuilder.SetAnchors((RectTransform)button.transform,
                new Vector2(i * slotWidth + .006f, 0f), new Vector2((i + 1) * slotWidth - .006f, 1f));
            var icon = UIBuilder.Image(button.transform, "Icon", Color.white);
            icon.sprite = MonsterHud.IntentSprite(intent) ?? PlaceholderSprite.Rainbow;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIBuilder.SetAnchors(icon.rectTransform, new Vector2(.09f, .10f), new Vector2(.91f, .90f));
            var tooltip = button.gameObject.AddComponent<TooltipTarget>();
            tooltip.title = MonsterHud.IntentTitle(intent);
            _patterns.Add(button);
        }
        ShowPattern(observed[0], 0);
    }

    void ShowPattern(MonsterIntent intent, int selected)
    {
        for (int i = 0; i < _patterns.Count; i++)
            _patterns[i].GetComponent<Image>().color = i == selected ? Selected : ButtonColor;
        bool mirror = intent == MonsterIntent.Mirror;
        _patternName.text = MonsterHud.IntentTitle(intent);
        _description.text = mirror
            ? $"{Monster.MirrorDuration}턴 동안 오른쪽에 왼쪽의 반사가 보인다. 착지와 매칭은 실제 칸에서 판정한다."
            : MonsterHud.IntentDesc(intent);
        _counterplay.text = "대응  ·  " + MonsterBestiary.Counterplay(intent);
        _mirrorExample.SetActive(mirror);
    }

    static GameObject BuildMirrorExample(Transform frame)
    {
        var example = UIBuilder.NewUI("MirrorExample", frame, typeof(RectTransform));
        UIBuilder.SetAnchors((RectTransform)example.transform, new Vector2(.555f, .22f), new Vector2(.88f, .401f));
        int[,] board =
        {
            { 2, 2, 1, 0, 0, 4, 4, 4, 0, 3, 3 },
            { 0, 2, 1, 1, 0, 4, 0, 4, 0, 3, 0 },
            { 0, 0, 1, 0, 0, 0, 0, 4, 0, 0, 0 },
            { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }
        };
        BuildDiagram(example.transform, board, mirrored: false);
        BuildDiagram(example.transform, board, mirrored: true);
        return example;
    }

    static void BuildDiagram(Transform parent, int[,] board, bool mirrored)
    {
        var panel = UIBuilder.NewUI(mirrored ? "ReflectedBoard" : "ActualBoard", parent, typeof(RectTransform));
        UIBuilder.SetAnchors((RectTransform)panel.transform, new Vector2(mirrored ? .52f : 0f, 0f),
            new Vector2(mirrored ? 1f : .48f, 1f));
        Label(panel.transform, "Caption", mirrored ? "거울이 켜졌을 때" : "실제 배치", 23, Ink,
            TextAnchor.MiddleCenter, 0, .77f, 1, 1, bold: true);

        var grid = UIBuilder.Image(panel.transform, "Grid", new Color(.08f, .10f, .15f));
        grid.raycastTarget = false;
        UIBuilder.SetAnchors(grid.rectTransform, new Vector2(.012f, .18f), new Vector2(.988f, .68f));
        int columns = board.GetLength(1);
        int rows = board.GetLength(0);
        float seam = (columns + 1) / 2 / (float)columns;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            bool reflected = mirrored && x >= (columns + 1) / 2;
            int id = board[y, reflected ? columns - 1 - x : x];
            var cell = UIBuilder.Image(grid.transform, $"Cell_{x}_{y}", id == 0
                ? new Color(.12f, .15f, .20f) : BlockColors.Get(id));
            cell.raycastTarget = false;
            UIBuilder.SetAnchors(cell.rectTransform, new Vector2((x + .06f) / columns, (y + .06f) / rows),
                new Vector2((x + .94f) / columns, (y + .94f) / rows));
            if (id == 0) continue;
            var icon = UIBuilder.Image(cell.transform, "Effect", Color.white);
            icon.sprite = BlockColors.Icon(id);
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIBuilder.SetAnchors(icon.rectTransform, new Vector2(.12f, .12f), new Vector2(.88f, .88f));
        }

        if (mirrored)
        {
            var mist = UIBuilder.Image(grid.transform, "MirrorTint", new Color(.50f, .72f, .96f, .25f));
            mist.raycastTarget = false;
            UIBuilder.SetAnchors(mist.rectTransform, new Vector2(seam, 0f), Vector2.one);
            var edge = UIBuilder.Image(grid.transform, "MirrorEdge", new Color(.59f, .83f, .99f, .77f));
            edge.raycastTarget = false;
            UIBuilder.SetAnchors(edge.rectTransform, new Vector2(seam - .003f, 0f), new Vector2(seam + .003f, 1f));
        }
    }

    static Button MakeButton(Transform parent, string name, string title, int size, UnityAction action)
    {
        var button = UIBuilder.Button(parent, name, title, size, action, ButtonColor);
        if (title != null) button.GetComponentInChildren<Text>().color = new Color(1f, .91f, .73f);
        return button;
    }

    static Text Label(Transform parent, string name, string value, int size, Color color, TextAnchor alignment,
        float left, float bottom, float right, float top, bool bold = false)
    {
        var label = UIBuilder.Text(parent, name, value, size, color, alignment);
        UIBuilder.SetAnchors(label.rectTransform, new Vector2(left, bottom), new Vector2(right, top));
        if (bold) label.font = UIFont.Bold;
        label.raycastTarget = false;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = size * 2 / 3;
        label.resizeTextMaxSize = size;
        return label;
    }
}
