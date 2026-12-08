using System;

public sealed class MonsterStatusEffects
{
    public int PoisonStacks { get; private set; }
    public int BurnStacks { get; private set; }
    public int PoisonOrder { get; private set; } = -1;
    public int BurnOrder { get; private set; } = -1;
    int _sequence;

    public void AddPoison(int stacks)
    {
        if (stacks <= 0) return;
        if (PoisonStacks == 0) PoisonOrder = _sequence++;
        PoisonStacks = (int)Math.Min(int.MaxValue, (long)PoisonStacks + stacks);
    }

    public void AddBurn(int stacks)
    {
        if (stacks <= 0) return;
        if (BurnStacks == 0) BurnOrder = _sequence++;
        BurnStacks = (int)Math.Min(int.MaxValue, (long)BurnStacks + stacks);
    }

    public DamageTick GetTick(DamageKind kind) => new DamageTick(kind, kind switch
    {
        DamageKind.Poison => PoisonStacks,
        DamageKind.Burn => BurnStacks,
        _ => 0
    });

    public void Consume(DamageKind kind)
    {
        switch (kind)
        {
            case DamageKind.Poison:
                PoisonStacks = Math.Max(0, PoisonStacks - 1);
                if (PoisonStacks == 0) PoisonOrder = -1;
                break;
            case DamageKind.Burn:
                BurnStacks = 0;
                BurnOrder = -1;
                break;
        }
    }

    public void Clear()
    {
        PoisonStacks = BurnStacks = 0;
        PoisonOrder = BurnOrder = -1;
        _sequence = 0;
    }
}
