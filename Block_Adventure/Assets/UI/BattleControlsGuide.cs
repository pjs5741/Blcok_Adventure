using UnityEngine;
using UnityEngine.UI;

//--- 2026-08-10 전투 화면 왼쪽의 상시 조작 가이드. 처음 하는 플레이어가 키를 추측하지 않도록 이미지+실제 텍스트를 함께 표시한다.
public static class BattleControlsGuide
{
    public static void Create()
    {
        if (GameObject.Find("BattleControlsGuide") != null) return;
        var sprite = Resources.Load<Sprite>("UI/ControlsGuide-v1");
        if (sprite == null) { Debug.LogWarning("조작 가이드 이미지를 찾을 수 없음: UI/ControlsGuide-v1"); return; }

        var canvasGo = new GameObject("BattleControlsGuide", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 25;
        UIScale.Configure(canvasGo.GetComponent<CanvasScaler>());

        // 화면 왼쪽 세로 여백에만 배치. 전투판과 튜토리얼을 가리지 않도록 폭을 제한한다.
        var root = UIBuilder.NewUI("Root", canvasGo.transform, typeof(RectTransform), typeof(CanvasGroup));
        UIBuilder.SetAnchors((RectTransform)root.transform, new Vector2(0.012f, 0.13f), new Vector2(0.245f, 0.86f));
        root.GetComponent<CanvasGroup>().alpha = 0.9f;

        var art = UIBuilder.NewUI("KeyboardArt", root.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.SetAnchors((RectTransform)art.transform, new Vector2(0f, 0f), new Vector2(0.52f, 1f));
        var image = art.GetComponent<Image>(); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;

        MakeLabel(root.transform, "Move", "이동", "방향키", 0.63f, 0.81f);
        MakeLabel(root.transform, "Rotate", "블록 회전", "A  /  S", 0.38f, 0.57f);
        MakeLabel(root.transform, "Drop", "즉시 놓기", "SPACE", 0.12f, 0.31f);

        var hint = UIBuilder.Text(root.transform, "Hint", "블록을 움직여\n색을 맞추고 줄을 완성하세요", 18,
            new Color(0.67f, 0.72f, 0.82f), TextAnchor.UpperCenter);
        UIBuilder.SetAnchors(hint.rectTransform, new Vector2(0.50f, 0f), new Vector2(1f, 0.11f));
        hint.raycastTarget = false;
    }

    static void MakeLabel(Transform parent, string name, string title, string keys, float y0, float y1)
    {
        var titleText = UIBuilder.Text(parent, name + "Title", title, 23, new Color(1f, 0.84f, 0.32f), TextAnchor.LowerCenter);
        UIBuilder.SetAnchors(titleText.rectTransform, new Vector2(0.50f, y0 + (y1 - y0) * 0.48f), new Vector2(1f, y1));
        titleText.font = UIFont.Bold; titleText.raycastTarget = false;
        var keyText = UIBuilder.Text(parent, name + "Keys", keys, 19, Color.white, TextAnchor.UpperCenter);
        UIBuilder.SetAnchors(keyText.rectTransform, new Vector2(0.50f, y0), new Vector2(1f, y0 + (y1 - y0) * 0.48f));
        keyText.raycastTarget = false;
    }
}
