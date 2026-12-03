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
        public IEnumerator MatchPreviewFollowsThePieceAndMatchesTheRealClear()
        {
            _monster.SetProfile(MonsterRegistry.GetForNode(NodeType.Battle, 1));
            _monster.Init();
            _monster.SetIntentByName("RowAttack");
            _player.stats.matchThreshold = 15;
            PreparePreviewRows(1);
            var movement = SpawnPreviewPiece(1);
            float hpBefore = _monster.CurrentHp;
            string folder = Environment.GetEnvironmentVariable("BLOCK_MATCH_PREVIEW_VIDEO_DIR");
            bool recording = !string.IsNullOrEmpty(folder);
            var previousTarget = _camera.targetTexture;
            float previousAspect = _camera.aspect;
            float previousCapture = Time.captureDeltaTime;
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
                Time.captureDeltaTime = 1f / 30f;
                Object.FindFirstObjectByType<Background>().ResizeAndReposition();
                overlay = new GameObject("LinePreviewCaption", typeof(Canvas));
                var canvas = overlay.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _camera;
                canvas.planeDistance = 1f;
                canvas.sortingOrder = 30000;
                caption = UIBuilder.Text(canvas.transform, "Caption", "", 30, Color.white, TextAnchor.MiddleCenter);
                caption.font = UIFont.Bold;
                caption.gameObject.AddComponent<Outline>().effectColor = Color.black;
                UIBuilder.SetAnchors(caption.rectTransform, new Vector2(0.02f, 0.88f), new Vector2(0.98f, 0.97f));
            }

            IEnumerator Observe(int frames, string text)
            {
                if (!recording) yield break;
                caption.text = text;
                for (int i = 0; i < frames; i++)
                {
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var active = RenderTexture.active;
                    _camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder, $"frame-{frame++:D5}.jpg"), pixels.EncodeToJPG(92));
                    RenderTexture.active = active;
                }
            }

            try
            {
                var frozen = _grid.data.gridArray[1, 0].GetComponent<BlockColor>();
                frozen.frozenTurns = 2;
                _grid.ShowMatchPreview(movement.transform);
                AssertColorPreview(false);
                frozen.frozenTurns = 0;
                _grid.ShowMatchPreview(movement.transform);

                AssertPreviewMarkers(0);
                AssertColorPreview(true);
                yield return Observe(45, "하늘빛 외곽선 · 흰색 15칸 연결");
                MovePreviewPiece(movement, Vector3.right);
                AssertPreviewMarkers(2);
                AssertColorPreview(true);
                Assert.That(_grid.data.gridArray[7, 0], Is.Null, "preview must not place the active piece");
                yield return Observe(60, "금빛 양끝 · 가로줄 두 줄도 완성");
                MovePreviewPiece(movement, Vector3.left);
                AssertPreviewMarkers(0);
                AssertColorPreview(true);
                yield return Observe(42, "조각을 옮기면 색 매칭만 남음");
                MovePreviewPiece(movement, Vector3.right);
                AssertPreviewMarkers(2);
                AssertColorPreview(true);
                yield return Observe(50, "두 종류가 함께 표시되는 자리에 놓기");

                typeof(BlockMovement).GetMethod("LockBlock", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(movement, null);
                AssertPreviewMarkers(0);
                AssertColorPreview(false);
                bool resolved = false;
                _grid.StartCoroutine(ResolvePreviewTurn(() => resolved = true));
                yield return Observe(103, "줄 제거 + 색 매칭 → 몬스터 공격");
                yield return WaitForPreviewResolution(() => resolved);
                for (int y = 0; y < 2; y++)
                    for (int x = 0; x < _grid.data.width; x++)
                        Assert.That(_grid.data.gridArray[x, y], Is.Null);
                Assert.That(_monster.CurrentHp, Is.LessThan(hpBefore));
            }
            finally
            {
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

        [UnityTest]
        public IEnumerator LinePreviewHonorsGrayRowsBombsAndReplacement()
        {
            PreparePreviewRows(99);
            var gray = SpawnPreviewPiece(99);
            MovePreviewPiece(gray, Vector3.right);
            AssertPreviewMarkers(0);

            var regular = SpawnPreviewPiece(1);
            MovePreviewPiece(regular, Vector3.right);
            AssertPreviewMarkers(2);
            Object.Destroy(gray.gameObject);
            yield return null;
            AssertPreviewMarkers(2);

            var bomb = SpawnPreviewPiece(5);
            MovePreviewPiece(bomb, Vector3.right);
            AssertPreviewMarkers(0);
            AssertColorPreview(false);
            Assert.That(_grid.data.gridArray[6, 0], Is.Not.Null, "predicting a bomb must not modify the board");
            Object.Destroy(regular.gameObject);
            typeof(BlockMovement).GetMethod("LockBlock", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(bomb, null);
            bool resolved = false;
            _grid.StartCoroutine(ResolvePreviewTurn(() => resolved = true));
            yield return WaitForPreviewResolution(() => resolved);
            Assert.That(_grid.data.gridArray[6, 0], Is.Null, "the blast should remove the neighboring block after lock");
            Assert.That(_grid.data.gridArray[5, 0], Is.Not.Null, "blocks outside the blast should survive");
        }

        IEnumerator ResolvePreviewTurn(Action onResolved)
        {
            yield return _grid.ProcessTurn();
            onResolved();
        }

        static IEnumerator WaitForPreviewResolution(Func<bool> isResolved)
        {
            float deadline = Time.realtimeSinceStartup + 6f;
            while (!isResolved() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(isResolved(), Is.True, "the actual turn must finish");
        }

        void PreparePreviewRows(int color)
        {
            foreach (var cell in _grid.data.gridArray)
                if (cell != null) Object.Destroy(cell.gameObject);
            _grid.data.gridArray = new Transform[_grid.data.width, _grid.data.height];
            var spawner = Object.FindFirstObjectByType<BlockSpawner>(FindObjectsInactive.Include);
            for (int y = 0; y < 2; y++)
            {
                for (int x = 0; x < _grid.data.width; x++)
                {
                    if (x == 7 || x == 8) continue;
                    int id = color;
                    if (color == 1 && (x < 1 + y || x > 6)) id = (x + y) % 2 + 2;
                    var block = spawner.SpawnStaticBlock(x, y, id, BlockColors.Get(id)).transform;
                    block.SetParent(_grid.transform, true);
                    _grid.data.gridArray[x, y] = block;
                }
            }
        }

        BlockMovement SpawnPreviewPiece(int color)
        {
            var prefab = Resources.Load<GameObject>("Block/Block_Square");
            var piece = Object.Instantiate(prefab, new Vector3(6, _grid.data.height, 0), Quaternion.identity);
            foreach (Transform cell in piece.transform)
            {
                var info = cell.GetComponent<BlockColor>() ?? cell.gameObject.AddComponent<BlockColor>();
                info.SetColorInfo(color, BlockColors.Get(color));
            }
            var movement = piece.GetComponent<BlockMovement>();
            movement.myGrid = _grid;
            movement.Initialize();
            return movement;
        }

        static void MovePreviewPiece(BlockMovement movement, Vector3 direction)
        {
            typeof(BlockMovement).GetMethod("MoveHorizontal", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(movement, new object[] { direction });
        }

        void AssertPreviewMarkers(int rows, int? rightRows = null)
        {
            int left = 0, right = 0;
            foreach (Transform child in _grid.transform)
            {
                if (!child.gameObject.activeSelf) continue;
                if (child.name == "LinePreviewLeft") left++;
                if (child.name == "LinePreviewRight") right++;
            }
            Assert.That(left, Is.EqualTo(rows));
            Assert.That(right, Is.EqualTo(rightRows ?? rows));
        }

        void AssertColorPreview(bool visible)
        {
            int edges = 0;
            foreach (Transform child in _grid.transform)
                if (child.gameObject.activeSelf && child.name == "ColorPreviewEdge") edges++;
            Assert.That(edges > 0, Is.EqualTo(visible));
        }
    }
}
