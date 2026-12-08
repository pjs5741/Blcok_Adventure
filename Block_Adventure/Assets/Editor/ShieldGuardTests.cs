using System.Collections;
using System.IO;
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
        public IEnumerator FilledShieldBracesThenSpendsAndDelaysBeforeTheAttackIsDue()
        {
            var manager = GameManager.Instance;
            var battle = manager.battleManager;
            var turn = typeof(GameManager).GetMethod("MonsterTurnPhase", BindingFlags.Instance | BindingFlags.NonPublic);
            var renderer = _player.GetComponent<SpriteRenderer>();
            var countdown = _monster.GetComponentInChildren<Canvas>().transform.Find("IntentIcon/NumberPlate/Count").GetComponent<Text>();
            var buffUi = new GameObject("Shield Test HUD", typeof(PlayerBuffUI));
            var stats = Run.stats;
            int saved = stats.shieldStacks;
            _monster.SetIntentByName("RowAttack");
            _monster.SetAttackCountdown(3);
            string folder = System.Environment.GetEnvironmentVariable("BLOCK_SHIELD_VIDEO_DIR");
            bool record = !string.IsNullOrEmpty(folder);
            RenderTexture target = null;
            Texture2D pixels = null;
            GameObject overlay = null;
            Text caption = null;
            float previousCapture = Time.captureDeltaTime;
            var previousTarget = _camera.targetTexture;
            int frame = 0;

            void Record(string label)
            {
                if (!record) return;
                caption.text = label;
                Canvas.ForceUpdateCanvases();
                var previous = RenderTexture.active;
                try
                {
                    _camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder, $"frame-{frame++:D5}.jpg"), pixels.EncodeToJPG(92));
                }
                finally { RenderTexture.active = previous; }
            }

            IEnumerator Hold(int frames, string label)
            {
                if (!record) yield break;
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    Record(label);
                }
            }

            try
            {
                if (record)
                {
                    Directory.CreateDirectory(folder);
                    target = new RenderTexture(1280, 800, 24);
                    pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                    _camera.targetTexture = target;
                    Time.captureDeltaTime = 1f / 30f;
                    overlay = new GameObject("Shield Preview Caption", typeof(Canvas));
                    var canvas = overlay.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = _camera;
                    canvas.planeDistance = 1f;
                    canvas.sortingOrder = 30000;
                    caption = UIBuilder.Text(canvas.transform, "Caption", "", 29, Color.white, TextAnchor.MiddleCenter);
                    caption.font = UIFont.Bold;
                    caption.gameObject.AddComponent<Outline>().effectColor = Color.black;
                    UIBuilder.SetAnchors(caption.rectTransform, new Vector2(.05f, .88f), new Vector2(.95f, .99f));
                }

                stats.shieldStacks = 9;
                yield return (IEnumerator)turn.Invoke(manager, null);
                Assert.That(_monster.AttackCountdown, Is.EqualTo(2));
                Assert.That(stats.shieldStacks, Is.EqualTo(9));
                Assert.That(_player.animator.GetCurrentAnimatorStateInfo(0).IsName("Player_Guard"), Is.False);
                _monster.SetAttackCountdown(2);
                yield return Hold(33, "방패 9 · 적의 다음 행동까지 2턴");

                IconEffects.Apply(new AttackContext { shieldCleared = 3 }, _monster);
                Assert.That(stats.shieldStacks, Is.EqualTo(12));
                yield return Hold(20, "이번 턴 방패 +3 · 10스택 도달");

                bool finished = false;
                bool braced = false;
                bool appliedDuringGuard = false;
                IEnumerator Resolve()
                {
                    yield return (IEnumerator)turn.Invoke(manager, null);
                    finished = true;
                }
                _grid.StartCoroutine(Resolve());
                float deadline = Time.realtimeSinceStartup + 4f;
                while (!finished && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    bool guarding = _player.animator.GetCurrentAnimatorStateInfo(0).IsName("Player_Guard");
                    if (guarding && (renderer.sprite.name.EndsWith("_pose_08") || renderer.sprite.name.EndsWith("_pose_09")))
                    {
                        braced = true;
                        if (stats.shieldStacks == 2)
                        {
                            Assert.That(countdown.text, Is.EqualTo("3"));
                            appliedDuringGuard = true;
                        }
                    }
                    Record(stats.shieldStacks == 2 ? "방어 발동 · 방패 −10 · 적 행동 +1턴" : "방패를 들어 올리는 중");
                }
                Assert.That(finished && braced && appliedDuringGuard, Is.True);
                Assert.That(_monster.AttackCountdown, Is.EqualTo(2), "normal tick happens after the extra turn is awarded");
                _monster.SetAttackCountdown(_monster.AttackCountdown);
                yield return Hold(50, "방패 2스택 유지 · 다음 턴에도 행동까지 2턴");

                stats.shieldStacks = 24;
                yield return battle.PlayShieldDelay(20);
                Assert.That(stats.shieldStacks, Is.EqualTo(4));
                Assert.That(_monster.AttackCountdown, Is.EqualTo(4));
            }
            finally
            {
                stats.shieldStacks = saved;
                Object.Destroy(buffUi);
                _camera.targetTexture = previousTarget;
                Time.captureDeltaTime = previousCapture;
                if (target != null) { target.Release(); Object.Destroy(target); }
                if (pixels != null) Object.Destroy(pixels);
                if (overlay != null) Object.Destroy(overlay);
            }
        }
    }
}
