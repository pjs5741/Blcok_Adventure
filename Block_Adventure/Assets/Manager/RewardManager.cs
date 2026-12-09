using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

public class RewardManager : MonoBehaviour
{
    private const int RewardLabelSize = 60;

    public static RewardManager Instance;

    [Header("UI")]
    public GameObject rewardSelectPanel;
    public GameObject cardSelectPanel;
    public RewardCard[] rewardCards;
    public Button blockCardButton;
    public Button relicButton;
    public Button skipButton;

    [Header("보상 블록 목록 (빈 경우 Resources/Block 전체 사용)")]
    public GameObject[] rewardBlockPrefabs;

    private bool _isProceeded;
    private RelicHolder relicHolder;
    private List<Relic> _relicChoices = new();
    private GameObject _relicOptions;
    private Relic _pendingRelic;   // 이번 보상에서 줄 유물 (엘리트/보스에서만, 중복 제외하고 미리 뽑음)
    //--- 2026-07-15 골드도 블록/유물처럼 "버튼(슬롯)"으로 표시 (기존 떠 있는 텍스트 → 버튼). 클릭 시 획득.
    private Button goldButton;
    private Text goldAmount;
    private Button _consumableButton;
    private Button _openCardReward;
    private Text _cardTitle;
    private readonly List<(GameObject prefab, int color)> _blockOffers = new();
    private readonly List<(GameObject prefab, int color)> _consumableOffers = new();
    private int _pendingGold;

    void Awake()
    {
        Instance = this;
        Init();

        DungeonButtonSkin.Apply(blockCardButton);
        DungeonButtonSkin.Apply(relicButton);
        DungeonButtonSkin.Apply(skipButton);
        foreach (var card in rewardCards) DungeonButtonSkin.Apply(card.GetComponent<Button>());

        blockCardButton.onClick.AddListener(ClickBlockButton);
        relicButton.onClick.AddListener(ClickRelicButton);
        skipButton.onClick.AddListener(ClickSkipButton);
        blockCardButton.onClick.AddListener(() => AudioManager.Play(GameSound.UiClick));
        relicButton.onClick.AddListener(() => AudioManager.Play(GameSound.Reward));
        skipButton.onClick.AddListener(() => AudioManager.Play(GameSound.UiCancel));

        //--- 2026-08-24 WebGL 보상 글씨 가독성: 씬에 저장된 LegacyRuntime 폰트는 WebGL에서 한글이
        // 매우 흐리거나 거의 안 보일 수 있다. 보상 패널의 기존 Text까지 프로젝트 한글 폰트로 강제한다.
        NormalizeRewardTypography();
        CreateGoldButton();
        CreateCardRewardControls();

        cardSelectPanel.SetActive(false);
        rewardSelectPanel.SetActive(false);
    }

    void CreateGoldButton()
    {
        goldButton = UIBuilder.Button(rewardSelectPanel.transform, "GoldButton", null, RewardLabelSize,
            ClickGoldButton, new Color(0.55f, 0.45f, 0.15f));
        var content = UIBuilder.NewUI("CoinAndAmount", goldButton.transform, typeof(RectTransform),
            typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        UIBuilder.SetAnchors((RectTransform)content.transform, Vector2.one * 0.5f, Vector2.one * 0.5f);
        var layout = content.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 14f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        var fitter = content.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var icon = UIBuilder.Image(content.transform, "Coin", Color.white);
        icon.sprite = Resources.Load<Sprite>("UI/RewardCoin");
        icon.raycastTarget = false;
        icon.preserveAspect = true;
        icon.gameObject.SetActive(icon.sprite != null);
        var iconSize = icon.gameObject.AddComponent<LayoutElement>();
        iconSize.preferredWidth = 76;
        iconSize.preferredHeight = 76;

        goldAmount = UIBuilder.Text(content.transform, "Amount", "", RewardLabelSize, Color.white, TextAnchor.MiddleCenter);
        goldAmount.raycastTarget = false;
        ApplyTypography(goldAmount);
        goldButton.gameObject.SetActive(false);
    }

    void CreateCardRewardControls()
    {
        _consumableButton = UIBuilder.Button(rewardSelectPanel.transform, "ConsumableReward", "일회성",
            RewardLabelSize, () => OpenCardReward(_consumableButton, _consumableOffers, "일회성"), new Color(0.45f, 0.26f, 0.42f));
        ApplyTypography(_consumableButton.GetComponentInChildren<Text>());

        _cardTitle = UIBuilder.ChildText(cardSelectPanel.transform, "CardTitle", new Vector2(0.2f, 0.89f),
            new Vector2(0.8f, 0.99f), "", RewardLabelSize, Color.white);
        _cardTitle.raycastTarget = false;
        ApplyTypography(_cardTitle);
        var back = UIBuilder.Button(cardSelectPanel.transform, "BackToRewards", "보상 목록", 34,
            ReturnToRewardList, new Color(0.29f, 0.32f, 0.39f));
        UIBuilder.SetAnchors((RectTransform)back.transform, new Vector2(0.78f, 0.025f), new Vector2(0.98f, 0.12f));
    }

    void NormalizeRewardTypography()
    {
        ApplyTypography(rewardSelectPanel);
        ApplyTypography(cardSelectPanel);
    }

    static void ApplyTypography(GameObject panel)
    {
        if (panel == null) return;
        foreach (var text in panel.GetComponentsInChildren<Text>(true))
        {
            if (text.gameObject.name == "TitleText") text.fontSize = Mathf.Max(text.fontSize, 72);
            else if (text.transform.parent != null && text.transform.parent.GetComponent<Button>() != null)
                text.fontSize = RewardLabelSize;
            ApplyTypography(text);
        }
    }

    static void ApplyTypography(Text text)
    {
        text.font = UIFont.Bold;
        Color c = text.color;
        c.a = 1f;
        text.color = c;

        if (text.GetComponent<Outline>() != null) return;
        var outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.92f);
        outline.effectDistance = new Vector2(2f, -2f);
        outline.useGraphicAlpha = true;
    }

    private void Init()
    {
        if (cardSelectPanel == null)
            cardSelectPanel = transform.Find("CardSelectPanel").gameObject;
        if (rewardSelectPanel == null)
            rewardSelectPanel = transform.Find("RewardSelectPanel").gameObject;
        if (rewardCards == null || rewardCards.Length == 0)
            rewardCards = cardSelectPanel.GetComponentsInChildren<RewardCard>(true);
        if (rewardBlockPrefabs == null || rewardBlockPrefabs.Length == 0)
            rewardBlockPrefabs = Resources.LoadAll<GameObject>("RewardBlock");
        if (blockCardButton == null)
            blockCardButton = rewardSelectPanel.transform.Find("BlockCardButton").GetComponent<Button>();
        if (relicButton == null)
            relicButton = rewardSelectPanel.transform.Find("RelicButton").GetComponent<Button>();
        if (skipButton == null)
            skipButton = rewardSelectPanel.transform.Find("SkipButton").GetComponent<Button>();
        if (relicHolder == null)
            relicHolder = FindFirstObjectByType<RelicHolder>();
    }

    public IEnumerator ShowReward(Monster monster = null)
    {
        bool offersConsumable = monster != null && Random.value < Tuning.ConsumableRewardChance;
        AudioManager.Play(GameSound.Reward);
        _isProceeded = false;

        //--- 2026-07-15 골드 보상: 자동 지급/텍스트 → 블록·유물처럼 버튼(슬롯)으로. 클릭 시 획득(스킵해도 안 잃도록 스킵 시 자동 수령).
        _pendingGold = monster != null ? monster.GoldReward : 0;
        if (goldButton != null)
        {
            goldButton.gameObject.SetActive(_pendingGold > 0);
            goldAmount.text = $"+{_pendingGold}";
        }

        var shapes = monster != null ? monster.RewardShapes : null;
        _consumableOffers.Clear();
        if (offersConsumable)
        {
            var bombShape = RollShape(shapes);
            if (bombShape != null) _consumableOffers.Add((bombShape, BlockColors.Bomb));
            var cutterShape = LoadShape(BlockColors.LineCutterShape);
            if (cutterShape != null) _consumableOffers.Add((cutterShape, BlockColors.LineCutter));
        }

        _openCardReward = null;
        _blockOffers.Clear();
        for (int i = 0; i < rewardCards.Length; i++)
        {
            var prefab = RollShape(shapes);
            if (prefab != null) _blockOffers.Add((prefab, CharacterBuilds.RollDeckOfferColor(Run.stats.character)));
        }

        //--- 2026-06-23 유물은 엘리트/보스 노드에서만, 종류당 1개(중복 제외). 다 모았으면 버튼 X
        var node = Run.mapState?.GetNode(Run.mapState.currentNodeId);
        bool relicNode = node != null && (node.type == NodeType.Elite || node.type == NodeType.Boss);
        _relicChoices.Clear();
        if (node != null && node.type == NodeType.Elite &&
            !Run.mapState.completedNodeIds.Any(id => Run.mapState.GetNode(id)?.type == NodeType.Elite))
        {
            foreach (var buildRelic in new Relic[] { new Relic_WideAnvil(), new Relic_ChainFuse() })
                if (!Run.ownedRelics.Any(relic => relic.GetType() == buildRelic.GetType())) _relicChoices.Add(buildRelic);
        }
        _pendingRelic = relicNode ? RelicRegistry.GetRandomExcluding(Run.ownedRelics.Concat(_relicChoices)) : null;

        blockCardButton.gameObject.SetActive(_blockOffers.Count > 0);
        _consumableButton.gameObject.SetActive(_consumableOffers.Count > 0);
        relicButton.gameObject.SetActive(_pendingRelic != null || _relicChoices.Count > 0);
        skipButton.gameObject.SetActive(true);
        RealignButtons();

        gameObject.SetActive(true);
        rewardSelectPanel.SetActive(true);

        yield return new WaitUntil(() => _isProceeded);

        cardSelectPanel.SetActive(false);
        rewardSelectPanel.SetActive(false);
        gameObject.SetActive(false);
    }

    //--- 2026-07-15 골드 버튼 클릭 → 골드 획득 후 버튼 숨김(블록 카드 획득 흐름과 동일)
    public void ClickGoldButton()
    {
        if (_pendingGold <= 0) return;
        Run.stats.gold += _pendingGold;
        AudioManager.Play(GameSound.Gold);
        Debug.Log($"💰 골드 +{_pendingGold} 획득");
        _pendingGold = 0;
        goldButton.gameObject.SetActive(false);
        RealignButtons();
    }

    //--- 2026-06-30 모양 가중 추첨(카드 1장 = 1회 독립시행). 가중치 없거나 로드 실패 시 기본 풀로 폴백.
    GameObject RollShape(ShapeDrop[] shapes)
    {
        if (shapes != null && shapes.Length > 0)
        {
            float total = 0f;
            foreach (var s in shapes) total += s.weight;
            float r = Random.value * total;
            foreach (var s in shapes)
            {
                r -= s.weight;
                if (r <= 0f)
                {
                    var p = LoadShape(s.shape);
                    if (p != null) return p;   // 로드 실패(예: 미생성 프리팹)면 폴백으로
                    break;
                }
            }
        }
        if (rewardBlockPrefabs != null && rewardBlockPrefabs.Length > 0)
            return rewardBlockPrefabs[Random.Range(0, rewardBlockPrefabs.Length)];
        return null;
    }

    static GameObject LoadShape(string name)
        => Resources.Load<GameObject>($"Block/{name}") ?? Resources.Load<GameObject>($"RewardBlock/{name}");

    public void OnCardSelected(GameObject blockPrefab, int colorID)
    {
        if (_openCardReward == null || blockPrefab == null) return;
        AudioManager.Play(GameSound.Reward);
        GameManager.Instance?.spawner?.AddBlockToPool(blockPrefab, colorID);
        _openCardReward.gameObject.SetActive(false);
        RealignButtons();
        ReturnToRewardList();
    }

    public void ClickBlockButton() => OpenCardReward(blockCardButton, _blockOffers, "블록 보상");

    void OpenCardReward(Button reward, List<(GameObject prefab, int color)> offers, string title)
    {
        if (!reward.gameObject.activeInHierarchy || offers.Count == 0) return;
        _openCardReward = reward;
        _cardTitle.text = title;
        for (int i = 0; i < rewardCards.Length; i++)
        {
            var card = rewardCards[i];
            bool hasOffer = i < offers.Count;
            card.gameObject.SetActive(hasOffer);
            if (!hasOffer) continue;
            var (prefab, color) = offers[i];
            card.Setup(prefab, color);
            UIBuilder.SetRect((RectTransform)card.transform, new Vector2((i + 0.5f) / offers.Count, 0.51f),
                new Vector2(Mathf.Min(0.27f, 0.72f / offers.Count), 0.74f), Vector2.one * 0.5f);
        }
        rewardSelectPanel.SetActive(false);
        cardSelectPanel.SetActive(true);
    }

    void ReturnToRewardList()
    {
        _openCardReward = null;
        if (_relicOptions != null) { Destroy(_relicOptions); _relicOptions = null; }
        cardSelectPanel.SetActive(false);
        rewardSelectPanel.SetActive(true);
    }

    public void ClickRelicButton()
    {
        if (_relicChoices.Count == 0)
        {
            if (_pendingRelic != null) ClaimRelic(_pendingRelic);
            return;
        }

        var offers = new List<Relic>(_relicChoices);
        if (_pendingRelic != null) offers.Add(_pendingRelic);
        foreach (var card in rewardCards) card.gameObject.SetActive(false);
        _cardTitle.text = "유물 하나 선택";
        _relicOptions = UIBuilder.NewUI("RelicOptions", cardSelectPanel.transform, typeof(RectTransform));
        for (int i = 0; i < offers.Count; i++)
        {
            Relic relic = offers[i];
            var btn = UIBuilder.Button(_relicOptions.transform, $"Relic_{RelicRegistry.IndexOf(relic)}", null, 0,
                () => ClaimRelic(relic), new Color(0.31f, 0.24f, 0.36f));
            UIBuilder.SetRect((RectTransform)btn.transform, new Vector2((i + 0.5f) / offers.Count, 0.52f),
                new Vector2(0.28f, 0.65f), Vector2.one * 0.5f);
            var icon = UIBuilder.Image(btn.transform, "Icon", Color.white);
            icon.sprite = relic.GetIcon();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            UIBuilder.SetAnchors(icon.rectTransform, new Vector2(0.14f, 0.51f), new Vector2(0.86f, 0.91f));
            var name = UIBuilder.ChildText(btn.transform, "Name", new Vector2(0.05f, 0.38f), new Vector2(0.95f, 0.54f),
                relic.Name, 41, new Color(1f, 0.81f, 0.44f));
            ApplyTypography(name);
            UIBuilder.ChildText(btn.transform, "Description", new Vector2(0.08f, 0.07f), new Vector2(0.92f, 0.4f),
                relic.Description, 30, Color.white);
        }
        rewardSelectPanel.SetActive(false);
        cardSelectPanel.SetActive(true);
    }

    void ClaimRelic(Relic relic)
    {
        if (relic != _pendingRelic && !_relicChoices.Contains(relic)) return;
        if (relicHolder == null) relicHolder = FindFirstObjectByType<RelicHolder>();
        if (relicHolder == null) return;
        relicHolder.AddRelic(relic);
        _pendingRelic = null;
        _relicChoices.Clear();
        relicButton.gameObject.SetActive(false);
        RealignButtons();
        ReturnToRewardList();
    }

    public void ClickSkipButton()
    {
        //--- 2026-07-15 골드는 보장 보상이므로 안 받고 스킵해도 잃지 않게 자동 수령
        if (_pendingGold > 0) { Run.stats.gold += _pendingGold; Debug.Log($"💰 골드 +{_pendingGold} 자동 수령(스킵)"); _pendingGold = 0; }
        _isProceeded = true;
    }

    void RealignButtons()
    {
        // SkipButton은 우하단 고정 위치. 나머지 보상은 위 슬롯부터 채움
        //--- 2026-07-15 골드 버튼을 맨 위에 추가. x는 0.72까지만(우하단 스킵 버튼 0.75~와 안 겹치게)
        var active = new List<RectTransform>();
        if (goldButton != null && goldButton.gameObject.activeSelf) active.Add(goldButton.GetComponent<RectTransform>());
        if (blockCardButton.gameObject.activeSelf) active.Add(blockCardButton.GetComponent<RectTransform>());
        if (_consumableButton.gameObject.activeSelf) active.Add(_consumableButton.GetComponent<RectTransform>());
        if (relicButton.gameObject.activeSelf) active.Add(relicButton.GetComponent<RectTransform>());

        const float topY = 0.72f;
        const float spacing = 0.04f;
        float slotHeight = Mathf.Min(0.19f, (topY - 0.04f - spacing * (active.Count - 1)) / Mathf.Max(1, active.Count));

        for (int i = 0; i < active.Count; i++)
        {
            float top = topY - i * (slotHeight + spacing);
            float bottom = top - slotHeight;
            active[i].anchorMin = new Vector2(0.2f, bottom);
            active[i].anchorMax = new Vector2(0.72f, top);
            active[i].anchoredPosition = Vector2.zero;
            active[i].sizeDelta = Vector2.zero;
        }
    }
}
