using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator CombatStatusBadgesShareReadableNumbersAndFollowThePlayer()
        {
            _monster.SetAttackCountdown(3);
            _monster.ApplyPoison(24);
            _monster.ApplyBurn(9);
            var monsterCanvas = _monster.GetComponentInChildren<Canvas>().transform;
            var intent = monsterCanvas.Find("IntentIcon");
            var intentPlate = intent.GetComponent<Image>().color;
            foreach (MonsterIntent pattern in System.Enum.GetValues(typeof(MonsterIntent)))
            {
                _monster.SetIntentByName(pattern.ToString());
                Assert.That(intent.Find("Icon").GetComponent<Image>().sprite.name, Is.EqualTo(pattern.ToString()));
                CheckStatusNumber(intent, "3");
            }
            _monster.SetIntentByName("RowAttack");
            CheckStatusNumber(monsterCanvas.Find("Debuff_Poison"), "24");
            CheckStatusNumber(monsterCanvas.Find("Debuff_Burn"), "9");
            Assert.That(monsterCanvas.Find("Debuff_Poison/Icon").GetComponent<Image>().sprite.name, Is.EqualTo("Poison"));
            Assert.That(monsterCanvas.Find("Debuff_Burn/Icon").GetComponent<Image>().sprite.name, Is.EqualTo("Burn"));
            Assert.That(monsterCanvas.Find("Debuff_Poison").GetComponent<Image>().color, Is.EqualTo(intentPlate));

            var ui = new GameObject("Status Test", typeof(PlayerBuffUI));
            _player.stats.shieldStacks = 12;
            _player.stats.buffAttack = 45;
            _grid.ApplyBlind(2);
            yield return null;

            var playerCanvas = _player.transform.Find("PlayerStatusCanvas");
            Assert.That(playerCanvas, Is.Not.Null);
            Assert.That(playerCanvas.position.y, Is.GreaterThan(_player.transform.position.y));
            Assert.That(playerCanvas.Find("Buff_Shield").GetComponent<Image>().color, Is.EqualTo(intentPlate));
            CheckStatusNumber(playerCanvas.Find("Buff_Shield"), "12");
            CheckStatusNumber(playerCanvas.Find("Buff_Attack"), "+45");
            CheckStatusNumber(playerCanvas.Find("Debuff_Blind"), "2");
            Assert.That(playerCanvas.Find("Buff_Shield/Icon").GetComponent<Image>().sprite.name, Is.EqualTo("Shield"));
            Assert.That(playerCanvas.Find("Buff_Attack/Icon").GetComponent<Image>().sprite.name, Is.EqualTo("Attack"));
            Assert.That(playerCanvas.Find("Debuff_Blind/Icon").GetComponent<Image>().sprite.name, Is.EqualTo("Blind"));
            CaptureCombatStatus();

            Vector3 home = _player.transform.position;
            Vector3 badgeOffset = playerCanvas.position - home;
            _grid.ApplyPivot(1);
            yield return WaitForPivot();
            Assert.That(Vector3.Distance(_player.transform.position, home), Is.GreaterThan(0.1f));
            AssertPosition(playerCanvas.position - _player.transform.position, badgeOffset, "player badge follows pivot dodge");

            _player.stats.ResetBattleBuffs();
            GameEvents.RaiseTurnStart();
            yield return null;
            Assert.That(playerCanvas.Find("Buff_Shield").gameObject.activeSelf, Is.False);
            Assert.That(playerCanvas.Find("Buff_Attack").gameObject.activeSelf, Is.False);
            CheckStatusNumber(playerCanvas.Find("Debuff_Blind"), "1");
            yield return WaitForPivot();
            AssertPosition(playerCanvas.position - _player.transform.position, badgeOffset, "player badge follows pivot return");
            GameEvents.RaiseTurnStart();
            yield return null;
            Assert.That(playerCanvas.Find("Debuff_Blind").gameObject.activeSelf, Is.False);
            Object.Destroy(ui);
        }

        static void CheckStatusNumber(Transform badge, string expected)
        {
            Assert.That(badge.gameObject.activeSelf, Is.True);
            var plate = badge.Find("NumberPlate");
            Assert.That(badge.Find("Icon").GetComponent<Image>().sprite, Is.Not.Null);
            var bg = plate.GetComponent<Image>().color;
            Assert.That(bg.a, Is.EqualTo(1f));
            Assert.That(bg.maxColorComponent, Is.LessThan(0.12f));
            var count = plate.Find("Count").GetComponent<Text>();
            Assert.That(count.color, Is.EqualTo(Color.white));
            Assert.That(count.text, Is.EqualTo(expected));
        }

        void CaptureCombatStatus()
        {
            string path = System.Environment.GetEnvironmentVariable("BLOCK_STATUS_PREVIEW_PATH");
            if (string.IsNullOrEmpty(path)) return;

            var previous = _camera.targetTexture;
            var active = RenderTexture.active;
            var target = new RenderTexture(1280, 800, 24);
            var pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            _camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            _camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
            RenderTexture.active = active;
            _camera.targetTexture = previous;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(pixels);
        }
    }
}
