using UnityEngine;
using UnityEngine.UI;
using System.Linq;

public class RelicHolder : MonoBehaviour
{
    private PlayerStats stats;
    private RectTransform listPanel;

    void Start()
    {
        if (!Run.IsInitialized) Run.StartNew();
        stats = Run.stats;

        var found = GameObject.Find("RelicListPanel");
        if (found != null) listPanel = found.GetComponent<RectTransform>();

        // 씬 재진입 시 보유한 유물 아이콘 다시 그림 (OnAcquire는 호출하지 않음)
        foreach (var relic in Run.ownedRelics)
            SpawnIcon(relic);
    }

    public void AddRelic(Relic relic)
    {
        Run.ownedRelics.Add(relic);
        relic.OnAcquire(stats);
        SpawnIcon(relic);
        if (relic is Relic_Hold or Relic_Clairvoyance) GameManager.Instance?.spawner?.RefreshVisuals();
        Debug.Log($"⚔ 유물 획득: {relic.Name} - {relic.Description}");
    }

    void SpawnIcon(Relic relic)
    {
        if (listPanel == null) return;

        GameObject iconGO = new GameObject(relic.Name, typeof(RectTransform), typeof(Image));
        iconGO.transform.SetParent(listPanel, false);

        int columns = 12;
        int rows = Mathf.Max(1, Mathf.CeilToInt(listPanel.childCount / (float)columns));
        for (int i = 0; i < listPanel.childCount; i++)
        {
            var icon = (RectTransform)listPanel.GetChild(i);
            UIBuilder.SetRect(icon, new Vector2((i % columns + 0.5f) / columns, 1f - (i / columns + 0.5f) / rows),
                new Vector2(0.8f / columns, 0.8f / rows), Vector2.one * 0.5f);
        }

        Image img = iconGO.GetComponent<Image>();
        img.sprite = relic.GetIcon();
        img.preserveAspect = true;

        //--- 2026-06-29 호버 툴팁: 유물 이름 + 설명
        var tip = iconGO.AddComponent<TooltipTarget>();
        tip.title = relic.Name;
        tip.body = relic.Description;
    }

    //--- 2026-07-09 치트키가 실배포(WebGL/itch.io) 빌드에 그대로 들어가던 문제 → 에디터/개발빌드에서만 동작 (리팩토링)
    // 빌드에서 테스트 키가 필요하면 Build Settings의 Development Build 체크 후 빌드.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // [TEST] 디버그 키. R = 랜덤 유물, P = 몬스터에 독 10스택
    void Update()
    {
        if (CoopBattleChat.BlocksGameplayInput) return;
        //--- 2026-06-23 [TEST] R = 천리안+홀드 강제 지급 (미리보기/홀드 테스트용). 기존: 랜덤 유물
        // if (Input.GetKeyDown(KeyCode.R)) AddRelic(RelicRegistry.GetRandom());
        if (Input.GetKeyDown(KeyCode.R))
        {
            if (!Run.ownedRelics.Any(r => r is Relic_Clairvoyance)) AddRelic(new Relic_Clairvoyance());
            if (!Run.ownedRelics.Any(r => r is Relic_Hold)) AddRelic(new Relic_Hold());
        }

        if (Input.GetKeyDown(KeyCode.P))
        {
            var monster = GameManager.Instance?.battleManager?.currentMonster;
            if (monster != null) monster.ApplyPoison(10);
        }

        //--- 2026-06-24 [TEST] B = 은폐 3턴 강제 발동 (안경 유물 없을 때만 적용됨)
        if (Input.GetKeyDown(KeyCode.B))
            GameManager.Instance?.blockGrid?.ApplyBlind(3);

        //--- 2026-06-24 [TEST] G = 중력 왼쪽, H = 중력 오른쪽 강제 발동
        if (Input.GetKeyDown(KeyCode.G))
            GameManager.Instance?.blockGrid?.ApplyGravityShift(true);
        if (Input.GetKeyDown(KeyCode.H))
            GameManager.Instance?.blockGrid?.ApplyGravityShift(false);

        // F8 = 몬스터의 다음 인텐트를 판 회전으로 지정(디버그 전용)
        // 기존: ApplyPivot(3) 즉시 호출 → 플레이어 턴 중(블록 떠있을 때)에도 발동돼 미추적 셀 등 문제
        if (Input.GetKeyDown(KeyCode.F8))
        {
            var monster = GameManager.Instance?.battleManager?.currentMonster;
            if (monster != null) monster.ForceNextIntent(MonsterIntent.Pivot);
        }
    }
#endif
}
