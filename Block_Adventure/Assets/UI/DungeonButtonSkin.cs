using UnityEngine;
using UnityEngine.UI;

public static class DungeonButtonSkin
{
    static Sprite _surface;
    static Sprite _frame;

    public static void Apply(Button button)
    {
        var image = button.GetComponent<Image>();
        if (image == null || image.color.a <= 0f || button.transform.Find("ButtonFrame") != null) return;

        if (_surface == null) _surface = CreateSprite("ButtonPlate", false);
        if (_frame == null) _frame = CreateSprite("ButtonFrame", true);

        image.sprite = _surface;
        image.type = Image.Type.Sliced;
        if (button.targetGraphic == null) button.targetGraphic = image;

        var frame = UIBuilder.Image(button.transform, "ButtonFrame", Color.white);
        frame.transform.SetAsFirstSibling();
        frame.sprite = _frame;
        frame.type = Image.Type.Sliced;
        frame.raycastTarget = false;
    }

    static Sprite CreateSprite(string name, bool frame)
    {
        const int size = 40, border = 10;
        var pixels = new Color32[size * size];
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x);
                int dy = Mathf.Min(y, size - 1 - y);
                int edge = Mathf.Min(Mathf.Min(dx, dy), dx + dy - 5);
                if (edge < 0) continue;

                if (!frame)
                {
                    byte shade = (byte)(145 + y * 2);
                    pixels[y * size + x] = new Color32(shade, shade, shade, 255);
                }
                else if (edge == 0 || edge == 4)
                    pixels[y * size + x] = new Color32(26, 19, 15, 255);
                else if (edge <= 3)
                    pixels[y * size + x] = y >= size / 2
                        ? new Color32(166, 130, 78, 255)
                        : new Color32(100, 76, 47, 255);
                else if (dx >= 5 && dx <= 7 && dy >= 5 && dy <= 7)
                    pixels[y * size + x] = new Color32(204, 162, 97, 255);
            }

        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f,
            0, SpriteMeshType.FullRect, Vector4.one * border);
        sprite.name = name;
        return sprite;
    }
}
