using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator MirrorGuardianRevealsItsBodyAndRecoversInBattleScene()
        {
            var body = _monster.GetComponent<SpriteRenderer>();
            var visual = MirrorBossPreview.Create(body);
            var solid = visual.transform.GetChild(0).GetComponent<SpriteRenderer>();
            var veil = visual.transform.GetChild(1).GetComponent<SpriteRenderer>();
            var originalBoard = (Transform[,])_grid.data.gridArray.Clone();
            var previousTarget = _camera.targetTexture;
            float previousAspect = _camera.aspect;
            float previousCapture = Time.captureDeltaTime;
            bool previousRendering = body.forceRenderingOff;
            string folder = System.Environment.GetEnvironmentVariable("BLOCK_MIRROR_VIDEO_DIR");
            bool record = !string.IsNullOrEmpty(folder);
            RenderTexture target = null;
            Texture2D pixels = null;
            int frame = 0;

            IEnumerator Hold(float seconds, int frames)
            {
                if (!record)
                {
                    yield return new WaitForSecondsRealtime(seconds);
                    yield break;
                }

                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    var active = RenderTexture.active;
                    try
                    {
                        _camera.Render();
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                        pixels.Apply();
                        File.WriteAllBytes(Path.Combine(folder, $"frame-{frame++:D5}.jpg"), pixels.EncodeToJPG(91));
                    }
                    finally { RenderTexture.active = active; }
                }
            }

            try
            {
                body.forceRenderingOff = true;
                if (record)
                {
                    Directory.CreateDirectory(folder);
                    target = new RenderTexture(1280, 800, 24);
                    pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
                    _camera.targetTexture = target;
                    _camera.aspect = 1.6f;
                    Time.captureDeltaTime = 1f / 24f;
                    Object.FindFirstObjectByType<Background>().ResizeAndReposition();
                }

                yield return Hold(0.35f, 60);
                Assert.That(solid.color.a, Is.EqualTo(1f));
                Assert.That(veil.color.a, Is.EqualTo(0.3f).Within(0.001f));
                Assert.That(solid.bounds.max.x, Is.EqualTo(veil.bounds.min.x).Within(0.001f));
                AssertFrame("Idle");

                visual.SetPhase(MirrorBossVisual.Phase.Mirror);
                AssertFrame("Windup");
                yield return Hold(0.40f, 48);
                AssertFrame("Cast");
                Assert.That(veil.color.a, Is.EqualTo(0.3f).Within(0.001f));
                Assert.That(veil.color.r, Is.LessThan(veil.color.b));

                visual.SetPhase(MirrorBossVisual.Phase.Staggered);
                AssertFrame("Recoil");
                yield return Hold(0.40f, 72);
                AssertFrame("Stagger");
                Assert.That(solid.color.a, Is.EqualTo(1f));
                Assert.That(veil.color, Is.EqualTo(Color.white));
                if (record)
                {
                    var bounds = solid.bounds;
                    bounds.Encapsulate(veil.bounds);
                    var min = _camera.WorldToViewportPoint(bounds.min);
                    var max = _camera.WorldToViewportPoint(bounds.max);
                    Assert.That(min.x, Is.GreaterThan(0f));
                    Assert.That(min.y, Is.GreaterThan(0f));
                    Assert.That(max.x, Is.LessThan(1f));
                    Assert.That(max.y, Is.LessThan(1f));
                }

                visual.SetPhase(MirrorBossVisual.Phase.Idle);
                AssertFrame("Recover");
                yield return Hold(0.40f, 60);
                AssertFrame("Idle");
                Assert.That(veil.color.a, Is.EqualTo(0.3f).Within(0.001f));
                CollectionAssert.AreEqual(originalBoard, _grid.data.gridArray);
            }
            finally
            {
                body.forceRenderingOff = previousRendering;
                Object.Destroy(visual.gameObject);
                _camera.targetTexture = previousTarget;
                _camera.aspect = previousAspect;
                Time.captureDeltaTime = previousCapture;
                if (target != null) { target.Release(); Object.Destroy(target); }
                if (pixels != null) Object.Destroy(pixels);
            }

            void AssertFrame(string expected)
            {
                Assert.That(solid.sprite.name, Does.StartWith(expected));
                Assert.That(veil.sprite.name, Is.EqualTo(solid.sprite.name.Replace(" left", " right")));
                AssertPosition(visual.transform.position, body.transform.position, "boss sprite anchor");
                Assert.That(visual.transform.rotation, Is.EqualTo(Quaternion.identity));
                Assert.That(visual.transform.localScale, Is.EqualTo(Vector3.one));
            }
        }
    }
}
