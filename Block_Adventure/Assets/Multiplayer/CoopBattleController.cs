using System;
using System.Collections;
using UnityEngine;

public sealed class CoopBattleController : IDisposable
{
    readonly BlockSpawner _spawner;
    readonly BlockGrid _grid;
    readonly BattleManager _battle;
    readonly CoopBattleView _view = new CoopBattleView();
    readonly CoopTurnBuffer _turns = new CoopTurnBuffer(CoopSession.BattleTurnId);
    CoopClient _client;
    CoopBattleChat _chat;
    string _telegraphedIntent;
    int _telegraphedSeed;
    readonly int _nodeId = CoopSession.BattleNodeId;
    CoopClient.PatternCompleteData _patternComplete;
    int _legacyBattleEndNodeId = -1;
    float _gridTimer;
    int[] _lastSentGrid;
    int _lastWidth, _lastHeight;

    public bool Failed { get; private set; }
    public bool Ended { get; private set; }
    public int EndNodeId { get; private set; }

    public CoopBattleController(BlockSpawner spawner, BlockGrid grid, BattleManager battle)
    {
        _spawner = spawner;
        _grid = grid;
        _battle = battle;
    }

    public void Initialize(Canvas canvas, GameObject owner)
    {
        var monster = _battle != null ? _battle.currentMonster : null;
        if (monster != null)
        {
            var node = Run.mapState?.GetNode(Run.mapState.currentNodeId);
            if (node != null) monster.SetProfile(MonsterRegistry.GetForNode(node.type, CoopSession.MonsterSeed));
            if (CoopSession.MonsterMaxHp > 0) monster.SetMaxHp(CoopSession.MonsterMaxHp);
            monster.SetAttackCountdown(CoopSession.AttackCountdown);
            Telegraph(monster, CoopSession.InitialIntent, CoopSession.InitialIntentSeed);
        }

        _view.Initialize(canvas, owner);
        _client = CoopClient.Instance;
        if (_client == null) return;
        if (canvas != null) _chat = CoopBattleChat.Create(_client);
        _client.OnResolve += OnResolve;
        _client.OnPartnerGrid += OnPartnerGrid;
        _client.OnBattleEnd += OnBattleEnd;
        _client.OnWaitPartner += OnWaitPartner;
        _client.OnPatternComplete += OnPatternComplete;
    }

    public void Dispose()
    {
        if (_chat != null) { _chat.Dispose(); _chat = null; }
        if (_client == null) return;
        _client.OnResolve -= OnResolve;
        _client.OnPartnerGrid -= OnPartnerGrid;
        _client.OnBattleEnd -= OnBattleEnd;
        _client.OnWaitPartner -= OnWaitPartner;
        _client.OnPatternComplete -= OnPatternComplete;
    }

    public void UpdateGrid()
    {
        if (!CoopSession.Active) return;
        _gridTimer += Time.deltaTime;
        if (_gridTimer < 0.2f) return;
        _gridTimer = 0f;
        if (_client == null || !_client.Connected || _grid == null || _grid.IsBusy) return;

        // 조작 중 블록도 포함하되, 최대 초당 5회 변경된 그리드만 보낸다.
        int[] colors = _grid.FlattenColors(_spawner != null ? _spawner.ActiveBlock : null);
        if (_lastWidth == _grid.data.width && _lastHeight == _grid.data.height && GridEquals(colors, _lastSentGrid)) return;
        _lastSentGrid = colors;
        _lastWidth = _grid.data.width;
        _lastHeight = _grid.data.height;
        _client.SendGrid(colors, _lastWidth, _lastHeight);
    }

    public IEnumerator SynchronizeTurn()
    {
        var monster = _battle != null ? _battle.currentMonster : null;
        int attackDamage = _grid != null ? Mathf.Max(0, Mathf.RoundToInt(_grid.CoopLastAttackDmg)) : 0;
        int poisonDamage = monster?.PrepareStatusDamage(DamageKind.Poison).Amount ?? 0;
        int[] colors = _grid != null ? _grid.FlattenColors() : Array.Empty<int>();

        if (_turns.Current == null)
            _client?.SendTurnReady(_turns.TurnId, attackDamage, poisonDamage, colors, _grid.data.width, _grid.data.height,
                Run.IsInitialized ? Run.stats.shieldStacks : 0, monster != null ? monster.ConsumeCoopAttackDelay() : 0);

        // 연결 생존 여부는 CoopClient의 헬스체크가 담당한다. 살아 있으면 상대의 입력을 계속 기다린다.
        yield return new WaitUntil(() => _turns.Current != null);

        var resolve = _turns.Current;
        bool directAttackKills = monster != null && (long)resolve.ownDamage + resolve.partnerDamage >= monster.CurrentHp;
        if (monster == null || resolve.ownDamage != attackDamage || resolve.partnerDamage < 0
            || resolve.ownPoisonDamage != (directAttackKills ? 0 : poisonDamage) || resolve.partnerPoisonDamage < 0
            || resolve.monsterHp < 0 || resolve.monsterDead != (resolve.monsterHp == 0))
        {
            Debug.LogWarning("[Coop] 서버 턴 결과와 제출한 데미지가 일치하지 않아 전투를 종료합니다.");
            Failed = true;
            yield break;
        }

        _grid.RecordCoopPlacement(Mathf.Min(resolve.ownDamage, monster.CurrentHp));
        yield return PlayAttack(monster, resolve.ownDamage, partner: false);
        yield return PlayAttack(monster, resolve.partnerDamage, partner: true);
        if (resolve.ownPoisonDamage > 0 || resolve.partnerPoisonDamage > 0)
        {
            monster.PlayCoopDot(new DamageTick(DamageKind.Poison, resolve.ownPoisonDamage), resolve.partnerPoisonDamage);
            yield return new WaitForSeconds(Tuning.DotTickPause);
        }

        monster.SetHp(resolve.monsterHp);
        if (resolve.monsterDead) monster.EnsureDead();
        if (resolve.shieldSpent > 0 || resolve.partnerShieldSpent > 0)
            yield return _battle.PlayShieldDelay(resolve.shieldSpent, resolve.partnerShieldSpent, _view.BuddyAnimator);
        monster.SetAttackCountdown(resolve.attackCountdown);
        yield return new WaitWhile(() => !monster.IsDead && monster.IsAppearanceAnimating);
        monster.BeginCoopPattern();

        if (!resolve.monsterDead && HasIntent(resolve.intent))
        {
            // 이미 예고한 칸을 유지해야 플레이어가 보고 피한 위치와 실제 공격이 일치한다.
            if (monster.CurrentIntent.ToString() != resolve.intent) monster.SetIntentByName(resolve.intent, resolve.intentSeed);
            _grid.SetPatternSeed(resolve.intentSeed);
            _telegraphedIntent = null;
            yield return _battle.ExecuteMonsterAttack();
        }
        bool diedFromBurn = false;
        if (!resolve.monsterDead)
        {
            yield return new WaitWhile(() => _grid.IsBusy);
            _patternComplete = null;
            var burn = monster.PrepareStatusDamage(DamageKind.Burn);
            _client.SendPatternDone(_turns.TurnId, monster.PendingCoopDevoured, burn.Amount,
                _grid.FlattenColors(), _grid.data.width, _grid.data.height);
            yield return new WaitUntil(() => _patternComplete != null);
            var result = _patternComplete;
            long expectedHp = Math.Max(0L, (long)resolve.monsterHp - result.ownBurnDamage - result.partnerBurnDamage);
            if (result.ownBurnDamage != burn.Amount || result.partnerBurnDamage < 0
                || result.monsterHp != expectedHp || result.monsterDead != (expectedHp == 0))
            {
                Debug.LogWarning("[Coop] 서버의 화상 정산 결과가 일치하지 않아 전투를 종료합니다.");
                Failed = true;
                yield break;
            }
            monster.ApplySharedDevourGrowth(result.devouredBlocks);
            yield return new WaitWhile(() => monster.IsAppearanceAnimating);
            OnPartnerGrid(result.partnerGrid, result.partnerGridWidth, result.partnerGridHeight, result.nodeId);
            if (result.ownBurnDamage > 0 || result.partnerBurnDamage > 0)
            {
                monster.PlayCoopDot(burn, result.partnerBurnDamage);
                yield return new WaitForSeconds(Tuning.DotTickPause);
            }
            monster.SetHp(result.monsterHp);
            diedFromBurn = result.monsterDead;
            if (diedFromBurn) monster.EnsureDead();
            else Telegraph(monster, resolve.nextIntent, resolve.nextIntentSeed);
        }

        bool battleEnded = resolve.monsterDead || resolve.battleEnd || diedFromBurn || _legacyBattleEndNodeId >= 0;
        int endNodeId = resolve.monsterDead || resolve.battleEnd || diedFromBurn ? resolve.nodeId : _legacyBattleEndNodeId;
        _turns.Advance();
        CoopSession.BattleTurnId = _turns.TurnId;
        if (battleEnded && !Ended)
        {
            Ended = true;
            EndNodeId = endNodeId;
            _legacyBattleEndNodeId = -1;
        }
    }

    IEnumerator PlayAttack(Monster monster, int damage, bool partner)
    {
        if (damage <= 0 || !_battle.HasLivingMonster()) yield break;

        bool heavy = damage >= monster.MaxHp * Tuning.HitKnockbackRatio;
        if (partner) _view.PlayBuddyAttack(heavy);
        else if (_battle.player != null) _battle.player.Attack(heavy);

        yield return new WaitForSeconds(Tuning.MonsterTelegraph);
        if (_battle.HasLivingMonster()) monster.PlayCoopDamage(damage);
        yield return new WaitWhile(() => _battle.HasLivingMonster() && monster.IsHitReacting);
    }

    void Telegraph(Monster monster, string intent, int seed)
    {
        if (!HasIntent(intent) || (intent == _telegraphedIntent && seed == _telegraphedSeed)) return;
        monster.SetIntentByName(intent, seed);
        _telegraphedIntent = intent;
        _telegraphedSeed = seed;
    }

    void OnResolve(CoopClient.ResolveData resolve)
    {
        if (_turns.Receive(resolve)) _view.ShowWait(false);
    }

    void OnPartnerGrid(int[] colors, int width, int height, int nodeId)
    {
        if (nodeId == _nodeId) CoopPartnerView.Instance?.Render(colors, width, height);
    }
    void OnPatternComplete(CoopClient.PatternCompleteData result)
    {
        if (result.nodeId == _nodeId && result.turnId == _turns.TurnId && _patternComplete == null)
            _patternComplete = result;
    }
    // 구 서버의 별도 종료 메시지도 현재 턴 연출이 끝날 때까지 보관한다.
    void OnBattleEnd(int nodeId) => _legacyBattleEndNodeId = nodeId;
    void OnWaitPartner() => _view.ShowWait(true);

    static bool HasIntent(string intent) => !string.IsNullOrEmpty(intent) && intent != "None";

    static bool GridEquals(int[] first, int[] second)
    {
        if (second == null || first.Length != second.Length) return false;
        for (int i = 0; i < first.Length; i++)
            if (first[i] != second[i]) return false;
        return true;
    }
}
