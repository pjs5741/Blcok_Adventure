using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        // 옵션을 명시한 로컬 검증에서만 녹화한다. 게임 빌드에는 포함되지 않는다.
        [UnityTest]
        public IEnumerator RecordFullBossPivotAndRestoration()
        {
            string folder = System.Environment.GetEnvironmentVariable("BLOCK_PIVOT_VIDEO_DIR");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Set BLOCK_PIVOT_VIDEO_DIR to record the real scene.");
            Directory.CreateDirectory(folder);
            var target = new RenderTexture(1280, 800, 24);
            var pixels = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            var previousTarget = _camera.targetTexture;
            float previousAspect = _camera.aspect;
            float previousCapture = Time.captureDeltaTime;
            _camera.targetTexture = target;
            _camera.aspect = 1.6f;
            Time.captureDeltaTime = 1f / 30f;
            Object.FindFirstObjectByType<Background>().ResizeAndReposition();
            var cameraHome = _camera.transform.position;
            var playerHome = _player.transform.position;
            var bossHome = _monster.transform.position;
            float zoomHome = _camera.orthographicSize;
            Transform[,] rotated = null;
            var overlay = new GameObject("PivotVerification", typeof(Canvas), typeof(CanvasScaler));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 1f;
            canvas.sortingOrder = 30000;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 800);
            var title = UIBuilder.Text(overlay.transform, "Phase", "", 27, Color.white, TextAnchor.MiddleCenter);
            title.font = UIFont.Bold;
            UIBuilder.SetAnchors(title.rectTransform, new Vector2(0.02f, 0.91f), new Vector2(0.98f, 0.99f));
            var info = UIBuilder.Text(overlay.transform, "Coordinates", "", 20, Color.white, TextAnchor.MiddleCenter);
            info.font = UIFont.Bold;
            UIBuilder.SetAnchors(info.rectTransform, new Vector2(0.01f, 0.01f), new Vector2(0.99f, 0.12f));
            foreach (var label in new[] { title, info })
            {
                var outline = label.gameObject.AddComponent<Outline>();
                outline.effectColor = Color.black;
                outline.effectDistance = new Vector2(2, -2);
            }
            int frame = 0;
            string phase = "시작 위치 확인";
            using var trace = new StreamWriter(Path.Combine(folder, "coordinates.csv"));
            trace.WriteLine("frame,phase,cameraX,cameraY,playerX,playerY,bossX,bossY,zoom,width,height");
            void Record()
            {
                title.text = phase;
                var c = _camera.transform.position;
                var p = _player.transform.position;
                var b = _monster.transform.position;
                info.text = $"시작 위치와 차이  |  카메라 {Vector3.Distance(c, cameraHome):F3}  ·  플레이어 {Vector3.Distance(p, playerHome):F3}  ·  보스 {Vector3.Distance(b, bossHome):F3}\n판 {_grid.data.width} × {_grid.data.height}  |  줌 {_camera.orthographicSize:F3} (시작 {zoomHome:F3})";
                Canvas.ForceUpdateCanvases();
                var active = RenderTexture.active;
                _camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder, $"frame-{frame:D5}.jpg"), pixels.EncodeToJPG(92));
                RenderTexture.active = active;
                trace.WriteLine(System.FormattableString.Invariant($"{frame},{phase},{c.x},{c.y},{p.x},{p.y},{b.x},{b.y},{_camera.orthographicSize},{_grid.data.width},{_grid.data.height}"));
                frame++;
            }
            IEnumerator Hold(int frames)
            {
                for (int i = 0; i < frames; i++) { yield return null; Record(); }
            }
            bool attackDone = false;
            IEnumerator Attack()
            {
                yield return _monster.AttackCoroutine();
                attackDone = true;
            }
            void CheckRestored()
            {
                AssertPosition(_camera.transform.position, cameraHome, "video restored camera");
                AssertPosition(_player.transform.position, playerHome, "video restored player");
                AssertPosition(_monster.transform.position, bossHome, "video restored boss");
                Assert.That(_camera.orthographicSize, Is.EqualTo(zoomHome).Within(0.002f));
                Assert.That(_grid.data.width, Is.EqualTo(11));
                Assert.That(_grid.data.height, Is.EqualTo(21));
                AssertCellsMatchData();
            }
            try
            {
                yield return Hold(60);
                for (int cycle = 1; cycle <= 2; cycle++)
                {
                    var original = (Transform[,])_grid.data.gridArray.Clone();
                    phase = $"{cycle}차 · 보스 점프 공격 → 판 회전";
                    attackDone = false;
                    _monster.SetIntentByName("Pivot");
                    _monster.StartCoroutine(Attack());
                    int guard = 0;
                    while ((!attackDone || _grid.IsBusy) && guard++ < 300) { yield return null; Record(); }
                    Assert.That(attackDone && !_grid.IsBusy, Is.True, "full boss attack must complete");
                    rotated = (Transform[,])_grid.data.gridArray.Clone();
                    int spread = AssertPivotFlow(original, rotated);
                    if (cycle == 1) Assert.That(spread, Is.GreaterThan(0), "the recording must show a sideways drop");
                    phase = $"{cycle}차 · 가로판 유지";
                    yield return Hold(60);
                    AssertBossVisible();
                    for (int turn = 1; turn <= 3; turn++)
                    {
                        phase = $"{cycle}차 · 턴 경과 {turn}/3";
                        typeof(BlockGrid).GetMethod("TickPivot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(_grid, null);
                        yield return Hold(30);
                    }
                    guard = 0;
                    while (_grid.IsBusy && guard++ < 150) { yield return null; Record(); }
                    Assert.That(_grid.IsBusy, Is.False, "the upright board must finish settling");
                    AssertPivotFlow(rotated, _grid.data.gridArray, ccw: false);
                    phase = $"{cycle}차 · 원상복구 후 3초 관찰";
                    for (int i = 0; i < 90; i++) { yield return null; CheckRestored(); Record(); }
                }
                Debug.Log($"Pivot video: {frame} frames at 30 FPS in {folder}");
            }
            finally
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
