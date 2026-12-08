using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockAdventure.Tests
{
    public class UIAnchorLayoutTests
    {
        RectTransform _root;
        static readonly Vector2[] Sizes =
        {
            new Vector2(1920, 1080), new Vector2(1024, 768),
            new Vector2(2560, 1080), new Vector2(1080, 1920)
        };

        [SetUp]
        public void SetUp()
        {
            // 이전 PlayMode 검증의 GameScene과 미리보기 씬의 전역 조명이 중복되지 않게 격리한다.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _root = new GameObject("AnchorTest", typeof(RectTransform)).GetComponent<RectTransform>();
            _root.sizeDelta = Sizes[0];
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root.gameObject);

        [Test]
        public void PivotAndAnchorBoundsRemainRelativeAfterResize()
        {
            var child = Rect("Child", _root);
            UIBuilder.SetRect(child, new Vector2(0.9f, 0.8f), new Vector2(0.2f, 0.3f), Vector2.one);
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                Rect bounds = Bounds(child, _root);
                Assert.That(bounds.xMin / size.x, Is.EqualTo(0.7f).Within(0.001f));
                Assert.That(bounds.yMin / size.y, Is.EqualTo(0.5f).Within(0.001f));
                Assert.That(bounds.width / size.x, Is.EqualTo(0.2f).Within(0.001f));
                Assert.That(bounds.height / size.y, Is.EqualTo(0.3f).Within(0.001f));
                AssertAnchored(child);
            }
        }

        [Test]
        public void DungeonButtonsKeepTheirHitAreaAndKeywordLinksStayUnframed()
        {
            var button = UIBuilder.Button(_root, "TestButton", "시작", 28, null, Color.gray);
            var link = UIBuilder.Button(_root, "TestKeyword", "일회성", 28, null, Color.clear);
            var frame = button.transform.Find("ButtonFrame").GetComponent<Image>();
            Assert.That(button.GetComponent<Image>().type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(button.GetComponent<Image>().sprite.border.x, Is.Positive);
            Assert.That(frame.raycastTarget, Is.False);
            Assert.That(link.transform.Find("ButtonFrame"), Is.Null);
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                AssertAnchored((RectTransform)frame.transform);
                Assert.That(frame.rectTransform.rect.size, Is.EqualTo(((RectTransform)button.transform).rect.size));
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(4)]
        [TestCase(37)]
        public void ScrollGridKeepsRowsInsideContentAndLastRowReachable(int count)
        {
            var viewport = Rect("Viewport", _root);
            var content = Rect("Content", viewport);
            var items = new List<RectTransform>();
            for (int i = 0; i < count; i++) items.Add(Rect("Item", content));
            UIBuilder.LayoutScrollGrid(content, items, 4, 0.32f, new Vector2(0.012f, 0.024f));
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                foreach (var item in items)
                {
                    AssertAnchored(item);
                    Assert.That(item.rect.height / viewport.rect.height, Is.EqualTo(0.32f).Within(0.001f));
                    AssertInside(item, content);
                }
                if (count > 4)
                {
                    Rect first = Bounds(items[0], content), second = Bounds(items[4], content);
                    Assert.That(second.yMax, Is.LessThan(first.yMin));
                }
                if (count > 0) Assert.That(items[count - 1].anchorMin.y, Is.GreaterThanOrEqualTo(0f));
            }
        }

        [Test]
        public void PartnerBoardAndCellsScaleWithParent()
        {
            var owner = new GameObject("PartnerView");
            owner.transform.SetParent(_root, false);
            var view = owner.AddComponent<CoopPartnerView>();
            view.Ensure(_root);
            int[] cells = new int[11 * 21];
            cells[0] = 1; cells[cells.Length - 1] = 4;
            view.Render(cells);
            var panel = (RectTransform)_root.Find("CoopPartnerPanel");
            var grid = (RectTransform)panel.Find("Grid");
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                AssertInside(panel, _root);
                Assert.That(panel.rect.width / size.x, Is.EqualTo(0.055f).Within(0.001f));
                foreach (RectTransform cell in grid)
                {
                    AssertAnchored(cell);
                    AssertInside(cell, grid);
                }
            }
        }

        [Test]
        public void BlockPreviewStaysSquareAndInsideItsAreaWhileRotating()
        {
            var host = Rect("Shape", _root);
            UIBuilder.SetAnchors(host, new Vector2(0.1f, 0.2f), new Vector2(0.9f, 0.8f));
            ShapeMiniView.Build(host, "Block_I", 1);
            Assert.That(host.childCount, Is.GreaterThan(0), "Block_I resource must be available");
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                // RectTransform changes are applied immediately in player builds; explicitly notify in EditMode.
                typeof(ShapeMiniView).GetMethod("OnRectTransformDimensionsChange", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(host.GetComponent<ShapeMiniView>(), null);
                foreach (RectTransform cell in host)
                {
                    AssertAnchored(cell);
                    Assert.That(cell.rect.width, Is.EqualTo(cell.rect.height).Within(0.01f));
                    Vector3[] corners = new Vector3[4];
                    cell.GetLocalCorners(corners);
                    foreach (Vector3 corner in corners)
                    {
                        Vector3 point = host.InverseTransformPoint(cell.TransformPoint(corner));
                        Assert.That(((Vector2)point).magnitude,
                            Is.LessThanOrEqualTo(Mathf.Min(host.rect.width, host.rect.height) * 0.5f));
                    }
                }
            }
        }

        [Test]
        public void SliderHandleAndFillFollowValueWithoutFixedSize()
        {
            var owner = new GameObject("Settings");
            owner.transform.SetParent(_root, false);
            var settings = owner.AddComponent<GameSettingsUI>();
            float value = 0.5f;
            typeof(GameSettingsUI).GetMethod("MakeSlider", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(settings, new object[] { _root, "Test", 0.5f,
                    (System.Func<float>)(() => value), (System.Action<float>)(v => value = v) });
            var slider = _root.GetComponentInChildren<Slider>();
            var handle = (RectTransform)slider.transform.Find("Handle Slide Area/Handle");
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                foreach (float target in new[] { 0f, 0.5f, 1f })
                {
                    slider.value = target;
                    Assert.That(value, Is.EqualTo(target));
                    Assert.That(slider.fillRect.anchorMax.x, Is.EqualTo(target));
                    AssertAnchored(handle);
                    Assert.That(handle.rect.width / ((RectTransform)slider.transform).rect.width,
                        Is.EqualTo(0.06f).Within(0.001f));
                    Assert.That(handle.anchorMin.x, Is.GreaterThanOrEqualTo(-0.001f));
                    Assert.That(handle.anchorMax.x, Is.LessThanOrEqualTo(1.001f));
                }
            }
        }

        [Test]
        public void MapNodesStayInsideContentAndEdgesFollowTheirCenters()
        {
            var panel = Rect("Map", _root);
            UIBuilder.SetAnchors(panel, new Vector2(0.1f, 0.09f), new Vector2(0.9f, 0.88f));
            var state = MapState.GenerateRandom(123);
            MapNode clicked = null;
            new MapView(panel, node => clicked = node).Build(state);
            var content = (RectTransform)panel.Find("MapContent");
            var available = new HashSet<int>(state.GetAvailableNextNodes());
            foreach (var node in state.nodes)
            {
                var button = content.Find("Node_" + node.id).GetComponent<Button>();
                var icon = button.transform.Find("Icon").GetComponent<Image>();
                Assert.That(icon.sprite, Is.Not.Null, $"{node.type} should have a map sprite");
                Assert.That(icon.sprite.name, Is.EqualTo(node.type.ToString()));
                Assert.That(button.interactable, Is.EqualTo(available.Contains(node.id)));
                Assert.That(icon.GetComponent<Outline>() != null, Is.EqualTo(button.interactable));
                clicked = null;
                button.OnPointerClick(new PointerEventData(null) { button = PointerEventData.InputButton.Left });
                Assert.That(clicked, Is.SameAs(button.interactable ? node : null));
            }
            foreach (Vector2 size in Sizes)
            {
                Resize(size);
                Assert.That(content.rect.height, Is.EqualTo(panel.rect.height).Within(0.01f), "all standard map rows should be visible");
                foreach (var node in state.nodes)
                {
                    var rect = (RectTransform)content.Find("Node_" + node.id);
                    AssertAnchored(rect);
                    AssertInside(rect, content);
                    var label = rect.GetComponentInChildren<Text>();
                    Assert.That(label.preferredWidth, Is.LessThanOrEqualTo(rect.rect.width + 0.1f));
                }
                int edgeIndex = 0;
                foreach (var node in state.nodes)
                    foreach (int next in node.nextNodeIds)
                    {
                        var line = content.GetChild(edgeIndex++).GetComponent<AnchorLine>();
                        using var mesh = new VertexHelper();
                        typeof(AnchorLine).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                            .Invoke(line, new object[] { mesh });
                        var a = new UIVertex(); var b = new UIVertex();
                        mesh.PopulateUIVertex(ref a, 0); mesh.PopulateUIVertex(ref b, 1);
                        Vector2 start = (a.position + b.position) * 0.5f;
                        mesh.PopulateUIVertex(ref a, 2); mesh.PopulateUIVertex(ref b, 3);
                        Vector2 end = (a.position + b.position) * 0.5f;
                        Assert.That(Vector2.Distance(start, content.Find("Node_" + node.id).localPosition), Is.LessThan(0.01f));
                        Assert.That(Vector2.Distance(end, content.Find("Node_" + next).localPosition), Is.LessThan(0.01f));
                    }
            }
        }

        [TestCase("GameScene")]
        [TestCase("MapScene")]
        [TestCase("RestScene")]
        [TestCase("ShopScene")]
        [TestCase("EndScene")]
        public void SavedSceneUiHasNoFixedOffsetsBelowCanvas(string name)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/" + name + ".unity");
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
                    {
                        // A world-space canvas defines the coordinate frame attached to a monster.
                        // Its descendants must still use only relative anchors.
                        if (rect.GetComponent<Canvas>() != null) continue;
                        AssertAnchored(rect);
                    }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        void Resize(Vector2 size)
        {
            _root.sizeDelta = size;
            _root.ForceUpdateRectTransforms();
            Canvas.ForceUpdateCanvases();
        }

        static RectTransform Rect(string name, Transform parent) =>
            (RectTransform)UIBuilder.NewUI(name, parent, typeof(RectTransform)).transform;

        static void AssertAnchored(RectTransform rect)
        {
            Assert.That(rect.anchoredPosition.sqrMagnitude, Is.LessThan(0.0001f), rect.name + " position");
            Assert.That(rect.sizeDelta.sqrMagnitude, Is.LessThan(0.0001f), rect.name + " size");
        }

        static Rect Bounds(RectTransform child, RectTransform parent)
        {
            var corners = new Vector3[4];
            child.GetWorldCorners(corners);
            Vector2 min = (Vector2)parent.InverseTransformPoint(corners[0]) - parent.rect.min;
            Vector2 max = (Vector2)parent.InverseTransformPoint(corners[2]) - parent.rect.min;
            return new Rect(min, max - min);
        }

        static void AssertInside(RectTransform child, RectTransform parent)
        {
            Rect bounds = Bounds(child, parent);
            Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(-0.01f), child.name);
            Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(-0.01f), child.name);
            Assert.That(bounds.xMax, Is.LessThanOrEqualTo(parent.rect.width + 0.01f), child.name);
            Assert.That(bounds.yMax, Is.LessThanOrEqualTo(parent.rect.height + 0.01f), child.name);
        }
    }
}
