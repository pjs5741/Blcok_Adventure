using UnityEngine;
using UnityEngine.UI;

//--- 2026-07-01 협동: 상대 플레이어 그리드를 화면 우상단 빈 공간에 조그맣게 표시. resolve마다 Render로 갱신.
public class CoopPartnerView : MonoBehaviour
{
    public static CoopPartnerView Instance;

    RectTransform _panel;
    private RectTransform _host;
    private readonly System.Collections.Generic.List<GameObject> _cells = new System.Collections.Generic.List<GameObject>();

    void Awake() { Instance = this; }

    public void Ensure(Transform canvas)
    {
        if (_host != null || canvas == null) return;

        // 우상단 라벨 + 격자 배경
        var panel = UIBuilder.NewUI("CoopPartnerPanel", canvas, typeof(RectTransform), typeof(Image));
        var prt = (RectTransform)panel.transform;
        _panel = prt;
        UIBuilder.SetRect(prt, new Vector2(0.992f, 0.915f),
            new Vector2(0.055f, 0.196f), Vector2.one);
        panel.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.1f, 0.85f);

        var label = UIBuilder.Text(panel.transform, "Label", "상대", 20, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperCenter);
        UIBuilder.SetAnchors(label.rectTransform, new Vector2(0f, 0.88f), new Vector2(1f, 1f));
        label.raycastTarget = false;

        var gridGO = UIBuilder.NewUI("Grid", panel.transform, typeof(RectTransform));
        _host = (RectTransform)gridGO.transform;
        UIBuilder.SetAnchors(_host, new Vector2(0.077f, 0.038f), new Vector2(0.923f, 0.83f));
    }

    public void Render(int[] flat, int width = 11, int height = 21)
    {
        if (_host == null || flat == null || width <= 0 || height <= 0
            || width > 64 || height > 64 || flat.Length != width * height) return;
        UIBuilder.SetRect(_panel, new Vector2(0.992f, 0.915f),
            new Vector2(0.055f * width / 11f, 0.032f + 0.164f * height / 21f), Vector2.one);
        foreach (var g in _cells) if (g != null) { g.SetActive(false); Destroy(g); }
        _cells.Clear();

        for (int i = 0; i < flat.Length; i++)
        {
            int colorID = flat[i];
            if (colorID == 0) continue;
            int x = i % width, y = i / width;
            var img = UIBuilder.Image(_host, "c", BlockColors.Get(colorID));
            img.raycastTarget = false;
            var rt = img.rectTransform;
            UIBuilder.SetAnchors(rt, new Vector2((x + 0.06f) / width, (y + 0.06f) / height),
                new Vector2((x + 0.94f) / width, (y + 0.94f) / height));
            _cells.Add(img.gameObject);
        }
    }
}
