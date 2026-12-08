using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace BlockAdventure.Tests
{
    public class MonsterLifecycleTests
    {
        GameObject _object;
        Monster _monster;

        [SetUp]
        public void SetUp()
        {
            _object = new GameObject("TestMonster", typeof(SpriteRenderer));
            _object.transform.localScale = Vector3.one * 2f;
            _monster = _object.AddComponent<Monster>();
            _monster.SetProfile(new MonsterProfile
            {
                maxHp = 100,
                tint = Color.green,
                attackInterval = 3,
                intentPool = new[] { MonsterIntent.RowAttack }
            });
            _monster.Init();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_object);
            foreach (var popup in Object.FindObjectsByType<FloatingDamage>(FindObjectsSortMode.None))
                Object.DestroyImmediate(popup.gameObject);
        }

        [Test]
        public void InitRestoresBattleStateAndAppearance()
        {
            foreach (string field in new[] { "_enraged", "_hitting", "_deathPlaying", "isDead" })
                typeof(Monster).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_monster, true);
            typeof(Monster).GetField("_devourTimes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_monster, 4);
            _monster.SetHp(10);
            _monster.ApplyPoison(40);
            _monster.ApplyBurn(20);
            _object.transform.localScale *= 3f;
            _object.GetComponent<SpriteRenderer>().color = Color.clear;

            _monster.Init();

            Assert.That(_monster.CurrentHp, Is.EqualTo(100));
            Assert.That(_monster.IsDead, Is.False);
            Assert.That(_monster.IsDeathPlaying, Is.False);
            Assert.That(_monster.IsHitReacting, Is.False);
            Assert.That(_monster.IsEnraged, Is.False);
            Assert.That(_monster.HasDoT, Is.False);
            Assert.That(_monster.CurrentDevourRadius, Is.EqualTo(Tuning.DevourRadius));
            Assert.That(_monster.AttackCountdown, Is.EqualTo(3));
            Assert.That(_object.transform.localScale, Is.EqualTo(Vector3.one * 2f));
            Assert.That(_object.GetComponent<SpriteRenderer>().color, Is.EqualTo(Color.green));
        }

        [Test]
        public void PreparingCoopDotsLeavesHpAndStacksUnchanged()
        {
            _monster.ApplyPoison(60);
            _monster.ApplyBurn(20);

            var first = _monster.PrepareStatusDamage(DamageKind.Poison);
            var second = _monster.PrepareStatusDamage(DamageKind.Poison);

            Assert.That(_monster.CurrentHp, Is.EqualTo(100));
            Assert.That(_monster.IsDead, Is.False);
            Assert.That(first.Amount, Is.EqualTo(60));
            Assert.That(second.Amount, Is.EqualTo(60));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.EqualTo(20));
        }

        [Test]
        public void ApplyingProfileAgainDoesNotKeepBattleGrowth()
        {
            _object.transform.localScale *= 3f;

            _monster.SetProfile(new MonsterProfile { maxHp = 200, tint = Color.blue });
            _monster.Init();

            Assert.That(_object.transform.localScale, Is.EqualTo(Vector3.one * 2f));
            Assert.That(_object.GetComponent<SpriteRenderer>().color, Is.EqualTo(Color.blue));
            Assert.That(_monster.CurrentHp, Is.EqualTo(200));
        }

    }
}
