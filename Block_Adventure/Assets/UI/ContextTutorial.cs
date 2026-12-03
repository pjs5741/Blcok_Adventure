using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

//--- 2026-07-09 컨텍스트 튜토리얼: 특정 상황이 "처음 일어나는 순간" 게임을 멈추고(timeScale=0)
// 화면을 어둡게 + 해당 위치만 원형 스포트라이트로 원래 색 유지 + 설명 표시. 클릭하면 계속.
// 시작하자마자 몰아서 보여주던 도움말(TutorialOverlay)은 다 무시하는 문제 → 상황별 1회 학습 방식.
// 행동별 평생 1회(PlayerPrefs). 협동에서는 미표시(상대가 턴 타임아웃까지 기다리게 되므로).
public class ContextTutorial : MonoBehaviour
{
    const string KeyPrefix = "CtxTuto_";
    const float DimAlpha = 0.78f;      // 어둠 농도
    const int TexSize = 512;           // 스포트라이트 텍스처 크기
    const float TexHole = 128f;        // 텍스처 내 구멍 반지름(px)
    const float TexSoft = 64f;         // 구멍 가장자리 소프트(px)

    static ContextTutorial _inst;
    static Sprite _spotSprite;

    //--- 게임 일시정지 여부 (블록 조작 등 입력 차단용)
    public static bool IsPaused => _inst != null && _inst._showing;

    readonly Queue<(Vector3 pos, float radius, string title, string body)> _queue
        = new Queue<(Vector3, float, string, string)>();
    bool _showing;
    float _savedTimeScale = 1f;

    Canvas _canvas;
    GameObject _root;
    Text _title, _body;
    RectTransform _spot, _description;
    readonly RectTransform[] _dims = new RectTransform[4];
    Vector3 _targetPosition;
    float _targetRadius;

    //--- 2026-07-23 "평생 1회"(PlayerPrefs) → "한 런에 1회"(static)로 변경. 새 게임(Run.StartNew)마다 리셋되어 매 판 다시 봄.
    // static이라 씬 전환엔 유지되고, 앱 재시작/새 게임 시 초기화. 협동은 여전히 미표시.
    static readonly System.Collections.Generic.HashSet<string> _shownThisRun = new System.Collections.Generic.HashSet<string>();

    public static bool WasShown(string key) => _shownThisRun.Contains(key);

    //--- 새 런 시작 시 호출 → 이번 판에서 다시 뜨게 초기화
    public static void ResetForNewRun() => _shownThisRun.Clear();

    //--- 상황 발생 지점에서 호출. key별 이번 런 1회. worldPos 중심 worldRadius 반경만 밝게 남김.
    public static void Show(string key, Vector3 worldPos, float worldRadius, string title, string body)
    {
        if (CoopSession.Active) return;   // 협동: 일시정지가 상대 대기를 유발 → 미표시
        if (!_shownThisRun.Add(key)) return;   // 이미 이번 런에서 봄 (Add=false면 중복 → 스킵. 같은 턴 중복도 방지)

        if (_inst == null) _inst = new GameObject("ContextTutorial").AddComponent<ContextTutorial>();
        _inst._queue.Enqueue((worldPos, worldRadius, title, body));
        if (!_inst._showing) _inst.Next();
    }

    // [TEST] 다시 보고 싶을 때 (타이틀 옵션/에디터 메뉴 등에서 호출)
    public static void ResetAll()
    {
        _shownThisRun.Clear();   //--- 2026-07-23 이번 런 컨텍스트 튜토 기록 초기화
        //--- 인트로 오버레이(TutorialOverlay, "tutorialSeen")는 여전히 평생 1회(PlayerPrefs) → 함께 초기화
        PlayerPrefs.DeleteKey("tutorialSeen");
        PlayerPrefs.Save();
    }

    void Update()
    {
        if (!_showing) return;
        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
            Next();
    }

    void LateUpdate()
    {
        if (_showing && _spot != null) LayoutOverlay();
    }

    void Next()
    {
        if (_queue.Count == 0) { Close(); return; }

        if (!_showing)
        {
            _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;   // 그 "순간"에 정지 (연출 코루틴 전부 멈춤)
            _showing = true;
        }
        var (pos, radius, title, body) = _queue.Dequeue();
        //--- 2026-07-10 오버레이 생성 실패가 게임을 영구 정지시키지 않게 안전장치
        try { BuildOverlay(pos, radius, title, body); }
        catch (System.Exception e) { Debug.LogError($"ContextTutorial 오버레이 실패: {e.Message}"); Close(); }
    }

    void Close()
    {
        _showing = false;
        Time.timeScale = _savedTimeScale;
        if (_root != null) Destroy(_root);
    }

    void OnDestroy()
    {
        if (_showing) Time.timeScale = _savedTimeScale;   // 씬 전환 등 안전장치
        if (_inst == this) _inst = null;
    }

    // ---------- 오버레이 구성 ----------
    void BuildOverlay(Vector3 worldPos, float worldRadius, string title, string body)
    {
        if (_root != null) Destroy(_root);

        if (_canvas == null)
        {
            var cgo = UIBuilder.NewUI("CtxTutoCanvas", transform, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasScaler));
            _canvas = cgo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 900;   // 모든 UI 위
            UIScale.Configure(cgo.GetComponent<CanvasScaler>());
            Canvas.ForceUpdateCanvases();   //--- 2026-07-10 생성 직후 rect가 0이라 스포트라이트 위치가 틀어지던 문제 → 레이아웃 강제 갱신
        }

        _root = UIBuilder.NewUI("Overlay", _canvas.transform, typeof(RectTransform));
        UIBuilder.Stretch((RectTransform)_root.transform);

        _targetPosition = worldPos;
        _targetRadius = worldRadius;
        var spot = UIBuilder.NewUI("Spot", _root.transform, typeof(RectTransform), typeof(Image));
        spot.GetComponent<Image>().sprite = SpotSprite();
        _spot = (RectTransform)spot.transform;
        for (int i = 0; i < _dims.Length; i++)
        {
            var dim = UIBuilder.Image(_root.transform, "Dim" + i, new Color(0f, 0f, 0f, DimAlpha));
            _dims[i] = dim.rectTransform;
        }
        var panel = UIBuilder.NewUI("Panel", _root.transform, typeof(RectTransform), typeof(Image));
        panel.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.11f, 0.97f);
        _description = (RectTransform)panel.transform;
        LayoutOverlay();

        _title = UIBuilder.Text(panel.transform, "Title", title, 36, new Color(1f, 0.85f, 0.3f), TextAnchor.MiddleCenter);
        _title.font = UIFont.Bold;
        UIBuilder.SetAnchors(_title.rectTransform, new Vector2(0f, 0.66f), new Vector2(1f, 1f));

        _body = UIBuilder.Text(panel.transform, "Body", body, 27, Color.white, TextAnchor.UpperCenter);
        UIBuilder.SetAnchors(_body.rectTransform, new Vector2(0.04f, 0.14f), new Vector2(0.96f, 0.66f));

        var hint = UIBuilder.Text(panel.transform, "Hint", "클릭해서 계속 ▶", 20, new Color(0.7f, 0.75f, 0.85f), TextAnchor.MiddleRight);
        UIBuilder.SetAnchors(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.97f, 0.16f));
    }

    void LayoutOverlay()
    {
        var cam = Camera.main;
        Vector2 point = cam != null ? (Vector2)cam.WorldToViewportPoint(_targetPosition) : Vector2.one * 0.5f;
        Vector2 radius = new Vector2(0.04f, 0.07f);
        if (cam != null)
        {
            Vector2 right = cam.WorldToViewportPoint(_targetPosition + cam.transform.right * _targetRadius);
            Vector2 up = cam.WorldToViewportPoint(_targetPosition + cam.transform.up * _targetRadius);
            radius = Vector2.Max(new Vector2(Mathf.Abs(right.x - point.x), Mathf.Abs(up.y - point.y)),
                new Vector2(0.021f, 0.037f));
        }
        radius = Vector2.Min(radius, Vector2.one * 0.49f);
        point.x = Mathf.Clamp(point.x, radius.x, 1f - radius.x);
        point.y = Mathf.Clamp(point.y, radius.y, 1f - radius.y);
        Vector2 size = radius * (TexSize / TexHole);
        UIBuilder.SetRect(_spot, point, size, Vector2.one * 0.5f);

        Vector2 min = point - size * 0.5f, max = point + size * 0.5f;
        SetDim(_dims[0], Vector2.zero, new Vector2(min.x, 1f));
        SetDim(_dims[1], new Vector2(max.x, 0f), Vector2.one);
        SetDim(_dims[2], new Vector2(min.x, 0f), new Vector2(max.x, min.y));
        SetDim(_dims[3], new Vector2(min.x, max.y), new Vector2(max.x, 1f));

        float y = point.y > 0.5f ? min.y - 0.15f : max.y + 0.15f;
        UIBuilder.SetRect(_description, new Vector2(Mathf.Clamp(point.x, 0.25f, 0.75f), Mathf.Clamp(y, 0.14f, 0.86f)),
            new Vector2(0.46f, 0.24f), Vector2.one * 0.5f);
    }

    static void SetDim(RectTransform rect, Vector2 min, Vector2 max)
    {
        min = Vector2.Max(min, Vector2.zero);
        max = Vector2.Min(max, Vector2.one);
        bool visible = max.x > min.x && max.y > min.y;
        rect.gameObject.SetActive(visible);
        if (visible) UIBuilder.SetAnchors(rect, min, max);
    }

    // 스포트라이트 스프라이트: 중앙 원은 투명, 바깥은 어둠 (가장자리 소프트). 1회 절차 생성.
    static Sprite SpotSprite()
    {
        if (_spotSprite != null) return _spotSprite;
        var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
        var px = new Color[TexSize * TexSize];
        Vector2 c = new Vector2(TexSize / 2f, TexSize / 2f);
        for (int y = 0; y < TexSize; y++)
            for (int x = 0; x < TexSize; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), c);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(TexHole, TexHole + TexSoft, d));
                px[y * TexSize + x] = new Color(0f, 0f, 0f, DimAlpha * a);
            }
        tex.SetPixels(px);
        tex.Apply();
        _spotSprite = Sprite.Create(tex, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.5f));
        return _spotSprite;
    }
}
