using UnityEngine;

//--- 2026-07-13 [인텐트 예고 마커] 다음 공격에 영향받을 칸 위에 반투명 펄스 오버레이 (삼키기=점액 연두, 오염=보라).
// 카운트다운 동안 미리 보여줘 카운터플레이(해당 줄 클리어로 회피) 유도. 스프라이트는 절차 생성 — 리소스 막판 교체.
public class TelegraphMark : MonoBehaviour
{
    static Sprite _sprite;
    SpriteRenderer _sr;
    Color _base;

    public static GameObject Create(Transform parent, Vector2Int cell, Color color)
    {
        var go = new GameObject("TelegraphMark");
        go.transform.SetParent(parent);
        go.transform.position = new Vector3(cell.x, cell.y, -0.1f);   // 블록·아이콘보다 앞
        go.transform.localScale = Vector3.one * 1.1f;   //--- 살짝 크게 → 테두리 링이 블록 밖으로 삐져나와 눈에 띔
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetSprite();
        //--- 2026-07-23 색이 흐려서 안 보이던 문제: RGB를 선명하게 끌어올려 사용(원색이 칙칙해도 또렷하게)
        Color vivid = color; float mx = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        if (mx > 0f) vivid = new Color(color.r / mx, color.g / mx, color.b / mx, 1f);
        sr.color = vivid;
        sr.sortingOrder = 20;   // 블록(0)/아이콘(+1)/얼음(+2)/폭탄(+2) 위 — 무조건 최상단
        var tm = go.AddComponent<TelegraphMark>();
        tm._sr = sr;
        tm._base = vivid;
        return go;
    }

    void Update()
    {
        if (_sr == null) return;
        float rate = FxTuning.I != null ? FxTuning.I.telegraphPulseRate : 4f;
        if (rate <= 0f) rate = 4f;
        float t = (Mathf.Sin(Time.time * rate) + 1f) * 0.5f;   // 0~1 펄스
        var c = _base;
        //--- 2026-07-23 약한 소스 알파(0.4) 무시 → 강한 알파로 펄스(테두리 링은 픽셀 알파가 이미 1이라 또렷)
        c.a = Mathf.Lerp(0.7f, 1f, t);
        _sr.color = c;
    }

    // 1칸 크기 둥근 사각형: "굵은 테두리 링(불투명) + 반투명 안쪽 채움" → 영향받을 칸을 액자처럼 감싸 표시
    static Sprite GetSprite()
    {
        if (_sprite != null) return _sprite;
        const int S = 64;
        const float corner = 12f, soft = 2f;
        const float border = 8f;   // 테두리 두께(px)
        const float innerFill = 0.32f;   // 안쪽 채움 알파
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        var px = new Color[S * S];
        float half = S / 2f;
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                // 둥근 사각형 경계까지 부호거리(outside≈0이 테두리 라인)
                float dx = Mathf.Abs(x + 0.5f - half) - (half - corner);
                float dy = Mathf.Abs(y + 0.5f - half) - (half - corner);
                float outside = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f))
                                + Mathf.Min(Mathf.Max(dx, dy), 0f) - corner;
                float a;
                if (outside > soft) a = 0f;                                   // 칸 밖
                else if (outside > -border) a = 1f;                            // 테두리 링(불투명)
                else a = innerFill;                                            // 안쪽 채움(반투명)
                px[y * S + x] = new Color(1f, 1f, 1f, a);
            }
        tex.SetPixels(px);
        tex.Apply();
        _sprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);   // PPU=64 → 1칸
        return _sprite;
    }
}
