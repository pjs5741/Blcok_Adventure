using UnityEngine;
using System.Collections;

public class BattleManager : MonoBehaviour
{
    //--- 2026-07-21 [테스트] 한방킬 — 매칭 1회로 몹 즉사(사망/보상/데스모션 테스트 편의). ★배포 전 반드시 false★ (솔로 전용, 협동은 서버 권위라 미적용)
    const bool DEBUG_ONE_SHOT = false;

    [Header("연결 대상")]
    public Monster currentMonster;
    public Player player;

    [Header("연출")]
    //--- 2026-07-09 직렬화 필드는 씬에 저장된 옛 값이 Tuning 기본값을 덮어씀(pivotDuration과 동일 문제) → 프로퍼티로 고정 (리팩토링)
    // public float monsterTelegraph = Tuning.MonsterTelegraph;   //--- 몬스터 공격 전 예고 멈춤(초)
    public float monsterTelegraph => Tuning.MonsterTelegraph;     //--- 몬스터 공격 전 예고 멈춤(초)
    public string playerAttackState = "Player_BasicAttack";    //--- 플레이어 공격 애니 상태명(애니 변경 시 인스펙터에서 수정)
    public string playerHeavyAttackState = "Player_HeavyAttack";   //--- 2026-07-09 강공격 상태명(클립은 리소스 작업 때)

    void Awake()
    {
        player = FindFirstObjectByType<Player>();
    }

    //--- 2026-06-30 이벤트(OnMatchCompleted) 구독 제거 → BlockGrid가 AttackRoutine을 직접 호출하고 모션 완료까지 대기.

    // 블록 매칭 공격 한 번: 효과 적용 → 플레이어 공격 → (공격 모션 끝까지) → 몬스터 피격 → (피격 연출 끝까지).
    // 시간 예측(고정 대기) 없이 실제 애니메이션/연출 완료를 기다린다.
    public IEnumerator AttackRoutine(AttackContext ctx)
    {
        if (!HasLivingMonster()) yield break;

        float chargeDamage = IconEffects.Apply(ctx, currentMonster);
        float finalDamage = player.stats.EffectiveDamage * ctx.damageMultiplier + chargeDamage;
        if (finalDamage <= 0f) yield break;

        //--- 2026-07-21 [테스트] 한방킬: 실제 공격(데미지>0)이면 몹 최대체력만큼 줘서 즉사시킴
        if (DEBUG_ONE_SHOT && finalDamage > 0 && HasLivingMonster()) finalDamage = currentMonster.MaxHp;

        //--- 2026-07-09 공격 2분화: 넉백급 데미지(몬스터 넉백 조건과 동일 기준)면 강공격 모션 → "쌔게 휘두름↔몬스터 날아감" 항상 한 쌍
        bool heavy = HasLivingMonster() && finalDamage >= currentMonster.MaxHp * Tuning.HitKnockbackRatio;
        bool heavyPlayed = player.Attack(heavy);   // 강공격 클립 없으면 기본공격 폴백(false)
        yield return WaitAnimDone(player.animator, heavyPlayed ? playerHeavyAttackState : playerAttackState);   // 공격 모션 끝까지

        if (finalDamage > 0 && HasLivingMonster())
        {
            float before = currentMonster.CurrentHp;
            currentMonster.TakeDamage(finalDamage);
            ctx.damageDealt = before - currentMonster.CurrentHp;
        }

        // 몬스터 피격 연출 끝까지 (죽으면 즉시 통과)
        yield return new WaitWhile(() => HasLivingMonster() && currentMonster.IsHitReacting);
    }

    // 트리거 후 해당 상태에 진입했다가 끝(normalizedTime>=1)날 때까지 대기. 진입 안 되면 안전상 빠져나옴(무한대기 방지).
    static IEnumerator WaitAnimDone(Animator anim, string stateName)
    {
        if (anim == null) yield break;
        float guard = 0f;
        while (!anim.GetCurrentAnimatorStateInfo(0).IsName(stateName) && guard < Tuning.AnimWaitGuard)
        {
            guard += Time.deltaTime;
            yield return null;
        }
        while (anim.GetCurrentAnimatorStateInfo(0).IsName(stateName) &&
               anim.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
            yield return null;
    }

    public bool HasLivingMonster()
    {
        //--- 2026-07-15 데드 페이즈 도입: activeSelf 대신 isDead 기준으로 판정.
        //    데스모션 재생 중엔 오브젝트가 아직 활성(activeSelf=true)이라 예전 판정은 "살아있음"으로 봤고,
        //    그 사이 죽어가는 몬스터가 다시 공격하거나 피격되는 버그가 있었음.
        // (기존: return currentMonster != null && currentMonster.gameObject.activeSelf;)
        return currentMonster != null && !currentMonster.IsDead;
    }

    public IEnumerator PlayShieldDelay(int spent, int partnerSpent = 0, Animator partner = null)
    {
        var monster = currentMonster;
        if (monster == null || monster.IsDead) yield break;

        Animator own = spent > 0 && player != null ? player.animator : null;
        Animator ally = partnerSpent > 0 ? partner : null;
        bool ownGuard = StartGuard(own);
        bool allyGuard = StartGuard(ally);
        const float braceProgress = 0.36f;
        float elapsed = 0f;
        while (elapsed < Tuning.AnimWaitGuard &&
            ((ownGuard && !HasBraced(own, braceProgress)) || (allyGuard && !HasBraced(ally, braceProgress))))
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (spent > 0 && Run.IsInitialized)
        {
            Run.stats.shieldStacks = Mathf.Max(0, Run.stats.shieldStacks - spent);
            Run.stats.AddCharge(spent / Tuning.ShieldPerDelay * Run.stats.chargePerGuard);
        }

        int turns = spent / Tuning.ShieldPerDelay + partnerSpent / Tuning.ShieldPerDelay;
        monster.SetAttackCountdown((int)System.Math.Min(int.MaxValue, (long)monster.AttackCountdown + turns));
        var shieldColor = new Color(0.40f, 0.82f, 1f);
        var popupOffset = new Vector3(2.5f, 4.6f, 0f);
        const float popupSize = 0.52f;
        if (spent > 0 && own != null)
            FloatingDamage.SpawnLabel(own.transform.position + popupOffset, $"-{spent}", shieldColor, popupSize);
        if (partnerSpent > 0 && ally != null)
            FloatingDamage.SpawnLabel(ally.transform.position + popupOffset, $"-{partnerSpent}", shieldColor, popupSize);
        FloatingDamage.SpawnLabel(monster.transform.position + popupOffset, $"+{turns}턴", shieldColor, popupSize);
        AudioManager.Play(GameSound.Shield);

        elapsed = 0f;
        while (elapsed < Tuning.AnimWaitGuard &&
            ((ownGuard && IsGuarding(own)) || (allyGuard && IsGuarding(ally))))
        {
            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    static bool StartGuard(Animator animator)
    {
        if (!AnimHelper.HasTrigger(animator, "guard")) return false;
        animator.SetTrigger("guard");
        return true;
    }

    static bool HasBraced(Animator animator, float progress) => IsGuarding(animator) &&
        animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= progress;

    static bool IsGuarding(Animator animator) => animator != null &&
        animator.GetCurrentAnimatorStateInfo(0).IsName("Player_Guard");

    public IEnumerator ExecuteMonsterAttack()
    {
        //--- 2026-07-03 공격 여부/방패지연 판정은 Monster.AdvanceTurnAndCheckAttack로 이관. 여기선 공격 수행만.
        if (!HasLivingMonster()) yield break;

        //--- 2026-07-01 무한 대기 방지: 플레이어 공격 상태가 안 끝나도 가드 시간 지나면 통과
        //--- 2026-07-09 강공격 상태도 대기 대상에 포함
        float exitGuard = 0f;
        yield return new WaitUntil(() =>
            (exitGuard += Time.deltaTime) > Tuning.AnimWaitGuard ||
            (!player.animator.GetCurrentAnimatorStateInfo(0).IsName(playerAttackState) &&
             !player.animator.GetCurrentAnimatorStateInfo(0).IsName(playerHeavyAttackState)));

        //--- 2026-06-30 공격 예고(텔레그래프) — 인텐트 보고 대비할 틈. 너무 빨리 때리던 문제
        yield return new WaitForSeconds(monsterTelegraph);

        // The pivot routine plays the player's dodge when the board tips.
        if (currentMonster.CurrentIntent != MonsterIntent.Pivot && currentMonster.CurrentIntent != MonsterIntent.Mirror)
            player.animator.SetTrigger("hit");
        yield return currentMonster.StartCoroutine(currentMonster.AttackCoroutine());
    }

    // [TEST] 실제로는 맵에서 다음 노드 선택 후 새 몬스터 로드해야 함
    public void RespawnMonster()
    {
        if (currentMonster == null) return;
        currentMonster.gameObject.SetActive(true);
        currentMonster.Init();
    }

}
