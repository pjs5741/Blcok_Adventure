public static class IconEffects
{
    public static float Apply(AttackContext ctx, Monster target)
    {
        if (target == null || target.IsDead || !Run.IsInitialized) return 0f;

        var stats = Run.stats;
        int spent = ctx.playerPlacement && ctx.lineClearCount > 0 ? stats.chargeStacks : 0;
        stats.chargeStacks -= spent;
        stats.AddCharge(ctx.chargeEarned);

        if (ctx.poisonStacks > 0)
        {
            int stacks = ctx.poisonStacks * Tuning.PoisonStacksPerBlock;
            if (ctx.burnStacks > 0 && stats.character == PlayerCharacter.Alchemist)
                stacks += CharacterBuilds.MixedPoisonBonus;
            target.ApplyPoison(stacks);
        }

        if (ctx.burnStacks > 0)
        {
            int stacks = ctx.burnStacks * Tuning.BurnStacksPerBlock;
            if (target.PoisonStacks > 0) stacks += stats.burnAgainstPoison;
            target.ApplyBurn(stacks);
        }

        stats.shieldStacks += ctx.shieldCleared;
        if (ctx.poisonStacks > 0 && ctx.shieldCleared > 0)
            stats.shieldStacks += stats.shieldFromPoisonClear;

        return spent * (PlayerStats.DamagePerCharge + stats.bonusDamagePerCharge);
    }
}
