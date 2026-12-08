using NUnit.Framework;

namespace BlockAdventure.Tests
{
    public class MonsterStatusEffectsTests
    {
        [Test]
        public void EachPhaseReadsItsOwnStatusDamage()
        {
            var effects = new MonsterStatusEffects();
            effects.AddBurn(20);
            effects.AddPoison(60);
            effects.AddBurn(5);

            Assert.That(effects.GetTick(DamageKind.Poison).Amount, Is.EqualTo(60));
            Assert.That(effects.GetTick(DamageKind.Burn).Amount, Is.EqualTo(25));
        }

        [Test]
        public void PreparingTurnDoesNotConsumeStacks()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(60);
            effects.GetTick(DamageKind.Poison);
            effects.GetTick(DamageKind.Poison);

            Assert.That(effects.PoisonStacks, Is.EqualTo(60));
            effects.Consume(DamageKind.Poison);
            Assert.That(effects.PoisonStacks, Is.EqualTo(59));
        }

        [Test]
        public void PoisonDecaysByOneAndBurnDischargesEntirely()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(2);
            effects.AddBurn(3);

            effects.Consume(DamageKind.Poison);

            Assert.That(effects.PoisonStacks, Is.EqualTo(1));
            Assert.That(effects.BurnStacks, Is.EqualTo(3));
            effects.Consume(DamageKind.Burn);
            Assert.That(effects.BurnStacks, Is.Zero);
        }

        [Test]
        public void ExpiredEffectReappliesAfterTheRemainingEffect()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(1);
            effects.AddBurn(5);
            effects.Consume(DamageKind.Poison);
            effects.AddPoison(3);

            Assert.That(effects.BurnOrder, Is.LessThan(effects.PoisonOrder));
        }

        [Test]
        public void ClearResetsStacksAndOrderForAnotherBattle()
        {
            var effects = new MonsterStatusEffects();
            effects.AddPoison(2);
            effects.AddBurn(3);

            effects.Clear();

            Assert.That(effects.GetTick(DamageKind.Poison).Amount, Is.Zero);
            Assert.That(effects.GetTick(DamageKind.Burn).Amount, Is.Zero);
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

            Assert.That(effects.GetTick(DamageKind.Poison).Amount, Is.Zero);
            Assert.That(effects.GetTick(DamageKind.Burn).Amount, Is.Zero);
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

}
