using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace BlockAdventure.Tests
{
    public partial class PivotLayoutTests
    {
        BlockGrid _grid;
        Camera _camera;
        Player _player;
        Monster _monster;
        int _shakeSetting;

        [UnitySetUp]
        public IEnumerator EnterBattle()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            // 실제 씬 배치를 사용하되, 자동 턴 진행과 보상 진입만 중단한다.
            GameObject.Find("Managers").SetActive(false);
            GameObject.Find("RewardCanvas").SetActive(false);
            yield return new EnterPlayMode();
            _shakeSetting = PlayerPrefs.GetInt(GameSettingsUI.ShakeKey, 1);
            PlayerPrefs.SetInt(GameSettingsUI.ShakeKey, 1);
            Time.timeScale = 1f;
            _grid = Object.FindFirstObjectByType<BlockGrid>();
            _camera = Camera.main;
            _player = Object.FindFirstObjectByType<Player>();
            _monster = Object.FindFirstObjectByType<Monster>();
            var manager = Object.FindFirstObjectByType<GameManager>(FindObjectsInactive.Include);
            GameManager.Instance = manager;
            manager.blockGrid = _grid;
            manager.battleManager.player = _player;
            _grid.spawner = null;
            _monster.SetProfile(MonsterRegistry.GetForNode(NodeType.Boss, 1));
            _monster.Init();
            Object.FindFirstObjectByType<Background>().ResizeAndReposition();
            // 회전 튜토리얼이 시간을 멈추지 않도록 이미 본 상태로 둔다.
            var shown = (HashSet<string>)typeof(ContextTutorial)
                .GetField("_shownThisRun", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            shown.Add("pivot");
            shown.Add("gray");
            shown.Add("lineclear");
            shown.Add("match");
            shown.Add("mirror");
            shown.Add("freeze");
            shown.Add("timebomb");
            PopulateBoard();
            SceneBackdrop.CreateBattle();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator LeaveBattle()
        {
            PlayerPrefs.SetInt(GameSettingsUI.ShakeKey, _shakeSetting);
            Time.timeScale = 1f;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator RepeatedPivotRestoresCameraActorsAndEveryCell()
        {
            var spawner = new GameObject("PivotLayoutSpawner").AddComponent<BlockSpawner>();
            spawner.myGrid = _grid;
            _grid.spawner = spawner;
            spawner.RefreshSwapSlots();
            Vector3 playerHome = _player.transform.position;
            Vector3 monsterHome = _monster.transform.position;
            float bossGap = monsterHome.x - (_grid.data.width - 1);
            for (int cycle = 0; cycle < 2; cycle++)
            {
                _camera.aspect = cycle == 0 ? 16f / 9f : 4f / 3f;
                yield return null;
                yield return null;
                Vector3 cameraHome = _camera.transform.position;
                float cameraSize = _camera.orthographicSize;
                if (cycle == 0)
                {
                    Assert.That(cameraSize, Is.LessThanOrEqualTo(15.6f), "larger board in a wide browser");
                    Capture("before");
                }
                AssertBoardFrame();
                AssertSwapSlotsFit(spawner.transform);
                AssertCellsMatchData();
                var original = (Transform[,])_grid.data.gridArray.Clone();
                _grid.ApplyPivot(1);
                yield return WaitForPivot();
                yield return new WaitForSecondsRealtime(FxTuning.I.pivotLandShakeDuration + 0.1f);
                Assert.That(_grid.data.width, Is.EqualTo(21));
                Assert.That(_grid.data.height, Is.EqualTo(11));
                AssertPosition(_camera.transform.position, new Vector3(10, 5, cameraHome.z), "rotated camera");
                Assert.That(_monster.transform.position.x, Is.GreaterThanOrEqualTo(26f));
                Assert.That(_monster.transform.position.x - (_grid.data.width - 1),
                    Is.EqualTo(bossGap).Within(0.002f), "boss must keep its original distance from the board edge");
                AssertBossVisible();
                AssertSwapSlotsFit(spawner.transform);
                AssertCellsMatchData();
                AssertBoardFrame();
                var rotated = (Transform[,])_grid.data.gridArray.Clone();
                int spread = AssertPivotFlow(original, rotated);
                if (cycle == 0)
                {
                    Assert.That(spread, Is.GreaterThan(0), "a grain should roll diagonally when it finds support");
                    Assert.That(rotated[16, 0], Is.SameAs(original[4, 4]), "the exposed left tip should fall to the floor");
                }
                Capture("rotated-" + cycle);

                typeof(BlockGrid).GetMethod("TickPivot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_grid, null);
                yield return WaitForPivot();
                // 복구 직후뿐 아니라 다음 프레임에 흔들림 코드가 위치를 덮어쓰는지도 확인한다.
                for (int frame = 0; frame < 12; frame++)
                {
                    yield return null;
                    AssertPosition(_camera.transform.position, cameraHome, "restored camera");
                    AssertPosition(_player.transform.position, playerHome, "restored player");
                    AssertPosition(_monster.transform.position, monsterHome, "restored boss");
                }
                Assert.That(_grid.data.width, Is.EqualTo(11));
                Assert.That(_grid.data.height, Is.EqualTo(21));
                Assert.That(_camera.orthographicSize, Is.EqualTo(cameraSize).Within(0.002f), "restored camera zoom");
                AssertPivotFlow(rotated, _grid.data.gridArray, ccw: false);
                AssertCellsMatchData();
                AssertBoardFrame();
                AssertSwapSlotsFit(spawner.transform);
                Capture("restored-" + cycle);
            }
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCK_BOARD_PREVIEW")))
                yield return CaptureFirstMatchHelp();
        }

        static int AssertPivotFlow(Transform[,] original, Transform[,] rotated, bool ccw = true)
        {
            var homes = new Dictionary<Transform, Vector2Int>();
            for (int x = 0; x < original.GetLength(0); x++)
                for (int y = 0; y < original.GetLength(1); y++)
                    if (original[x, y] != null) homes.Add(original[x, y], new Vector2Int(x, y));

            int spread = 0;
            for (int x = 0; x < rotated.GetLength(0); x++)
            {
                for (int y = 0; y < rotated.GetLength(1); y++)
                {
                    var block = rotated[x, y];
                    if (block == null) continue;
                    Assert.That(homes.TryGetValue(block, out var home), Is.True, "every rotated block must be unique and come from the original board");
                    homes.Remove(block);
                    int startX = ccw ? rotated.GetLength(0) - 1 - home.y : home.y;
                    int startY = ccw ? home.x : rotated.GetLength(1) - 1 - home.x;
                    int sideways = Mathf.Abs(x - startX);
                    Assert.That(y, Is.LessThanOrEqualTo(startY), "flow never moves a block up");
                    Assert.That(sideways, Is.LessThanOrEqualTo(startY - y), "each diagonal step must also descend one cell");
                    if (sideways > 0)
                        spread++;

                    if (y == 0) continue;
                    Assert.That(rotated[x, y - 1], Is.Not.Null, "settled blocks have support below");
                    if (x > 0 && rotated[x - 1, y] == null)
                        Assert.That(rotated[x - 1, y - 1], Is.Not.Null, "no open diagonal to the left");
                    if (x + 1 < rotated.GetLength(0) && rotated[x + 1, y] == null)
                        Assert.That(rotated[x + 1, y - 1], Is.Not.Null, "no open diagonal to the right");
                }
            }
            Assert.That(homes, Is.Empty, "pivot must preserve all blocks");
            return spread;
        }

        [UnityTest]
        public IEnumerator PivotResolvesLineOnTipAndColorMatchOnReturn()
        {
            foreach (var cell in _grid.data.gridArray)
                if (cell != null) Object.Destroy(cell.gameObject);
            _grid.data.gridArray = new Transform[11, 21];
            _player.stats.matchThreshold = 15;

            for (int y = 0; y < 21; y++) PutColoredCell(y % 2, y, y % 2 + 1);
            float hpBeforeLine = _monster.CurrentHp;
            _grid.ApplyPivot(1);
            yield return WaitForPivot();
            Assert.That(_grid.comboCount, Is.EqualTo(1), "the falling blocks completed a line");
            Assert.That(_monster.CurrentHp, Is.LessThan(hpBeforeLine), "the automatic line should damage the boss");
            foreach (var cell in _grid.data.gridArray) Assert.That(cell, Is.Null);

            for (int x = 0; x < 5; x++)
                for (int y = 5; y <= 9; y += 2)
                    PutColoredCell(20 - y, x, 1);
            typeof(BlockGrid).GetMethod("TickPivot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_grid, null);
            yield return WaitForPivot();
            Assert.That(_grid.comboCount, Is.EqualTo(1), "the falling blocks connected three groups of the same color");
            foreach (var cell in _grid.data.gridArray) Assert.That(cell, Is.Null);
        }

        void PutColoredCell(int x, int y, int color)
        {
            var cell = new GameObject($"MatchCell_{x}_{y}", typeof(SpriteRenderer), typeof(BlockColor));
            cell.transform.SetParent(_grid.transform, false);
            cell.transform.position = new Vector3(x, y, 0);
            cell.GetComponent<BlockColor>().SetColorInfo(color, BlockColors.Get(color));
            _grid.data.gridArray[x, y] = cell.transform;
        }

        void AssertBoardFrame()
        {
            var background = Object.FindFirstObjectByType<Background>();
            var frame = background.transform.Find("BoardFrame");
            Assert.That(frame, Is.Not.Null, "frame must survive pivot-root destruction");
            var edges = frame.GetComponentsInChildren<SpriteRenderer>();
            Assert.That(edges.Length, Is.EqualTo(8));
            var bounds = edges[0].bounds;
            foreach (var edge in edges) bounds.Encapsulate(edge.bounds);
            Assert.That(bounds.min.x, Is.EqualTo(-0.76f).Within(0.002f));
            Assert.That(bounds.min.y, Is.EqualTo(-0.76f).Within(0.002f));
            Assert.That(bounds.max.x, Is.EqualTo(_grid.data.width - 0.24f).Within(0.002f));
            Assert.That(bounds.max.y, Is.EqualTo(_grid.data.height - 0.24f).Within(0.002f));
        }

        // 로컬 화면 확인용: 문구를 복제하지 않고 실제 첫 색 매칭 이벤트를 발생시킨다.
        IEnumerator CaptureFirstMatchHelp()
        {
            foreach (var cell in _grid.data.gridArray) if (cell != null) Object.Destroy(cell.gameObject);
            _grid.data.gridArray = new Transform[11, 21];
            ContextTutorial.ResetForNewRun();
            CoopSession.Active = false;
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1f);
            for (int x = 0; x < 5; x++)
                for (int y = 0; y < 3; y++)
                {
                    var cell = new GameObject("MatchPreview", typeof(SpriteRenderer), typeof(BlockColor));
                    cell.transform.SetParent(_grid.transform, false);
                    cell.transform.position = new Vector3(x, y, 0);
                    cell.transform.localScale = Vector3.one * 0.95f;
                    cell.GetComponent<SpriteRenderer>().sprite = sprite;
                    cell.GetComponent<BlockColor>().SetColorInfo(1, Color.white);
                    _grid.data.gridArray[x, y] = cell.transform;
                }
            _player.stats.matchThreshold = 15;
            _grid.StartCoroutine(_grid.ProcessTurn());
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!ContextTutorial.IsPaused && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(ContextTutorial.IsPaused, Is.True, "actual first match must show its help");
            var canvas = GameObject.Find("CtxTutoCanvas").GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 1f;
            yield return null;
            Canvas.ForceUpdateCanvases();
            var body = canvas.transform.Find("Overlay/Panel/Body").GetComponent<UnityEngine.UI.Text>();
            Assert.That(body.preferredHeight, Is.LessThanOrEqualTo(body.rectTransform.rect.height), "help must fit without clipping");
            Capture("first-match-help");
            _grid.StopAllCoroutines();
            Object.Destroy(canvas.transform.parent.gameObject);
            Object.Destroy(sprite);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OverlappingShakesCannotChangeTheCameraDestination()
        {
            var shake = _camera.GetComponent<CameraShake>();
            Vector3 destination = new Vector3(10, 5, -10);
            shake.TriggerShake(0.15f, 0.5f);
            yield return null;
            shake.SetPosition(destination);
            shake.TriggerShake(0.15f, 0.5f);
            yield return new WaitForSecondsRealtime(0.25f);
            AssertPosition(_camera.transform.position, destination, "shake destination");
            yield return null;
            AssertPosition(_camera.transform.position, destination, "idle camera");
        }

        IEnumerator WaitForPivot()
        {
            float deadline = Time.realtimeSinceStartup + 5f;
            while (_grid.IsBusy && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(_grid.IsBusy, Is.False, "pivot must finish");
        }

        void PopulateBoard()
        {
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1f);
            for (int x = 0; x < 11; x++)
                for (int y = 0; y <= x % 5; y++)
                {
                    var cell = new GameObject($"Cell_{x}_{y}", typeof(SpriteRenderer));
                    cell.transform.SetParent(_grid.transform, false);
                    cell.transform.position = new Vector3(x, y, 0);
                    cell.transform.localScale = Vector3.one * 0.95f;
                    cell.GetComponent<SpriteRenderer>().sprite = sprite;
                    cell.GetComponent<SpriteRenderer>().color = BlockColors.Get((x + y) % 5 + 1);
                    _grid.data.gridArray[x, y] = cell.transform;
                }
        }

        void AssertCellsMatchData()
        {
            for (int x = 0; x < _grid.data.width; x++)
                for (int y = 0; y < _grid.data.height; y++)
                    if (_grid.data.gridArray[x, y] != null)
                        AssertPosition(_grid.data.gridArray[x, y].position, new Vector3(x, y, 0), "cell");
        }

        static void AssertPosition(Vector3 actual, Vector3 expected, string label) =>
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.002f), label);

        void AssertSwapSlotsFit(Transform spawner)
        {
            var hold = (RectTransform)spawner.Find("HoldSlot");
            var pocket = (RectTransform)spawner.Find("PocketSlot");
            var corners = new Vector3[4];
            foreach (var slot in new[] { hold, pocket })
            {
                slot.GetWorldCorners(corners);
                Assert.That(corners[0].x, Is.GreaterThan(_grid.data.width - 0.5f), "slot clears the board edge");
                Assert.That(corners[2].x - corners[0].x, Is.EqualTo(4.6f).Within(0.01f), "larger slot");
                foreach (Vector3 corner in corners)
                {
                    Vector3 viewport = _camera.WorldToViewportPoint(corner);
                    Assert.That(viewport.x, Is.InRange(0f, 1f));
                    Assert.That(viewport.y, Is.InRange(0f, 1f));
                }
            }
            Assert.That(hold.position.y - pocket.position.y, Is.GreaterThan(4.6f), "slots have a visible gap");
        }

        void AssertBossVisible()
        {
            Bounds bounds = Background.VisibleSpriteBounds(_monster.GetComponent<SpriteRenderer>());
            Vector3 min = _camera.WorldToViewportPoint(bounds.min);
            Vector3 max = _camera.WorldToViewportPoint(bounds.max);
            Assert.That(min.x, Is.GreaterThanOrEqualTo(0f), "boss left edge");
            Assert.That(max.x, Is.LessThanOrEqualTo(1f), "boss right edge");
            Assert.That(min.y, Is.GreaterThanOrEqualTo(0f), "boss bottom edge");
            Assert.That(max.y, Is.LessThanOrEqualTo(1f), "boss top edge");
        }

        void Capture(string name)
        {
            // 그래픽 장치가 없는 CI에서는 좌표 검증만 실행한다.
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            string folder = Path.Combine(Application.temporaryCachePath, "PivotLayout");
            Directory.CreateDirectory(folder);
            var target = new RenderTexture(1920, 1080, 24);
            var previousTarget = _camera.targetTexture;
            var previousActive = RenderTexture.active;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                _camera.targetTexture = target;
                _camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
                Debug.Log("Pivot capture: " + Path.Combine(folder, name + ".png"));
            }
            finally
            {
                _camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                Object.Destroy(image);
                target.Release();
                Object.Destroy(target);
            }
        }
    }
}
