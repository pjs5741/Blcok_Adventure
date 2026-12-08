using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlockAdventure.Tests
{
    public class MonsterCombatTests
    {
        GameObject _object;
        Monster _monster;

        [UnitySetUp]
        public IEnumerator EnterGame()
        {
            yield return new EnterPlayMode();
            _object = new GameObject("TestMonster", typeof(SpriteRenderer));
            _monster = _object.AddComponent<Monster>();
            _monster.enabled = false;
            _monster.SetProfile(new MonsterProfile
            {
                maxHp = 100,
                tint = Color.white,
                intentPool = new[] { MonsterIntent.RowAttack }
            });
            _monster.Init();
        }

        [UnityTearDown]
        public IEnumerator LeaveGame()
        {
            Object.Destroy(_object);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator CoopPoisonAndBurnEachDamageHpOnce()
        {
            _monster.ApplyPoison(60);
            _monster.ApplyBurn(20);
            _monster.PlayCoopDot(_monster.PrepareStatusDamage(DamageKind.Poison));
            Assert.That(_monster.CurrentHp, Is.EqualTo(40));
            _monster.PlayCoopDot(_monster.PrepareStatusDamage(DamageKind.Burn));
            Assert.That(_monster.CurrentHp, Is.EqualTo(20));

            Assert.That(_monster.PrepareStatusDamage(DamageKind.Poison).Amount, Is.EqualTo(59));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.Zero);
            Assert.That(_monster.IsDead, Is.False);
            yield break;
        }

        [UnityTest]
        public IEnumerator CoopPlaybackCannotRaiseDeathBeforeServerConfirmation()
        {
            int deaths = 0;
            System.Action onDeath = () => deaths++;
            GameEvents.OnMonsterDeath += onDeath;
            try
            {
                _monster.PlayCoopDamage(200);

                Assert.That(_monster.IsDead, Is.False);
                Assert.That(deaths, Is.Zero);
                _monster.SetHp(50);
                Assert.That(_monster.CurrentHp, Is.EqualTo(50));
                Assert.That(_monster.IsDead, Is.False);

                _monster.EnsureDead();
                _monster.EnsureDead();
                Assert.That(_monster.IsDead, Is.True);
                Assert.That(deaths, Is.EqualTo(1));
            }
            finally
            {
                GameEvents.OnMonsterDeath -= onDeath;
            }
            yield break;
        }
    }
}
