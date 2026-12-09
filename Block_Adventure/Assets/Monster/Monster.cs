using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

//--- 2026-07-09 Freeze(얼림)/TimeBomb(시한폭탄) 추가
//--- 2026-07-13 Devour(삼키기 — 슬라임) 추가
public enum MonsterIntent { RowAttack, ConvertBlocks, Blind, GravityShift, GravityShiftRight, Pivot, SelfCleanse, Dispel, Freeze, TimeBomb, Devour, Mirror }

public partial class Monster : MonoBehaviour
{
    [Header("Base Stats")]
    [SerializeField] protected float maxHp = 5000f;
    [SerializeField] protected int goldReward = 25;
    protected float currentHp;
    protected MonsterIntent[] _intentPool;        // 이 몹이 쓰는 패턴 풀 (프로필에서 주입, 가중치는 중복으로)
    protected ShapeDrop[] _rewardShapes;          //--- 2026-06-30 보상 카드 모양 드랍 가중치
    public ShapeDrop[] RewardShapes => _rewardShapes;
    public bool LeavesResidue { get; private set; }
    protected Color _baseColor = Color.white;     // 외형 기본색 (피격 연출 후 복귀용)
    protected bool _hitting = false;              // 피격 연출 중 (독 펄스보다 우선)
    public bool IsHitReacting => _hitting;        //--- 2026-06-30 피격 모션 진행 중 여부 (공격 후 중력 대기용)
    static readonly Color PoisonColor = new Color(0.6f, 0.2f, 0.85f);   // 독 상태 보라색
    protected bool isDead = false;
    //--- 2026-07-15 데드 페이즈용 상태 노출: 사망 즉시(데스모션 재생 중 포함) 판정 + 데스모션 재생 여부
    public bool IsDead => isDead;              // 데스모션이 다 끝나기 전에도 true (죽어가는 몹이 공격/피격되는 것 방지)
    public bool IsDeathPlaying => _deathPlaying;   // GameManager 데드 페이즈가 이게 false 될 때까지 대기
    protected bool _deathPlaying = false;
    readonly MonsterStatusEffects _status = new MonsterStatusEffects();
    //--- 2026-07-03 공격 주기(프로필별) + 남은 카운트다운 + 특수 인텐트 쿨다운
    protected int attackInterval = 3;   // 일반 3 / 엘리트 2 / 보스 1
    protected int _attackCountdown = 3; // 다음 공격까지 남은 턴
    int[] _intentCooldown;
    //--- 2026-07-09 광폭화(보스 페이즈): 체력 EnrageHpRatio 이하 최초 1회 발동 → 이후 줄추가가 EnrageRows개
    protected bool _canEnrage;          // 프로필에서 주입 (보스만)
    protected bool _enraged;
    public bool IsEnraged => _enraged;
    //--- 2026-07-15 삼키기(Devour) 성장: 실제로 삼킨 횟수만큼 몸이 커지고(영구), 다음 삼키기 반경도 커짐
    protected int _devourTimes = 0;
    // 현재 삼키기 반경(삼킬수록 +0.15씩, 상한 +1.2). 예고(텔레그래프)와 실행이 같은 값을 쓰도록 단일 소스.
    public int PendingCoopDevoured { get; private set; }
    public int PendingCoopAttackDelay { get; private set; }
    public bool IsAppearanceAnimating { get; private set; }
    public void BeginCoopPattern() => PendingCoopDevoured = 0;
    public int ConsumeCoopAttackDelay() { int value = PendingCoopAttackDelay; PendingCoopAttackDelay = 0; return value; }
    public float CurrentDevourRadius => Tuning.DevourRadius + Mathf.Min(_devourTimes * 0.15f, 1.2f);

    [Header("보상 블록")]
    [SerializeField] protected List<GameObject> rewardPool = new List<GameObject>();

    public virtual List<GameObject> GetRewardPool() => rewardPool;

    [Header("UI & Visual")]
    [SerializeField] protected Slider hpSlider;
    protected SpriteRenderer spriteRenderer;
    Animator animator;
    MonsterAttack _attack;
    PivotActor _pivotActor;
    bool _appearanceCaptured;
    Vector3 _originalScale, _originalPosition, _profileScale, _profilePosition;
    Quaternion _originalRotation;
    Color _profileColor = Color.white;
    RuntimeAnimatorController _originalController;
    [SerializeField] protected string attackStateName = "Basic_Attack";   //--- 공격 애니 상태명(애니 변경 시 인스펙터 수정)
    [SerializeField] protected string castStateName = "Cast_Attack";      //--- 2026-07-09 특수패턴(판조작) 시전 애니 상태명(클립은 리소스 작업 때)

    public MonsterIntent CurrentIntent { get; private set; }
    string _codexId;
    //--- 2026-07-23 인텐트 아이콘/카운트다운/디버프 배지 UI는 MonsterHud로 분리(전투 로직과 표시 분리)
    protected MonsterHud _hud = new MonsterHud();

    protected virtual void Start()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();
        //--- 2026-06-26 피벗 연출 중 카메라 휩쓸림 방지 + 뒤집은 후 간격 유지용 헬퍼 부착
        _pivotActor = GetComponent<PivotActor>() ?? gameObject.AddComponent<PivotActor>();
        _attack = new MonsterAttack(this, animator, _pivotActor);
        _hud.Build(GetComponentInChildren<Canvas>());   //--- 2026-07-23 머리 위 HUD(인텐트/카운트다운/배지) 구성
        ApplyNodeProfile();   // 현재 노드 타입에 맞는 몬스터 프로필 적용 (HP/색/패턴풀)
        Init();

        // GameManager.Start와 Monster.Start의 실행 순서는 보장되지 않는다. 어느 쪽이 먼저 실행돼도
        // 협동 서버가 확정한 HP/카운트다운이 최종값이 되도록 Monster 초기화 마지막에도 적용한다.
        if (CoopSession.Active)
        {
            if (CoopSession.MonsterMaxHp > 0) SetMaxHp(CoopSession.MonsterMaxHp);
            SetAttackCountdown(CoopSession.AttackCountdown);
            if (!string.IsNullOrEmpty(CoopSession.InitialIntent) && CoopSession.InitialIntent != "None")
                SetIntentByName(CoopSession.InitialIntent, CoopSession.InitialIntentSeed);
        }
    }

    //--- 2026-06-25 노드별 몬스터 배정: 현재 노드 타입에 맞는 프로필을 골라 적용
    void ApplyNodeProfile()
    {
        var node = Run.mapState?.GetNode(Run.mapState.currentNodeId);
        NodeType type = node != null ? node.type : NodeType.Battle;
        // 양쪽 클라이언트가 처음부터 같은 프로필을 선택하도록 공유 시드를 사용한다.
        MonsterProfile profile = CoopSession.Active
            ? MonsterRegistry.GetForNode(type, CoopSession.MonsterSeed)
            : node != null && node.mirrorGuardian ? MonsterRegistry.GetMirrorGuardian() : MonsterRegistry.GetForNode(type);
        SetProfile(profile);
        if (CoopSession.Active)
            Debug.Log($"[Coop] 몬스터 동기화 seed={CoopSession.MonsterSeed}, profile={profile?.name}");
    }

    public void SetProfile(MonsterProfile p)
    {
        if (p == null) return;
        CaptureAppearance();
        maxHp = Mathf.Max(1f, p.maxHp);
        goldReward = p.goldReward;
        _intentPool = p.intentPool;
        _rewardShapes = p.rewardShapes;
        attackInterval = Mathf.Max(1, p.attackInterval);   //--- 2026-07-03 공격 주기
        _canEnrage = p.enrage;   //--- 2026-07-09 광폭화 가능 여부(보스)
        _isMirrorGuardian = p.mirrorGuardian;
        _codexId = p.codexId;
        LeavesResidue = p.leavesResidue;
        if (!string.IsNullOrEmpty(p.name)) gameObject.name = p.name;

        var controller = string.IsNullOrEmpty(p.animPath) ? null : Resources.Load<RuntimeAnimatorController>(p.animPath);
        bool hasArt = controller != null && animator != null;
        if (animator != null) animator.runtimeAnimatorController = hasArt ? controller : _originalController;
        _profileColor = hasArt && !p.tintArt ? Color.white : p.tint;
        _profileScale = _originalScale * (hasArt ? p.artScale : 1f);
        _profilePosition = _originalPosition + (hasArt || _isMirrorGuardian ? Vector3.up * p.spawnYOffset : Vector3.zero);
        RestoreAppearance();
    }

    void CaptureAppearance()
    {
        if (_appearanceCaptured) return;
        spriteRenderer = GetComponent<SpriteRenderer>();
        animator = GetComponent<Animator>();
        _originalScale = _profileScale = transform.localScale;
        _originalPosition = _profilePosition = transform.position;
        _originalRotation = transform.rotation;
        _originalController = animator != null ? animator.runtimeAnimatorController : null;
        _appearanceCaptured = true;
    }

    void RestoreAppearance()
    {
        _baseColor = _profileColor;
        transform.localScale = _profileScale;
        transform.rotation = _originalRotation;
        transform.position = _profilePosition;
        if (_pivotActor != null) _pivotActor.ResetPosition(_profilePosition);
        foreach (var sprite in GetComponentsInChildren<SpriteRenderer>(true))
        {
            var color = sprite.color;
            color.a = 1f;
            sprite.color = color;
        }
        if (spriteRenderer != null) spriteRenderer.color = _baseColor;
    }

    public virtual void Init()
    {
        CaptureAppearance();
        StopAllCoroutines();
        currentHp = maxHp;
        isDead = false;
        _deathPlaying = false;
        _hitting = false;
        _enraged = false;
        _status.Clear();
        PendingCoopDevoured = PendingCoopAttackDelay = 0;
        IsAppearanceAnimating = false;
        _devourTimes = 0;   //--- 2026-07-15 전투 단위 삼키기 성장 초기화(재사용 대비)
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.Rebind();
            animator.Update(0f);
        }
        RestoreAppearance();
        InitMirrorGuardian();
        PivotTrialTurns = PivotTrialLines = 0;
        SetAttackCountdown(Mathf.Max(1, attackInterval));
        if (_intentCooldown == null) _intentCooldown = new int[System.Enum.GetValues(typeof(MonsterIntent)).Length];
        else System.Array.Clear(_intentCooldown, 0, _intentCooldown.Length);
        UpdateUI();
        RefreshStatus();
        if (UsesPivotTrial) ForceNextIntent(MonsterIntent.Pivot);
        else PickIntent();
        if (GameManager.Instance != null && GameManager.Instance.isActiveAndEnabled)
            MonsterBestiary.Observe(_codexId);
    }

    public void RecordUsedIntent(MonsterIntent intent)
    {
        if (GameManager.Instance != null && GameManager.Instance.isActiveAndEnabled)
            MonsterBestiary.Observe(_codexId, intent);
    }

    //--- 2026-06-26 독 걸린 동안 보라색으로 반짝(펄스). 피격 중(_hitting)엔 양보.
    protected virtual void Update()
    {
        //--- 2026-07-01 체력바 부드럽게 보간(피격/사망과 무관하게 매 프레임 목표치로 수렴)
        if (hpSlider != null)
        {
            float target = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            hpSlider.value = Mathf.Abs(hpSlider.value - target) > 0.0005f
                ? Mathf.Lerp(hpSlider.value, target, Time.deltaTime * Tuning.HpBarLerpSpeed)
                : target;
        }

        if (isDead || _hitting || spriteRenderer == null) return;
        if (_status.PoisonStacks > 0)
        {
            float t = (Mathf.Sin(Time.time * Tuning.PoisonPulseRate) + 1f) * 0.5f;   // 0~1 펄스
            spriteRenderer.color = Color.Lerp(_baseColor, PoisonColor, t * Tuning.PoisonColorIntensity);
        }
        else
        {
            spriteRenderer.color = _baseColor;
        }
    }

    //--- 2026-07-01 정화 패턴: 자신의 독·화상 전부 제거
    public void CleanseSelf()
    {
        _status.Clear();
        RefreshStatus();
        Debug.Log($"✨ {gameObject.name} 정화 → 독·화상 제거");
    }

    public int AttackCountdown => Mathf.Max(0, _attackCountdown);

    // 몬스터 턴에 카운트다운을 한 칸 진행하고 이번 턴 공격 여부를 반환한다.
    public bool AdvanceTurnAndCheckAttack()
    {
        if ((_isMirrorGuardian || _staggerTurns > 0) && TickMirrorBeforeAttack()) return false;
        _attackCountdown--;
        if (_attackCountdown > 0) return false;

        _attackCountdown = attackInterval;   // 공격 후 주기 리셋
        return true;
    }

    // 유물(수호의 손) 등 외부에서 공격을 turns턴 미룸
    public void AddAttackDelay(int turns)
    {
        if (turns <= 0) return;
        if (CoopSession.Active) PendingCoopAttackDelay += turns;
        else _attackCountdown += turns;
        Debug.Log($"🛡 {gameObject.name} 공격 {turns}턴 지연 (남은 카운트 {_attackCountdown})");
    }

    public void ApplyPoison(int stacks)
    {
        _status.AddPoison(stacks);
        RefreshStatus();
    }

    public void ApplyBurn(int stacks)
    {
        _status.AddBurn(stacks);
        RefreshStatus();
    }

    public IEnumerator TickStatusDamage(DamageKind kind)
    {
        var tick = PrepareStatusDamage(kind);
        if (tick.Amount <= 0) yield break;
        _status.Consume(kind);
        RefreshStatus();
        TakeDamage(tick.Amount);
        yield return new WaitForSeconds(Tuning.DotTickPause);
    }

    public bool HasDoT => !isDead && (_status.PoisonStacks > 0 || _status.BurnStacks > 0);

    public DamageTick PrepareStatusDamage(DamageKind kind) =>
        isDead ? new DamageTick(kind, 0) : _status.GetTick(kind);

    // 협동에서는 서버가 승인한 턴을 재생할 때 데미지와 스택 감소를 각각 한 번씩 적용한다.
    public void PlayCoopDot(DamageTick tick, int partnerDamage = 0)
    {
        int total = (int)System.Math.Min(int.MaxValue, (long)tick.Amount + partnerDamage);
        if (total <= 0) return;
        PlayCoopDamage(total);
        if (tick.Amount > 0)
        {
            _status.Consume(tick.Kind);
            RefreshStatus();
        }
    }

    void RefreshStatus() => _hud.SetStatus(_status.PoisonStacks, _status.PoisonOrder, _status.BurnStacks, _status.BurnOrder);

    public void PickIntent()
    {
        if (_intentCooldown == null) _intentCooldown = new int[System.Enum.GetValues(typeof(MonsterIntent)).Length];
        for (int i = 0; i < _intentCooldown.Length; i++) if (_intentCooldown[i] > 0) _intentCooldown[i]--;

        MonsterIntent pick = MonsterIntent.RowAttack;
        if (_isMirrorGuardian && _mirrorTurns == 0 && _staggerTurns == 0 &&
            _intentCooldown[(int)MonsterIntent.Mirror] <= 0)
            pick = MonsterIntent.Mirror;
        else if (_intentPool != null && _intentPool.Length > 0)
        {
            //--- 2026-07-03 쿨다운 중인 특수 인텐트 제외하고 선택(다 막히면 줄추가로 폴백)
            var cand = new System.Collections.Generic.List<MonsterIntent>();
            foreach (var it in _intentPool) if (_intentCooldown[(int)it] <= 0) cand.Add(it);
            pick = cand.Count > 0 ? cand[Random.Range(0, cand.Count)] : MonsterIntent.RowAttack;
        }
        CurrentIntent = pick;
        if (pick != MonsterIntent.RowAttack) _intentCooldown[(int)pick] = Tuning.IntentCooldown;   // 특수 인텐트 재등장 쿨다운
        RefreshIntent();
        RefreshTelegraph();
    }

    // 디버그에서 지정한 인텐트는 다음 몬스터 턴에 발동한다.
    public void ForceNextIntent(MonsterIntent intent)
    {
        CurrentIntent = intent;
        RefreshIntent();
        RefreshTelegraph();
    }

    //--- 2026-07-03 협동: 서버가 정한 인텐트 이름으로 아이콘 반영(로컬 랜덤 인텐트 대신)
    public void SetIntentByName(string name)
    {
        if (System.Enum.TryParse(name, out MonsterIntent it)) { CurrentIntent = it; RefreshIntent(); RefreshTelegraph(); }
    }

    public void SetIntentByName(string name, int seed)
    {
        GameManager.Instance?.blockGrid?.SetPatternSeed(seed);
        SetIntentByName(name);
    }

    //--- 2026-07-13 인텐트 예고: 삼키기/오염은 대상 칸을 미리 확정해 판에 마커 표시 (그 외 인텐트는 예고 제거)
    internal void RefreshTelegraph()
    {
        var grid = GameManager.Instance != null ? GameManager.Instance.blockGrid : null;
        if (grid == null) return;
        switch (CurrentIntent)
        {
            case MonsterIntent.Devour:        grid.TelegraphDevour(CurrentDevourRadius); break;
            case MonsterIntent.ConvertBlocks: grid.TelegraphConvert(Tuning.ConvertSpotCount, Tuning.ConvertSpotRadius); break;
            default:                          grid.ClearTelegraph(); break;
        }
    }

    //--- 2026-06-30 공격까지 남은 턴 수 표시 (인텐트 아래). GameManager가 매 턴 갱신.
    //--- 공격까지 남은 턴 수 표시(HUD에 위임). GameManager가 매 턴 갱신.
    public void SetAttackCountdown(int turns) { _attackCountdown = Mathf.Max(0, turns); RefreshIntent(); }

    // 인텐트 아이콘/툴팁 갱신(HUD에 위임)
    void RefreshIntent()
    {
        _hud.SetIntent(CurrentIntent, _enraged);
        _hud.SetCountdown(_attackCountdown);
        if (PivotTrialTurns > 0 || (_staggerTurns > 0 && UsesPivotTrial))
            _hud.SetPivotTrialState(PivotTrialTurns, PivotTrialLines, PivotTrialGoal, _staggerTurns);
        else if (_mirrorTurns > 0 || _staggerTurns > 0)
            _hud.SetMirrorState(_mirrorTurns, Mathf.Min(_mirrorRows, MirrorBreakLines), MirrorBreakLines, _staggerTurns);
    }

    // 데미지 받는 함수 (virtual: 자식이 덮어쓰기 가능)
    public virtual void TakeDamage(float damage)
    {
        if (isDead || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
        if (_staggerTurns > 0) damage *= StaggerDamage;

        currentHp = Mathf.Max(0f, currentHp - damage);
        ShowDamageNumber(damage);

        //--- 2026-07-21 [버그픽스] 죽는 데미지면 피격/넉백 트리거(Hit)를 걸지 않고 바로 사망 → death 트리거만 남아
        // AnyState→Death 전이가 확실히 발동. (기존: Hit(damage)의 hit/knockBack 트리거가 death와 같은 프레임에 걸려
        // Death 진입이 씹히고 Idle로 남던 문제 — 슬라임 죽을 때 idle만 통통 튀던 원인)
        if (currentHp <= 0)
        {
            Die();
            return;
        }

        PlayHitReaction(damage);

        //--- 2026-07-09 광폭화: 체력 비율 최초 통과 시 1회 발동
        if (_canEnrage && !UsesPivotTrial && !_enraged && currentHp <= maxHp * Tuning.EnrageHpRatio)
        {
            StartCoroutine(EnrageRoutine());
        }
    }

    // 협동 연출 중의 HP 변화로 사망·유물 효과·광폭화를 확정하지 않는다.
    // 모든 개별 타격을 재생한 뒤 서버 HP와 monsterDead를 적용한다.
    public void PlayCoopDamage(int damage)
    {
        if (isDead || damage <= 0) return;
        currentHp = Mathf.Max(0f, currentHp - damage);
        ShowDamageNumber(damage);
        PlayHitReaction(damage);
    }

    void ShowDamageNumber(float damage)
    {
        FloatingDamage.Spawn(transform.position + Vector3.up * Tuning.DamagePopupYOffset, damage, Color.white);
    }

    void PlayHitReaction(float damage)
    {
        AudioManager.PlayMonster(damage >= maxHp * Tuning.HitKnockbackRatio ? GameSound.MonsterHeavyHit : GameSound.MonsterHit, gameObject.name);
        if (animator != null) Hit(damage);
        StartCoroutine(HitEffect());
    }

    //--- 2026-07-09 광폭화 연출: 셰이크 + 붉은 틴트 + 크기 업. 이후 줄추가가 EnrageRows개(AttackCoroutine).
    IEnumerator EnrageRoutine()
    {
        IsAppearanceAnimating = true;
        AudioManager.PlayMonster(GameSound.Enrage, gameObject.name);
        _enraged = true;
        var fx = FxTuning.I;
        RefreshIntent();
        Debug.Log($"{gameObject.name} 광폭화");
        if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(fx.enrageShakeDuration, fx.enrageShakeStrength);

        // 피격 연출(빨간 깜빡)이 끝난 뒤 기본색을 광폭화 색으로 전환 (HitEffect가 _baseColor로 복귀시키므로 기본색 자체를 바꿈)
        yield return new WaitWhile(() => _hitting);
        Color from = _baseColor;
        Color to = Color.Lerp(_baseColor, fx.enrageTint, fx.enrageTintStrength);
        Vector3 s0 = transform.localScale, s1 = s0 * fx.enrageScale;

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(fx.enrageDuration, 0.01f);
            float lin = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            _baseColor = Color.Lerp(from, to, lin);   // 독 펄스/피격 복귀도 이 색 기준
            if (!_hitting && spriteRenderer != null && _status.PoisonStacks <= 0) spriteRenderer.color = _baseColor;
            transform.localScale = Vector3.Lerp(s0, s1, lin);
            yield return null;
        }
        _baseColor = to;
        transform.localScale = s1;

        // 인텐트 툴팁에 광폭화 반영
        RefreshIntent();
        IsAppearanceAnimating = false;
    }

    //--- 2026-07-15 삼키기 성공(블록을 실제로 삼킴) 시 호출: 몸집 커짐(영구) + 다음 삼키기 반경 강화.
    // BlockGrid.DevourRoutine이 "꿀꺽" 연출 뒤 삼킨 개수와 함께 호출. 헛삼킴(0개, 플레이어 회피)이면 성장 없음.
    public void OnDevoured(int blocksEaten)
    {
        if (CoopSession.Active) { PendingCoopDevoured += Mathf.Max(0, blocksEaten); return; }
        ApplySharedDevourGrowth(blocksEaten);
    }

    public void ApplySharedDevourGrowth(int blocksEaten)
    {
        if (blocksEaten <= 0) return;
        _devourTimes++;
        StartCoroutine(DevourGrowRoutine(blocksEaten));
        Debug.Log($"🐛 슬라임 성장! (삼킨 횟수 {_devourTimes}, 이번 {blocksEaten}개, 다음 반경 {CurrentDevourRadius:F2})");
    }

    IEnumerator DevourGrowRoutine(int blocksEaten)
    {
        IsAppearanceAnimating = true;
        Vector3 from = transform.localScale;
        float grow = 1f + Mathf.Min(blocksEaten * 0.02f, 0.1f);   // 이번에 삼킨 만큼 커짐(한 번에 최대 +10%)
        Vector3 to = from * grow;
        if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(0.2f, 0.15f);
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / 0.35f;
            transform.localScale = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)));
            yield return null;
        }
        transform.localScale = to;
        IsAppearanceAnimating = false;
    }

    //--- 2026-07-20 협동: 서버가 사망 확정(_coopResolve.monsterDead)했는데 로컬 데미지 반올림으로 아직 안 죽었으면
    // 강제로 사망 처리 → 솔로와 동일하게 데스모션이 반드시 재생되도록 보장.
    public void EnsureDead()
    {
        if (isDead) return;
        currentHp = 0f;
        Die();
    }

    // 사망 처리 (virtual)
    protected virtual void Die()
    {
        if (isDead) return;
        isDead = true;
        PivotTrialTurns = PivotTrialLines = 0;
        ClearMirrorBoard();
        StopAllCoroutines();
        _hitting = false;
        if (animator != null)
        {
            animator.ResetTrigger("hit");
            animator.ResetTrigger("knockBack");
        }
        AudioManager.PlayMonster(GameSound.MonsterDeath, gameObject.name);
        //--- 2026-07-06 골드는 보상창(RewardManager)에서 눈에 보이게 지급 → 여기선 조용히 안 올림
        Debug.Log($"💀 {gameObject.name} 사망!");

        GameEvents.RaiseMonsterDeath();

        //--- 2026-07-14 사망 연출: death 클립 있으면 재생 후 꺼짐 (없으면 기존대로 즉시 꺼짐)
        if (AnimHelper.HasTrigger(animator, "death")) StartCoroutine(DeathRoutine());
        else gameObject.SetActive(false);
    }

    IEnumerator DeathRoutine()
    {
        _deathPlaying = true;   //--- 2026-07-15 데스모션 시작 → GameManager 데드 페이즈가 완료까지 대기
        animator.SetTrigger("death");
        float guard = 0f;
        yield return new WaitUntil(() =>
        {
            guard += Time.deltaTime;
            var st = animator.GetCurrentAnimatorStateInfo(0);
            return (st.IsName("Death") && st.normalizedTime >= 1f) || guard > 3f;   // 무한대기 방지
        });

        //--- 2026-07-21 데스 애니 마지막(쓰러진) 프레임에서 알파 페이드아웃 → 툭 사라지는 대신 스르륵 소멸.
        // 페이드 끝날 때까지 _deathPlaying 유지 → 데드 페이즈가 완전히 사라진 뒤에 보상창을 띄움.
        // (비루핑 클립이라 애니가 마지막 프레임을 계속 고정 → 알파만 내려도 흔들림 없음)
        var deathSrs = GetComponentsInChildren<SpriteRenderer>(true);
        float ft = 0f;
        const float fadeDur = 0.45f;
        while (ft < 1f)
        {
            ft += Time.deltaTime / fadeDur;
            float a = 1f - Mathf.Clamp01(ft);
            foreach (var sr in deathSrs) { if (sr == null) continue; var c = sr.color; c.a = a; sr.color = c; }
            yield return null;
        }

        //--- SetActive(false) 전에 내려야 함 (비활성 순간 이 코루틴이 중단되어 이후 줄이 실행되지 않음)
        _deathPlaying = false;
        gameObject.SetActive(false);
    }

    //--- 2026-07-06 이 몹 처치 골드 보상(노드 타입 배율 포함). 보상창에서 지급/표시.
    public int GoldReward => CalculateGoldReward();

    int CalculateGoldReward()
    {
        if (Run.mapState == null) return goldReward;
        var node = Run.mapState.GetNode(Run.mapState.currentNodeId);
        if (node == null) return goldReward;
        switch (node.type)
        {
            case NodeType.Elite: return goldReward * 2;
            case NodeType.Boss: return goldReward * 4;
            default: return goldReward;
        }
    }

    protected void UpdateUI()
    {
        if (hpSlider != null)
        {
            hpSlider.value = currentHp / maxHp;
        }
    }

    //--- 2026-07-01 협동: 공유 몬스터 HP를 서버 권위값으로 동기화
    public float CurrentHp => currentHp;
    internal int PoisonStacks => _status.PoisonStacks;
    public float MaxHp => maxHp;   //--- 2026-07-09 강공격(넉백급 데미지) 판정용
    public void SetHp(float hp)
    {
        currentHp = Mathf.Clamp(hp, 0f, maxHp);   // HP바는 Update()에서 보간
        //--- 2026-07-09 협동: 서버 권위값 반영으로 광폭화 임계를 지나친 경우도 발동 (TakeDamage 크로싱 놓침 방지)
        if (_canEnrage && !_enraged && !isDead && currentHp > 0f && currentHp <= maxHp * Tuning.EnrageHpRatio)
            StartCoroutine(EnrageRoutine());
    }
    public void SetMaxHp(float hp) { maxHp = Mathf.Max(1f, hp); currentHp = maxHp; UpdateUI(); }

    // 공통 피격 연출 (빨갛게 깜빡)
    protected IEnumerator HitEffect()
    {
        if (spriteRenderer != null)
        {
            if (!GameSettingsUI.FlashEffects) yield break;
            _hitting = true;
            spriteRenderer.color = Color.red;
            yield return new WaitForSeconds(0.1f);
            spriteRenderer.color = _baseColor;
            _hitting = false;
        }
    }
    
    public virtual IEnumerator AttackCoroutine() => _attack.Execute(attackStateName, castStateName);

    public void Hit(float fDamage)
    {
        if (fDamage < maxHp * Tuning.HitKnockbackRatio)
            animator.SetTrigger("hit");
        else
            KnockBack();
    }
    public void KnockBack()
    {
        animator.SetTrigger("knockBack");
    }
}
