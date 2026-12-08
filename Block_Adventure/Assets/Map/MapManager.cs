using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MapManager : MonoBehaviour
{
    public RectTransform mapPanel;
    public Text goldText;

    MapView _mapView;
    Canvas MapCanvas => mapPanel != null ? mapPanel.GetComponentInParent<Canvas>() : UIScale.FindSceneCanvas();

    void Start()
    {
        if (!Run.IsInitialized) Run.StartNew();
        UIScale.FixAll();   //--- 2026-07-03 캔버스 스케일 통일(창 크기 달라도 UI 안 깨지게)
        if (mapPanel == null)
            mapPanel = GameObject.Find("MapPanel")?.GetComponent<RectTransform>();
        SceneBackdrop.CreateMap(MapCanvas);
        if (goldText == null)
        {
            var go = GameObject.Find("GoldText");
            if (go != null) goldText = go.GetComponent<Text>();
        }

        // 전 씬(배틀/상점)에서 돌아온 거라면 현재 노드 완료 처리
        Run.mapState.CompleteCurrentNode();

        UpdateGoldUI();
        BuildMapUI();
        CreateDeckButton();
        CreateHelpButton();
        var mapCanvas = MapCanvas;
        if (mapCanvas != null)
        {
            var bestiary = UIBuilder.Button(mapCanvas.transform, "Bestiary", "몬스터 도감", 30, MonsterBestiaryView.Open,
                new Color(0.28f, 0.20f, 0.13f));
            UIBuilder.SetAnchors((RectTransform)bestiary.transform, new Vector2(0.36f, 0.02f), new Vector2(0.51f, 0.09f));
        }

        if (CoopSession.Active)
        {
            //--- 2026-07-03 협동 맵: 세이브 없음. 서버 이벤트 구독(방장 진행 결과 goNode, 참여자 의견 emote).
            var c = CoopClient.Instance;
            if (c != null)
            {
                c.OnGoNode += HandleGoNode;
                c.OnMapEmote += HandleEmote;
                c.OnAdvanceReady += HandleAdvanceReady;       // 둘 다 완료 → 진행 가능
                c.OnWaitPartnerNode += HandleWaitPartnerNode; // 상대 아직 진행 중
                //--- 2026-07-07 맵 복귀 = 현재 노드 완료 신호. 둘 다 완료해야 방장이 다음 진행 가능.
                _coopCanAdvance = false;
                c.SendNodeDone();
            }
            ShowCoopHint();
        }
        else
        {
            //--- 2026-07-01 노드 단위 자동 저장(이어하기). 맵에 올 때마다 현재 진행 상태 저장.
            SaveSystem.Save();
        }
    }

    //--- 2026-07-03 협동 맵 처리 ----
    void HandleGoNode(int nodeId, int hp, int maxHp, int seed)
    {
        Run.mapState.EnterNode(nodeId);
        var node = Run.mapState.GetNode(nodeId);
        NodeType t = node != null ? node.type : NodeType.Battle;
        switch (t)
        {
            case NodeType.Shop:  SceneManager.LoadScene("ShopScene"); break;
            case NodeType.Rest:  SceneManager.LoadScene("RestScene"); break;
            case NodeType.Event: ShowEvent(); break;   // 맵 오버레이(각자 개별 해결)
            default:                                    // Start/Battle/Elite/Boss
                CoopSession.MonsterHp = hp;
                CoopSession.MonsterMaxHp = maxHp;
                CoopSession.MonsterSeed = seed;
                SceneManager.LoadScene("GameScene");
                break;
        }
    }

    void HandleEmote(string from, int nodeId) => _mapView?.ShowEmote(from, nodeId);

    private bool _coopCanAdvance;   //--- 2026-07-07 둘 다 노드 완료 시 true → 방장 진행 가능
    private Text _coopHint;

    void ShowCoopHint()
    {
        var canvas = MapCanvas;
        if (canvas == null) return;
        _coopHint = canvas.transform.Find("CoopHint")?.GetComponent<Text>();
        if (_coopHint == null)
        {
            _coopHint = UIBuilder.Text(canvas.transform, "CoopHint", "", 26, new Color(0.8f, 0.9f, 1f), TextAnchor.MiddleCenter);
            UIBuilder.SetAnchors(_coopHint.rectTransform, new Vector2(0.15f, 0.94f), new Vector2(0.85f, 0.99f));
        }
        UpdateCoopHint();
    }

    void UpdateCoopHint()
    {
        if (_coopHint == null) return;
        bool host = CoopSession.PlayerId == 0;
        if (!_coopCanAdvance) _coopHint.text = "상대가 아직 진행 중 — 둘 다 완료해야 진행돼요";
        else _coopHint.text = host ? "협동 — 방장: 노드를 눌러 진행" : "협동 — 참여자: 노드 누르면 의견(진행은 방장)";
    }

    void HandleAdvanceReady() { _coopCanAdvance = true; UpdateCoopHint(); }        // 둘 다 노드 완료
    void HandleWaitPartnerNode() { _coopCanAdvance = false; UpdateCoopHint(); }    // 상대 아직 진행 중

    void OnDestroy()
    {
        var c = CoopClient.Instance;
        if (c != null)
        {
            c.OnGoNode -= HandleGoNode; c.OnMapEmote -= HandleEmote;
            c.OnAdvanceReady -= HandleAdvanceReady; c.OnWaitPartnerNode -= HandleWaitPartnerNode;
        }
    }

    //--- 2026-07-01 튜토리얼 재열람 버튼
    void CreateHelpButton()
    {
        var canvas = MapCanvas;
        if (canvas == null || canvas.transform.Find("HelpBtn") != null) return;
        var btn = UIBuilder.Button(canvas.transform, "HelpBtn", "도움말", 34,
            () => TutorialOverlay.Create(canvas.transform), new Color(0.3f, 0.5f, 0.4f));
        UIBuilder.SetAnchors((RectTransform)btn.transform, new Vector2(0.2f, 0.02f), new Vector2(0.34f, 0.09f));
    }

    //--- 2026-06-30 맵에서 덱 보기 (보기 전용 DeckEditPanel)
    void CreateDeckButton()
    {
        var canvas = MapCanvas;
        if (canvas == null || canvas.transform.Find("DeckViewBtn") != null) return;
        var btn = UIBuilder.Button(canvas.transform, "DeckViewBtn", "덱 보기", 34, OpenDeckView, new Color(0.25f, 0.4f, 0.55f));
        UIBuilder.SetAnchors((RectTransform)btn.transform, new Vector2(0.02f, 0.02f), new Vector2(0.18f, 0.09f));
    }

    void OpenDeckView()
    {
        var canvas = MapCanvas;
        if (canvas == null) return;
        var go = new GameObject("DeckView");
        go.AddComponent<DeckEditPanel>().Open(canvas.transform, 0, 0, null);   // 보기 전용
    }

    void UpdateGoldUI()
    {
        if (goldText != null) goldText.text = $"골드 {Run.stats.gold}";
    }

    void BuildMapUI()
    {
        if (mapPanel == null) { Debug.LogError("MapPanel 못 찾음"); return; }
        if (_mapView == null) _mapView = new MapView(mapPanel, OnNodeClicked);
        _mapView.Build(Run.mapState);
    }

    void OnNodeClicked(MapNode node)
    {
        AudioManager.Play(GameSound.MapMove);
        //--- 2026-07-03 협동: 방장은 노드 선택(진행), 참여자는 이모트(의견). 실제 진행은 서버 goNode로.
        if (CoopSession.Active)
        {
            var c = CoopClient.Instance;
            if (c == null) return;
            if (CoopSession.PlayerId == 0)
            {
                //--- 2026-07-07 둘 다 현재 노드 완료해야 다음 진행. 아직이면 대기 안내.
                if (!_coopCanAdvance) { HandleWaitPartnerNode(); return; }

                //--- 2026-07-06 노드 타입에 따라 전투/비전투(상점·휴식·이벤트) 라우팅. 전투면 몬스터 시드로 동기화.
                bool isBattle = node.type == NodeType.Start || node.type == NodeType.Battle
                             || node.type == NodeType.Elite || node.type == NodeType.Boss;
                int seed = UnityEngine.Random.Range(1, int.MaxValue);
                int hp = 0, interval = 3;
                string[] intents = null;   //--- 2026-07-20 협동도 솔로처럼 몹별 인텐트 풀 사용 → 방장이 뽑아 서버로 전송
                if (isBattle)
                {
                    var prof = MonsterRegistry.GetForNode(node.type, seed);
                    hp = Mathf.RoundToInt((prof != null ? prof.maxHp : 300f) * 2f);
                    interval = prof != null ? prof.attackInterval : 3;
                    // 솔로와 같은 패턴 풀을 전달한다. 상대 판 크기도 함께 동기화한다.
                    if (prof != null && prof.intentPool != null)
                    {
                        var list = new System.Collections.Generic.List<string>();
                        foreach (var it in prof.intentPool)
                            list.Add(it.ToString());
                        intents = list.ToArray();
                    }
                }
                c.MapSelect(node.id, isBattle, hp, seed, interval, intents);
            }
            else c.MapEmote(node.id);
            return;
        }

        Run.mapState.EnterNode(node.id);
        Debug.Log($"노드 진입: {node.type} (id={node.id})");

        switch (node.type)
        {
            case NodeType.Start:
            case NodeType.Battle:
            case NodeType.Elite:
            case NodeType.Boss:
                SceneManager.LoadScene("GameScene");
                break;
            case NodeType.Shop:
                SceneManager.LoadScene("ShopScene");
                break;
            case NodeType.Rest:
                SceneManager.LoadScene("RestScene");
                break;
            case NodeType.Event:
                ShowEvent();   // 씬 전환 없이 MapScene 위 전체화면 오버레이로 처리
                break;
        }
    }

    //--- 2026-06-29 이벤트 노드: 별도 씬 대신 오버레이 패널. 선택 해결 후 노드 완료 처리 + 맵 갱신
    void ShowEvent()
    {
        Canvas canvas = MapCanvas;
        if (canvas == null) { Debug.LogError("이벤트: Canvas 못 찾음"); return; }

        GameObject go = new GameObject("EventPanel");
        go.transform.SetParent(canvas.transform, false);
        var panel = go.AddComponent<EventPanel>();
        panel.Show(EventRegistry.GetRandom(), () =>
        {
            Destroy(go);
            Run.mapState.CompleteCurrentNode();
            UpdateGoldUI();
            BuildMapUI();
            if (CoopSession.Active)
            {
                _coopCanAdvance = false;
                UpdateCoopHint();
                CoopClient.Instance?.SendNodeDone();
            }
            else SaveSystem.Save();
        });
    }
}
