using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace BlockAdventure.Tests
{
    public class CharacterBuildTests
    {
        [Test]
        public void DecksAndOlderSavedStatsHaveStableDefaults()
        {
            var oldStats = JsonUtility.FromJson<PlayerStats>("{\"baseDamage\":100,\"matchThreshold\":15}");
            Assert.That(oldStats.character, Is.EqualTo(PlayerCharacter.Adventurer));
            var adventurer = CharacterBuilds.CreateDeck(oldStats.character);
            Assert.That(adventurer.Count(entry => entry.colorID == 1), Is.EqualTo(4));
            Assert.That(adventurer.Count(entry => entry.colorID == 4), Is.EqualTo(4));

            var smith = CharacterBuilds.CreateDeck(PlayerCharacter.Smith);
            Assert.That(smith.Count(entry => entry.colorID == BlockColors.Charge), Is.EqualTo(2));
            var alchemist = CharacterBuilds.CreateDeck(PlayerCharacter.Alchemist);
            Assert.That(alchemist.Count(entry => entry.colorID == 2), Is.EqualTo(2));
            Assert.That(alchemist.Count(entry => entry.colorID == 3), Is.EqualTo(2));

            var savedSmith = JsonUtility.FromJson<PlayerStats>(
                JsonUtility.ToJson(new PlayerStats { character = PlayerCharacter.Smith }));
            savedSmith.ResetBattleBuffs();
            Assert.That(savedSmith.chargeStacks, Is.EqualTo(CharacterBuilds.StartingCharge));
            Assert.That(RelicRegistry.IndexOf(new Relic_Glasses()), Is.EqualTo(10));
            Assert.That(RelicRegistry.Create(11), Is.TypeOf<Relic_GuardCoil>());
        }
    }

    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator ChargeMatchFundsNextManualLineAndKeepsNewCharge()
        {
            PrepareTrialTestBoard();
            Run.stats.ResetBattleBuffs();
            _player.stats.matchThreshold = 4;
            var relic = new Relic_TemperedEdge();
            relic.OnAcquire(_player.stats);
            float hp = _monster.CurrentHp;

            IEnumerator ResolvePlacement()
            {
                bool done = false;
                IEnumerator Resolve()
                {
                    yield return _grid.ProcessTurn();
                    done = true;
                }

                _grid.StartCoroutine(Resolve());
                float deadline = Time.realtimeSinceStartup + 5f;
                while (!done && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(done, Is.True, "placement and attack must complete");
            }

            for (int x = 0; x < 4; x++) PutColoredCell(x, 0, BlockColors.Charge);
            yield return ResolvePlacement();
            Assert.That(_player.stats.chargeStacks, Is.EqualTo(4));
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp));

            for (int x = 0; x < _grid.data.width; x++)
                PutColoredCell(x, 0, x == 0 ? BlockColors.Charge : x % 2 == 0 ? 4 : 2);
            yield return ResolvePlacement();
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp - 40).Within(0.01f));
            Assert.That(_player.stats.chargeStacks, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AlchemistAndRelicsReactToMixedEffectsInTheSameLine()
        {
            PrepareTrialTestBoard();
            _player.stats.character = PlayerCharacter.Alchemist;
            _player.stats.ResetBattleBuffs();
            new Relic_Still().OnAcquire(_player.stats);
            new Relic_FilterFlask().OnAcquire(_player.stats);
            for (int x = 0; x < _grid.data.width; x++)
                PutColoredCell(x, 0, x % 3 + 2);

            yield return _grid.ProcessTurn();
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Poison).Amount, Is.EqualTo(12));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.EqualTo(20));
            Assert.That(_player.stats.shieldStacks, Is.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator ChargeRelicsUseResolvedBombsAndSpentShield()
        {
            PrepareTrialTestBoard();
            _player.stats.ResetBattleBuffs();
            new Relic_BlastCell().OnAcquire(_player.stats);
            new Relic_GuardCoil().OnAcquire(_player.stats);
            PutColoredCell(3, 0, 5);
            yield return _grid.ProcessTurn();
            Assert.That(_player.stats.chargeStacks, Is.EqualTo(2));

            _player.stats.shieldStacks = Tuning.ShieldPerDelay;
            yield return GameManager.Instance.battleManager.PlayShieldDelay(Tuning.ShieldPerDelay);
            Assert.That(_player.stats.chargeStacks, Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator CharacterMenuStartsSelectedDeck()
        {
            const string saveKey = "BlockAdventure_Save";
            string previousSave = PlayerPrefs.GetString(saveKey, null);
            try
            {
                yield return SceneManager.LoadSceneAsync("TitleScene");
                yield return null;
                var canvas = GameObject.Find("TitleCanvas");
                var newGame = canvas.transform.Find("NewGame").GetComponent<UnityEngine.UI.Button>();
                newGame.onClick.Invoke();
                var selector = canvas.transform.Find("CharacterSelect");
                Assert.That(selector.Find("Character_Smith/Select"), Is.Not.Null);
                Assert.That(selector.Find("Character_Alchemist/Select"), Is.Not.Null);
                selector.Find("Back").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                yield return null;
                Assert.That(canvas.transform.Find("CharacterSelect"), Is.Null);

                newGame.onClick.Invoke();
                var selection = canvas.transform.Find("CharacterSelect");
                var smith = selection.Find("Character_Smith/Select");
                smith.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.That(selection.gameObject.activeInHierarchy, Is.True, "character selection covers the title until the map loads");
                Assert.That(selection.GetComponent<CanvasGroup>().interactable, Is.False);
                var alchemist = selection.Find("Character_Alchemist/Select");
                alchemist.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                float deadline = Time.realtimeSinceStartup + 5f;
                while (SceneManager.GetActiveScene().name != "MapScene" && Time.realtimeSinceStartup < deadline)
                    yield return null;
                yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("MapScene"));
                Assert.That(Run.stats.character, Is.EqualTo(PlayerCharacter.Smith));
                var firstNode = GameObject.Find("Node_0");
                Assert.That(firstNode.GetComponent<UnityEngine.UI.Button>().interactable, Is.True);
                Assert.That(firstNode.transform.Find("Label").GetComponent<UnityEngine.UI.Text>().text, Is.EqualTo("전투"));
                Assert.That(firstNode.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>().sprite,
                    Is.EqualTo(Resources.Load<Sprite>("MapNodes/Battle")));
                Assert.That(Run.deck.Count(entry => entry.colorID == BlockColors.Charge), Is.EqualTo(2));
                Assert.That(SaveSystem.Load(), Is.True);
                Assert.That(Run.stats.character, Is.EqualTo(PlayerCharacter.Smith));
            }
            finally
            {
                if (previousSave == null) PlayerPrefs.DeleteKey(saveKey);
                else PlayerPrefs.SetString(saveKey, previousSave);
                PlayerPrefs.Save();
            }
        }
    }
}
