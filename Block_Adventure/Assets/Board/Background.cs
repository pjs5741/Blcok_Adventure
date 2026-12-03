using UnityEngine;

public class Background : MonoBehaviour
{
    [Header("Target")]
    public BlockGrid targetGrid;

    [Header("Camera Setting")]
    public bool autoCenterCamera = true;
    public float padding = 5f;
    public int cameraDepth = -10;

    bool _initialFitComplete;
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
        _parentBeforePivot = transform.parent;
        transform.SetParent(pivot, true);
    }

    public void EndFramePivot()
    {
        if (_frame == null) return;
        transform.SetParent(_parentBeforePivot, false);
        transform.localRotation = Quaternion.identity;
    }

    void OnDestroy()
    {
        if (_frameSprite != null) Destroy(_frameSprite);
    }

    void LateUpdate()
    {
        if (_initialFitComplete || targetGrid == null) return;
        // Monster.Start에서 보스 스프라이트와 크기를 적용한 다음 첫 화면을 맞춘다.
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
                // ī�޶� ���� �߾��� �ٶ�
                Vector3 worldCenter = transform.parent.TransformPoint(new Vector3(centerX, centerY, cameraDepth));
                var position = new Vector3(worldCenter.x, worldCenter.y, cameraDepth);
                var shake = mainCam.GetComponent<CameraShake>();
                if (shake != null) shake.SetPosition(position);
                else mainCam.transform.position = position;
                //--- 2026-06-24 긴 변 기준으로 줌 고정 → 회전 전후 줌 안 변함(확대 X), 위치만 판 중심 따라감
                // 기존: height만 기준 → 회전 시 height(세로) 줄면 카메라가 당겨져 확대돼버림
                // mainCam.orthographicSize = (targetGrid.data.height / 2f) + padding;
                mainCam.orthographicSize = CameraSizeForBoard(targetGrid.data.width, targetGrid.data.height, mainCam);
            }
        }
    }

    // 가로판 바깥으로 이동한 큰 보스까지 화면에 포함한다. 복구 시 같은 계산으로 원래 줌을 얻는다.
    public float CameraSizeForBoard(int width, int height, Camera camera)
    {
        float size = Mathf.Max(width, height) / 2f + padding;
        Vector3 center = transform.parent.TransformPoint(new Vector3((width - 1) / 2f, (height - 1) / 2f, 0f));
        foreach (var actor in FindObjectsByType<PivotActor>(FindObjectsSortMode.None))
        {
            var sprite = actor.GetComponent<SpriteRenderer>();
            if (sprite == null || !sprite.enabled || sprite.sprite == null) continue;
            Bounds bounds = sprite.bounds;
            Vector3 targetCenter = bounds.center + actor.GapTarget(width) - actor.transform.position;
            const float margin = 1f;
            float halfWidth = Mathf.Abs(targetCenter.x - center.x) + bounds.extents.x + margin;
            float halfHeight = Mathf.Abs(targetCenter.y - center.y) + bounds.extents.y + margin;
            size = Mathf.Max(size, halfWidth / Mathf.Max(camera.aspect, 0.1f), halfHeight);
        }
        return size;
    }
}
