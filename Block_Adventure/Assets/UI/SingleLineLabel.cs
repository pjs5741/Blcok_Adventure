using UnityEngine;
using UnityEngine.UI;

// 한 줄 이름표는 부모의 가로·세로 크기에 맞춰 글자를 줄인다.
[ExecuteAlways, RequireComponent(typeof(Text))]
public sealed class SingleLineLabel : MonoBehaviour
{
    public int maxFontSize = 40;

    void OnEnable() => Fit();
    void OnRectTransformDimensionsChange() => Fit();

    void Fit()
    {
        var label = GetComponent<Text>();
        if (label == null || label.font == null || string.IsNullOrEmpty(label.text)) return;
        Vector2 size = label.rectTransform.rect.size;
        if (size.x <= 0f || size.y <= 0f) return;
        var settings = label.GetGenerationSettings(Vector2.zero);
        settings.fontSize = maxFontSize;
        settings.resizeTextForBestFit = false;
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        var generator = label.cachedTextGeneratorForLayout;
        float width = generator.GetPreferredWidth(label.text, settings) / label.pixelsPerUnit;
        float height = generator.GetPreferredHeight(label.text, settings) / label.pixelsPerUnit;
        float fit = Mathf.Min(size.x * 0.9f / Mathf.Max(1f, width), size.y * 0.9f / Mathf.Max(1f, height));
        label.fontSize = Mathf.Clamp(Mathf.FloorToInt(maxFontSize * fit), 1, maxFontSize);
    }
}
