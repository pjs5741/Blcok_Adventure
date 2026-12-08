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
        public IEnumerator SlimeKeepsTheSuctionVisibleUntilTheBlocksReachItsMouth()
        {
            PrepareTrialTestBoard();
            _monster.SetProfile(MonsterRegistry.GetBestiaryProfiles().First(profile => profile.codexId == "slime"));
            _monster.Init();
            _camera.aspect = 1.6f;
            Object.FindFirstObjectByType<Background>().ResizeAndReposition();
            yield return null;

            var target = _grid.spawner.SpawnStaticBlock(0, 0, 1, Color.white).transform;
            target.SetParent(_grid.transform, true);
            _grid.data.gridArray[0, 0] = target;
            _monster.ForceNextIntent(MonsterIntent.Devour);
            PutColoredCell(10, 0, 4);
            var animator = _monster.GetComponent<Animator>();
            bool finished = false;
            IEnumerator Attack()
            {
                yield return _monster.AttackCoroutine();
                finished = true;
            }
            _monster.StartCoroutine(Attack());

            float deadline = Time.realtimeSinceStartup + 6f;
            int flightFrames = 0;
            bool outOfView = false;
            bool returnedToIdleDuringFlight = false;
            while (!finished && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (target == null || _grid.data.gridArray[0, 0] != null) continue;
                flightFrames++;
                var viewport = _camera.WorldToViewportPoint(target.position);
                outOfView |= viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1;
                returnedToIdleDuringFlight |= !animator.GetCurrentAnimatorStateInfo(0).IsName("Cast_Attack");
            }

            Assert.That(finished, Is.True);
            Assert.That(flightFrames, Is.GreaterThan(2));
            Assert.That(outOfView || returnedToIdleDuringFlight, Is.False,
                $"block left the camera: {outOfView}; cast ended before the block arrived: {returnedToIdleDuringFlight}");
            Assert.That(target == null, Is.True);
            Assert.That(_grid.data.gridArray[10, 0] != null, Is.True);
            Assert.That(_monster.CurrentDevourRadius, Is.GreaterThan(Tuning.DevourRadius));
        }
    }
}
