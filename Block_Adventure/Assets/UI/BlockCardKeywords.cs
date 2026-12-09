using UnityEngine;
using UnityEngine.UI;

public sealed class BlockCardKeywords
{
    public const string SingleUse = "일회성";
    const string SingleUseDescription = "획득 시 아이템 주머니에 들어갑니다. V로 꺼내 Space로 놓으면 하나를 소모합니다. C 홀드와 V 교체는 한 턴에 합쳐 한 번만 할 수 있습니다.";

    readonly Button _effect;
    readonly Button _singleUse;
    int _color;

    public BlockCardKeywords(RectTransform card, Transform parent, Vector2 min, Vector2 max, int fontSize)
    {
        var row = UIBuilder.NewUI("Keywords", parent, typeof(RectTransform), typeof(HorizontalLayoutGroup));
        UIBuilder.SetAnchors((RectTransform)row.transform, min, max);
        var layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 8;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        _effect = CreateLink(row.transform, "Effect", "", fontSize,
            () => TooltipUI.Instance.ShowKeyword(card, BlockColors.Name(_color), BlockColors.Desc(_color)));
        _singleUse = CreateLink(row.transform, "SingleUse", SingleUse, fontSize,
            () => TooltipUI.Instance.ShowKeyword(card, SingleUse, SingleUseDescription));
    }

    public void SetColor(int color)
    {
        _color = color;
        SetLabel(_effect, BlockColors.Name(color));
        _singleUse.gameObject.SetActive(BlockColors.IsConsumable(color));
    }

    static Button CreateLink(Transform parent, string name, string text, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        var button = UIBuilder.Button(parent, name, text, fontSize, onClick, Color.clear);
        button.gameObject.AddComponent<LayoutElement>();
        var label = button.GetComponentInChildren<Text>();
        label.color = new Color(1f, 0.85f, 0.45f);
        label.font = UIFont.Bold;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;

        var underline = UIBuilder.Image(button.transform, "Underline", label.color);
        UIBuilder.SetAnchors(underline.rectTransform, new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.12f));
        underline.raycastTarget = false;
        SetLabel(button, text);
        return button;
    }

    static void SetLabel(Button button, string text)
    {
        var label = button.GetComponentInChildren<Text>(true);
        label.text = text;
        var size = button.GetComponent<LayoutElement>();
        size.preferredWidth = label.preferredWidth + 12f;
        size.preferredHeight = label.fontSize * 1.3f;
    }
}
