using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        [UnityTest]
        public IEnumerator BestiaryRevealsObservedPatternsAndUsesTheCombatIcon()
        {
            const string prefix = "BlockAdventure.Bestiary.";
            var keys = new[] { prefix + "mirror", prefix + "mirror.Mirror", prefix + "mirror.RowAttack" };
            var saved = keys.Where(PlayerPrefs.HasKey).ToDictionary(key => key, key => PlayerPrefs.GetInt(key));
            foreach (string key in keys) PlayerPrefs.DeleteKey(key);

            try
            {
                MonsterBestiaryView.Open();
                var view = Object.FindFirstObjectByType<MonsterBestiaryView>();
                var book = view.transform.Find("Backdrop/BookArea/Book");
                Assert.That(book.GetComponent<Image>().sprite, Is.Not.Null);
                foreach (var profile in MonsterRegistry.GetBestiaryProfiles())
                    Assert.That(Resources.Load<Sprite>("Bestiary/" + profile.codexId), Is.Not.Null, profile.codexId);
                view.transform.Find("Backdrop/Pages/Page_mirror").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.That(book.Find("MonsterName").GetComponent<Text>().text, Is.EqualTo("미발견"));
                Assert.That(book.Find("Portrait").GetComponent<Image>().enabled, Is.False);
                Assert.That(book.Find("Patterns").childCount, Is.Zero);
                book.Find("CloseBestiary").GetComponent<Button>().onClick.Invoke();
                yield return null;

                MonsterBestiary.Observe("mirror");
                Assert.That(MonsterBestiary.HasEncountered("mirror"), Is.True);
                Assert.That(MonsterBestiary.HasObserved("mirror", MonsterIntent.Mirror), Is.False);
                MonsterBestiary.Observe("mirror", MonsterIntent.Mirror);
                MonsterBestiaryView.Open();
                view = Object.FindFirstObjectByType<MonsterBestiaryView>();
                view.transform.Find("Backdrop/Pages/Page_mirror").GetComponent<Button>().onClick.Invoke();
                yield return null;
                book = view.transform.Find("Backdrop/BookArea/Book");
                Assert.That(book.Find("Portrait").GetComponent<Image>().sprite.name, Is.EqualTo("mirror"));
                Assert.That(book.Find("Discovery").GetComponent<Text>().text, Does.EndWith("1 / 2"));
                var icon = book.Find("Patterns/Intent_Mirror/Icon").GetComponent<Image>();
                Assert.That(icon.sprite, Is.SameAs(MonsterHud.IntentSprite(MonsterIntent.Mirror)));
                Assert.That(icon.sprite.texture.filterMode, Is.EqualTo(FilterMode.Trilinear));
                Assert.That(icon.sprite.texture.mipmapCount, Is.GreaterThan(1));
                Assert.That(book.Find("Patterns/Intent_RowAttack"), Is.Null);
                Assert.That(book.Find("MirrorExample").gameObject.activeSelf, Is.True);
                var actual = book.Find("MirrorExample/ActualBoard/Grid");
                var reflection = book.Find("MirrorExample/ReflectedBoard/Grid");
                Assert.That(actual.Find("Cell_10_0/Effect").GetComponent<Image>().sprite, Is.SameAs(BlockColors.Icon(3)));
                Assert.That(reflection.Find("Cell_10_0/Effect").GetComponent<Image>().sprite, Is.SameAs(BlockColors.Icon(2)));
                Assert.That(reflection.Find("Cell_5_0/Effect").GetComponent<Image>().sprite,
                    Is.SameAs(actual.Find("Cell_5_0/Effect").GetComponent<Image>().sprite));

                MonsterBestiary.Observe("mirror", MonsterIntent.RowAttack);
                view.transform.Find("Backdrop/Pages/Page_mirror").GetComponent<Button>().onClick.Invoke();
                yield return null;
                book.Find("Patterns/Intent_RowAttack").GetComponent<Button>().onClick.Invoke();
                Assert.That(book.Find("PatternName").GetComponent<Text>().text, Is.EqualTo(MonsterHud.IntentTitle(MonsterIntent.RowAttack)));
                Assert.That(book.Find("MirrorExample").gameObject.activeSelf, Is.False);

                book.Find("Patterns/Intent_Mirror").GetComponent<Button>().onClick.Invoke();
                yield return null;
                CaptureArtReview(System.Environment.GetEnvironmentVariable("BLOCK_BESTIARY_PREVIEW_PATH"), view.GetComponent<Canvas>());
                book.Find("CloseBestiary").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.That(Object.FindFirstObjectByType<MonsterBestiaryView>(), Is.Null);
            }
            finally
            {
                foreach (string key in keys)
                {
                    if (saved.TryGetValue(key, out int value)) PlayerPrefs.SetInt(key, value);
                    else PlayerPrefs.DeleteKey(key);
                }
                PlayerPrefs.Save();
            }
        }

        [UnityTest]
        public IEnumerator RefinedArtLoadsInAllCombatProfiles()
        {
            string folder = System.Environment.GetEnvironmentVariable("BLOCK_CHARACTER_REVIEW_DIR");
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            var profiles = MonsterRegistry.GetBestiaryProfiles();
            var playerAnimator = _player.animator;
            Assert.That(playerAnimator.runtimeAnimatorController.animationClips.Length, Is.GreaterThanOrEqualTo(5));
            CheckSpriteClips(playerAnimator.runtimeAnimatorController);
            foreach (var profile in profiles)
            {
                _monster.SetProfile(profile);
                _monster.Init();
                yield return null;
                if (profile.mirrorGuardian)
                {
                    var visual = Object.FindFirstObjectByType<MirrorBossVisual>();
                    Assert.That(visual, Is.Not.Null);
                    Assert.That(visual.GetComponentsInChildren<SpriteRenderer>().All(renderer => renderer.sprite != null), Is.True);
                }
                else
                {
                    var animator = _monster.GetComponent<Animator>();
                    CheckSpriteClips(animator.runtimeAnimatorController);
                    Assert.That(_monster.GetComponent<SpriteRenderer>().sprite.name, Does.StartWith(profile.codexId + "_idle"));
                }
                if (!string.IsNullOrEmpty(folder))
                {
                    CaptureArtReview(Path.Combine(folder, profile.codexId + ".png"));
                    if (profile.codexId == "boss")
                    {
                        var backdrop = GameObject.Find("BattleDungeonBackdrop").GetComponent<SpriteRenderer>();
                        var current = backdrop.sprite;
                        backdrop.sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Editor/ArtReference/BattleDungeon-v1.png");
                        yield return null;
                        CaptureArtReview(Path.Combine(folder, "boss-previous-backdrop.png"));
                        backdrop.sprite = current;
                    }
                }
            }
        }

        static void CheckSpriteClips(RuntimeAnimatorController controller)
        {
            foreach (var clip in controller.animationClips)
            {
                var binding = UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip)
                    .Single(curve => curve.propertyName == "m_Sprite");
                var keys = UnityEditor.AnimationUtility.GetObjectReferenceCurve(clip, binding);
                Assert.That(keys.Length, Is.GreaterThan(1), clip.name);
                foreach (var key in keys)
                    Assert.That(key.value, Is.TypeOf<Sprite>(), clip.name);
            }
        }

        void CaptureArtReview(string path, Canvas canvas = null)
        {
            if (string.IsNullOrEmpty(path)) return;
            var previous = _camera.targetTexture;
            var active = RenderTexture.active;
            var target = new RenderTexture(1440, 900, 24);
            var pixels = new Texture2D(1440, 900, TextureFormat.RGB24, false);
            try
            {
                if (canvas != null)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = _camera;
                    canvas.planeDistance = 1f;
                }
                _camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                _camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1440, 900), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                if (canvas != null) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                RenderTexture.active = active;
                _camera.targetTexture = previous;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(pixels);
            }
        }
    }
}
