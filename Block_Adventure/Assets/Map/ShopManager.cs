using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class ShopManager : MonoBehaviour
{
    [Header("Shop Settings")]
    public int cardCount = 2;
    public int relicCount = 2;
    public int cardPrice = 50;
    public int relicPrice = 100;
    public int removePrice = 75;   //--- 2026-06-30 카드 제거 비용(장당)

    public const int ReforgePrice = 35;
    static readonly string[] ReforgeShapes = { "Block_I", "Block_J", "Block_L", "Block_S", "Block_Z", "Block_T", "Block_Square" };

    private Transform _canvas;
    private Button _reforgeButton;
    private GameObject _reforgePanel;
    private bool _reforged;

    private Text goldText;
    private Transform itemContainer;
    private List<GameObject> cardOffers = new List<GameObject>();
    private List<int> cardColorIDs = new List<int>();   //--- 2026-06-29 카드별 색(효과) — 색 고정 덱빌딩
    private List<Relic> relicOffers = new List<Relic>();
    private List<GameObject> cardSlots = new List<GameObject>();
    private List<GameObject> relicSlots = new List<GameObject>();

    void Start()
    {
        if (!Run.IsInitialized) Run.StartNew();
        UIScale.FixAll();   //--- 2026-07-06 캔버스 스케일(글씨 안 보이던 문제)
        SetupCanvas();
        GenerateOffers();
        BuildUI();
    }

    void SetupCanvas()
    {
        var canvasGO = GameObject.Find("Canvas");
        if (canvasGO == null) { Debug.LogError("ShopScene Canvas 없음"); return; }
        Transform canvas = canvasGO.transform;

        var title = FindOrCreateText(canvas, "Title", new Vector2(0.1f, 0.9f), new Vector2(0.9f, 1f), 70, TextAnchor.MiddleCenter);
        title.text = "상점";
        title.color = new Color(1f, 0.85f, 0.3f);

        var goldMin = new Vector2(0.7f, 0.92f);
        var goldMax = new Vector2(0.91f, 0.99f);
        goldText = FindOrCreateText(canvas, "GoldText", goldMin, goldMax, 50, TextAnchor.MiddleRight);
        UIBuilder.SetAnchors(goldText.rectTransform, goldMin, goldMax);
        goldText.color = new Color(1f, 0.85f, 0.3f);
        goldText.resizeTextForBestFit = true;
        goldText.resizeTextMinSize = 28;
        goldText.resizeTextMaxSize = 50;

        itemContainer = FindOrCreateRect(canvas, "ItemContainer", new Vector2(0.1f, 0.15f), new Vector2(0.9f, 0.85f));

        CreateLeaveButton(canvas);

        //--- 2026-06-30 카드 제거 버튼 (장당 골드)
        _canvas = canvas;
        _reforgeButton = UIBuilder.Button(canvas, "ReforgeBlock", $"재가공 ({ReforgePrice}골드)", 30, OpenReforge,
            new Color(0.49f, 0.29f, 0.18f));
        UIBuilder.SetAnchors((RectTransform)_reforgeButton.transform, new Vector2(0.02f, 0.83f), new Vector2(0.26f, 0.90f));
        if (canvas.Find("RemoveCardBtn") == null)
        {
            var removeBtn = UIBuilder.Button(canvas, "RemoveCardBtn", $"카드 제거 ({removePrice}골드)", 30, OpenDeckEdit, new Color(0.45f, 0.3f, 0.5f));
            UIBuilder.SetAnchors((RectTransform)removeBtn.transform, new Vector2(0.02f, 0.92f), new Vector2(0.26f, 0.99f));
        }
    }

    void OpenDeckEdit()
    {
        var go = new GameObject("DeckEdit");
        var panel = go.AddComponent<DeckEditPanel>();
        panel.Open(_canvas, 0, removePrice, UpdateGoldUI);   // 골드 비용 방식
    }

    void OpenReforge()
    {
        if (_reforged || Run.stats.gold < ReforgePrice) return;
        var picker = new GameObject("ReforgePicker").AddComponent<DeckEditPanel>();
        picker.OpenSelection(_canvas, "재가공할 블록 선택", ShowReforgeOptions);
    }

    void ShowReforgeOptions(DeckEntry card)
    {
        _reforgePanel = UIBuilder.NewUI("ReforgeOptions", _canvas, typeof(RectTransform), typeof(Image));
        _reforgePanel.GetComponent<Image>().color = new Color(0.04f, 0.05f, 0.08f, 0.98f);
        UIBuilder.ChildText(_reforgePanel.transform, "Title", new Vector2(0.04f, 0.88f), new Vector2(0.96f, 0.99f),
            $"블록 재가공 · {ReforgePrice}골드", 58, Color.white);
        UIBuilder.ChildText(_reforgePanel.transform, "Color", new Vector2(0.05f, 0.72f), new Vector2(0.45f, 0.86f),
            "색 바꾸기", 39, new Color(0.95f, 0.74f, 0.47f));
        UIBuilder.ChildText(_reforgePanel.transform, "Shape", new Vector2(0.55f, 0.72f), new Vector2(0.95f, 0.86f),
            "모양 바꾸기", 39, new Color(0.95f, 0.74f, 0.47f));

        int index = 0;
        for (int color = BlockColors.MinEffect; color <= BlockColors.MaxEffect; color++)
        {
            if (color == card.colorID || BlockColors.IsConsumable(color) || !CharacterBuilds.CanOfferColor(Run.stats.character, color))
                continue;
            int selected = color;
            AddReforgeOption($"Color_{color}", 0.25f, index++, card.blockName, color,
                BlockColors.Name(color), () => Reforge(card, card.blockName, selected));
        }
        index = 0;
        foreach (string shape in ReforgeShapes)
        {
            if (shape == card.blockName) continue;
            AddReforgeOption("Shape_" + shape, 0.75f, index++, shape, card.colorID,
                "", () => Reforge(card, shape, card.colorID));
        }

        var close = UIBuilder.Button(_reforgePanel.transform, "Close", "취소", 32, CloseReforge, new Color(0.29f, 0.31f, 0.36f));
        UIBuilder.SetAnchors((RectTransform)close.transform, new Vector2(0.39f, 0.04f), new Vector2(0.61f, 0.12f));
    }

    void AddReforgeOption(string name, float column, int index, string shape, int color, string label, System.Action choice)
    {
        var button = UIBuilder.Button(_reforgePanel.transform, name, null, 0, () => choice(), new Color(0.23f, 0.27f, 0.35f));
        Vector2 center = new Vector2(column + (index % 2 == 0 ? -0.105f : 0.105f), 0.63f - index / 2 * 0.15f);
        UIBuilder.SetRect((RectTransform)button.transform, center, new Vector2(0.19f, 0.13f), Vector2.one * 0.5f);
        var art = UIBuilder.FindOrCreateRect(button.transform, "Block", new Vector2(0.03f, 0.04f), new Vector2(0.53f, 0.96f));
        if (string.IsNullOrEmpty(label)) UIBuilder.Stretch(art);
        else UIBuilder.ChildText(button.transform, "Label", new Vector2(0.48f, 0.02f), new Vector2(0.96f, 0.98f), label, 32, Color.white);
        ShapeMiniView.Build(art, shape, color, showIcons: true);
    }

    void Reforge(DeckEntry card, string shape, int color)
    {
        if (_reforged || !Run.deck.Contains(card) || Run.stats.gold < ReforgePrice) return;
        Run.stats.gold -= ReforgePrice;
        card.blockName = shape;
        card.colorID = color;
        _reforged = true;
        CloseReforge();
        UpdateGoldUI();
    }

    void CloseReforge()
    {
        if (_reforgePanel == null) return;
        _reforgePanel.SetActive(false);
        Destroy(_reforgePanel);
        _reforgePanel = null;
    }

    void GenerateOffers()
    {
        var blockPool = Resources.LoadAll<GameObject>("RewardBlock");
        if (blockPool.Length > 0)
            for (int i = 0; i < cardCount; i++)
            {
                var prefab = blockPool[Random.Range(0, blockPool.Length)];
                cardOffers.Add(prefab);
                cardColorIDs.Add(CharacterBuilds.RollOfferColor(Run.stats.character, prefab.name));
            }

        //--- 2026-06-23 유물은 엘리트 몹에서만 획득. 상점에서는 유물 판매 안 함
        // for (int i = 0; i < relicCount; i++)
        //     relicOffers.Add(RelicRegistry.GetRandom());
    }

    void BuildUI()
    {
        UpdateGoldUI();

        foreach (Transform c in itemContainer) Destroy(c.gameObject);
        cardSlots.Clear();
        relicSlots.Clear();

        int total = cardOffers.Count + relicOffers.Count;
        float slotW = 1f / total;

        int idx = 0;
        for (int i = 0; i < cardOffers.Count; i++, idx++)
        {
            int captured = i;
            bool sold = cardOffers[i] == null;
            GameObject slot = CreateItemSlot(idx * slotW, (idx + 1) * slotW,
                sold ? "(판매됨)" : BlockColors.Name(cardColorIDs[i]),
                sold ? 0 : cardPrice,
                !sold,
                () => BuyCard(captured),
                new Color(0.25f, 0.35f, 0.55f),
                sold ? null : cardOffers[i].name,          // 블록 모양(프리팹 이름)
                sold ? -1 : cardColorIDs[i]);              // 색
            cardSlots.Add(slot);
        }
        for (int i = 0; i < relicOffers.Count; i++, idx++)
        {
            int captured = i;
            GameObject slot = CreateItemSlot(idx * slotW, (idx + 1) * slotW,
                relicOffers[i] != null ? relicOffers[i].Name : "(판매됨)",
                relicOffers[i] != null ? relicPrice : 0,
                relicOffers[i] != null,
                () => BuyRelic(captured),
                new Color(0.55f, 0.4f, 0.18f));
            relicSlots.Add(slot);
        }
    }

    GameObject CreateItemSlot(float anchorMinX, float anchorMaxX, string itemName, int price, bool available, System.Action onBuy, Color bgColor, string shapeName = null, int colorID = -1)
    {
        GameObject slot = new GameObject($"Slot_{itemName}", typeof(RectTransform), typeof(Image));
        slot.transform.SetParent(itemContainer, false);
        slot.layer = LayerMask.NameToLayer("UI");

        RectTransform rt = slot.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(anchorMinX + 0.01f, 0.05f);
        rt.anchorMax = new Vector2(anchorMaxX - 0.01f, 0.95f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;

        Image img = slot.GetComponent<Image>();
        img.color = available ? bgColor : new Color(0.2f, 0.2f, 0.2f);

        bool isCard = false;   //--- 2026-07-15 카드 여부(가격 텍스트 위치 분기용)

        //--- 2026-07-06 카드면 블록 모양(색 셀) + 효과 이름, 아니면(유물/판매됨) 이름 텍스트
        if (shapeName != null && colorID > 0)
        {
            var shapeHost = UIBuilder.NewUI("Shape", slot.transform, typeof(RectTransform));
            UIBuilder.SetAnchors((RectTransform)shapeHost.transform, new Vector2(0.15f, 0.55f), new Vector2(0.85f, 0.9f));
            ShapeMiniView.Build((RectTransform)shapeHost.transform, shapeName, colorID);
            //--- 2026-07-15 이름/가격 세로 범위가 겹쳐 글씨가 포개지던 문제 → 이름(0.42~0.52)·가격(0.29~0.4)으로 분리
            var keywords = new BlockCardKeywords(rt, rt, new Vector2(0, 0.42f), new Vector2(1, 0.52f), 26);
            keywords.SetColor(colorID);
            isCard = true;
        }
        else
        {
            CreateChildText(slot.transform, "Name", new Vector2(0, 0.55f), new Vector2(1, 0.85f), itemName, 36, Color.white);
        }

        if (price > 0)
        {
            //--- 2026-07-15 카드면 이름 바로 아래 좁은 띠(겹침 방지), 유물/기타면 기존 위치
            Vector2 pMin = isCard ? new Vector2(0, 0.29f) : new Vector2(0, 0.3f);
            Vector2 pMax = isCard ? new Vector2(1, 0.4f)  : new Vector2(1, 0.55f);
            Text priceText = CreateChildText(slot.transform, "Price", pMin, pMax, $"{price} 골드", 32, new Color(1f, 0.85f, 0.3f));
        }

        if (available && Run.stats.gold >= price)
        {
            GameObject btnGO = new GameObject("BuyButton", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGO.transform.SetParent(slot.transform, false);
            btnGO.layer = LayerMask.NameToLayer("UI");
            RectTransform brt = btnGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.15f, 0.05f);
            brt.anchorMax = new Vector2(0.85f, 0.25f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = Vector2.zero;

            btnGO.GetComponent<Image>().color = new Color(0.3f, 0.65f, 0.3f);
            DungeonButtonSkin.Apply(btnGO.GetComponent<Button>());
            btnGO.GetComponent<Button>().onClick.AddListener(() => onBuy());

            CreateChildText(btnGO.transform, "Label", Vector2.zero, Vector2.one, "구매", 30, Color.white);
        }
        else if (available)
        {
            CreateChildText(slot.transform, "NotEnough", new Vector2(0.1f, 0.05f), new Vector2(0.9f, 0.25f), "골드 부족", 26, Color.gray);
        }

        return slot;
    }

    void BuyCard(int index)
    {
        if (cardOffers[index] == null) return;
        if (Run.stats.gold < cardPrice) return;

        Run.stats.gold -= cardPrice;
        Run.AddBlock(new DeckEntry(cardOffers[index].name, cardColorIDs[index]));
        Debug.Log($"카드 구매: {cardOffers[index].name} [{BlockColors.Name(cardColorIDs[index])}] (-{cardPrice}골드)");
        cardOffers[index] = null;
        BuildUI();
    }

    void BuyRelic(int index)
    {
        if (relicOffers[index] == null) return;
        if (Run.stats.gold < relicPrice) return;

        Run.stats.gold -= relicPrice;
        Relic relic = relicOffers[index];
        Run.ownedRelics.Add(relic);
        relic.OnAcquire(Run.stats);
        Debug.Log($"유물 구매: {relic.Name} (-{relicPrice}골드)");
        relicOffers[index] = null;
        BuildUI();
    }

    void CreateLeaveButton(Transform parent)
    {
        if (parent.Find("LeaveButton") != null) return;
        GameObject go = new GameObject("LeaveButton", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.4f, 0.02f);
        rt.anchorMax = new Vector2(0.6f, 0.1f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        go.GetComponent<Image>().color = new Color(0.4f, 0.4f, 0.4f);
        DungeonButtonSkin.Apply(go.GetComponent<Button>());
        go.GetComponent<Button>().onClick.AddListener(() => SceneManager.LoadScene("MapScene"));
        CreateChildText(go.transform, "Label", Vector2.zero, Vector2.one, "나가기", 40, Color.white);
    }

    void UpdateGoldUI()
    {
        if (goldText != null) goldText.text = $"골드 {Run.stats.gold}";
        if (_reforgeButton != null)
        {
            _reforgeButton.interactable = !_reforged && Run.stats.gold >= ReforgePrice;
            if (_reforged) _reforgeButton.GetComponentInChildren<Text>().text = "재가공 완료";
        }
    }

    //--- 2026-06-30 공용 UIBuilder로 위임(중복 제거)
    RectTransform FindOrCreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        => UIBuilder.FindOrCreateRect(parent, name, anchorMin, anchorMax);

    Text FindOrCreateText(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, int fontSize, TextAnchor align)
        => UIBuilder.FindOrCreateText(parent, name, anchorMin, anchorMax, fontSize, align);

    Text CreateChildText(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, string text, int fontSize, Color color)
        => UIBuilder.ChildText(parent, name, anchorMin, anchorMax, text, fontSize, color);
}
