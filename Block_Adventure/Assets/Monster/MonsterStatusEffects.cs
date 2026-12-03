using System;

public sealed class MonsterStatusEffects
{
    public int PoisonStacks { get; private set; }
    public int BurnStacks { get; private set; }
    public int PoisonOrder { get; private set; } = -1;
    public int BurnOrder { get; private set; } = -1;
    int _sequence;

    public bool HasDamage => PoisonStacks > 0 || BurnStacks > 0;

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

    public DamageTick[] GetTicks()
    {
        var poison = new DamageTick(DamageKind.Poison, PoisonStacks);
        var burn = new DamageTick(DamageKind.Burn, BurnStacks);
        if (PoisonStacks == 0) return BurnStacks > 0 ? new[] { burn } : Array.Empty<DamageTick>();
        if (BurnStacks == 0) return new[] { poison };
        return PoisonOrder < BurnOrder ? new[] { poison, burn } : new[] { burn, poison };
    }

    public void Consume(DamageKind kind)
    {
        switch (kind)
        {
            case DamageKind.Poison:
                PoisonStacks = Math.Max(0, PoisonStacks - 1);
                if (PoisonStacks == 0) PoisonOrder = -1;
                break;
            case DamageKind.Burn:
                BurnStacks = Math.Max(0, BurnStacks - 1);
                if (BurnStacks == 0) BurnOrder = -1;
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
