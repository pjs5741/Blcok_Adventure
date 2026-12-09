using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator ConsumableRewardIsASeparateOptionalClaimForEveryMonsterType()
        {
            PrepareTrialTestBoard();
            Run.StartNew(PlayerCharacter.Alchemist);
            var reward = Object.FindFirstObjectByType<RewardManager>(FindObjectsInactive.Include);
            var manager = GameManager.Instance;
            manager.spawner = new GameObject("RewardTestSpawner").AddComponent<BlockSpawner>();
            manager.spawner.myGrid = _grid;
            reward.gameObject.SetActive(true);
            var consumables = reward.rewardSelectPanel.transform.Find("ConsumableReward").GetComponent<Button>();
            var cardColor = typeof(RewardCard).GetField("_colorID", BindingFlags.Instance | BindingFlags.NonPublic);
            var previousRandom = Random.state;

            try
            {
                foreach (var type in new[] { NodeType.Battle, NodeType.Elite, NodeType.Boss })
                {
                    _monster.SetProfile(MonsterRegistry.GetForNode(type, 1));
                    foreach (bool succeeds in new[] { false, true })
                    {
                        int seed = 0;
                        Random.InitState(seed);
                        while ((Random.value < Tuning.ConsumableRewardChance) != succeeds)
                            Random.InitState(++seed);
                        Random.InitState(seed);

                        var flow = reward.ShowReward(_monster);
                        Assert.That(flow.MoveNext(), Is.True);
                        Assert.That(consumables.gameObject.activeInHierarchy, Is.EqualTo(succeeds));
                        reward.ClickBlockButton();
                        Assert.That(reward.rewardCards.All(card =>
                            !BlockColors.IsConsumable((int)cardColor.GetValue(card))), Is.True);

                        var back = reward.cardSelectPanel.transform.Find("BackToRewards").GetComponent<Button>();
                        back.onClick.Invoke();
                        if (succeeds)
                        {
                            int priorCount = Run.pocket.Count;
                            consumables.onClick.Invoke();
                            Assert.That(reward.rewardCards.Where(card => card.gameObject.activeSelf)
                                .Select(card => (int)cardColor.GetValue(card)),
                                Is.EqualTo(new[] { BlockColors.Bomb, BlockColors.LineCutter }));
                            back.onClick.Invoke();
                            Assert.That(consumables.gameObject.activeInHierarchy, Is.True);
                            consumables.onClick.Invoke();
                            reward.rewardCards[1].GetComponent<Button>().onClick.Invoke();
                            Assert.That(Run.pocket.Count, Is.EqualTo(priorCount + 1));
                            Assert.That(Run.pocket.Last().colorID, Is.EqualTo(BlockColors.LineCutter));
                            Assert.That(reward.blockCardButton.gameObject.activeInHierarchy, Is.True);
                            Assert.That(consumables.gameObject.activeInHierarchy, Is.False);
                        }
                        reward.ClickSkipButton();
                        Assert.That(flow.MoveNext(), Is.False);
                    }
                }
            }
            finally
            {
                Random.state = previousRandom;
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator PocketAndHoldShareOneSwapAndPocketConsumesOnLock()
        {
            PrepareTrialTestBoard();
            Run.StartNew();
            var legacyDeck = Run.deck;
            legacyDeck.Add(new DeckEntry("Block_Z", 5));
            Run.RestoreBlocks(legacyDeck, null);
            Assert.That(Run.pocket.Select(entry => entry.colorID), Is.EqualTo(new[] { 5 }));
            Assert.That(Run.deck.Any(entry => BlockColors.IsConsumable(entry.colorID)), Is.False);

            var spawner = new GameObject("PocketTestSpawner").AddComponent<BlockSpawner>();
            spawner.myGrid = _grid;
            var cutter = Resources.Load<GameObject>($"Block/{BlockColors.LineCutterShape}");
            spawner.AddBlockToPool(cutter, BlockColors.LineCutter);
            Assert.That(spawner.GetDeckAll().Any(entry => BlockColors.IsConsumable(entry.color)), Is.False);

            spawner.SpawnBlock();
            var original = spawner.ActiveBlock;
            string originalShape = original.name;
            int originalColor = original.GetChild(0).GetComponent<BlockColor>().colorID;
            var hold = spawner.transform.Find("HoldSlot/Contents");
            var pocket = spawner.transform.Find("PocketSlot/Contents");
            Assert.That(hold.Find("Header/Label").GetComponent<Text>().text, Is.EqualTo("홀드"));
            Assert.That(pocket.Find("Header/Label").GetComponent<Text>().text, Is.EqualTo("아이템 주머니"));
            Assert.That(hold.Find("Header/Keycap").GetComponent<Image>().sprite.name, Is.EqualTo("C Keycap"));
            Assert.That(pocket.Find("Header/Keycap").GetComponent<Image>().sprite.name, Is.EqualTo("V Keycap"));
            Assert.That(hold.Find("Action").GetComponent<Text>().text, Is.EqualTo("유물 필요"));
            Assert.That(hold.Find("Padlock").gameObject.activeSelf, Is.True);
            Assert.That(hold.Find("Block").gameObject.activeSelf, Is.False);
            Assert.That(pocket.Find("Block").GetComponentsInChildren<Image>().Any(cell => cell.color == BlockColors.Get(5)), Is.True);
            Assert.That(pocket.Find("State").GetComponent<Text>().text, Is.EqualTo("×2"));

            spawner.HoldCurrent();
            Assert.That(spawner.ActiveBlock, Is.SameAs(original));
            Run.ownedRelics.Add(new Relic_Hold());
            spawner.RefreshSwapSlots();
            Assert.That(hold.Find("Padlock").gameObject.activeSelf, Is.False);
            Assert.That(hold.Find("Header/Label").GetComponent<Text>().text, Is.EqualTo("홀드"));
            Assert.That(hold.Find("Action").GetComponent<Text>().text, Is.EqualTo("보관·교체"));
            Assert.That(pocket.Find("Action").GetComponent<Text>().text, Is.EqualTo("놓으면 소모"));
            Assert.That(hold.Find("Block").gameObject.activeSelf, Is.True);
            spawner.UsePocket();
            Assert.That(pocket.Find("State").GetComponent<Text>().text, Is.EqualTo("꺼냄"));
            var equippedBomb = spawner.ActiveBlock;
            Assert.That(equippedBomb.GetInstanceID(), Is.Not.EqualTo(original.GetInstanceID()));
            Assert.That(equippedBomb.GetChild(0).GetComponent<BlockColor>().colorID, Is.EqualTo(5));
            spawner.HoldCurrent();
            spawner.UsePocket();
            Assert.That(spawner.ActiveBlock.GetInstanceID(), Is.EqualTo(equippedBomb.GetInstanceID()));
            Assert.That(Run.pocket.Count, Is.EqualTo(2));

            var lockMethod = typeof(BlockMovement).GetMethod("LockBlock", BindingFlags.NonPublic | BindingFlags.Instance);
            lockMethod.Invoke(equippedBomb.GetComponent<BlockMovement>(), null);
            lockMethod.Invoke(equippedBomb.GetComponent<BlockMovement>(), null);
            Assert.That(Run.pocket.Select(entry => entry.colorID), Is.EqualTo(new[] { BlockColors.LineCutter }));
            Assert.That(pocket.Find("State").GetComponent<Text>().text, Is.EqualTo("×1"));
            Assert.That(pocket.Find("Block").GetComponentsInChildren<Image>().Any(cell => cell.color == BlockColors.Get(BlockColors.LineCutter)), Is.True);
            yield return null;
            PrepareTrialTestBoard();

            spawner.SpawnBlock();
            Assert.That(spawner.ActiveBlock.name, Is.EqualTo(originalShape));
            Assert.That(spawner.ActiveBlock.GetChild(0).GetComponent<BlockColor>().colorID, Is.EqualTo(originalColor));
            spawner.HoldCurrent();
            Assert.That(hold.Find("Block").GetComponentsInChildren<Image>().Any(cell => cell.color == BlockColors.Get(originalColor)), Is.True);
            var heldSwap = spawner.ActiveBlock;
            spawner.UsePocket();
            Assert.That(spawner.ActiveBlock.GetInstanceID(), Is.EqualTo(heldSwap.GetInstanceID()));
            Assert.That(Run.pocket.Count, Is.EqualTo(1));
        }
    }
}
