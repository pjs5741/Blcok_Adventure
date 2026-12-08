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
        public IEnumerator LineCutterClearsThePreviewedPerpendicularLine()
        {
            var prefab = Resources.Load<GameObject>($"Block/{BlockColors.LineCutterShape}");
            foreach (bool horizontal in new[] { true, false })
            {
                PrepareTrialTestBoard();
                int targetX = horizontal ? 4 : 0;
                int targetY = horizontal ? 0 : 5;
                PutColoredCell(targetX, targetY, BlockColors.Gray);
                PutColoredCell(0, 1, BlockColors.Gray);
                var target = _grid.data.gridArray[targetX, targetY];
                var neighbor = _grid.data.gridArray[0, 1];
                float monsterHp = _monster.CurrentHp;
                var piece = Object.Instantiate(prefab, new Vector3(4, 5, 0),
                    Quaternion.Euler(0, 0, horizontal ? 0 : 90), _grid.transform).transform;
                foreach (Transform cell in piece)
                {
                    var color = cell.GetComponent<BlockColor>() ?? cell.gameObject.AddComponent<BlockColor>();
                    color.SetColorInfo(BlockColors.LineCutter, BlockColors.Get(BlockColors.LineCutter));
                }

                _grid.ShowMatchPreview(piece);
                var beam = _grid.transform.Find("LineCutPreview");
                Assert.That(beam.gameObject.activeSelf, Is.True);
                Assert.That(horizontal ? beam.position.x : beam.position.y, Is.EqualTo(horizontal ? 4 : 5));
                Assert.That(beam.localScale.y > beam.localScale.x, Is.EqualTo(horizontal));
                _grid.AddToGrid(piece);
                _grid.ClearMatchPreview(piece);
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
                Assert.That(target == null, Is.True);
                Assert.That(neighbor != null, Is.True);
                Assert.That(_grid.data.gridArray.Cast<Transform>().Count(cell => cell != null), Is.EqualTo(1));
                Assert.That(_monster.CurrentHp, Is.EqualTo(monsterHp));
                Assert.That(beam.gameObject.activeSelf, Is.False);
            }
        }
    }
}
