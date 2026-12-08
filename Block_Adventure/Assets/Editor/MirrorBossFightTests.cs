using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator MirrorBossBreaksOnRealRowsAndSkipsTwoAttacks()
        {
            var solo = MapState.GenerateRandom(123, includeMirrorGuardian: true);
            var boss = solo.nodes.Find(node => node.type == NodeType.Boss);
            var rest = solo.GetNode(boss.nextNodeIds[0]);
            var finalBoss = solo.GetNode(rest.nextNodeIds[0]);
            Assert.That(rest.type, Is.EqualTo(NodeType.Rest));
            Assert.That(finalBoss.mirrorGuardian && finalBoss.nextNodeIds.Count == 0, Is.True);
            Assert.That(MapState.GenerateRandom(123).nodes.Count, Is.EqualTo(solo.nodes.Count - 2));

            _monster.SetProfile(MonsterRegistry.GetMirrorGuardian());
            _monster.Init();
            var battle = GameManager.Instance.battleManager;
            battle.currentMonster = _monster;
            _player.stats.matchThreshold = 99;
            PreparePreviewRows(1);
            var left = _grid.data.gridArray[0, 0];
            var right = _grid.data.gridArray[10, 0];
            var realRightRenderer = right.GetComponent<SpriteRenderer>();
            var visual = Object.FindFirstObjectByType<MirrorBossVisual>();
            var bodyHalf = visual.transform.GetChild(0).GetComponent<SpriteRenderer>();
            var previousTarget = _camera.targetTexture;
            float previousAspect = _camera.aspect;
            float previousCapture = Time.captureDeltaTime;
            string folder = System.Environment.GetEnvironmentVariable("BLOCK_MIRROR_FIGHT_VIDEO_DIR");
            bool recording = !string.IsNullOrEmpty(folder);
            RenderTexture target = null;
            Texture2D pixels = null;
            GameObject overlay = null;
            Text caption = null;
            int frame = 0;

            if (recording)
            {
                Directory.CreateDirectory(folder);
                target = new RenderTexture(1280, 800, 24);
                pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                _camera.targetTexture = target;
                _camera.aspect = 1.6f;
                Time.captureDeltaTime = 1f / 24f;
                Object.FindFirstObjectByType<Background>().ResizeAndReposition();
                overlay = new GameObject("Mirror Fight Capture", typeof(Canvas));
                var canvas = overlay.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _camera;
                canvas.planeDistance = 1f;
                canvas.sortingOrder = 30000;
                caption = UIBuilder.Text(canvas.transform, "Caption", "", 29, Color.white, TextAnchor.MiddleCenter);
                caption.font = UIFont.Bold;
                caption.gameObject.AddComponent<Outline>().effectColor = Color.black;
                UIBuilder.SetAnchors(caption.rectTransform, new Vector2(0.02f, 0.89f), new Vector2(0.98f, 0.97f));
            }

            IEnumerator Observe(int frames, string title)
            {
                if (!recording) yield break;
                caption.text = title;
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var active = RenderTexture.active;
                    try
                    {
                        _camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                        pixels.Apply();
                        File.WriteAllBytes(Path.Combine(folder, $"frame-{frame++:D5}.jpg"), pixels.EncodeToJPG(93));
                    }
                    finally { RenderTexture.active = active; }
                }
            }

            try
            {
                string idleCel = bodyHalf.sprite.name;
                if (recording) yield return Observe(39, "거울 수호자 · 대기");
                else
                {
                    float deadline = Time.realtimeSinceStartup + 1.0f;
                    while (bodyHalf.sprite.name == idleCel && Time.realtimeSinceStartup < deadline)
                        yield return null;
                }
                Assert.That(bodyHalf.sprite.name, Does.StartWith("Idle").And.Not.EqualTo(idleCel));
                Assert.That(_monster.CurrentIntent, Is.EqualTo(MonsterIntent.Mirror));
                Assert.That(_monster.AdvanceTurnAndCheckAttack(), Is.True);
                bool cast = false;
                _grid.StartCoroutine(Finish(battle.ExecuteMonsterAttack(), () => cast = true));
                yield return Observe(49, "거울 시전 · 오른쪽이 왼쪽의 반사로 바뀜");
                yield return WaitForPreviewResolution(() => cast);
                Assert.That(_monster.MirrorTurns, Is.EqualTo(3));
                Assert.That(_grid.IsMirrored, Is.True);
                Assert.That(_grid.data.gridArray[10, 0], Is.SameAs(right));
                Assert.That(_grid.VisibleCellAt(10, 0), Is.SameAs(left));
                Assert.That(realRightRenderer.forceRenderingOff, Is.True);
                Assert.That(_grid.data.gridArray[7, 0], Is.Null);
                Assert.That(_grid.VisibleCellAt(7, 0), Is.Not.Null);
                Assert.That(Array.Exists(_grid.GetComponentsInChildren<SpriteRenderer>(),
                    item => item.name == "Reflected Block" && item.enabled && item.transform.position.x == 10f), Is.True);

                var piece = SpawnPreviewPiece(1);
                AssertPreviewMarkers(0);
                yield return Observe(17, "왼쪽에서 반사된 칸 아래에 실제 빈칸이 있음");
                MovePreviewPiece(piece, Vector3.right);
                AssertPreviewMarkers(2, rightRows: 0);
                _grid.SetMirror(false);
                AssertPreviewMarkers(2);
                _grid.SetMirror(true);
                AssertPreviewMarkers(2, rightRows: 0);
                yield return Observe(35, "왼쪽 금빛 표시 · 여기에 놓으면 실제 두 줄 완성");
                typeof(BlockMovement).GetMethod("LockBlock", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(piece, null);
                float before = _monster.CurrentHp;
                bool cleared = false;
                _grid.StartCoroutine(ResolvePreviewTurn(() => cleared = true));
                yield return Observe(61, "두 줄 제거 · 거울 파괴 · 그로기 피해 1.5배");
                yield return WaitForPreviewResolution(() => cleared);
                Assert.That(_grid.IsMirrored, Is.False);
                Assert.That(_monster.MirrorRows, Is.EqualTo(2));
                Assert.That(_monster.StaggerTurns, Is.EqualTo(2));
                Assert.That(before - _monster.CurrentHp,
                    Is.EqualTo(_player.stats.EffectiveDamage * _grid.currentDamageMultiplier * 1.5f).Within(0.001f));

                Assert.That(_monster.AdvanceTurnAndCheckAttack(), Is.False);
                yield return Observe(27, "보스 공격 건너뜀 · 그로기 1턴 남음");
                Assert.That(_monster.StaggerTurns, Is.EqualTo(1));
                Assert.That(_monster.AdvanceTurnAndCheckAttack(), Is.False);
                Assert.That(_monster.StaggerTurns, Is.Zero);
                yield return Observe(32, "두 번째 공격도 건너뜀 · 대기 자세로 복귀");

                _monster.ForceNextIntent(MonsterIntent.Mirror);
                yield return _monster.AttackCoroutine();
                Assert.That(_grid.IsMirrored, Is.True);
                for (int i = 0; i < 3; i++) _monster.AdvanceTurnAndCheckAttack();
                Assert.That(_grid.IsMirrored, Is.False);
                Assert.That(_monster.StaggerTurns, Is.Zero);
            }
            finally
            {
                _grid.SetMirror(false);
                if (recording)
                {
                    Time.captureDeltaTime = previousCapture;
                    _camera.targetTexture = previousTarget;
                    _camera.aspect = previousAspect;
                    Object.Destroy(overlay);
                    Object.Destroy(pixels);
                    target.Release();
                    Object.Destroy(target);
                }
            }
        }

        static IEnumerator Finish(IEnumerator action, Action done)
        {
            yield return action;
            done();
        }
    }
}
