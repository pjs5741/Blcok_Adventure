using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

//--- 2026-08-10 모든 씬 공용 설정 버튼/패널. 오디오·화면·연출·튜토리얼 설정을 PlayerPrefs에 유지한다.
public sealed class GameSettingsUI : MonoBehaviour
{
    public const string ShakeKey = "Setting_ScreenShake";
    public const string FlashKey = "Setting_FlashEffects";
    public static bool ScreenShake => PlayerPrefs.GetInt(ShakeKey, 1) != 0;
    public static bool FlashEffects => PlayerPrefs.GetInt(FlashKey, 1) != 0;
    public static bool IsOpen { get; private set; }

    Canvas _canvas;
    GameObject _panel;
    Text _muteLabel, _screenLabel, _shakeLabel, _flashLabel, _message;
    float _savedTimeScale = 1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindFirstObjectByType<GameSettingsUI>() != null) return;
        var go = new GameObject("GameSettingsUI");
        DontDestroyOnLoad(go); go.AddComponent<GameSettingsUI>();
    }

    void Awake()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        BuildCanvas();
    }
    void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;
    void OnSceneLoaded(Scene s, LoadSceneMode m) { Close(); if (_canvas != null) _canvas.gameObject.SetActive(true); }

    void BuildCanvas()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("SettingsEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        var cgo = new GameObject("SettingsCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(transform, false);
        _canvas = cgo.GetComponent<Canvas>(); _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 850;
        UIScale.Configure(cgo.GetComponent<CanvasScaler>());

        var gear = UIBuilder.Button(cgo.transform, "SettingsButton", "설정", 25, Open, new Color(0.12f, 0.15f, 0.2f, 0.94f));
        UIBuilder.SetRect((RectTransform)gear.transform, new Vector2(0.9875f, 0.978f),
            new Vector2(0.0615f, 0.05f), Vector2.one);
    }

    void Open()
    {
        IsOpen = true;
        if (!CoopSession.Active)
        {
            _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
        }
        AudioManager.Play(GameSound.PanelOpen);
        if (_panel != null) { _panel.SetActive(true); RefreshLabels(); return; }
        _panel = UIBuilder.NewUI("SettingsPanelRoot", _canvas.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.Stretch((RectTransform)_panel.transform);
        _panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);

        var box = UIBuilder.NewUI("Box", _panel.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.SetAnchors((RectTransform)box.transform, new Vector2(0.27f, 0.06f), new Vector2(0.73f, 0.94f));
        box.GetComponent<Image>().color = new Color(0.055f, 0.065f, 0.095f, 0.99f);
        var title = UIBuilder.Text(box.transform, "Title", "설정", 46, new Color(1f, 0.84f, 0.32f), TextAnchor.MiddleCenter);
        UIBuilder.SetAnchors(title.rectTransform, new Vector2(0.05f, 0.9f), new Vector2(0.95f, 0.99f));

        MakeSlider(box.transform, "마스터", 0.80f, () => AudioManager.Master, v => AudioManager.Master = v);
        MakeSlider(box.transform, "배경음악", 0.69f, () => AudioManager.Music, v => AudioManager.Music = v);
        MakeSlider(box.transform, "효과음", 0.58f, () => AudioManager.Sfx, v => AudioManager.Sfx = v);
        MakeSlider(box.transform, "UI 소리", 0.47f, () => AudioManager.Ui, v => AudioManager.Ui = v);

        _muteLabel = MakeToggle(box.transform, "Mute", 0.37f, ToggleMute);
        _screenLabel = MakeToggle(box.transform, "Screen", 0.30f, ToggleFullscreen);
        _shakeLabel = MakeToggle(box.transform, "Shake", 0.23f, ToggleShake);
        _flashLabel = MakeToggle(box.transform, "Flash", 0.16f, ToggleFlash);

        var reset = UIBuilder.Button(box.transform, "ResetTutorial", "튜토리얼 다시 보기", 25, ResetTutorials, new Color(0.34f, 0.27f, 0.42f));
        UIBuilder.SetAnchors((RectTransform)reset.transform, new Vector2(0.08f, 0.075f), new Vector2(0.60f, 0.135f));
        var close = UIBuilder.Button(box.transform, "Close", "닫기", 27, Close, new Color(0.42f, 0.25f, 0.25f));
        UIBuilder.SetAnchors((RectTransform)close.transform, new Vector2(0.66f, 0.075f), new Vector2(0.92f, 0.135f));
        _message = UIBuilder.Text(box.transform, "Message", "", 19, new Color(0.65f, 0.9f, 0.7f), TextAnchor.MiddleCenter);
        UIBuilder.SetAnchors(_message.rectTransform, new Vector2(0.05f, 0.015f), new Vector2(0.95f, 0.07f));
        RefreshLabels();
    }

    void MakeSlider(Transform parent, string label, float y, System.Func<float> get, System.Action<float> set)
    {
        var t = UIBuilder.Text(parent, label + "Label", label, 24, Color.white, TextAnchor.MiddleLeft);
        UIBuilder.SetAnchors(t.rectTransform, new Vector2(0.08f, y), new Vector2(0.35f, y + 0.065f));
        var go = UIBuilder.NewUI(label + "Slider", parent, typeof(RectTransform), typeof(Slider));
        UIBuilder.SetAnchors((RectTransform)go.transform, new Vector2(0.36f, y + 0.012f), new Vector2(0.90f, y + 0.053f));
        var slider = go.GetComponent<Slider>(); slider.minValue = 0f; slider.maxValue = 1f; slider.value = get();
        var bg = UIBuilder.Image(go.transform, "Background", new Color(0.16f, 0.18f, 0.24f)); UIBuilder.Stretch(bg.rectTransform);
        var fillArea = UIBuilder.NewUI("Fill Area", go.transform, typeof(RectTransform)); UIBuilder.Stretch((RectTransform)fillArea.transform);
        var fill = UIBuilder.Image(fillArea.transform, "Fill", new Color(0.9f, 0.64f, 0.2f)); UIBuilder.Stretch(fill.rectTransform);
        slider.fillRect = fill.rectTransform; slider.targetGraphic = fill;
        var handleArea = UIBuilder.NewUI("Handle Slide Area", go.transform, typeof(RectTransform)); UIBuilder.Stretch((RectTransform)handleArea.transform);
        var handle = UIBuilder.Image(handleArea.transform, "Handle", new Color(1f, 0.9f, 0.55f));
        // Slider의 기본 핸들은 앵커를 한 점으로 덮어쓰므로, 표시 영역을 비율로 직접 갱신한다.
        void PlaceHandle(float value) => UIBuilder.SetRect(handle.rectTransform,
            new Vector2(0.03f + value * 0.94f, 0.5f), new Vector2(0.06f, 1.4f), Vector2.one * 0.5f);
        PlaceHandle(slider.value);
        slider.targetGraphic = handle;
        slider.onValueChanged.AddListener(v =>
        {
            PlaceHandle(v);
            set(v);
            if (label == "효과음" || label == "UI 소리") AudioManager.Play(GameSound.UiClick, 0.35f);
        });
    }

    Text MakeToggle(Transform parent, string name, float y, UnityEngine.Events.UnityAction action)
    {
        var b = UIBuilder.Button(parent, name, "", 24, action, new Color(0.18f, 0.22f, 0.3f));
        UIBuilder.SetAnchors((RectTransform)b.transform, new Vector2(0.08f, y), new Vector2(0.92f, y + 0.055f));
        var t = UIBuilder.Text(b.transform, "Label", "", 23, Color.white, TextAnchor.MiddleCenter); UIBuilder.Stretch(t.rectTransform); return t;
    }

    void ToggleMute() { AudioManager.Muted = !AudioManager.Muted; if (!AudioManager.Muted) AudioManager.Play(GameSound.UiConfirm); RefreshLabels(); }
    void ToggleFullscreen() { Screen.fullScreen = !Screen.fullScreen; AudioManager.Play(GameSound.UiConfirm); RefreshLabels(); }
    void ToggleShake() { PlayerPrefs.SetInt(ShakeKey, ScreenShake ? 0 : 1); PlayerPrefs.Save(); AudioManager.Play(GameSound.UiConfirm); RefreshLabels(); }
    void ToggleFlash() { PlayerPrefs.SetInt(FlashKey, FlashEffects ? 0 : 1); PlayerPrefs.Save(); AudioManager.Play(GameSound.UiConfirm); RefreshLabels(); }
    void ResetTutorials() { ContextTutorial.ResetAll(); AudioManager.Play(GameSound.Reward); _message.text = "튜토리얼이 초기화되었습니다. 다음 상황부터 다시 표시됩니다."; }
    void RefreshLabels()
    {
        if (_muteLabel != null) _muteLabel.text = "전체 음소거: " + (AudioManager.Muted ? "켜짐" : "꺼짐");
        if (_screenLabel != null) _screenLabel.text = "전체 화면: " + (Screen.fullScreen ? "켜짐" : "꺼짐");
        if (_shakeLabel != null) _shakeLabel.text = "화면 흔들림: " + (ScreenShake ? "켜짐" : "꺼짐");
        if (_flashLabel != null) _flashLabel.text = "번쩍임 효과: " + (FlashEffects ? "켜짐" : "꺼짐");
    }
    void Close()
    {
        bool wasOpen = IsOpen;
        IsOpen = false;
        if (!CoopSession.Active && Time.timeScale == 0f) Time.timeScale = _savedTimeScale;
        if (_panel != null) _panel.SetActive(false);
        if (wasOpen) AudioManager.Play(GameSound.UiCancel, 0.65f);
    }
    void Update() { if (_panel != null && _panel.activeSelf && Input.GetKeyDown(KeyCode.Escape)) Close(); }
}
