using System.Collections;
using UnityEngine;

public sealed class MonsterAttack
{
    readonly Monster _monster;
    readonly Animator _animator;
    readonly PivotActor _pivotActor;

    public MonsterAttack(Monster monster, Animator animator, PivotActor pivotActor)
    {
        _monster = monster;
        _animator = animator;
        _pivotActor = pivotActor;
    }

    public IEnumerator Execute(string attackStateName, string castStateName)
    {
        MonsterIntent intent = _monster.CurrentIntent;
        bool castIntent = IsCastIntent(intent);
        AudioManager.PlayMonster(castIntent ? GameSound.MonsterCast : GameSound.MonsterAttack, _monster.gameObject.name);

        if (intent == MonsterIntent.Mirror)
        {
            yield return _monster.CastMirror(GameManager.Instance.blockGrid);
        }
        else if (intent == MonsterIntent.Pivot)
        {
            yield return JumpStrike(attackStateName);
            var grid = GameManager.Instance.blockGrid;
            if (_monster.UsesPivotTrial)
                yield return _monster.StartPivotTrial(grid);
            else
                grid.ApplyPivot(3);
        }
        else if (intent == MonsterIntent.Devour)
        {
            yield return Devour(GameManager.Instance.blockGrid, attackStateName, castStateName);
        }
        else
        {
            bool castPlayed = castIntent && AnimHelper.TriggerOrFallback(_animator, "castAttack", "basicAttack");
            if (!castIntent) _animator.SetTrigger("basicAttack");
            yield return WaitForAttackProgress(castPlayed ? castStateName : attackStateName, 0.5f);
            ApplyIntent(GameManager.Instance.blockGrid);
            yield return WaitForAttackProgress(castPlayed ? castStateName : attackStateName, 0.94f);
        }

        _monster.RecordUsedIntent(intent);
        // 판 변경/삼키기가 끝나기 전에 다음 패턴 예고를 덮어쓰지 않는다.
        yield return new WaitWhile(() => GameManager.Instance.blockGrid.IsBusy || _monster.IsAppearanceAnimating);
        // 협동의 다음 인텐트와 예고 칸은 서버 응답으로만 갱신한다.
        if (!CoopSession.Active && !_monster.IsDead && _monster.PivotTrialTurns == 0) _monster.PickIntent();
    }

    void ApplyIntent(BlockGrid grid)
    {
        switch (_monster.CurrentIntent)
        {
            case MonsterIntent.RowAttack:
                int rows = _monster.IsEnraged ? Tuning.EnrageRows : 1;
                for (int i = 0; i < rows; i++) grid.ShiftAndCreateRow(99, Color.gray);
                break;
            case MonsterIntent.ConvertBlocks:
                AudioManager.Play(GameSound.Corrupt);
                grid.ApplyCorruption(Tuning.ConvertSpotCount, Tuning.ConvertSpotRadius);
                break;
            case MonsterIntent.Blind:
                grid.ApplyBlind(3);
                break;
            case MonsterIntent.GravityShift:
            case MonsterIntent.GravityShiftRight:
                AudioManager.Play(GameSound.Gravity);
                grid.ApplyGravityShift(_monster.CurrentIntent == MonsterIntent.GravityShift);
                break;
            case MonsterIntent.SelfCleanse:
                AudioManager.Play(GameSound.Cleanse);
                _monster.CleanseSelf();
                break;
            case MonsterIntent.Dispel:
                AudioManager.Play(GameSound.Dispel);
                if (Run.IsInitialized)
                {
                    Run.stats.shieldStacks = 0;
                    Run.stats.chargeStacks = 0;
                    Run.stats.buffAttack = 0f;
                }
                Debug.Log($"✖ {_monster.gameObject.name} 디스펠 → 플레이어 버프 제거");
                break;
            case MonsterIntent.Freeze:
                AudioManager.Play(GameSound.Freeze);
                grid.ApplyFreeze(Tuning.FreezeCount, Tuning.FreezeTurns);
                break;
            case MonsterIntent.TimeBomb:
                AudioManager.Play(GameSound.Telegraph);
                grid.ApplyTimeBomb(Tuning.TimeBombTurns);
                break;
        }
    }

    IEnumerator Devour(BlockGrid grid, string attackStateName, string castStateName)
    {
        bool castPlayed = AnimHelper.TriggerOrFallback(_animator, "castAttack", "basicAttack");
        string state = castPlayed ? castStateName : attackStateName;
        yield return WaitForAttackProgress(state, 0.5f);

        // Keep the open-mouth frame until the last block arrives.
        float originalSpeed = _animator.speed;
        bool holdingMouth = castPlayed && _animator.GetCurrentAnimatorStateInfo(0).IsName(castStateName);
        if (holdingMouth) _animator.speed = 0f;
        void ReleaseMouth()
        {
            if (!holdingMouth) return;
            _animator.speed = originalSpeed;
            holdingMouth = false;
        }
        try
        {
            yield return grid.ApplyDevour(_monster.CurrentDevourRadius, ReleaseMouth);
        }
        finally
        {
            ReleaseMouth();
        }

        if (_animator.GetCurrentAnimatorStateInfo(0).IsName(state))
            yield return WaitForAttackProgress(state, 0.94f);
    }

    IEnumerator WaitForAttackProgress(string stateName, float progress)
    {
        float elapsed = 0f;
        yield return new WaitUntil(() =>
        {
            elapsed += Time.deltaTime;
            var state = _animator.GetCurrentAnimatorStateInfo(0);
            return (state.IsName(stateName) && state.normalizedTime >= progress) || elapsed > Tuning.AttackMaxWait;
        });
    }

    IEnumerator JumpStrike(string attackStateName)
    {
        var fx = FxTuning.I;
        var grid = GameManager.Instance != null ? GameManager.Instance.blockGrid : null;
        Vector3 offset = Vector3.zero;
        if (grid != null)
        {
            var strikePosition = new Vector3(
                grid.data.width - 1 + fx.lungeTargetOffset.x,
                grid.data.height - 1 + fx.lungeTargetOffset.y, _monster.transform.position.z);
            offset = strikePosition - _monster.transform.position;
        }

        yield return HopOffset(Vector3.zero, offset, fx.lungeDuration, fx.lungeArc);
        if (AnimHelper.TriggerOrFallback(_animator, "pivotKick", "basicAttack"))
        {
            yield return WaitForAttackProgress("Pivot_Kick", 0.5f);
            AudioManager.Play(GameSound.MonsterHeavyHit, 0.7f);
            if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(0.14f, 0.32f);
            yield return WaitForAttackProgress("Pivot_Kick", 0.94f);
        }
        else
        {
            yield return WaitForAttackProgress(attackStateName, 0.84f);
        }
        yield return HopOffset(offset, Vector3.zero, fx.lungeDuration, 0f);
    }

    IEnumerator HopOffset(Vector3 from, Vector3 to, float duration, float arc)
    {
        if (_pivotActor == null) yield break;
        float progress = 0f;
        while (progress < 1f)
        {
            progress += Time.deltaTime / Mathf.Max(duration, 0.01f);
            float t = Mathf.Clamp01(progress);
            Vector3 offset = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
            offset.y += arc * 4f * t * (1f - t);
            // PivotActor.LateUpdate가 위치를 갱신하므로 transform 대신 추가 오프셋을 사용한다.
            _pivotActor.extraOffset = offset;
            yield return null;
        }
        _pivotActor.extraOffset = to;
    }

    static bool IsCastIntent(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack => false,
        MonsterIntent.ConvertBlocks => false,
        MonsterIntent.Pivot => false,
        _ => true
    };
}
