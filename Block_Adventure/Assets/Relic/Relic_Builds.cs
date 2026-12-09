using UnityEngine;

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

public sealed class Relic_WideAnvil : Relic
{
    public const int Bonus = 5;
    public override string Name => "넓은 모루";
    public override string Description => $"한 번에 가로줄을 2개 이상 지우면 그때 소모한 충전 1당 피해가 {Bonus} 늘어난다.";
    public override string IconResourcePath => "";
    public override Sprite GetIcon() => PlacementRelicArt.Anvil;
    public override void OnAcquire(PlayerStats stats) => stats.wideAnvilDamagePerCharge += Bonus;
    public override void OnRemove(PlayerStats stats) => stats.wideAnvilDamagePerCharge -= Bonus;
}

public sealed class Relic_ChainFuse : Relic
{
    public const int Burn = 8;
    public override string Name => "연쇄 도화선";
    public override string Description => $"블록을 놓은 뒤 색 매칭의 낙하가 또 색 매칭을 만들면 화상 {Burn}스택을 건다. 배치당 한 번.";
    public override string IconResourcePath => "";
    public override Sprite GetIcon() => PlacementRelicArt.Fuse;
    public override void OnAcquire(PlayerStats stats) => stats.chainFuseBurn += Burn;
    public override void OnRemove(PlayerStats stats) => stats.chainFuseBurn -= Burn;
}

static class PlacementRelicArt
{
    static Sprite _anvil, _fuse;
    public static Sprite Anvil => _anvil ??= Draw(new[]
    {
        "................", "................", "...###########..", "..#++++++++++#..",
        ".#++ooooooooo##.", "#++oooooooooo#..", ".##ooooooo###...", "...##oooo#......",
        ".....#oo#.......", ".....#oo#.......", "....#oooo#......", "...#++++++#.....",
        "...########.....", "................", "................", "................"
    }, new Color32(177, 116, 83, 255), new Color32(255, 219, 159, 255));
    public static Sprite Fuse => _fuse ??= Draw(new[]
    {
        ".........o..+...", "..........o+....", "........++o+o...",
        "..........oo+...", ".........o+.....", ".........#+.....",
        ".......##o#.....", "......#oo#......", ".....#oo#.......",
        "....#oo#........", "...#oo#.........", "..#+o#..........",
        "..###...........", "................", "................", "................"
    }, new Color32(225, 113, 56, 255), new Color32(255, 226, 112, 255));

    static Sprite Draw(string[] rows, Color32 body, Color32 highlight)
    {
        int size = rows.Length;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[x + (size - 1 - y) * size] = rows[y][x] switch
                {
                    '#' => new Color32(37, 24, 33, 255), 'o' => body, '+' => highlight, _ => default
                };
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
    }
}
