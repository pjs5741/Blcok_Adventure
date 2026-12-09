using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public enum GameState
{
    PlayerTurn,
    Calculate,
    MonsterTurn,
    GameOverCheck,
    Dead,
    Reward,
    GameOver,
    GameClear
}

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("Components")]
    public BlockSpawner spawner;
    public BlockGrid blockGrid;
    public BattleManager battleManager;
    public RewardManager rewardManager;

    [Header("Monster Settings")]
    public int monsterAttackInterval = 3;

    public GameState CurrentState { get; private set; }

    bool _isPlayerInputDone;
    CoopBattleController _coop;
    Monster CurrentMonster => battleManager != null ? battleManager.currentMonster : null;

    void Awake()
    {
        Instance = this;
        UIScale.FixAll();
        SceneBackdrop.CreateBattle();
        spawner = FindFirstObjectByType<BlockSpawner>();
        blockGrid = FindFirstObjectByType<BlockGrid>();
        battleManager = FindFirstObjectByType<BattleManager>();
        rewardManager = FindFirstObjectByType<RewardManager>();

        if (GetComponent<DeckViewer>() == null) gameObject.AddComponent<DeckViewer>();
        if (GetComponent<PlayerBuffUI>() == null) gameObject.AddComponent<PlayerBuffUI>();
    }

    void Start()
    {
        BattleControlsGuide.Create();
        spawner?.RefreshSwapSlots();
        if (Run.IsInitialized) Run.stats.ResetBattleBuffs();

        var canvas = UIScale.FindSceneCanvas();
        ShowTutorial(canvas);

        if (CoopSession.Active)
        {
            _coop = new CoopBattleController(spawner, blockGrid, battleManager);
            _coop.Initialize(canvas, gameObject);
        }

        StartCoroutine(GameLoop());
    }

    void ShowTutorial(Canvas canvas)
    {
        if (canvas == null) return;
        if (!CoopSession.Active)
        {
            TutorialOverlay.ShowOnce(canvas.transform);
            return;
        }

        // 협동은 런마다 한 번, 싱글은 처음 시작할 때 한 번 표시한다.
        if (CoopSession.TutorialShown) return;
        TutorialOverlay.Create(canvas.transform);
        CoopSession.TutorialShown = true;
    }

    IEnumerator CoopBattleEndRoutine(int nodeId)
    {
        var node = Run.mapState != null ? Run.mapState.GetNode(nodeId) : null;

        var monster = CurrentMonster;
        if (monster != null && monster.IsDead)
            yield return new WaitWhile(() => monster.IsDeathPlaying);

        if (monster != null && monster.LeavesResidue) yield return ShowDeathResidue();
        if (blockGrid != null) yield return blockGrid.RestorePivot();

        // 보상: 각자 자기 덱에 카드 획득(개인별)
        if (rewardManager != null && battleManager != null)
            yield return StartCoroutine(rewardManager.ShowReward(battleManager.currentMonster));

        if (blockGrid != null) blockGrid.SaveSnapshot();

        if (node != null && node.type == NodeType.Boss)
        {
            EndCoop(true);
            yield break;
        }
        SceneManager.LoadScene("MapScene");
    }

    void Update() => _coop?.UpdateGrid();

    void OnDestroy() => _coop?.Dispose();

    IEnumerator GameLoop()
    {
        yield return new WaitForSeconds(0.3f);
        if (!CoopSession.Active) CurrentMonster?.RefreshTelegraph();
        if (CurrentMonster != null && CurrentMonster.LeavesResidue)
        {
            blockGrid.PrepareResidueMarks();
            FloatingDamage.SpawnLabel(CurrentMonster.transform.position + Vector3.up * 7f,
                "표시된 칸을 지우면 잔해를 막을 수 있다", new Color(1f, 0.76f, 0.26f), 0.53f);
        }

        while (!IsTerminated() && !(_coop?.Ended ?? false))
        {
            yield return StartCoroutine(PlayerTurnPhase());
            if (IsTerminated()) break;
            if (!CoopSession.Active && MonsterIsDead())
            {
                yield return StartCoroutine(DeadPhase());
                break;
            }

            yield return StartCoroutine(CalculatePhase());
            if (IsTerminated()) break;
            if (!CoopSession.Active && !MonsterIsDead())
                blockGrid.TickBlockEffects(pauseBombs: CurrentMonster != null && CurrentMonster.PivotTrialTurns > 0);

            if (CoopSession.Active)
                yield return StartCoroutine(CoopSyncPhase());
            else
                yield return StartCoroutine(MonsterTurnPhase());
            if (IsTerminated()) break;

            if (_coop != null && _coop.Ended) break;
            if (!CoopSession.Active && MonsterIsDead())
            {
                yield return StartCoroutine(DeadPhase());
                break;
            }

            yield return StartCoroutine(GameOverCheckPhase());
        }
    }

    IEnumerator PlayerTurnPhase()
    {
        CurrentState = GameState.PlayerTurn;
        _isPlayerInputDone = false;

        GameEvents.RaiseTurnStart();

        // 협동 카운트다운은 서버 응답에서 갱신한다.
        var monster = CurrentMonster;
        if (monster != null && !CoopSession.Active)
            monster.SetAttackCountdown(monster.AttackCountdown);

        // 그리드 변형 중에는 블록의 위치와 크기가 달라지므로 스폰을 미룬다.
        yield return new WaitUntil(() => blockGrid == null || !blockGrid.IsBusy);
        if (!CoopSession.Active && MonsterIsDead()) yield break;

        spawner.SpawnBlock();

        yield return new WaitUntil(() => _isPlayerInputDone);
    }

    IEnumerator CalculatePhase()
    {
        CurrentState = GameState.Calculate;
        if (CurrentMonster != null && CurrentMonster.LeavesResidue) blockGrid.PrepareResidueMarks();
        yield return StartCoroutine(blockGrid.ProcessTurn());
    }

    IEnumerator MonsterTurnPhase()
    {
        CurrentState = GameState.MonsterTurn;

        var monster = CurrentMonster;
        if (monster != null && !monster.IsDead)
            yield return monster.TickStatusDamage(DamageKind.Poison);
        if (monster != null && monster.IsDead) yield break;

        if (monster != null && Run.IsInitialized && battleManager.HasLivingMonster())
        {
            int stacks = Run.stats.shieldStacks;
            int spent = stacks / Tuning.ShieldPerDelay * Tuning.ShieldPerDelay;
            if (spent > 0) yield return battleManager.PlayShieldDelay(spent);
        }
        if (monster != null && monster.PivotTrialTurns > 0)
            yield return monster.EndPivotTrialTurn(blockGrid);
        else if (monster != null && !monster.IsDead && monster.AdvanceTurnAndCheckAttack())
            yield return battleManager.ExecuteMonsterAttack();

        if (monster != null && !monster.IsDead)
            yield return monster.TickStatusDamage(DamageKind.Burn);

        GameEvents.RaiseTurnEnd();
    }

    IEnumerator CoopSyncPhase()
    {
        CurrentState = GameState.MonsterTurn;
        yield return _coop.SynchronizeTurn();
        if (_coop.Failed)
        {
            EndCoop(false);
            yield break;
        }
        if (_coop.Ended)
            StartCoroutine(CoopBattleEndRoutine(_coop.EndNodeId));
        GameEvents.RaiseTurnEnd();
    }

    void EndCoop(bool victory)
    {
        StopAllCoroutines();
        CurrentState = victory ? GameState.GameClear : GameState.GameOver;
        CoopSession.End(victory);
    }

    IEnumerator GameOverCheckPhase()
    {
        CurrentState = GameState.GameOverCheck;

        if (blockGrid.IsGameOver())
        {
            if (CoopSession.Active) EndCoop(false);
            else SetGameOver();
        }
        yield break;
    }

    bool MonsterIsDead()
    {
        var monster = CurrentMonster;
        return monster != null && monster.IsDead;
    }

    IEnumerator DeadPhase()
    {
        CurrentState = GameState.Dead;

        var monster = CurrentMonster;
        if (monster != null)
            yield return new WaitWhile(() => monster.IsDeathPlaying);

        if (monster != null && monster.LeavesResidue) yield return ShowDeathResidue();
        yield return blockGrid.RestorePivot();
        yield return StartCoroutine(RewardPhase());

        // 보스 처치면 라운드 클리어
        var currentNode = Run.mapState?.GetNode(Run.mapState.currentNodeId);
        if (currentNode != null && currentNode.type == NodeType.Boss && currentNode.nextNodeIds.Count == 0)
        {
            Run.lastResult = RunResult.Victory;
            SceneManager.LoadScene("EndScene");
            yield break;
        }

        blockGrid.SaveSnapshot();
        SceneManager.LoadScene("MapScene");
    }

    IEnumerator ShowDeathResidue()
    {
        int left = blockGrid.ResolveDeathResidue();
        if (left < 0) yield break;
        var position = new Vector3((blockGrid.data.width - 1) * 0.5f, blockGrid.data.height * 0.45f, 0f);
        string label = left == 0 ? "잔해 없이 처치" : $"잔해 {left}칸";
        FloatingDamage.SpawnLabel(position, label, new Color(1f, 0.76f, 0.26f), 0.65f);
        yield return new WaitForSeconds(0.65f);
    }

    IEnumerator RewardPhase()
    {
        CurrentState = GameState.Reward;
        if (rewardManager != null)
            yield return StartCoroutine(rewardManager.ShowReward(battleManager.currentMonster));
    }

    public void OnPlayerInputDone()
    {
        if (CurrentState == GameState.PlayerTurn)
            _isPlayerInputDone = true;
    }

    public void SetGameOver()
    {
        AudioManager.Play(GameSound.Defeat);
        StopAllCoroutines();
        CurrentState = GameState.GameOver;
        Debug.Log("GAME OVER");
        Run.lastResult = RunResult.GameOver;
        SceneManager.LoadScene("EndScene");
    }

    public void SetGameClear()
    {
        AudioManager.Play(GameSound.Victory);
        StopAllCoroutines();
        CurrentState = GameState.GameClear;
        Debug.Log("GAME CLEAR");
    }

    bool IsTerminated()
    {
        return CurrentState == GameState.GameOver || CurrentState == GameState.GameClear;
    }
}
