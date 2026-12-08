public sealed class Relic_GuardCoil : Relic
{
    public override string Name => "축전 코일";
    public override string Description => "방패가 10스택 소모돼 적의 공격을 늦출 때마다 충전 3을 얻는다.";
    public override string IconResourcePath => "RelicIcons/GuardCoil";

    public override void OnAcquire(PlayerStats stats) => stats.chargePerGuard += 3;
    public override void OnRemove(PlayerStats stats) => stats.chargePerGuard -= 3;
}

public sealed class Relic_TemperedEdge : Relic
{
    public override string Name => "담금질 칼날";
    public override string Description => "가로줄을 지울 때 소모한 충전 1당 추가 피해가 3 늘어난다.";
    public override string IconResourcePath => "RelicIcons/TemperedEdge";

    public override void OnAcquire(PlayerStats stats) => stats.bonusDamagePerCharge += 3;
    public override void OnRemove(PlayerStats stats) => stats.bonusDamagePerCharge -= 3;
}

public sealed class Relic_BlastCell : Relic
{
    public override string Name => "폭발 전지";
    public override string Description => "직접 발동한 일반 폭탄 하나마다 충전 2를 얻는다.";
    public override string IconResourcePath => "RelicIcons/BlastCell";

    public override void OnAcquire(PlayerStats stats) => stats.chargePerBomb += 2;
    public override void OnRemove(PlayerStats stats) => stats.chargePerBomb -= 2;
}

public sealed class Relic_Still : Relic
{
    public override string Name => "증류기";
    public override string Description => "독이 걸린 적에게 화상을 걸 때 화상 4스택을 추가한다.";
    public override string IconResourcePath => "RelicIcons/Still";

    public override void OnAcquire(PlayerStats stats) => stats.burnAgainstPoison += 4;
    public override void OnRemove(PlayerStats stats) => stats.burnAgainstPoison -= 4;
}

public sealed class Relic_FilterFlask : Relic
{
    public override string Name => "여과 약병";
    public override string Description => "같은 제거에서 독과 방패를 함께 얻으면 방패 3스택을 추가한다.";
    public override string IconResourcePath => "RelicIcons/FilterFlask";

    public override void OnAcquire(PlayerStats stats) => stats.shieldFromPoisonClear += 3;
    public override void OnRemove(PlayerStats stats) => stats.shieldFromPoisonClear -= 3;
}
