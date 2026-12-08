using System.Collections.Generic;
using UnityEngine;

//--- 2026-06-29 이벤트 노드 데이터 + 효과 적용. 유물/몬스터 레지스트리와 같은 정적 목록 패턴.
// 효과는 전부 Run 상태 조작(상점/보상과 동일). 배경은 Resources/UI/Event의 공용 테마를 재사용한다.

public enum EventEffect { None, Gold, Relic, Card, GridClean, GridGarbage, GridGold, GridScrap }

public class EventChoice
{
    public string label;
    public string resultText;
    public EventEffect effect;
    public int amount;        // 골드량 / 정리·쓰레기 줄 수
    public int goldCost;      // 선택 비용(골드). 부족하면 버튼 비활성
    public EventEffect effect2;   // 보조 효과(위험-보상용, 예: 골드+회색줄)
    public int amount2;
    public int cardColor;
    public string cardShape;

    public bool IsAvailableFor(PlayerCharacter character) =>
        cardColor == 0 || CharacterBuilds.CanOfferColor(character, cardColor);

    public EventChoice(string label, string resultText, EventEffect effect, int amount = 0, int goldCost = 0,
        EventEffect effect2 = EventEffect.None, int amount2 = 0, int cardColor = 0, string cardShape = null)
    {
        this.label = label;
        this.resultText = resultText;
        this.effect = effect;
        this.amount = amount;
        this.goldCost = goldCost;
        this.effect2 = effect2;
        this.amount2 = amount2;
        this.cardColor = cardColor;
        this.cardShape = cardShape;
    }
}

public class EventDef
{
    public string title;
    public string body;
    public List<EventChoice> choices;
    public string backgroundName;   // 선택: Resources 경로. 지금은 비움(플레이스홀더 배경)

    public EventDef(string title, string body, List<EventChoice> choices, string backgroundName = null)
    {
        this.title = title;
        this.body = body;
        this.choices = choices;
        this.backgroundName = backgroundName;
    }
}

public static class EventRegistry
{
    public static EventDef GetRandom() => All[Random.Range(0, All.Count)];

    public static readonly List<EventDef> All = new List<EventDef>
    {
        new EventDef("낡은 제단", "이끼 낀 돌 제단에 동전 구멍이 보인다. 무언가 응답을 기다리는 듯하다.",
            new List<EventChoice>
            {
                new EventChoice("동전을 바친다 (50골드)", "제단이 빛나고, 낯선 힘이 손에 깃든다.", EventEffect.Relic, goldCost: 50),
                new EventChoice("그냥 지나간다", "제단을 뒤로하고 길을 재촉한다.", EventEffect.None),
            }, "UI/Event/AncientAltar-v1"),

        new EventDef("버려진 보급품", "무너진 천막 아래 먼지 쌓인 상자가 놓여 있다.",
            new List<EventChoice>
            {
                new EventChoice("상자를 연다", "안에서 쓸 만한 블록 하나를 찾아냈다!", EventEffect.Card),
                new EventChoice("주변 금화만 줍는다", "상자는 두고, 바닥에 흩어진 금화만 챙겼다.", EventEffect.Gold, amount: 40),
            }, "UI/Event/AbandonedCamp-v1"),

        new EventDef("굶주린 떠돌이", "야윈 떠돌이가 길을 막는다. \"가진 걸 조금만 나눠주겠나…?\"",
            new List<EventChoice>
            {
                new EventChoice("골드를 나눠준다 (30골드)", "떠돌이는 미소 지으며 낡은 부적을 건넸다.", EventEffect.Relic, goldCost: 30),
                new EventChoice("매몰차게 지나친다", "떠돌이의 시선을 뒤로하고 떠난다.", EventEffect.None),
            }, "UI/Event/StrangeEncounter-v1"),

        new EventDef("버려진 정비소", "녹슨 작업대가 놓인 정비소. 연장 몇 개가 아직 쓸 만해 보인다.",
            new List<EventChoice>
            {
                new EventChoice("쌓인 블록을 정리한다", "위쪽에 쌓인 블록을 말끔히 걷어냈다.", EventEffect.GridClean, amount: 2),
                new EventChoice("연장을 팔아 금화를 챙긴다", "쓸 만한 연장을 팔아 금화를 얻었다.", EventEffect.Gold, amount: 35),
            }, "UI/Event/AbandonedCamp-v1"),

        new EventDef("도박꾼의 제안", "복면을 쓴 자가 동전을 튕긴다. \"운을 시험해보겠나?\"",
            new List<EventChoice>
            {
                new EventChoice("건다 (40골드)", "운이 좋았다 — 희귀한 블록을 손에 넣었다!", EventEffect.Card, goldCost: 40),
                new EventChoice("거절한다", "도박꾼은 어깨를 으쓱하며 사라졌다.", EventEffect.None),
            }, "UI/Event/StrangeEncounter-v1"),

        new EventDef("버려진 광맥", "동굴 벽에 금빛 광맥이 번뜩인다. 캐내면 그리드에 금괴가 박힐 것이다.",
            new List<EventChoice>
            {
                new EventChoice("한 줄 캐낸다", "금괴 한 줄을 그리드에 실어 담았다. 깨서 챙겨야 한다.", EventEffect.GridGold, amount: 1),
                new EventChoice("그냥 지나간다", "괜한 짐이 될까 봐 손대지 않았다.", EventEffect.None),
            }, "UI/Event/CursedTreasury-v1"),

        new EventDef("무너진 보물 창고", "금괴가 천장까지 쌓인 창고. 욕심내면 손이 무거워진다.",
            new List<EventChoice>
            {
                new EventChoice("두 줄 가득 퍼담는다", "금괴 두 줄을 그리드에 실었다. 다 깨면 큰 돈이지만 공간이 빠듯하다.", EventEffect.GridGold, amount: 2),
                new EventChoice("한 줄만 챙긴다", "무리하지 않고 한 줄만 담았다.", EventEffect.GridGold, amount: 1),
            }, "UI/Event/CursedTreasury-v1"),

        new EventDef("저주받은 금고", "묵직한 금고가 반쯤 열려 금화가 흘러나온다. 불길한 기운이 감돈다.",
            new List<EventChoice>
            {
                new EventChoice("금화를 움켜쥔다", "금화를 두둑이 챙겼지만, 저주가 깨어나 회색 잔해가 쏟아져 내렸다…",
                    EventEffect.Gold, amount: 90, effect2: EventEffect.GridGarbage, amount2: 2),
                new EventChoice("건드리지 않는다", "불길함을 느끼고 조용히 발길을 돌린다.", EventEffect.None),
            }, "UI/Event/CursedTreasury-v1"),

        new EventDef("멈춘 대장간", "모루 위에 충전 블록이 얹혀 있다. 풀무를 다시 켜면 쌓인 재도 함께 쏟아질 것 같다.",
            new List<EventChoice>
            {
                new EventChoice("풀무를 켠다 (충전 블록, 회색 1줄)", "충전 블록을 건져냈다. 풀무에서 튀어나온 재가 보드에 내려앉았다.",
                    EventEffect.Card, effect2: EventEffect.GridGarbage, amount2: 1, cardColor: BlockColors.Charge),
                new EventChoice("절단 블록을 산다 (45골드)", "모루 아래에 보관된 1자 절단 블록을 받았다.",
                    EventEffect.Card, goldCost: 45, cardColor: BlockColors.LineCutter, cardShape: BlockColors.LineCutterShape),
                new EventChoice("작업대만 빌린다 (윗줄 1개 정리)", "공구를 빌려 보드 위쪽을 정리했다.", EventEffect.GridClean, amount: 1),
            }, "UI/Event/AbandonedCamp-v1"),

        new EventDef("두 병의 시약", "연금술사가 독약과 화염 시약을 하나씩 내려놓는다. 빈 병을 두 개 가져갈 여유는 없어 보인다.",
            new List<EventChoice>
            {
                new EventChoice("독약을 받는다", "보랏빛이 도는 병을 건네받았다.", EventEffect.Card, cardColor: 3),
                new EventChoice("화염 시약을 받는다", "뜨거운 병을 천으로 감싸 챙겼다.", EventEffect.Card, cardColor: 2),
                new EventChoice("시약 대신 금화를 받는다 (+20)", "빈손으로 갈 바에는 거래 값을 금화로 받기로 했다.", EventEffect.Gold, amount: 20),
                new EventChoice("정리 도구를 빌린다 (윗줄 1개 정리)", "남는 도구를 빌려 보드 위쪽을 정리했다.", EventEffect.GridClean, amount: 1),
            }, "UI/Event/StrangeEncounter-v1"),

        new EventDef("잔해 감정사", "수집상이 보드에 박힌 회색 잔해를 들여다본다. 그에게는 평범한 잔해도 연구 재료다.",
            new List<EventChoice>
            {
                new EventChoice("잔해를 넘긴다 (회색 최대 12칸 제거)", "감정사가 보드 위쪽부터 회색 잔해를 떼어냈다.", EventEffect.GridScrap, amount: 12),
                new EventChoice("감정사의 금괴를 산다 (15골드)", "금괴 한 줄을 보드에 실었다.", EventEffect.GridGold, amount: 1, goldCost: 15),
            }, "UI/Event/StrangeEncounter-v1"),

        new EventDef("봉인된 금제함", "제단 아래 쇠사슬에 묶인 함이 있다. 걸쇠 틈으로 유물이 보이고, 바닥에는 제물로 쓰인 금화가 남아 있다.",
            new List<EventChoice>
            {
                new EventChoice("봉인을 푼다 (25골드, 회색 1줄)", "함에서 유물을 꺼내자 천장의 잔해가 떨어졌다.", EventEffect.Relic,
                    goldCost: 25, effect2: EventEffect.GridGarbage, amount2: 1),
                new EventChoice("바닥의 금화만 챙긴다 (+25)", "걸쇠에 손대지 않고 제물로 쓰인 금화만 주웠다.", EventEffect.Gold, amount: 25),
            }, "UI/Event/AncientAltar-v1"),

        new EventDef("파수꾼의 무기고", "밤샘 근무를 마친 파수꾼이 무기를 정리하고 있다. 방패와 칼 중 하나를 넘겨주겠다고 한다.",
            new List<EventChoice>
            {
                new EventChoice("방패를 받는다 (25골드)", "파수꾼이 쓰던 방패를 챙겼다.", EventEffect.Card, goldCost: 25, cardColor: 4),
                new EventChoice("공격 블록을 받는다 (25골드)", "파수꾼이 손질한 장비를 챙겼다.", EventEffect.Card, goldCost: 25, cardColor: 1),
                new EventChoice("인사만 한다", "파수꾼과 인사를 나누고 길을 떠났다.", EventEffect.None),
            }, "UI/Event/AbandonedCamp-v1"),

        new EventDef("무너지는 수문", "수문 뒤에 물과 모래가 고여 있다. 옆에는 금화 주머니가 돌에 걸려 있다.",
            new List<EventChoice>
            {
                new EventChoice("수문을 열게 한다 (35골드, 윗줄 3개 정리)", "관리인이 수문을 열었다. 물살이 보드 위쪽을 쓸어냈다.", EventEffect.GridClean,
                    amount: 3, goldCost: 35),
                new EventChoice("금화 주머니를 당긴다 (+45, 회색 1줄)", "금화를 건졌지만 돌이 풀리며 잔해가 쏟아졌다.", EventEffect.Gold,
                    amount: 45, effect2: EventEffect.GridGarbage, amount2: 1),
                new EventChoice("수문에서 물러난다", "흔들리는 수문을 두고 자리를 피했다.", EventEffect.None),
            }, "UI/Event/CursedTreasury-v1"),
    };

    // 효과(주+보조) 적용 + 결과 보조 텍스트(획득/손실 내역) 반환
    public static string Apply(EventChoice c)
    {
        if (!c.IsAvailableFor(Run.stats.character) || Run.stats.gold < c.goldCost) return "";
        if (c.goldCost > 0) Run.stats.gold = Mathf.Max(0, Run.stats.gold - c.goldCost);

        string d1 = ApplyOne(c.effect, c.amount, c.cardColor, c.cardShape);
        string d2 = ApplyOne(c.effect2, c.amount2);
        return string.IsNullOrEmpty(d2) ? d1 : (d1 + " " + d2).Trim();
    }

    static string ApplyOne(EventEffect effect, int amount, int cardColor = 0, string cardShape = null)
    {
        switch (effect)
        {
            case EventEffect.Gold:
                Run.stats.gold = Mathf.Max(0, Run.stats.gold + amount);
                return amount >= 0 ? $"(골드 +{amount})" : $"(골드 {amount})";

            case EventEffect.Relic:
            {
                var relic = RelicRegistry.GetRandomExcluding(Run.ownedRelics);
                if (relic != null)
                {
                    Run.ownedRelics.Add(relic);
                    relic.OnAcquire(Run.stats);
                    return $"(유물 획득: {relic.Name})";
                }
                return "(하지만 더 얻을 유물이 없었다)";
            }

            case EventEffect.Card:
            {
                var prefab = cardShape == null ? RollEventBlock() : Resources.Load<GameObject>($"Block/{cardShape}");
                if (prefab == null) return "(하지만 얻을 블록이 없었다)";
                int colorID = cardColor == 0 ? CharacterBuilds.RollOfferColor(Run.stats.character, prefab.name) : cardColor;
                Run.AddBlock(new DeckEntry(prefab.name, colorID));
                if (BlockColors.IsConsumable(colorID))
                    return $"({BlockColors.Name(colorID)} 블록을 주머니에 추가)";
                return $"({BlockColors.Name(colorID)} 블록 카드 획득)";
            }

            case EventEffect.GridClean:
                return $"(블록 {CleanTopRows(amount)}줄 정리)";

            case EventEffect.GridGarbage:
                AddGarbageRows(amount);
                return $"(회색 줄 {amount}개 추가)";

            case EventEffect.GridGold:
                AddGoldRows(amount);
                return $"(금 블럭 {amount}줄 추가 — 줄/폭탄으로 깨면 골드)";

            case EventEffect.GridScrap:
                return $"(회색 블록 {ScrapGrayCells(amount)}칸 제거)";

            default:
                return "";
        }
    }

    static GameObject RollEventBlock()
    {
        var pool = Resources.LoadAll<GameObject>("RewardBlock");
        return pool.Length > 0 ? pool[Random.Range(0, pool.Length)] : null;
    }

    static int ScrapGrayCells(int count)
    {
        var snap = Run.gridSnapshot;
        if (snap == null) return 0;
        int cleared = 0;
        for (int y = snap.GetLength(1) - 1; y >= 0 && cleared < count; y--)
            for (int x = 0; x < snap.GetLength(0) && cleared < count; x++)
                if (snap[x, y] == BlockColors.Gray)
                {
                    snap[x, y] = 0;
                    cleared++;
                }
        return cleared;
    }

    // 가장 위쪽(위험한) 차 있는 줄부터 count개 비움. 실제 비운 줄 수 반환.
    static int CleanTopRows(int count)
    {
        var snap = Run.gridSnapshot;
        if (snap == null) return 0;
        int w = snap.GetLength(0), h = snap.GetLength(1), cleared = 0;
        for (int y = h - 1; y >= 0 && cleared < count; y--)
        {
            bool any = false;
            for (int x = 0; x < w; x++) if (snap[x, y] != 0) { any = true; break; }
            if (!any) continue;
            for (int x = 0; x < w; x++) snap[x, y] = 0;
            cleared++;
        }
        return cleared;
    }

    // 바닥에 회색(99) 줄을 count개 추가(전체 위로 밀고 구멍 하나). 전투의 ShiftAndCreateRow와 동일 개념.
    static void AddGarbageRows(int count) => AddBottomRows(count, 99);

    // 바닥에 금 블럭(보물) 줄을 count개 추가. 구멍 하나 — 채워서 줄 클리어(또는 폭탄)로 깨면 골드.
    static void AddGoldRows(int count) => AddBottomRows(count, BlockGrid.GoldBlockID);

    static void AddBottomRows(int count, int colorID)
    {
        if (Run.gridSnapshot == null) Run.gridSnapshot = new int[11, 21];
        var snap = Run.gridSnapshot;
        int w = snap.GetLength(0), h = snap.GetLength(1);
        for (int n = 0; n < count; n++)
        {
            for (int y = h - 2; y >= 0; y--)
                for (int x = 0; x < w; x++)
                    snap[x, y + 1] = snap[x, y];
            int hole = Random.Range(0, w);
            for (int x = 0; x < w; x++) snap[x, 0] = (x == hole) ? 0 : colorID;
        }
    }
}
