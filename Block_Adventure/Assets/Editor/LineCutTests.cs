using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator LineCutterClearsFourPreviewedPerpendicularLines()
        {
            var prefab = Resources.Load<GameObject>($"Block/{BlockColors.LineCutterShape}");

            IEnumerator CompletePlacement()
            {
                bool resolved = false;
                IEnumerator Resolve()
                {
                    yield return _grid.ProcessTurn();
                    resolved = true;
                }
                _grid.StartCoroutine(Resolve());
                float deadline = Time.realtimeSinceStartup + 8f;
                while (!resolved && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(resolved, Is.True);
            }

            foreach (bool horizontal in new[] { true, false })
            {
                PrepareTrialTestBoard();
                float monsterHp = _monster.CurrentHp;
                var piece = Object.Instantiate(prefab, new Vector3(4, 5, 0),
                    Quaternion.Euler(0, 0, horizontal ? 0 : 90), _grid.transform).transform;
                foreach (Transform cell in piece)
                {
                    var color = cell.GetComponent<BlockColor>() ?? cell.gameObject.AddComponent<BlockColor>();
                    color.SetColorInfo(BlockColors.LineCutter, BlockColors.Get(BlockColors.LineCutter));
                }

                var lands = piece.Cast<Transform>().Select(cell => Vector2Int.RoundToInt(cell.position)).ToArray();
                var lanes = lands.Select(cell => horizontal ? cell.x : cell.y).OrderBy(lane => lane).ToArray();
                Assert.That(lanes.Distinct().Count(), Is.EqualTo(4));
                var targets = new Transform[lanes.Length];
                for (int i = 0; i < lanes.Length; i++)
                {
                    int x = horizontal ? lanes[i] : 0;
                    int y = horizontal ? 0 : lanes[i];
                    PutColoredCell(x, y, BlockColors.Gray);
                    targets[i] = _grid.data.gridArray[x, y];
                }

                var outside = new[] { lanes[0] - 1, lanes[lanes.Length - 1] + 1 };
                var neighbors = outside.Select(lane =>
                {
                    int x = horizontal ? lane : 0;
                    int y = horizontal ? 0 : lane;
                    PutColoredCell(x, y, BlockColors.Gray);
                    return _grid.data.gridArray[x, y];
                }).ToArray();

                _grid.ShowMatchPreview(piece);
                var beams = _grid.GetComponentsInChildren<SpriteRenderer>()
                    .Where(beam => beam.name.StartsWith("LineCutPreview_")).ToArray();
                Assert.That(beams.Select(beam => horizontal ? beam.transform.position.x : beam.transform.position.y),
                    Is.EqualTo(lanes.Select(lane => (float)lane)));
                Assert.That(beams.All(beam => (beam.transform.localScale.y > beam.transform.localScale.x) == horizontal), Is.True);
                _grid.AddToGrid(piece);
                _grid.ClearMatchPreview(piece);
                yield return CompletePlacement();
                Assert.That(targets.All(target => target == null), Is.True);
                Assert.That(neighbors.All(neighbor => neighbor != null), Is.True);
                Assert.That(_grid.data.gridArray.Cast<Transform>().Count(cell => cell != null), Is.EqualTo(2));
                Assert.That(_monster.CurrentHp, Is.EqualTo(monsterHp));
                Assert.That(beams.All(beam => !beam.gameObject.activeSelf), Is.True);
            }

            PrepareTrialTestBoard();
            var cutter = Object.Instantiate(prefab, new Vector3(4, 6, 0),
                Quaternion.Euler(0, 0, 90), _grid.transform).transform;
            foreach (Transform cell in cutter)
            {
                var color = cell.GetComponent<BlockColor>() ?? cell.gameObject.AddComponent<BlockColor>();
                color.SetColorInfo(BlockColors.LineCutter, BlockColors.Get(BlockColors.LineCutter));
            }
            var cutterCells = cutter.Cast<Transform>().ToArray();
            _grid.AddToGrid(cutter);
            // Old snapshots can still contain bombs. Their gravity runs before the cut.
            PutColoredCell(2, 0, BlockColors.Bomb);
            yield return CompletePlacement();
            Assert.That(cutterCells.All(cell => cell == null), Is.True);
        }
    }
}
