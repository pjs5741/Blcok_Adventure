using UnityEngine;
using UnityEngine.UI;

public sealed class CombatStatusBadge
{
    static readonly Vector2 Size = new Vector2(0.54f, 2.7f);
    const float SlotSpacing = 0.62f;
    public RectTransform Rect { get; }
    public Image Icon { get; }
    public TooltipTarget Tooltip { get; }
    public Text Count { get; }

    public CombatStatusBadge(Transform parent, string name, Sprite sprite, string title, string description)
    {
        var plate = UIBuilder.NewUI(name, parent, typeof(RectTransform), typeof(Image), typeof(TooltipTarget));
        Rect = (RectTransform)plate.transform;
        plate.GetComponent<Image>().color = new Color(0.075f, 0.105f, 0.15f, 1f);
        var outline = plate.AddComponent<Outline>();
        outline.effectColor = new Color(0.35f, 0.46f, 0.55f, 1f);
        outline.effectDistance = new Vector2(1.5f, 1.5f);

        Tooltip = plate.GetComponent<TooltipTarget>();
        Tooltip.title = title;
        Tooltip.body = description;

        Icon = UIBuilder.Image(Rect, "Icon", Color.white);
        Icon.sprite = sprite ?? PlaceholderSprite.Rainbow;
        Icon.preserveAspect = true;
        Icon.raycastTarget = false;
        UIBuilder.SetAnchors(Icon.rectTransform, new Vector2(0.08f, 0.32f), new Vector2(0.92f, 0.94f));

        var numberPlate = UIBuilder.Image(Rect, "NumberPlate", new Color(0.02f, 0.03f, 0.05f, 1f));
        numberPlate.raycastTarget = false;
        UIBuilder.SetAnchors(numberPlate.rectTransform, Vector2.zero, new Vector2(1f, 0.34f));
        Count = UIBuilder.Text(numberPlate.transform, "Count", "", 20, Color.white, TextAnchor.MiddleCenter);
        Count.font = UIFont.Bold;
        Count.raycastTarget = false;
        Count.resizeTextForBestFit = true;
        Count.resizeTextMinSize = 9;
        Count.resizeTextMaxSize = 20;
        plate.SetActive(false);
    }

    public void Place(int slot, int total, float anchorY)
    {
        float x = 0.5f + (slot - (total - 1) * 0.5f) * SlotSpacing;
        UIBuilder.SetRect(Rect, new Vector2(x, anchorY), Size, Vector2.one * 0.5f);
    }

    public void SetVisible(bool visible)
    {
        if (Rect.gameObject.activeSelf != visible) Rect.gameObject.SetActive(visible);
    }
}
