using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

public sealed class CoopBattleChat : MonoBehaviour
{
    const int MessageLimit = 120;
    const int HistoryLimit = 30;
    static CoopBattleChat _active;

    CoopClient _client;
    GameObject _panel;
    Text _history;
    Text _latest;
    ScrollRect _scroll;
    InputField _input;
    readonly Queue<string> _messages = new Queue<string>();
    bool _open;
    int _closedFrame = -1;

#if UNITY_WEBGL && !UNITY_EDITOR
    bool _browserInput;
    bool _previousKeyboardCapture;
    [DllImport("__Internal")] static extern int CoopChatShow(float x, float y, float width, float height, int limit);
    [DllImport("__Internal")] static extern void CoopChatSubmit();
    [DllImport("__Internal")] static extern void CoopChatHide();
#endif

    public static bool BlocksGameplayInput => _active != null &&
        (_active._open || _active._closedFrame == Time.frameCount);

    public static CoopBattleChat Create(CoopClient client)
    {
        if (client == null) return null;
        var root = new GameObject("CoopBattleChat", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        root.GetComponent<Canvas>().sortingOrder = 840;
        UIScale.Configure(root.GetComponent<CanvasScaler>());
        var chat = root.AddComponent<CoopBattleChat>();
        chat.Build(client);
        return chat;
    }

    void Build(CoopClient client)
    {
        _active = this;
        _client = client;
        client.OnRoomChat += Receive;
        var footer = UIBuilder.NewUI("ChatFooter", transform, typeof(RectTransform));
        PlaceAtCorner((RectTransform)footer.transform, new Vector2(-20f, 20f), new Vector2(450f, 46f));
        var toggle = UIBuilder.Button(footer.transform, "ChatToggle", "채팅 ↵", 23, Toggle, new Color(0.12f, 0.18f, 0.26f, 0.94f));
        UIBuilder.SetAnchors((RectTransform)toggle.transform, new Vector2(0.76f, 0f), Vector2.one);
        _latest = UIBuilder.ChildText(footer.transform, "Latest", Vector2.zero, new Vector2(0.73f, 1f),
            "", 20, new Color(0.82f, 0.91f, 1f));
        _latest.alignment = TextAnchor.MiddleRight;
        _latest.supportRichText = _latest.raycastTarget = false;
        var outline = _latest.gameObject.AddComponent<Outline>();
        outline.effectColor = Color.black;

        _panel = UIBuilder.NewUI("ChatPanel", transform, typeof(RectTransform), typeof(Image));
        _panel.GetComponent<Image>().color = new Color(0.045f, 0.065f, 0.10f, 0.96f);
        PlaceAtCorner((RectTransform)_panel.transform, new Vector2(-20f, 74f), new Vector2(450f, 254f));
        var viewport = UIBuilder.NewUI("ChatHistory", _panel.transform, typeof(RectTransform),
            typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        UIBuilder.SetAnchors((RectTransform)viewport.transform, new Vector2(0.03f, 0.23f), new Vector2(0.97f, 0.95f));
        viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.18f);
        _scroll = viewport.GetComponent<ScrollRect>();
        _scroll.viewport = (RectTransform)viewport.transform;
        _scroll.horizontal = false;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 30f;
        _history = UIBuilder.Text(viewport.transform, "Messages", "", 22, Color.white, TextAnchor.UpperLeft);
        _history.supportRichText = _history.raycastTarget = false;
        var content = _history.rectTransform;
        UIBuilder.SetAnchors(content, new Vector2(0.026f, 1f), new Vector2(0.974f, 1f));
        content.pivot = new Vector2(0.5f, 1f);
        _scroll.content = content;

        var field = UIBuilder.NewUI("ChatInput", _panel.transform, typeof(RectTransform), typeof(Image), typeof(InputField));
        UIBuilder.SetAnchors((RectTransform)field.transform, new Vector2(0.03f, 0.04f), new Vector2(0.77f, 0.19f));
        field.GetComponent<Image>().color = new Color(0.87f, 0.92f, 0.97f);
        _input = field.GetComponent<InputField>();
        _input.targetGraphic = field.GetComponent<Image>();
        _input.characterLimit = MessageLimit;
        _input.textComponent = UIBuilder.ChildText(field.transform, "Text", new Vector2(0.035f, 0f), new Vector2(0.965f, 1f),
            "", 22, new Color(0.06f, 0.12f, 0.2f));
        _input.textComponent.alignment = TextAnchor.MiddleLeft;
        _input.textComponent.supportRichText = false;
        var placeholder = UIBuilder.ChildText(field.transform, "Placeholder", new Vector2(0.035f, 0f), new Vector2(0.965f, 1f),
            "메시지 입력", 22, new Color(0.20f, 0.28f, 0.37f));
        placeholder.alignment = TextAnchor.MiddleLeft;
        _input.placeholder = placeholder;
        _input.onEndEdit.AddListener(SubmitWithKeyboard);

        var send = UIBuilder.Button(_panel.transform, "ChatSend", "전송", 22, Submit, new Color(0.23f, 0.37f, 0.52f));
        UIBuilder.SetAnchors((RectTransform)send.transform, new Vector2(0.79f, 0.04f), new Vector2(0.97f, 0.19f));
        _panel.SetActive(false);
    }

    static void PlaceAtCorner(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.right;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    void Update()
    {
        if (_open)
        {
            if (GameSettingsUI.IsOpen || (Input.GetKeyDown(KeyCode.Escape) && string.IsNullOrEmpty(Input.compositionString)))
                Close();
            return;
        }
        if (!GameSettingsUI.IsOpen && _closedFrame != Time.frameCount && EnterPressed())
            Open();
    }

    void Toggle()
    {
        if (_open) Close();
        else Open();
    }

    void Open()
    {
        if (_open || _client == null || !_client.Connected || GameSettingsUI.IsOpen) return;
        _open = true;
        ClearChatSelection();
        _panel.SetActive(true);
        RefreshHistory();
#if UNITY_WEBGL && !UNITY_EDITOR
        Canvas.ForceUpdateCanvases();
        var corners = new Vector3[4];
        ((RectTransform)_input.transform).GetWorldCorners(corners);
        _previousKeyboardCapture = WebGLInput.captureAllKeyboardInput;
        WebGLInput.captureAllKeyboardInput = false;
        _browserInput = CoopChatShow(corners[0].x / Screen.width, 1f - corners[1].y / Screen.height,
            (corners[2].x - corners[0].x) / Screen.width, (corners[2].y - corners[0].y) / Screen.height,
            MessageLimit) != 0;
        if (_browserInput)
        {
            _input.gameObject.SetActive(false);
            return;
        }
        WebGLInput.captureAllKeyboardInput = _previousKeyboardCapture;
#endif
        _input.ActivateInputField();
    }

    static bool EnterPressed() => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);

    void SubmitWithKeyboard(string text)
    {
        if (!_open) return;
        if (_input.wasCanceled) Close();
        else if (EnterPressed() && string.IsNullOrEmpty(Input.compositionString)) OnChatSubmitted(text);
    }

    void Submit()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        if (_browserInput) { CoopChatSubmit(); return; }
#endif
        OnChatSubmitted(_input.text);
    }

    [UnityEngine.Scripting.Preserve]
    public void OnChatSubmitted(string text)
    {
        if (!_open) return;
        string message = text?.Trim();
        if (!string.IsNullOrEmpty(message) && _client != null && _client.Connected)
            _client.RoomChat(message);
        Close();
    }

    [UnityEngine.Scripting.Preserve]
    public void OnChatCancelled() => Close();

    void Close()
    {
        if (!_open) return;
        _open = false;
        _closedFrame = Time.frameCount;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (_browserInput)
        {
            _browserInput = false;
            CoopChatHide();
            WebGLInput.captureAllKeyboardInput = _previousKeyboardCapture;
            _input.gameObject.SetActive(true);
        }
#endif
        ClearChatSelection();
        _input.SetTextWithoutNotify("");
        _panel.SetActive(false);
    }

    void ClearChatSelection()
    {
        var events = EventSystem.current;
        var selection = events != null ? events.currentSelectedGameObject : null;
        if (selection != null && selection.transform.IsChildOf(transform)) events.SetSelectedGameObject(null);
    }

    void Receive(string from, string text)
    {
        string speaker = from == _client.MyId ? "나" : "상대";
        string line = speaker + "  " + text;
        if (_messages.Count == HistoryLimit) _messages.Dequeue();
        _messages.Enqueue(line);
        _latest.text = line;
        if (_open) RefreshHistory();
    }

    void RefreshHistory()
    {
        _history.text = string.Join("\n", _messages);
        Canvas.ForceUpdateCanvases();
        _history.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            Mathf.Max(_scroll.viewport.rect.height, _history.preferredHeight + 12f));
        _scroll.StopMovement();
        _scroll.verticalNormalizedPosition = 0f;
    }

    public void Dispose()
    {
        Close();
        if (_client != null) _client.OnRoomChat -= Receive;
        _client = null;
        if (_active == this) _active = null;
        Destroy(gameObject);
    }

    void OnDestroy()
    {
        if (_client != null) _client.OnRoomChat -= Receive;
        if (_active == this) _active = null;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (_browserInput)
        {
            CoopChatHide();
            WebGLInput.captureAllKeyboardInput = _previousKeyboardCapture;
        }
#endif
    }
}
