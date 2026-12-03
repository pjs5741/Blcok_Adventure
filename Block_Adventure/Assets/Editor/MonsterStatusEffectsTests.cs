using NUnit.Framework;

namespace BlockAdventure.Tests
{
    public class MonsterStatusEffectsTests
    {
        [Test]
        public void PoisonAndBurnRemainSeparateAndFollowApplicationOrder()
        {
            var effects = new MonsterStatusEffects();
            effects.AddBurn(20);
            effects.AddPoison(60);
            effects.AddBurn(5);

            var ticks = effects.GetTicks();

            Assert.That(ticks.Length, Is.EqualTo(2));
            Assert.That(ticks[0].Kind, Is.EqualTo(DamageKind.Burn));
            Assert.That(ticks[0].Amount, Is.EqualTo(25));
            Assert.That(ticks[1].Kind, Is.EqualTo(DamageKind.Poison));
            Assert.That(ticks[1].Amount, Is.EqualTo(60));
        }

        [Test]
        public void PreparingTurnDoesNotConsumeStacks()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(60);
            effects.GetTicks();
            effects.GetTicks();

            Assert.That(effects.PoisonStacks, Is.EqualTo(60));
            effects.Consume(DamageKind.Poison);
            Assert.That(effects.PoisonStacks, Is.EqualTo(59));
        }

        [Test]
        public void EachEffectDecaysIndependently()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(2);
            effects.AddBurn(3);

            effects.Consume(DamageKind.Poison);

            Assert.That(effects.PoisonStacks, Is.EqualTo(1));
            Assert.That(effects.BurnStacks, Is.EqualTo(3));
            effects.Consume(DamageKind.Burn);
            Assert.That(effects.BurnStacks, Is.EqualTo(2));
        }

        [Test]
        public void ExpiredEffectReappliesAfterTheRemainingEffect()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(1);
            effects.AddBurn(5);
            effects.Consume(DamageKind.Poison);
            effects.AddPoison(3);

            var ticks = effects.GetTicks();

            Assert.That(ticks[0].Kind, Is.EqualTo(DamageKind.Burn));
            Assert.That(ticks[1].Kind, Is.EqualTo(DamageKind.Poison));
        }

        [Test]
        public void ClearResetsStacksAndOrderForAnotherBattle()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(2);
            effects.AddBurn(3);

            effects.Clear();

            Assert.That(effects.HasDamage, Is.False);
            Assert.That(effects.GetTicks(), Is.Empty);
            Assert.That(effects.PoisonOrder, Is.EqualTo(-1));
            Assert.That(effects.BurnOrder, Is.EqualTo(-1));
            effects.AddBurn(1);
            Assert.That(effects.BurnOrder, Is.EqualTo(0));
        }

        [Test]
        public void NonpositiveStacksDoNotCreateAnEffect()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(0);
            effects.AddBurn(-10);
            effects.Consume(DamageKind.Poison);

            Assert.That(effects.GetTicks(), Is.Empty);
            Assert.That(effects.PoisonOrder, Is.EqualTo(-1));
            Assert.That(effects.BurnOrder, Is.EqualTo(-1));
        }

        [Test]
        public void StackingCannotOverflowIntoNegativeDamage()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(int.MaxValue);
            effects.AddPoison(1);
            effects.AddBurn(int.MaxValue);
            effects.AddBurn(1);

            Assert.That(effects.PoisonStacks, Is.EqualTo(int.MaxValue));
            Assert.That(effects.BurnStacks, Is.EqualTo(int.MaxValue));
        }
    }

    public class CoopDamagePlanTests
    {
        [Test]
        public void SubmittedTotalContainsEachIndividualHitExactlyOnce()
        {
            var plan = new CoopDamagePlan(10, new[]
            {
                new DamageTick(DamageKind.Poison, 60),
                new DamageTick(DamageKind.Burn, 20)
            });

            Assert.That(plan.TotalDamage, Is.EqualTo(90));
            Assert.That(plan.Hits.Count, Is.EqualTo(3));
            Assert.That(plan.Hits[0].Amount, Is.EqualTo(10));
            Assert.That(plan.Hits[1].Kind, Is.EqualTo(DamageKind.Poison));
            Assert.That(plan.Hits[1].Amount, Is.EqualTo(60));
            Assert.That(plan.Hits[2].Kind, Is.EqualTo(DamageKind.Burn));
            Assert.That(plan.Hits[2].Amount, Is.EqualTo(20));
        }

        [Test]
        public void PoisonOnlyTurnDoesNotInventAWeaponAttack()
        {
            var plan = new CoopDamagePlan(0, new[] { new DamageTick(DamageKind.Poison, 60) });

            Assert.That(plan.TotalDamage, Is.EqualTo(60));
            Assert.That(plan.Hits.Count, Is.EqualTo(1));
            Assert.That(plan.Hits[0].Kind, Is.EqualTo(DamageKind.Poison));
        }

        [Test]
        public void HugeDamageUsesTheSameBoundedTotalForSubmissionAndPlayback()
        {
            var plan = new CoopDamagePlan(int.MaxValue - 10, new[] { new DamageTick(DamageKind.Burn, 30) });

            Assert.That(plan.TotalDamage, Is.EqualTo(int.MaxValue));
            Assert.That(plan.Hits[1].Amount, Is.EqualTo(10));
        }
    }
}
