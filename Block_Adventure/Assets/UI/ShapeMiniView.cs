using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 셀 크기는 표시 영역에서 구한다. 창 크기 변경과 보상 카드 회전에도 모양이 영역 안에 남는다.
public sealed class ShapeMiniView : MonoBehaviour
{
    readonly List<(RectTransform rect, Vector2 offset)> _cells = new();
    float _diameter;
    float _occupancy;

    public static void Build(RectTransform host, string shape, int colorID, float occupancy = 0.85f, bool showIcons = false)
    {
        var prefab = Resources.Load<GameObject>($"Block/{shape}")
            ?? Resources.Load<GameObject>($"RewardBlock/{shape}");
        if (prefab == null || prefab.transform.childCount == 0) return;

        var view = host.GetComponent<ShapeMiniView>() ?? host.gameObject.AddComponent<ShapeMiniView>();
        view._cells.Clear();
        view._occupancy = Mathf.Clamp01(occupancy);
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (Transform cell in prefab.transform)
        {
            Vector2 point = new Vector2(Mathf.Round(cell.localPosition.x), Mathf.Round(cell.localPosition.y));
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        Vector2 center = (min + max) * 0.5f;
        float radius = 0f;
        var iconSprite = showIcons ? BlockColors.Icon(colorID) : null;
        foreach (Transform cell in prefab.transform)
        {
            Vector2 offset = new Vector2(Mathf.Round(cell.localPosition.x), Mathf.Round(cell.localPosition.y)) - center;
            radius = Mathf.Max(radius, new Vector2(Mathf.Abs(offset.x) + 0.5f, Mathf.Abs(offset.y) + 0.5f).magnitude);
            var image = UIBuilder.Image(host, "Cell", BlockColors.Get(colorID));
            image.raycastTarget = false;
            if (iconSprite != null)
            {
                var icon = UIBuilder.Image(image.transform, "Effect", Color.white);
                icon.sprite = iconSprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                UIBuilder.SetAnchors(icon.rectTransform, Vector2.one * 0.15f, Vector2.one * 0.85f);
            }
            view._cells.Add((image.rectTransform, offset));
        }
        view._diameter = radius * 2f;
        view.LayoutCells();
    }

    void OnRectTransformDimensionsChange() => LayoutCells();

    void LayoutCells()
    {
        Vector2 size = ((RectTransform)transform).rect.size;
        if (size.x <= 0f || size.y <= 0f || _diameter <= 0f) return;
        float cellSize = Mathf.Min(size.x, size.y) * _occupancy / _diameter;
        Vector2 step = new Vector2(cellSize / size.x, cellSize / size.y);
        foreach (var cell in _cells)
            if (cell.rect != null)
                UIBuilder.SetRect(cell.rect, Vector2.one * 0.5f + Vector2.Scale(cell.offset, step),
                    step * 0.92f, Vector2.one * 0.5f);
    }
}
