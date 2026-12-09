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
            if (target.PoisonStacks > 0 && stats.burnAgainstPoison > 0)
            {
                stacks += stats.burnAgainstPoison;
                ctx.relics |= PlacementRelic.Still;
            }
            target.ApplyBurn(stacks);
        }

        if (ctx.followsColorFall && stats.chainFuseBurn > 0)
        {
            target.ApplyBurn(stats.chainFuseBurn);
            ctx.relics |= PlacementRelic.ChainFuse;
        }

        int anvil = spent > 0 && ctx.lineClearCount >= 2 ? stats.wideAnvilDamagePerCharge : 0;
        if (anvil > 0) ctx.relics |= PlacementRelic.WideAnvil;
        if (spent > 0 && stats.bonusDamagePerCharge > 0) ctx.relics |= PlacementRelic.TemperedEdge;

        stats.shieldStacks += ctx.shieldCleared;
        if (ctx.poisonStacks > 0 && ctx.shieldCleared > 0 && stats.shieldFromPoisonClear > 0)
        {
            stats.shieldStacks += stats.shieldFromPoisonClear;
            ctx.relics |= PlacementRelic.FilterFlask;
        }

        return spent * (PlayerStats.DamagePerCharge + stats.bonusDamagePerCharge + anvil);
    }
}
