using UnityEngine;
using UnityEngine.UI;

// 양 끝점을 부모 영역의 비율로 보관해, 종횡비가 바뀌어도 노드를 정확히 연결한다.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class AnchorLine : MaskableGraphic
{
    Vector2 _from, _to;
    float _thickness;

    public void SetEndpoints(Vector2 from, Vector2 to, float thickness)
    {
        _from = from;
        _to = to;
        _thickness = thickness;
        raycastTarget = false;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        Vector2 from = rect.min + Vector2.Scale(_from, rect.size);
        Vector2 to = rect.min + Vector2.Scale(_to, rect.size);
        Vector2 direction = (to - from).normalized;
        Vector2 side = new Vector2(-direction.y, direction.x)
            * (Mathf.Min(rect.width, rect.height) * _thickness * 0.5f);
        mesh.AddVert(from - side, color, Vector2.zero);
        mesh.AddVert(from + side, color, Vector2.up);
        mesh.AddVert(to + side, color, Vector2.one);
        mesh.AddVert(to - side, color, Vector2.right);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(0, 2, 3);
    }
}
