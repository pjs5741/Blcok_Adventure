using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class RestManager : MonoBehaviour
{
    [Header("Settings")]
    public int maxClears = 3;
    public int gridWidth = 11;
    public int gridHeight = 21;

    private int clearsRemaining;
    private Text counterText;
    private RectTransform rowButtonContainer;
    private RectTransform gridDisplay;
    private Transform _canvas;
    private int _cardRemoveLeft = 1;   //--- 2026-06-30 휴식 1회 무료 카드 제거

    void Start()
    {
        if (!Run.IsInitialized) Run.StartNew();
        UIScale.FixAll();   //--- 2026-07-06 캔버스 스케일(글씨 안 보이던 문제)
        Run.gridSnapshot = BlockGrid.UprightSnapshot(Run.gridSnapshot) ?? new int[gridWidth, gridHeight];
        gridWidth = Run.gridSnapshot.GetLength(0);
        gridHeight = Run.gridSnapshot.GetLength(1);

        clearsRemaining = maxClears;

        SetupCanvas();
        BuildUI();
    }

    void SetupCanvas()
    {
        var canvasGO = GameObject.Find("Canvas");
        if (canvasGO == null) { Debug.LogError("RestScene Canvas 없음"); return; }
        Transform canvas = canvasGO.transform;

        counterText = FindOrCreateText(canvas, "CounterText", new Vector2(0.3f, 0.92f), new Vector2(0.7f, 1f), 50, TextAnchor.MiddleCenter);
        gridDisplay = FindOrCreateRect(canvas, "GridDisplay", new Vector2(0.05f, 0.05f), new Vector2(0.55f, 0.9f));
        rowButtonContainer = FindOrCreateRect(canvas, "RowButtons", new Vector2(0.6f, 0.05f), new Vector2(0.95f, 0.9f));

        CreateDoneButton(canvas);

        //--- 2026-06-30 카드 제거 버튼 (1회 무료)
        _canvas = canvas;
        if (canvas.Find("RemoveCardBtn") == null)
        {
            var removeBtn = UIBuilder.Button(canvas, "RemoveCardBtn", "카드 제거 (1회)", 30, OpenDeckEdit, new Color(0.45f, 0.3f, 0.5f));
            UIBuilder.SetAnchors((RectTransform)removeBtn.transform, new Vector2(0.02f, 0.92f), new Vector2(0.24f, 0.99f));
        }
    }

    void OpenDeckEdit()
    {
        var go = new GameObject("DeckEdit");
        var panel = go.AddComponent<DeckEditPanel>();
        panel.Open(_canvas, _cardRemoveLeft, 0, () => _cardRemoveLeft--);
    }

    //--- 2026-06-30 공용 UIBuilder로 위임(중복 제거)
    RectTransform FindOrCreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        => UIBuilder.FindOrCreateRect(parent, name, anchorMin, anchorMax);

    Text FindOrCreateText(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, int fontSize, TextAnchor align)
        => UIBuilder.FindOrCreateText(parent, name, anchorMin, anchorMax, fontSize, align);

    void CreateDoneButton(Transform parent)
    {
        if (parent.Find("DoneButton") != null) return;

        GameObject go = new GameObject("DoneButton", typeof(RectTransform), typeof(Image), typeof(Button));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.4f, 0.92f);
        rt.anchorMax = new Vector2(0.6f, 0.99f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;

        Image img = go.GetComponent<Image>();
        img.color = new Color(0.4f, 0.4f, 0.4f);

        Button btn = go.GetComponent<Button>();
        DungeonButtonSkin.Apply(btn);
        btn.onClick.AddListener(ReturnToMap);

        // label
        GameObject lbl = new GameObject("Label", typeof(RectTransform), typeof(Text));
        lbl.transform.SetParent(go.transform, false);
        RectTransform lrt = lbl.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.sizeDelta = Vector2.zero;
        Text lt = lbl.GetComponent<Text>();
        lt.text = "휴식 종료";
        lt.alignment = TextAnchor.MiddleCenter;
        lt.fontSize = 40;
        lt.color = Color.white;
        lt.font = UIFont.Regular;
    }

    void BuildUI()
    {
        if (gridDisplay != null)
        {
            foreach (Transform c in gridDisplay) Destroy(c.gameObject);
            BuildGridDisplay();
        }
        if (rowButtonContainer != null)
        {
            foreach (Transform c in rowButtonContainer) Destroy(c.gameObject);
            BuildRowButtons();
        }
        UpdateCounter();
    }

    void BuildGridDisplay()
    {
        float cellW = 1f / gridWidth;
        float cellH = 1f / gridHeight;

        for (int y = 0; y < gridHeight; y++)
            for (int x = 0; x < gridWidth; x++)
            {
                int colorID = Run.gridSnapshot[x, y];
                if (colorID == 0) continue;

                GameObject cell = new GameObject($"Cell_{x}_{y}", typeof(RectTransform), typeof(Image));
                cell.transform.SetParent(gridDisplay, false);
                cell.layer = LayerMask.NameToLayer("UI");

                RectTransform rt = cell.GetComponent<RectTransform>();
                UIBuilder.SetAnchors(rt, new Vector2((x + 0.04f) * cellW, (y + 0.04f) * cellH),
                    new Vector2((x + 0.96f) * cellW, (y + 0.96f) * cellH));

                Image img = cell.GetComponent<Image>();
                img.color = ColorByID(colorID);
            }
    }

    void BuildRowButtons()
    {
        float btnH = 1f / gridHeight;
        for (int y = 0; y < gridHeight; y++)
        {
            int row = y;
            int blocks = 0;
            for (int x = 0; x < gridWidth; x++) if (Run.gridSnapshot[x, y] != 0) blocks++;

            GameObject btnGO = new GameObject($"Row_{y}", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGO.transform.SetParent(rowButtonContainer, false);
            btnGO.layer = LayerMask.NameToLayer("UI");

            RectTransform rt = btnGO.GetComponent<RectTransform>();
            UIBuilder.SetAnchors(rt, new Vector2(0.02f, (y + 0.06f) * btnH),
                new Vector2(0.98f, (y + 0.94f) * btnH));

            Image img = btnGO.GetComponent<Image>();
            bool empty = blocks == 0;
            img.color = empty ? new Color(0.15f, 0.15f, 0.15f) : new Color(0.3f, 0.5f, 0.4f);

            Button btn = btnGO.GetComponent<Button>();
            DungeonButtonSkin.Apply(btn);
            btn.interactable = !empty && clearsRemaining > 0;
            btn.onClick.AddListener(() => ClearRow(row));

            GameObject lbl = new GameObject("Label", typeof(RectTransform), typeof(Text));
            lbl.transform.SetParent(btnGO.transform, false);
            RectTransform lrt = lbl.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.sizeDelta = Vector2.zero;
            Text lt = lbl.GetComponent<Text>();
            lt.text = $"R{y} ({blocks})";
            lt.alignment = TextAnchor.MiddleCenter;
            lt.fontSize = 24;
            lt.color = Color.white;
            lt.font = UIFont.Regular;
        }
    }

    void ClearRow(int y)
    {
        if (clearsRemaining <= 0) return;
        AudioManager.Play(GameSound.Heal);
        var snapshot = Run.gridSnapshot;
        for (int row = y; row < gridHeight - 1; row++)
            for (int x = 0; x < gridWidth; x++)
                snapshot[x, row] = snapshot[x, row + 1];
        for (int x = 0; x < gridWidth; x++) snapshot[x, gridHeight - 1] = 0;
        clearsRemaining--;
        BuildUI();
        if (clearsRemaining <= 0) ReturnToMap();
    }

    void UpdateCounter()
    {
        if (counterText != null)
            counterText.text = $"휴식 — 정리할 줄 선택 (남은: {clearsRemaining}/{maxClears})";
    }

    void ReturnToMap()
    {
        SceneManager.LoadScene("MapScene");
    }

    Color ColorByID(int id) => BlockColors.Get(id);
}
