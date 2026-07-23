using UnityEngine;
using UnityEngine.UI;

//--- 2026-07-23 몬스터 머리 위 HUD(인텐트 아이콘 + 공격 카운트다운 + 독/화상 배지) 전담.
// Monster.cs가 전투 로직과 UI 생성을 한 파일에 섞어 비대해져서 분리(SRP). Monster는 상태만 넘기고 표시는 이 클래스가 담당.
// HP바는 currentHp와 강결합이라 Monster에 남김.
public class MonsterHud
{
    Image _intentIcon;
    TooltipTarget _intentTip;
    Text _countdown;
    GameObject _poisonBadge, _burnBadge;
    Text _poisonCount, _burnCount;

    //--- 인텐트별 아이콘 캐시. Resources/IntentIcons/<enum이름>.png. 없으면 무지개 placeholder.
    static readonly System.Collections.Generic.Dictionary<MonsterIntent, Sprite> _intentSprites
        = new System.Collections.Generic.Dictionary<MonsterIntent, Sprite>();

    public bool Built => _intentTip != null;

    // 몬스터 자식 월드스페이스 Canvas 위에 HUD 구성. canvas 없으면 조용히 스킵(널가드는 각 Set 메서드가 담당).
    public void Build(Canvas canvas)
    {
        if (canvas == null) return;

        // 월드 스페이스 캔버스에서 호버(툴팁) 동작하도록 레이캐스터 + 카메라 보장
        if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
        if (canvas.renderMode == RenderMode.WorldSpace && canvas.worldCamera == null) canvas.worldCamera = Camera.main;

        Transform existing = canvas.transform.Find("IntentIcon");
        if (existing != null)
        {
            _intentIcon = existing.GetComponent<Image>();
            _intentTip = existing.GetComponent<TooltipTarget>();
            var cd = existing.Find("Countdown");
            if (cd != null) _countdown = cd.GetComponent<Text>();
            return;
        }

        GameObject iconObj = new GameObject("IntentIcon", typeof(RectTransform), typeof(Image), typeof(TooltipTarget));
        iconObj.transform.SetParent(canvas.transform, false);

        _intentIcon = iconObj.GetComponent<Image>();
        _intentIcon.sprite = PlaceholderSprite.Rainbow;   // 아이콘 없는 인텐트(예: 신규) 폴백
        _intentIcon.preserveAspect = true;
        _intentTip = iconObj.GetComponent<TooltipTarget>();

        RectTransform rt = iconObj.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0, 40);
        rt.sizeDelta = new Vector2(48, 48);

        // 공격까지 남은 턴 숫자 — 인텐트 아이콘 우하단(독/화상 배지와 동일한 위치 규칙)
        GameObject cdObj = new GameObject("Countdown", typeof(RectTransform), typeof(Text));
        cdObj.transform.SetParent(iconObj.transform, false);
        _countdown = cdObj.GetComponent<Text>();
        _countdown.font = UIFont.Bold;
        _countdown.fontSize = 22;
        _countdown.alignment = TextAnchor.LowerRight;
        _countdown.color = Color.white;
        _countdown.raycastTarget = false;
        _countdown.horizontalOverflow = HorizontalWrapMode.Overflow;
        _countdown.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform cdrt = cdObj.GetComponent<RectTransform>();
        cdrt.anchorMin = cdrt.anchorMax = new Vector2(1f, 0f);   // 우하단
        cdrt.pivot = new Vector2(1f, 0f);
        cdrt.anchoredPosition = new Vector2(6, -4);
        cdrt.sizeDelta = new Vector2(40, 26);

        // 상태(독/화상) 배지 — 아이콘 이미지 + 우하단 숫자 + 호버 툴팁. 인텐트 옆에 나란히.
        _poisonBadge = CreateDebuffBadge(canvas.transform, 3, new Vector2(50, 40), out _poisonCount);  // 독=독약
        _burnBadge   = CreateDebuffBadge(canvas.transform, 2, new Vector2(98, 40), out _burnCount);    // 화상=화염
    }

    // 인텐트 아이콘 + 호버 툴팁 갱신
    public void SetIntent(MonsterIntent intent, bool enraged)
    {
        if (_intentTip == null) return;
        if (_intentIcon != null)
        {
            var sp = IntentSprite(intent);
            _intentIcon.sprite = sp != null ? sp : PlaceholderSprite.Rainbow;
        }
        _intentTip.title = IntentTitle(intent);
        _intentTip.body = IntentDesc(intent);
        //--- 광폭화 중 줄추가는 개수 강화 안내
        if (enraged && intent == MonsterIntent.RowAttack)
            _intentTip.body = $"광폭화! 바닥에 회색 줄을 {Tuning.EnrageRows}개 추가한다.";
    }

    // 공격까지 남은 턴 수 표시
    public void SetCountdown(int turns)
    {
        if (_countdown != null) _countdown.text = turns.ToString();
    }

    // 독/화상 배지 갱신 — 걸린 순서(order 작을수록 왼쪽)로 빈틈없이 배치
    public void SetStatus(int poisonStacks, int poisonOrder, int burnStacks, int burnOrder)
    {
        const float baseX = 50f, y = 40f;
        float spacing = Tuning.BadgeSpacing;

        var active = new System.Collections.Generic.List<(int order, GameObject badge, Text count, int stacks)>();
        if (poisonStacks > 0 && _poisonBadge != null) active.Add((poisonOrder, _poisonBadge, _poisonCount, poisonStacks));
        if (burnStacks > 0 && _burnBadge != null) active.Add((burnOrder, _burnBadge, _burnCount, burnStacks));
        active.Sort((a, b) => a.order.CompareTo(b.order));

        if (_poisonBadge != null) _poisonBadge.SetActive(false);
        if (_burnBadge != null) _burnBadge.SetActive(false);

        for (int i = 0; i < active.Count; i++)
        {
            active[i].badge.SetActive(true);
            ((RectTransform)active[i].badge.transform).anchoredPosition = new Vector2(baseX + i * spacing, y);
            if (active[i].count != null) active[i].count.text = active[i].stacks.ToString();
        }
    }

    // 디버프 배지 생성: 아이콘 + 우하단 숫자 텍스트 + 호버 툴팁
    static GameObject CreateDebuffBadge(Transform parent, int colorID, Vector2 anchoredPos, out Text countText)
    {
        GameObject b = new GameObject("DebuffBadge", typeof(RectTransform), typeof(Image), typeof(TooltipTarget));
        b.transform.SetParent(parent, false);
        var img = b.GetComponent<Image>();
        var icon = BlockColors.Icon(colorID);
        img.sprite = icon != null ? icon : PlaceholderSprite.Rainbow;
        img.preserveAspect = true;
        img.raycastTarget = true;   // 호버용

        var tip = b.GetComponent<TooltipTarget>();
        tip.title = BlockColors.Name(colorID);
        tip.body = BlockColors.Desc(colorID);
        var rt = b.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(Tuning.BadgeSize, Tuning.BadgeSize);   //--- 버프/디버프 공용 크기

        GameObject c = new GameObject("Count", typeof(RectTransform), typeof(Text));
        c.transform.SetParent(b.transform, false);
        countText = c.GetComponent<Text>();
        countText.font = UIFont.Bold;
        countText.fontSize = 22;
        countText.alignment = TextAnchor.LowerRight;
        countText.color = Color.white;
        countText.raycastTarget = false;
        countText.horizontalOverflow = HorizontalWrapMode.Overflow;
        countText.verticalOverflow = VerticalWrapMode.Overflow;
        var crt = c.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(1f, 0f);   // 아이콘 우하단
        crt.pivot = new Vector2(1f, 0f);
        crt.anchoredPosition = new Vector2(6, -4);             // 살짝 바깥쪽
        crt.sizeDelta = new Vector2(40, 26);
        return b;
    }

    static Sprite IntentSprite(MonsterIntent intent)
    {
        if (_intentSprites.TryGetValue(intent, out var s)) return s;
        s = Resources.Load<Sprite>($"IntentIcons/{intent}");   // 아직 없는 건 null → 폴백
        _intentSprites[intent] = s;
        return s;
    }

    static string IntentTitle(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack         => "줄 추가",
        MonsterIntent.ConvertBlocks     => "블록 변환",
        MonsterIntent.Blind             => "시야 가림",
        MonsterIntent.GravityShift      => "중력 왼쪽",
        MonsterIntent.GravityShiftRight => "중력 오른쪽",
        MonsterIntent.Pivot             => "판 회전",
        MonsterIntent.SelfCleanse       => "정화",
        MonsterIntent.Dispel            => "디스펠",
        MonsterIntent.Freeze            => "얼림",
        MonsterIntent.TimeBomb          => "시한폭탄",
        MonsterIntent.Devour            => "삼키기",
        _ => "?"
    };

    static string IntentDesc(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack         => "바닥에 회색 줄을 추가한다.",
        MonsterIntent.ConvertBlocks     => $"판 {Tuning.ConvertSpotCount}군데를 오염시켜 주변 블록을 회색으로 만든다.",
        MonsterIntent.Blind             => "몇 턴간 쌓인 블록이 보이지 않는다.",
        MonsterIntent.GravityShift      => "몇 턴간 중력이 왼쪽으로 작용한다.",
        MonsterIntent.GravityShiftRight => "몇 턴간 중력이 오른쪽으로 작용한다.",
        MonsterIntent.Pivot             => "판을 90도 회전시킨다.",
        MonsterIntent.SelfCleanse       => "자신의 독·화상을 모두 제거한다.",
        MonsterIntent.Dispel            => "플레이어의 버프(방패·공격 버프)를 모두 제거한다.",
        MonsterIntent.Freeze            => $"블록 {Tuning.FreezeCount}개를 얼린다. 언 블록은 색깔 매칭이 안 되고, 줄 클리어로만 지울 수 있다. {Tuning.FreezeTurns}턴 뒤 녹는다.",
        MonsterIntent.TimeBomb          => $"판에 시한폭탄을 설치한다. {Tuning.TimeBombTurns}턴 안에 줄 클리어 등으로 없애지 못하면 터져서 주변이 회색이 된다.",
        MonsterIntent.Devour            => "쌓인 블록을 원형으로 삼켜 소화해버린다. 삼켜진 자리는 구멍이 되어 줄 완성이 어려워진다.",
        _ => ""
    };
}
