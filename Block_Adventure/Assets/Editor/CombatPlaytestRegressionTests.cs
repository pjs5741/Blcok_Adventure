using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator MonsterTurnAppliesPoisonBeforeCleanseAndBurnAfterTheAction()
        {
            PrepareTrialTestBoard();
            _monster.SetProfile(MonsterRegistry.GetBestiaryProfiles().Single(profile => profile.codexId == "golem"));
            _monster.Init();
            Run.stats.shieldStacks = 0;
            var manager = GameManager.Instance;
            var monsterTurn = typeof(GameManager).GetMethod("MonsterTurnPhase", BindingFlags.Instance | BindingFlags.NonPublic);
            _monster.ForceNextIntent(MonsterIntent.SelfCleanse);
            _monster.SetAttackCountdown(1);
            _monster.ApplyPoison(6);
            _monster.ApplyBurn(12);
            float hp = _monster.CurrentHp;

            bool done = false;
            IEnumerator PlayTurn()
            {
                yield return (IEnumerator)monsterTurn.Invoke(manager, null);
                done = true;
            }
            _monster.StartCoroutine(PlayTurn());
            float deadline = Time.realtimeSinceStartup + 6f;
            while (!done && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done, Is.True);
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp - 6));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.Zero);

            done = false;
            _monster.SetAttackCountdown(2);
            _monster.ApplyPoison(6);
            _monster.ApplyBurn(12);
            hp = _monster.CurrentHp;
            _monster.StartCoroutine(PlayTurn());
            deadline = Time.realtimeSinceStartup + 6f;
            while (!done && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done, Is.True);
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp - 18));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Poison).Amount, Is.EqualTo(5));
            Assert.That(_monster.PrepareStatusDamage(DamageKind.Burn).Amount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PivotTrialCountsPlacementLinesAndAwardsTwoStaggerTurns()
        {
            PrepareTrialTestBoard();
            bool completed = false, sawRowsBeforePivot = false, sawRowsFallAfterPivot = false;
            IEnumerator StartTrial()
            {
                yield return _monster.StartPivotTrial(_grid);
                completed = true;
            }

            _grid.StartCoroutine(StartTrial());
            float deadline = Time.realtimeSinceStartup + 8f;
            while (!completed && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (!_grid.IsBusy) continue;

                var trialBlocks = _grid.GetComponentsInChildren<BlockColor>()
                    .Where(block => block.name == "PivotTrialBlock").ToArray();
                if (trialBlocks.Length == 0) continue;

                Assert.That(_monster.PivotTrialTurns, Is.Zero, "turns start only after the pour");
                if (!_grid.IsPivoted && trialBlocks.All(block => block.transform.parent == _grid.transform))
                {
                    Assert.That(trialBlocks.Length, Is.EqualTo(42));
                    Assert.That(trialBlocks.All(block => block.transform.position.x >= _grid.data.width), Is.True);
                    Assert.That(trialBlocks.Select(block => Mathf.FloorToInt(block.transform.position.x)).Distinct().Count(),
                        Is.EqualTo(2));
                    sawRowsBeforePivot = true;
                }
                if (_grid.IsPivoted)
                {
                    Assert.That(sawRowsBeforePivot, Is.True);
                    sawRowsFallAfterPivot |= trialBlocks.Any(block => block.transform.position.y < _grid.data.height - 0.5f);
                }
            }

            Assert.That(completed && sawRowsBeforePivot && sawRowsFallAfterPivot, Is.True);
            Assert.That(_grid.IsPivoted, Is.True);
            Assert.That(_monster.PivotTrialTurns, Is.EqualTo(5));
            AssertCellsMatchData();
            var columns = Enumerable.Range(0, _grid.data.width);
            int lowerGap = columns.Single(x => _grid.data.gridArray[x, 0] == null);
            int upperGap = columns.Single(x => _grid.data.gridArray[x, 1] == null);
            Assert.That(Mathf.Abs(upperGap - lowerGap), Is.GreaterThanOrEqualTo(4));
            PutColoredCell(upperGap, 1, 1);
            yield return _grid.ProcessTurn();
            Assert.That(_monster.PivotTrialLines, Is.EqualTo(1));
            yield return _monster.EndPivotTrialTurn(_grid);

            PutColoredCell(lowerGap, 0, 1);
            yield return _grid.ProcessTurn();
            Assert.That(_monster.PivotTrialLines, Is.EqualTo(2));
            yield return _monster.EndPivotTrialTurn(_grid);
            Assert.That(_grid.IsPivoted, Is.False);
            Assert.That(_monster.StaggerTurns, Is.EqualTo(2));
            Assert.That(_monster.IsEnraged, Is.False);
            float hp = _monster.CurrentHp;
            _monster.TakeDamage(40f);
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp - 60f));
            Assert.That(_monster.AdvanceTurnAndCheckAttack(), Is.False);
            Assert.That(_monster.AdvanceTurnAndCheckAttack(), Is.False);
        }

        [UnityTest]
        public IEnumerator FailedPivotTrialStartsRageAfterReturningUpright()
        {
            PrepareTrialTestBoard();
            var manager = GameManager.Instance;
            var turn = typeof(GameManager).GetMethod("MonsterTurnPhase", BindingFlags.Instance | BindingFlags.NonPublic);
            IEnumerator PlayMonsterTurn()
            {
                bool done = false;
                IEnumerator RunTurn()
                {
                    yield return (IEnumerator)turn.Invoke(manager, null);
                    done = true;
                }

                _grid.StartCoroutine(RunTurn());
                float deadline = Time.realtimeSinceStartup + 8f;
                while (!done && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(done, Is.True, "monster turn finished");
            }

            Run.stats.shieldStacks = 0;
            Assert.That(_monster.CurrentIntent, Is.EqualTo(MonsterIntent.Pivot));
            yield return PlayMonsterTurn();
            Assert.That(_monster.PivotTrialTurns, Is.EqualTo(5));

            for (int remaining = 4; remaining > 0; remaining--)
            {
                yield return PlayMonsterTurn();
                Assert.That(_monster.PivotTrialTurns, Is.EqualTo(remaining));
                Assert.That(_grid.IsPivoted, Is.True);
                Assert.That(_monster.IsEnraged, Is.False);
            }

            yield return PlayMonsterTurn();
            Assert.That(_grid.IsPivoted, Is.False);
            Assert.That(_monster.PivotTrialTurns, Is.Zero);
            Assert.That(_monster.IsEnraged, Is.True);
            Assert.That(_monster.CurrentIntent, Is.EqualTo(MonsterIntent.RowAttack));
            Assert.That(_grid.data.gridArray.Cast<Transform>().All(cell => cell == null), Is.True);
        }

        [UnityTest]
        public IEnumerator KillingBossOnSideRestoresBoardBeforeTheNextEncounter()
        {
            PrepareTrialTestBoard();
            PutColoredCell(1, 0, 99);
            PutColoredCell(3, 0, 1);
            yield return _monster.StartPivotTrial(_grid);
            Assert.That(_grid.IsPivoted, Is.True);
            _monster.EnsureDead();
            Assert.That(_monster.PivotTrialTurns, Is.Zero);

            yield return _grid.RestorePivot();
            Assert.That(_grid.IsPivoted, Is.False);
            _grid.SaveSnapshot();
            var snapshot = Run.gridSnapshot;
            Assert.That(snapshot.GetLength(0), Is.EqualTo(11));
            Assert.That(snapshot.GetLength(1), Is.EqualTo(21));
            CollectionAssert.AreEquivalent(new[] { 1, 99 }, snapshot.Cast<int>().Where(id => id != 0));
            foreach (Transform cell in _grid.data.gridArray)
                if (cell != null) Object.Destroy(cell.gameObject);

            _grid.data = new GridData(11, 21);
            _monster.SetProfile(MonsterRegistry.GetMirrorGuardian());
            _grid.LoadSnapshot();
            for (int x = 0; x < 11; x++)
                for (int y = 0; y < 21; y++)
                    Assert.That(_grid.data.gridArray[x, y]?.GetComponent<BlockColor>().colorID ?? 0,
                        Is.EqualTo(snapshot[x, y]), $"loaded cell ({x}, {y})");
        }

        [Test]
        public void LegacySidewaysSavePreservesGarbageHolesAndPositions()
        {
            var sideways = new int[21, 11];
            sideways[20, 1] = 99;
            sideways[20, 3] = 99;
            sideways[17, 1] = 4;
            var upright = BlockGrid.UprightSnapshot(sideways);
            Assert.That(upright[1, 0], Is.EqualTo(99));
            Assert.That(upright[2, 0], Is.Zero);
            Assert.That(upright[3, 0], Is.EqualTo(99));
            Assert.That(upright[1, 3], Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator DevourMarksEmptyBoardAndShieldMatchDoesNotSwing()
        {
            PrepareTrialTestBoard();
            _monster.ForceNextIntent(MonsterIntent.Devour);
            var marks = _grid.GetComponentsInChildren<TelegraphMark>();
            Assert.That(marks.Length, Is.GreaterThan(0));
            Assert.That(marks.Any(mark => (Vector2)mark.transform.position == new Vector2(5, 0)), Is.True);

            float hp = _monster.CurrentHp;
            int shield = Run.stats.shieldStacks;
            _player.stats.matchThreshold = 4;
            for (int x = 3; x < 7; x++) PutColoredCell(x, 0, 4);
            bool completed = false, swung = false;
            IEnumerator ResolveShieldMatch()
            {
                yield return _grid.ProcessTurn();
                completed = true;
            }
            _grid.StartCoroutine(ResolveShieldMatch());
            float deadline = Time.realtimeSinceStartup + 4f;
            while (!completed && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                var state = _player.animator.GetCurrentAnimatorStateInfo(0);
                swung |= state.IsName("Player_BasicAttack") || state.IsName("Player_HeavyAttack");
            }
            Assert.That(completed, Is.True);
            Assert.That(swung, Is.False);
            Assert.That(_monster.CurrentHp, Is.EqualTo(hp));
            Assert.That(Run.stats.shieldStacks, Is.EqualTo(shield + 4));
        }

        [UnityTest]
        public IEnumerator ATimeBombLeavesGarbageHolesAndDoesNotCompleteAGrayRow()
        {
            PrepareTrialTestBoard();
            for (int x = 1; x < _grid.data.width; x++) PutColoredCell(x, 0, 99);
            for (int x = 0; x < _grid.data.width; x++) PutColoredCell(x, 1, 99);

            _grid.ApplyTimeBomb(3);
            var bomb = _grid.GetComponentInChildren<TimeBombBlock>();
            Assert.That((int)bomb.transform.position.y, Is.EqualTo(2));
            Assert.That(_grid.data.gridArray[0, 0], Is.Null);

            _grid.data.gridArray[(int)bomb.transform.position.x, 2] = null;
            bomb.transform.position = Vector3.zero;
            _grid.data.gridArray[0, 0] = bomb.transform;
            yield return _grid.ProcessTurn();
            Assert.That(_grid.data.gridArray[0, 0], Is.EqualTo(bomb.transform));
            Assert.That(bomb.turnsLeft, Is.EqualTo(3));
            _grid.TickBlockEffects(pauseBombs: true);
            Assert.That(bomb.turnsLeft, Is.EqualTo(3));
            _grid.TickBlockEffects();
            Assert.That(bomb.turnsLeft, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ReturnRotationLeavesTimeBombForTheNextPlacement()
        {
            PrepareTrialTestBoard();
            Assert.That(_grid.BeginPivot(), Is.True);
            yield return WaitForPivot();

            int right = _grid.data.width - 1;
            for (int y = 0; y < _grid.data.height; y++)
                PutColoredCell(right, y, y == 5 ? BlockGrid.TimeBombID : y == 4 ? 1 : 99);
            var bomb = _grid.data.gridArray[right, 5].gameObject.AddComponent<TimeBombBlock>();
            bomb.Init(3);

            yield return _grid.RestorePivot();
            Assert.That(_grid.data.gridArray[5, 0], Is.EqualTo(bomb.transform));
            yield return _grid.ProcessTurn();
            Assert.That(_grid.data.gridArray[5, 0], Is.Null);
        }

        [UnityTest]
        public IEnumerator RestDropsOnlyRowsAboveTheClearedRow()
        {
            Run.gridSnapshot = new int[11, 21];
            var snapshot = Run.gridSnapshot;
            snapshot[5, 0] = 99;
            snapshot[0, 1] = 1;
            snapshot[2, 2] = 4;
            snapshot[4, 4] = 3;
            yield return SceneManager.LoadSceneAsync("RestScene");
            yield return null;

            var rest = Object.FindFirstObjectByType<RestManager>();
            var clear = typeof(RestManager).GetMethod("ClearRow", BindingFlags.Instance | BindingFlags.NonPublic);
            clear.Invoke(rest, new object[] { 1 });
            Assert.That(snapshot[5, 0], Is.EqualTo(99));
            Assert.That(snapshot[0, 1], Is.Zero);
            Assert.That(snapshot[2, 1], Is.EqualTo(4));
            Assert.That(snapshot[4, 2], Is.Zero);
            Assert.That(snapshot[4, 3], Is.EqualTo(3));
            Assert.That(snapshot[4, 4], Is.Zero);
        }

        [UnityTest]
        public IEnumerator FreezeLastsTwoPlacementsBeforeColorMatchCanUseTheBlock()
        {
            PrepareTrialTestBoard();
            PutColoredCell(3, 0, 4);
            var block = _grid.data.gridArray[3, 0].GetComponent<BlockColor>();
            var renderer = block.GetComponent<SpriteRenderer>();
            Color originalColor = renderer.color;
            _grid.ApplyFreeze(1, 2);
            Assert.That(block.IsFrozen, Is.True);
            var ice = block.transform.Find("FrostOverlay").GetComponent<SpriteRenderer>();
            Assert.That(ice.sprite.name, Is.EqualTo("FrostOverlay"));
            Assert.That(ice.sortingOrder, Is.GreaterThan(renderer.sortingOrder));
            yield return null;
            Assert.That(renderer.color, Is.EqualTo(originalColor));
            _grid.TickBlockEffects();
            Assert.That(block.frozenTurns, Is.EqualTo(1));
            _grid.TickBlockEffects();
            Assert.That(block.IsFrozen, Is.False);
            yield return null;
            Assert.That(block.transform.Find("FrostOverlay"), Is.Null);
        }

        void PrepareTrialTestBoard()
        {
            foreach (Transform cell in _grid.data.gridArray)
                if (cell != null) Object.Destroy(cell.gameObject);
            _grid.data = new GridData(11, 21);
            _grid.spawner = Object.FindFirstObjectByType<BlockSpawner>(FindObjectsInactive.Include);
            _player.stats.matchThreshold = 15;
        }
    }
}
