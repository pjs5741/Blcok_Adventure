using UnityEngine;
using UnityEngine.UI;

public class PlayerBuffUI : MonoBehaviour
{
    Canvas _canvas;
    Player _player;
    BlockGrid _grid;
    CombatStatusBadge _shield, _attack, _blind, _charge;
    int _lastShield = -1, _lastAttack = -1, _lastBlind = -1, _lastCharge = -1;

    void EnsureBuilt()
    {
        if (_canvas != null) return;
        _player = FindFirstObjectByType<Player>();
        if (_player == null) return;
        _grid = FindFirstObjectByType<BlockGrid>();

        var go = UIBuilder.NewUI("PlayerStatusCanvas", _player.transform, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        _canvas = go.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        _canvas.worldCamera = Camera.main;
        _canvas.sortingOrder = 2;

        const float worldScale = 0.043f;
        const float headOffset = 1.46f;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(100f, 20f);
        Vector3 scale = _player.transform.lossyScale;
        rect.localScale = new Vector3(worldScale / Mathf.Abs(scale.x), worldScale / Mathf.Abs(scale.y), 1f);
        Vector3 position = _player.transform.TransformPoint(Vector3.up * headOffset);
        position.z -= 0.15f;
        rect.SetPositionAndRotation(position, Quaternion.identity);

        _shield = new CombatStatusBadge(rect, "Buff_Shield", Resources.Load<Sprite>("CombatStatusIcons/Shield"), "방패",
            $"턴에 쌓인 방패를 {Tuning.ShieldPerDelay}개마다 소모해 다음 몬스터 공격을 1턴 지연시킨다.");
        _attack = new CombatStatusBadge(rect, "Buff_Attack", Resources.Load<Sprite>("CombatStatusIcons/Attack"), "공격력 버프",
            "누적된 추가 공격력. 몬스터의 디스펠에 당하면 사라진다.");
        _blind = new CombatStatusBadge(rect, "Debuff_Blind", Resources.Load<Sprite>("IntentIcons/Blind"), "시야 가림",
            "숫자가 표시된 턴 동안 쌓인 블록이 가려진다.");
        _charge = new CombatStatusBadge(rect, "Buff_Charge", BlockColors.Icon(BlockColors.Charge), "충전",
            BlockColors.Desc(BlockColors.Charge));
        _lastShield = _lastAttack = _lastBlind = _lastCharge = -1;
    }

    void Update()
    {
        EnsureBuilt();
        if (_canvas == null || _player.stats == null) return;

        int shield = _player.stats.shieldStacks;
        int attack = Mathf.RoundToInt(_player.stats.buffAttack);
        int blind = _grid != null ? _grid.BlindTurnsRemaining : 0;
        int charge = _player.stats.chargeStacks;
        if (shield == _lastShield && attack == _lastAttack && blind == _lastBlind && charge == _lastCharge) return;
        _lastShield = shield;
        _lastAttack = attack;
        _lastBlind = blind;
        _lastCharge = charge;

        int total = (shield > 0 ? 1 : 0) + (attack > 0 ? 1 : 0) + (blind > 0 ? 1 : 0) + (charge > 0 ? 1 : 0);
        int slot = 0;
        Place(_shield, shield, false, total, ref slot);
        Place(_attack, attack, true, total, ref slot);
        Place(_charge, charge, false, total, ref slot);
        Place(_blind, blind, false, total, ref slot);
    }

    static void Place(CombatStatusBadge badge, int value, bool prefix, int total, ref int slot)
    {
        badge.SetVisible(value > 0);
        if (value <= 0) return;
        badge.Place(slot++, total, 0.5f);
        badge.Count.text = prefix ? $"+{value}" : value.ToString();
    }

    void OnEnable()
    {
        if (_canvas != null) _canvas.enabled = true;
    }

    void OnDisable()
    {
        if (_canvas != null) _canvas.enabled = false;
    }

    void OnDestroy()
    {
        if (_canvas != null) Destroy(_canvas.gameObject);
    }
}
