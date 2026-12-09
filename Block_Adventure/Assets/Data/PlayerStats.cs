[System.Serializable]
public class PlayerStats
{
    public float baseDamage = 100f;
    public float comboMultiplier = 0.1f;
    public int matchThreshold = 15;
    public int gold = 0;
    public PlayerCharacter character;

    public const int MaxCharge = 20;
    public const int DamagePerCharge = 7;
    public int chargeStacks;
    public int chargePerGuard;
    public int chargePerBomb;
    public int bonusDamagePerCharge;
    public int wideAnvilDamagePerCharge;
    public int chainFuseBurn;
    public PlacementHighlight bestPlacement = new();
    public int burnAgainstPoison;
    public int shieldFromPoisonClear;

    public void AddCharge(int amount) => chargeStacks = System.Math.Clamp(chargeStacks + amount, 0, MaxCharge);

    //--- 2026-06-23 유물 조건부 배율 (유물 미보유 시 1f → 무영향)
    public float chainComboBonus = 1f;   // 성좌의 사슬: 콤보 4 이상이면 적용
    public float glassHeartBonus = 1f;   // 유리 심장: 그리드 60% 이상 차면 적용

    //--- 2026-07-01 전투 단위 플레이어 버프(전투 시작 시 리셋, 몬스터 디스펠로 제거 가능)
    public int shieldStacks = 0;    // 누적 방패 — 몬스터 공격마다 Tuning.ShieldPerDelay 소모해 1턴 지연
    public float buffAttack = 0f;   // 누적 공격력 버프(분노/사신 등) — 디스펠로 제거

    public float EffectiveDamage => baseDamage + buffAttack;   // 실제 공격 계산에 쓰는 공격력

    // 전투 시작 시 버프 초기화
    public void ResetBattleBuffs()
    {
        shieldStacks = 0;
        buffAttack = 0f;
        chargeStacks = character == PlayerCharacter.Smith ? CharacterBuilds.StartingCharge : 0;
    }
}

[System.Serializable]
public sealed class PlacementHighlight
{
    public int chain, lines, damage;
    public PlacementRelic relics;

    public void Consider(int chain, int lines, float damage, PlacementRelic relics)
    {
        int dealt = UnityEngine.Mathf.RoundToInt(damage);
        if (chain == 0 && lines == 0) return;
        if (dealt < this.damage || (dealt == this.damage &&
            (chain < this.chain || (chain == this.chain && lines <= this.lines)))) return;
        this.chain = chain;
        this.lines = lines;
        this.damage = dealt;
        this.relics = relics;
    }

    public bool HasPlacement => chain > 0 || lines > 0;

    public string RelicNames => NamesFor(relics);

    public static string NamesFor(PlacementRelic effects)
    {
        var names = new System.Collections.Generic.List<string>();
        if (effects.HasFlag(PlacementRelic.WideAnvil)) names.Add("넓은 모루");
        if (effects.HasFlag(PlacementRelic.ChainFuse)) names.Add("연쇄 도화선");
        if (effects.HasFlag(PlacementRelic.TemperedEdge)) names.Add("담금질 칼날");
        if (effects.HasFlag(PlacementRelic.Still)) names.Add("증류기");
        if (effects.HasFlag(PlacementRelic.FilterFlask)) names.Add("여과 약병");
        if (effects.HasFlag(PlacementRelic.StarChain)) names.Add("성좌의 사슬");
        if (effects.HasFlag(PlacementRelic.GlassHeart)) names.Add("유리 심장");
        if (effects.HasFlag(PlacementRelic.BlastCell)) names.Add("폭발 전지");
        return string.Join(" · ", names);
    }
}
