using UnityEngine;

public class BlockColor : MonoBehaviour
{
    public int colorID = 0; // 0:비어있음, 1~5: 아이콘 ID, 97:시한폭탄, 98:금, 99:회색 garbage

    //--- 2026-07-09 [몬스터 패턴: 얼림] 빙결 상태. 색은 보이되 색깔 매칭 불가(줄클리어로만 제거), N턴 후 해동.
    public int frozenTurns;
    public bool IsFrozen => frozenTurns > 0;
    Transform _frost;
    static Sprite _frostSprite;

    public void Freeze(int turns)
    {
        var sr = GetComponent<SpriteRenderer>();
        if (sr == null || turns <= 0) return;
        frozenTurns = turns;
        AddFrost(sr);
    }

    // 매 턴 감소. 해동되는 턴이면 true (호출부 로그용)
    public bool TickFrozen()
    {
        if (frozenTurns <= 0) return false;
        frozenTurns--;
        if (frozenTurns > 0) return false;
        RemoveFrost();
        return true;
    }

    void AddFrost(SpriteRenderer block)
    {
        if (_frost != null) return;
        if (_frostSprite == null) _frostSprite = Resources.Load<Sprite>("BlockIcons/FrostOverlay");
        if (_frostSprite == null)
        {
            Debug.LogError("빙결 오버레이 스프라이트를 찾을 수 없습니다.");
            return;
        }
        var go = new GameObject("FrostOverlay", typeof(SpriteRenderer));
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, -0.02f);
        go.transform.localScale = Vector3.one * (1.12f / _frostSprite.bounds.size.x);
        var ice = go.GetComponent<SpriteRenderer>();
        ice.sprite = _frostSprite;
        ice.color = new Color(1f, 1f, 1f, block.color.a);
        ice.enabled = block.enabled;
        ice.sortingLayerID = block.sortingLayerID;
        ice.sortingOrder = block.sortingOrder + 2;
        _frost = go.transform;
    }

    void RemoveFrost()
    {
        if (_frost != null) { Destroy(_frost.gameObject); _frost = null; }
    }

    // 옛 호환
    public void SetColorInfo(int id, Color color)
    {
        SetIconInfo(id, color, null);
    }

    // 배경색 + 아이콘 오버레이 (P&D 스타일)
    public void SetIconInfo(int id, Color bgColor, Sprite iconSprite)
    {
        this.colorID = id;
        frozenTurns = 0;
        RemoveFrost();

        SpriteRenderer mainSr = GetComponent<SpriteRenderer>();
        if (mainSr != null) mainSr.color = bgColor;

        Transform iconChild = transform.Find("IconOverlay");

        if (iconSprite == null)
        {
            if (iconChild != null) Destroy(iconChild.gameObject);
            return;
        }

        if (iconChild == null)
        {
            GameObject iconGo = new GameObject("IconOverlay", typeof(SpriteRenderer));
            iconGo.transform.SetParent(transform, false);
            iconGo.transform.localScale = Vector3.one * 0.75f;
            iconGo.transform.localPosition = new Vector3(0, 0, -0.01f); // 살짝 앞으로
            iconChild = iconGo.transform;
        }

        SpriteRenderer iconSr = iconChild.GetComponent<SpriteRenderer>();
        iconSr.sprite = iconSprite;
        iconSr.color = Color.white;
        if (mainSr != null) iconSr.sortingOrder = mainSr.sortingOrder + 1;
    }
}
