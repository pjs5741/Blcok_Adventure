using System;
using System.Collections;
using System.IO;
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
        public IEnumerator CombatPosesFinishBeforeDamageAndBoardRotation()
        {
            var battle = GameManager.Instance.battleManager;
            var bossActor = _monster.GetComponent<PivotActor>();
            var bossAnimator = _monster.GetComponent<Animator>();
            var bossRenderer = _monster.GetComponent<SpriteRenderer>();
            var playerRenderer = _player.GetComponent<SpriteRenderer>();
            string folder = Environment.GetEnvironmentVariable("BLOCK_MOTION_VIDEO_DIR");
            bool record = !string.IsNullOrEmpty(folder);
            GameObject overlay = null;
            Text caption = null;
            RenderTexture target = null;
            Texture2D pixels = null;
            var previousTarget = _camera.targetTexture;
            float previousAspect = _camera.aspect;
            float previousCapture = Time.captureDeltaTime;
            int frame = 0;

            if (record)
            {
                Directory.CreateDirectory(folder);
                target = new RenderTexture(1280, 800, 24);
                pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                _camera.targetTexture = target;
                _camera.aspect = 1.6f;
                Time.captureDeltaTime = 1f / 30f;
                Object.FindFirstObjectByType<Background>().ResizeAndReposition();
                overlay = new GameObject("MotionCaption", typeof(Canvas));
                var canvas = overlay.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _camera;
                canvas.planeDistance = 1f;
                canvas.sortingOrder = 30000;
                caption = UIBuilder.Text(canvas.transform, "Caption", "", 30, Color.white, TextAnchor.MiddleLeft);
                caption.font = UIFont.Bold;
                caption.gameObject.AddComponent<Outline>().effectColor = Color.black;
                UIBuilder.SetAnchors(caption.rectTransform, new Vector2(0.04f, 0.91f), new Vector2(0.96f, 0.99f));
            }

            void Record(string label)
            {
                if (!record) return;
                caption.text = label;
                Canvas.ForceUpdateCanvases();
                var active = RenderTexture.active;
                _camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder, $"frame-{frame++:D5}.jpg"), pixels.EncodeToJPG(92));
                RenderTexture.active = active;
            }

            IEnumerator Observe(int frames, string label)
            {
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    Record(label);
                }
            }

            IEnumerator WaitAfter(IEnumerator action, string label, Action check)
            {
                bool completed = false;
                IEnumerator RunAction()
                {
                    yield return action;
                    completed = true;
                }
                _grid.StartCoroutine(RunAction());
                float deadline = Time.realtimeSinceStartup + 12f;
                while (!completed && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    check();
                    Record(label);
                }
                Assert.That(completed, Is.True, label);
            }

            IEnumerator CheckPlayerAttack(string stateName, string label, float damage, float endOfOriginalClip)
            {
                float hp = _monster.CurrentHp;
                bool sawRecovery = false;
                var damageContext = new AttackContext { damageMultiplier = damage / _player.stats.EffectiveDamage };
                yield return WaitAfter(battle.AttackRoutine(damageContext), label, () =>
                {
                    var state = _player.animator.GetCurrentAnimatorStateInfo(0);
                    if (!state.IsName(stateName)) return;
                    float progress = state.normalizedTime * state.length;
                    if (progress >= endOfOriginalClip && state.normalizedTime < 1f)
                    {
                        sawRecovery = true;
                        Assert.That(_monster.CurrentHp, Is.EqualTo(hp), "damage must wait for the recovery frames");
                        Assert.That(playerRenderer.sprite, Is.Not.Null);
                    }
                });
                Assert.That(sawRecovery, Is.True, "the runtime controller must play the added recovery frames");
                Assert.That(_monster.CurrentHp, Is.EqualTo(hp - damage).Within(0.01f));
            }

            try
            {
                _monster.SetIntentByName("Pivot");
                yield return Observe(18, "플레이어와 보스 동작 확인");
                yield return CheckPlayerAttack("Player_BasicAttack", "평타 · 검을 거두고 대기 자세", 75f, 0.5f);
                yield return Observe(18, "평타 · 복귀 완료");
                yield return CheckPlayerAttack("Player_HeavyAttack", "강공격 · 휘두른 뒤 검을 거둠", 230f, 8f / 12f);
                yield return Observe(16, "보스 · 기본 공격 준비");

                IEnumerator PlayBasicBossAttack()
                {
                    yield return battle.ExecuteMonsterAttack();
                    yield return new WaitWhile(() => bossAnimator.GetCurrentAnimatorStateInfo(0).IsName("Basic_Attack"));
                }

                _grid.spawner = Object.FindFirstObjectByType<BlockSpawner>(FindObjectsInactive.Include);
                _monster.SetIntentByName("RowAttack");
                bool sawWindup = false, sawThrust = false;
                yield return WaitAfter(PlayBasicBossAttack(), "보스 기본 공격 · 왼손 찌르기", () =>
                {
                    var state = bossAnimator.GetCurrentAnimatorStateInfo(0);
                    Assert.That(state.IsName("Pivot_Kick"), Is.False);
                    if (!state.IsName("Basic_Attack")) return;
                    var sprite = bossRenderer.sprite;
                    if (sprite.name == "boss_attack_5" || sprite.name == "boss_attack_6")
                    {
                        sawWindup = true;
                        Assert.That(sprite.pivot.x, Is.EqualTo(37f).Within(0.02f), "the windup shifts the sprite back");
                    }
                    if (sprite.name == "boss_attack_7")
                    {
                        sawThrust = true;
                        Assert.That(sawWindup, Is.True);
                        Assert.That(sprite.pivot.x, Is.EqualTo(26f).Within(0.02f), "the first thrust frame drives the sprite forward");
                    }
                });
                Assert.That(sawWindup && sawThrust, Is.True);

                _monster.SetIntentByName("Pivot");
                yield return Observe(18, "보스 · 판 회전 예고");
                bool sawKick = false, sawPivot = false, sawDodge = false;
                float strikeY = _grid.data.height - 1 + FxTuning.I.lungeTargetOffset.y;
                yield return WaitAfter(battle.ExecuteMonsterAttack(), "판 회전 · 뒤돌려차고 착지", () =>
                {
                    var state = bossAnimator.GetCurrentAnimatorStateInfo(0);
                    Assert.That(state.IsName("Basic_Attack"), Is.False, "the board tip should use its dedicated kick");
                    if (state.IsName("Pivot_Kick") && state.normalizedTime >= 0.55f && state.normalizedTime < 0.71f)
                    {
                        sawKick = true;
                        Assert.That(bossRenderer.sprite.name, Does.StartWith("boss_pivot_kick_"));
                        Assert.That(_monster.transform.position.y, Is.EqualTo(strikeY).Within(0.02f));
                        Assert.That(_grid.IsPivotAnimating, Is.False);
                    }
                    if (_grid.IsPivotAnimating)
                    {
                        sawPivot = true;
                        Assert.That(bossActor.extraOffset.sqrMagnitude, Is.LessThan(0.001f), "boss must land before the board tips");
                    }
                    var playerState = _player.animator.GetCurrentAnimatorStateInfo(0);
                    Assert.That(playerState.IsName("Player_Hit"), Is.False, "a board tip calls for a dodge, without a premature hit pose");
                    sawDodge |= playerState.IsName("Player_Jump");
                });
                Assert.That(sawKick && sawPivot && sawDodge, Is.True);
                yield return Observe(30, "가로판 · 양쪽 캐릭터 복귀");
            }
            finally
            {
                if (record)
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
    }
}
