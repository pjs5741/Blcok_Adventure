using UnityEngine;
using UnityEngine.UI;

//--- 2026-08-10 전투 화면 왼쪽의 상시 조작 가이드. 처음 하는 플레이어가 키를 추측하지 않도록 이미지+실제 텍스트를 함께 표시한다.
public static class BattleControlsGuide
{
    public static Text Create()
    {
        var existing = GameObject.Find("BattleControlsGuide");
        if (existing != null) return existing.transform.Find("Root/SwapHint")?.GetComponent<Text>();
        var sprite = Resources.Load<Sprite>("UI/ControlsGuide-v1");
        if (sprite == null) { Debug.LogWarning("조작 가이드 이미지를 찾을 수 없음: UI/ControlsGuide-v1"); return null; }

        var canvasGo = new GameObject("BattleControlsGuide", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 덱 버튼(15000) 바로 아래. 서로 영역은 분리하되 덱 팝업은 항상 가이드보다 위에 둔다.
        canvas.sortingOrder = 14900;
        UIScale.Configure(canvasGo.GetComponent<CanvasScaler>());

        // 플레이어 캐릭터가 화면 좌측 중단에 있으므로 그 옆 열을 쓰지 않는다.
        // 덱 버튼(x=0~11%, y=44~61%) 바로 위인 좌측 상단에 세로로 이어 붙인다.
        var root = UIBuilder.NewUI("Root", canvasGo.transform, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        UIBuilder.SetAnchors((RectTransform)root.transform, new Vector2(0.005f, 0.62f), new Vector2(0.15f, 0.99f));
        root.GetComponent<Image>().color = new Color(0.025f, 0.035f, 0.06f, 0.88f);
        root.GetComponent<Image>().raycastTarget = false;
        root.GetComponent<CanvasGroup>().alpha = 1f;   // 자식 Text까지 흐려지지 않게 불투명 유지

        var art = UIBuilder.NewUI("KeyboardArt", root.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.SetAnchors((RectTransform)art.transform, new Vector2(0.02f, 0.42f), new Vector2(0.98f, 0.99f));
        var image = art.GetComponent<Image>(); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;

        // 이미지 아래에 바로 붙는 단일 설명부. 키캡과 설명이 좌우로 따로 놀지 않도록 한 줄씩 정렬한다.
        MakeLabel(root.transform, "Move", "방향키", "이동", 0.34f, 0.41f);
        MakeLabel(root.transform, "Rotate", "A / S", "회전", 0.27f, 0.34f);
        MakeLabel(root.transform, "Drop", "SPACE", "즉시 놓기", 0.20f, 0.27f);

        var hint = UIBuilder.Text(root.transform, "SwapHint", "C 홀드\nV 주머니", 22, Color.white, TextAnchor.MiddleCenter);
        UIBuilder.SetAnchors(hint.rectTransform, new Vector2(0.04f, 0.025f), new Vector2(0.96f, 0.19f));
        hint.font = UIFont.Bold; hint.raycastTarget = false; AddOutline(hint);
        return hint;
    }

    static void MakeLabel(Transform parent, string name, string keys, string action, float y0, float y1)
    {
        var keyText = UIBuilder.Text(parent, name + "Keys", keys, 24, new Color(1f, 0.86f, 0.34f), TextAnchor.MiddleRight);
        UIBuilder.SetAnchors(keyText.rectTransform, new Vector2(0.035f, y0), new Vector2(0.47f, y1));
        keyText.font = UIFont.Bold; keyText.raycastTarget = false; AddOutline(keyText);
        var actionText = UIBuilder.Text(parent, name + "Action", action, 23, Color.white, TextAnchor.MiddleLeft);
        UIBuilder.SetAnchors(actionText.rectTransform, new Vector2(0.52f, y0), new Vector2(0.98f, y1));
        actionText.font = UIFont.Bold; actionText.raycastTarget = false; AddOutline(actionText);
    }

    static void AddOutline(Text text)
    {
        var outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
        outline.effectDistance = new Vector2(2f, -2f);
        outline.useGraphicAlpha = true;
    }
}
