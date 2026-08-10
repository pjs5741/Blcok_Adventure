using UnityEngine;
using UnityEngine.UI;

// MapScene과 GameScene이 같은 던전 키아트를 공유하도록 런타임에 최하단 배경을 만든다.
public static class SceneBackdrop
{
    private const string MapResource = "UI/SceneBackgrounds/MapDungeon-v1";
    private const string BattleResource = "UI/SceneBackgrounds/BattleDungeon-v1";

    public static void CreateMap(Canvas canvas)
    {
        if (canvas == null || canvas.transform.Find("MapDungeonBackdrop") != null) return;

        var sprite = Resources.Load<Sprite>(MapResource);
        if (sprite == null)
        {
            Debug.LogWarning($"맵 배경을 찾을 수 없음: {MapResource}");
            return;
        }

        var go = UIBuilder.NewUI("MapDungeonBackdrop", canvas.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.Stretch((RectTransform)go.transform);
        go.transform.SetAsFirstSibling();

        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = new Color(0.72f, 0.76f, 0.82f, 1f);
        image.raycastTarget = false;
    }

    public static void CreateBattle()
    {
        if (GameObject.Find("BattleDungeonBackdrop") != null) return;

        var sprite = Resources.Load<Sprite>(BattleResource);
        if (sprite == null)
        {
            Debug.LogWarning($"배틀 배경을 찾을 수 없음: {BattleResource}");
            return;
        }

        var go = new GameObject("BattleDungeonBackdrop", typeof(SpriteRenderer), typeof(BattleBackdropFitter));
        var renderer = go.GetComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = new Color(0.68f, 0.72f, 0.78f, 1f);
        renderer.sortingOrder = -100;
    }
}

// Background.cs가 전투 그리드에 맞춰 카메라를 옮긴 뒤에도 배경이 화면을 계속 덮도록 보정한다.
public class BattleBackdropFitter : MonoBehaviour
{
    private SpriteRenderer _renderer;

    void Awake() => _renderer = GetComponent<SpriteRenderer>();
    void LateUpdate() => FitToCamera();

    void FitToCamera()
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic || _renderer == null || _renderer.sprite == null) return;

        float viewHeight = cam.orthographicSize * 2f;
        float viewWidth = viewHeight * cam.aspect;
        Vector2 spriteSize = _renderer.sprite.bounds.size;
        float scale = Mathf.Max(viewWidth / spriteSize.x, viewHeight / spriteSize.y);

        transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, cam.transform.position.z + 20f);
        transform.localScale = new Vector3(scale, scale, 1f);
    }
}
