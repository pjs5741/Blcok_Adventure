using System;
using System.Collections.Generic;

public sealed class CoopDamagePlan
{
    public IReadOnlyList<DamageTick> Hits { get; }
    public int TotalDamage { get; }

    public CoopDamagePlan(int attackDamage, DamageTick[] dotTicks)
    {
        var hits = new List<DamageTick>();
        long total = 0;
        Add(DamageKind.Attack, attackDamage);
        foreach (var tick in dotTicks) Add(tick.Kind, tick.Amount);
        Hits = hits.AsReadOnly();
        TotalDamage = (int)total;

        void Add(DamageKind kind, int amount)
        {
            int accepted = (int)Math.Min(Math.Max(0, amount), int.MaxValue - total);
            if (accepted == 0) return;
            hits.Add(new DamageTick(kind, accepted));
            total += accepted;
        }
    }
}
