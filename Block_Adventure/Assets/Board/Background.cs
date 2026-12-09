using System.Collections.Generic;
using UnityEngine;

public class Background : MonoBehaviour
{
    [Header("Target")]
    public BlockGrid targetGrid;

    [Header("Camera Setting")]
    public bool autoCenterCamera = true;
    public float padding = Tuning.BoardCameraPadding;
    public int cameraDepth = -10;

    bool _initialFitComplete;
    bool _framePivoting;
    float _cameraAspect;
    readonly Dictionary<SpriteRenderer, (RuntimeAnimatorController controller, Sprite sprite)> _framingSprites = new();
    static readonly List<Vector2> SpriteOutline = new();
    Transform _frame;
    Transform _parentBeforePivot;
    readonly SpriteRenderer[] _frameEdges = new SpriteRenderer[8];
    Sprite _frameSprite;

    // 셀 바깥에 두 겹의 선을 두어 어두운 던전 배경과 플레이 영역을 구분한다.
    void FitFrame()
    {
        if (_frame == null)
        {
            _frame = new GameObject("BoardFrame").transform;
            _frame.SetParent(transform, false);
            _frameSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1),
                Vector2.one * 0.5f, 1f);
            var boardRenderer = GetComponent<SpriteRenderer>();
            for (int i = 0; i < _frameEdges.Length; i++)
            {
                var edge = new GameObject((i < 4 ? "Shadow" : "Edge") + i, typeof(SpriteRenderer));
                edge.transform.SetParent(_frame, false);
                var renderer = edge.GetComponent<SpriteRenderer>();
                renderer.sprite = _frameSprite;
                if (boardRenderer != null) renderer.sortingLayerID = boardRenderer.sortingLayerID;
                renderer.sortingOrder = (boardRenderer != null ? boardRenderer.sortingOrder : 0) + (i < 4 ? 1 : 2);
                renderer.color = i < 4 ? new Color(0.025f, 0.045f, 0.065f, 1f)
                    : new Color(0.63f, 0.79f, 0.84f, 1f);
                _frameEdges[i] = renderer;
            }
        }

        float width = targetGrid.data.width, height = targetGrid.data.height;
        // 가로·세로 크기로 각각 나눠 회전 전후에도 선 두께를 일정하게 유지한다.
        for (int layer = 0; layer < 2; layer++)
        {
            float thickness = layer == 0 ? 0.28f : 0.12f;
            const float gap = 0.12f;
            float x = 0.5f + gap / width, y = 0.5f + gap / height;
            SetEdge(layer * 4, new Vector2(-x, 0), new Vector2(thickness / width, (height + gap * 2 + thickness) / height));
            SetEdge(layer * 4 + 1, new Vector2(x, 0), new Vector2(thickness / width, (height + gap * 2 + thickness) / height));
            SetEdge(layer * 4 + 2, new Vector2(0, -y), new Vector2((width + gap * 2 + thickness) / width, thickness / height));
            SetEdge(layer * 4 + 3, new Vector2(0, y), new Vector2((width + gap * 2 + thickness) / width, thickness / height));
        }
    }

    void SetEdge(int index, Vector2 position, Vector2 scale)
    {
        var edge = _frameEdges[index].transform;
        edge.localPosition = new Vector3(position.x, position.y, -0.1f);
        edge.localScale = new Vector3(scale.x, scale.y, 1f);
    }

    public void BeginFramePivot(Transform pivot)
    {
        if (targetGrid == null) return;
        FitFrame();
        _framePivoting = true;
        _parentBeforePivot = transform.parent;
        transform.SetParent(pivot, true);
    }

    public void EndFramePivot()
    {
        if (_frame == null) return;
        transform.SetParent(_parentBeforePivot, false);
        transform.localRotation = Quaternion.identity;
        _framePivoting = false;
    }

    void OnDestroy()
    {
        if (_frameSprite != null) Destroy(_frameSprite);
    }

    void LateUpdate()
    {
        if (targetGrid == null || _framePivoting) return;
        var camera = autoCenterCamera ? Camera.main : null;
        if (_initialFitComplete && (camera == null || Mathf.Approximately(camera.aspect, _cameraAspect))) return;
        // Monster.Start에서 보스 크기를 적용한 뒤, 그리고 브라우저 화면 비율이 바뀔 때 맞춘다.
        ResizeAndReposition();
        _initialFitComplete = true;
    }

    [ContextMenu("Fit to Grid & Center Camera")]
    public void ResizeAndReposition()
    {
        if (targetGrid == null)
        {
            Debug.LogError("Grid�� �������ּ���!");
            return;
        }

        // �� [���� ����] (���� - 1) / 2f
        // Width 10 -> (9 / 2) = 4.5 (��Ȯ�� �߾�)
        // Width 11 -> (10 / 2) = 5.0 (��Ȯ�� �߾�)
        float centerX = (targetGrid.data.width - 1) / 2f;
        float centerY = (targetGrid.data.height - 1) / 2f;

        // ��� ũ��� �׸��� ũ�� �״��
        transform.localScale = new Vector3(targetGrid.data.width, targetGrid.data.height, 1);

        // ��� ��ġ�� ���� �߾Ӱ�(�Ǽ� ����)���� ��ġ
        transform.localPosition = new Vector3(centerX, centerY, 1);
        FitFrame();

        if (autoCenterCamera)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                var frame = CameraFrameForBoard(targetGrid.data.width, targetGrid.data.height, mainCam);
                var shake = mainCam.GetComponent<CameraShake>();
                if (shake != null) shake.SetPosition(frame.position);
                else mainCam.transform.position = frame.position;
                _cameraAspect = mainCam.aspect;
                mainCam.orthographicSize = frame.size;
            }
        }
    }

    public (Vector3 position, float size) CameraFrameForBoard(int width, int height, Camera camera)
    {
        float aspect = Mathf.Max(camera.aspect, 0.1f);
        Vector3 center = transform.parent.TransformPoint(new Vector3((width - 1) * 0.5f, (height - 1) * 0.5f, cameraDepth));
        float slotRight = BlockSpawner.HoldSlotPosition(width, height).x + Tuning.SwapSlotSize * 0.5f;
        float halfWidth = slotRight - (width - 1) * 0.5f + 0.5f;
        float bottom = center.y - height * 0.5f - 0.5f;
        float top = center.y + height * 0.5f + padding; // 스폰 영역

        foreach (var actor in FindObjectsByType<PivotActor>(FindObjectsSortMode.None))
        {
            var renderer = actor.GetComponent<SpriteRenderer>();
            if (renderer == null || !renderer.enabled || renderer.sprite == null) continue;
            var animator = actor.GetComponent<Animator>();
            var controller = animator != null ? animator.runtimeAnimatorController : null;
            // 공격 프레임이 바뀔 때 카메라가 튀지 않도록 기본 스프라이트를 기준으로 잡는다.
            if (!_framingSprites.TryGetValue(renderer, out var sample) || sample.controller != controller)
            {
                sample = (controller, renderer.sprite);
                _framingSprites[renderer] = sample;
            }

            var bounds = VisibleSpriteBounds(renderer, sample.sprite);
            var offset = actor.GapTarget(width) - actor.transform.position;
            bounds.center += offset;
            halfWidth = Mathf.Max(halfWidth, Mathf.Abs(bounds.center.x - center.x) + bounds.extents.x + 1f);
            bottom = Mathf.Min(bottom, bounds.min.y - 0.7f);
            top = Mathf.Max(top, bounds.max.y + 0.7f);
        }

        float size = Mathf.Max(Mathf.Max(width, height) * 0.5f + padding,
            halfWidth / aspect, (top - bottom) * 0.5f);
        float lowestCenter = top - size;
        center.y = Mathf.Clamp(center.y, lowestCenter, Mathf.Max(lowestCenter, bottom + size));
        return (center, size);
    }

    // 임포터가 만든 실루엣을 쓰면 스프라이트 시트의 투명 여백이 줌 계산에 포함되지 않는다.
    public static Bounds VisibleSpriteBounds(SpriteRenderer renderer, Sprite sprite = null)
    {
        sprite ??= renderer.sprite;
        Bounds bounds = default;
        bool hasVertex = false;
        for (int i = 0; i < sprite.GetPhysicsShapeCount(); i++)
        {
            SpriteOutline.Clear();
            sprite.GetPhysicsShape(i, SpriteOutline);
            foreach (Vector2 vertex in SpriteOutline)
            {
                var local = new Vector2(renderer.flipX ? -vertex.x : vertex.x, renderer.flipY ? -vertex.y : vertex.y);
                Vector3 world = renderer.transform.TransformPoint(local);
                if (hasVertex) bounds.Encapsulate(world);
                else bounds = new Bounds(world, Vector3.zero);
                hasVertex = true;
            }
        }
        return hasVertex ? bounds : renderer.bounds;
    }
}
