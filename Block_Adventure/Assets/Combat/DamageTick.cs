public enum DamageKind { Attack, Poison, Burn }

public readonly struct DamageTick
{
    public DamageKind Kind { get; }
    public int Amount { get; }

    public DamageTick(DamageKind kind, int amount)
    {
        Kind = kind;
        Amount = System.Math.Max(0, amount);
    }
}
