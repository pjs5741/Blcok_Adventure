using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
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

            Run.ownedRelics.Add(new Relic_Hold());
            var spawner = new GameObject("PocketTestSpawner").AddComponent<BlockSpawner>();
            spawner.myGrid = _grid;
            var cutter = Resources.Load<GameObject>($"Block/{BlockColors.LineCutterShape}");
            spawner.AddBlockToPool(cutter, BlockColors.LineCutter);
            Assert.That(spawner.GetDeckAll().Any(entry => BlockColors.IsConsumable(entry.color)), Is.False);

            spawner.SpawnBlock();
            var original = spawner.ActiveBlock;
            string originalShape = original.name;
            int originalColor = original.GetChild(0).GetComponent<BlockColor>().colorID;
            spawner.UsePocket();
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
            yield return null;
            PrepareTrialTestBoard();

            spawner.SpawnBlock();
            Assert.That(spawner.ActiveBlock.name, Is.EqualTo(originalShape));
            Assert.That(spawner.ActiveBlock.GetChild(0).GetComponent<BlockColor>().colorID, Is.EqualTo(originalColor));
            spawner.HoldCurrent();
            var heldSwap = spawner.ActiveBlock;
            spawner.UsePocket();
            Assert.That(spawner.ActiveBlock.GetInstanceID(), Is.EqualTo(heldSwap.GetInstanceID()));
            Assert.That(Run.pocket.Count, Is.EqualTo(1));
        }
    }
}
