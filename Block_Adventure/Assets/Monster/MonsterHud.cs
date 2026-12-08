using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class MonsterHud
{
    const float BadgeY = 2.65f;
    CombatStatusBadge _intent, _poison, _burn;
    static readonly Dictionary<MonsterIntent, Sprite> _intentSprites = new Dictionary<MonsterIntent, Sprite>();

    public void Build(Canvas canvas)
    {
        if (canvas == null || _intent != null) return;
        if (canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
        if (canvas.renderMode == RenderMode.WorldSpace && canvas.worldCamera == null) canvas.worldCamera = Camera.main;

        _intent = new CombatStatusBadge(canvas.transform, "IntentIcon", null, "", "");
        _poison = new CombatStatusBadge(canvas.transform, "Debuff_Poison", Resources.Load<Sprite>("CombatStatusIcons/Poison"), BlockColors.Name(3), BlockColors.Desc(3));
        _burn = new CombatStatusBadge(canvas.transform, "Debuff_Burn", Resources.Load<Sprite>("CombatStatusIcons/Burn"), BlockColors.Name(2), BlockColors.Desc(2));
        _intent.SetVisible(true);
        SetStatus(0, 0, 0, 0);
    }

    public void SetIntent(MonsterIntent intent, bool enraged)
    {
        if (_intent == null) return;
        _intent.Icon.sprite = IntentSprite(intent) ?? PlaceholderSprite.Rainbow;
        _intent.Icon.color = Color.white;
        _intent.Tooltip.title = IntentTitle(intent);
        _intent.Tooltip.body = enraged && intent == MonsterIntent.RowAttack
            ? $"광폭화! 바닥에 회색 줄을 {Tuning.EnrageRows}개 추가한다."
            : IntentDesc(intent);
    }

    public void SetCountdown(int turns)
    {
        if (_intent != null) _intent.Count.text = turns.ToString();
    }

    public void SetMirrorState(int turns, int lines, int threshold, int staggerTurns)
    {
        if (_intent == null) return;
        bool staggered = staggerTurns > 0;
        _intent.Icon.sprite = IntentSprite(MonsterIntent.Mirror) ?? PlaceholderSprite.Rainbow;
        _intent.Icon.color = staggered ? new Color(1f, 0.72f, 0.38f) : Color.white;
        _intent.Count.text = staggered ? staggerTurns.ToString() : $"{lines}/{threshold}";
        _intent.Tooltip.title = staggered ? "그로기" : $"거울 · {turns}턴";
        _intent.Tooltip.body = staggered
            ? "보스가 행동하지 못하고 피해를 1.5배 받습니다."
            : $"오른쪽에는 왼쪽의 반사가 보입니다. 왼쪽의 금빛 표시를 보고 가로줄을 {threshold}개 지우면 거울이 깨집니다.";
    }

    public void SetPivotTrialState(int turns, int lines, int threshold, int staggerTurns)
    {
        if (_intent == null) return;
        bool staggered = staggerTurns > 0;
        _intent.Icon.sprite = IntentSprite(MonsterIntent.Pivot) ?? PlaceholderSprite.Rainbow;
        _intent.Icon.color = staggered ? new Color(1f, 0.72f, 0.38f) : Color.white;
        _intent.Count.text = staggered ? staggerTurns.ToString() : $"{lines}/{threshold} · {turns}턴";
        _intent.Tooltip.title = staggered ? "그로기" : "회전 도전";
        _intent.Tooltip.body = staggered
            ? "보스가 행동하지 못하고 피해를 1.5배 받습니다."
            : $"남은 {turns}턴 동안 보스가 기다립니다. 가로줄을 {threshold}개 지우면 그로기, 실패하면 판이 선 뒤 광폭화합니다.";
    }

    public void SetStatus(int poisonStacks, int poisonOrder, int burnStacks, int burnOrder)
    {
        if (_intent == null) return;
        bool poison = poisonStacks > 0, burn = burnStacks > 0;
        int total = 1 + (poison ? 1 : 0) + (burn ? 1 : 0);
        _intent.Place(0, total, BadgeY);
        _poison.SetVisible(poison);
        _burn.SetVisible(burn);
        if (poison)
        {
            _poison.Place(burn && burnOrder < poisonOrder ? 2 : 1, total, BadgeY);
            _poison.Count.text = poisonStacks.ToString();
        }
        if (burn)
        {
            _burn.Place(poison && poisonOrder <= burnOrder ? 2 : 1, total, BadgeY);
            _burn.Count.text = burnStacks.ToString();
        }
    }

    public static Sprite IntentSprite(MonsterIntent intent)
    {
        if (_intentSprites.TryGetValue(intent, out var s)) return s;
        s = Resources.Load<Sprite>($"IntentIcons/{intent}");   // 아직 없는 건 null → 폴백
        _intentSprites[intent] = s;
        return s;
    }

    public static string IntentTitle(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack         => "줄 추가",
        MonsterIntent.ConvertBlocks     => "블록 변환",
        MonsterIntent.Blind             => "시야 가림",
        MonsterIntent.GravityShift      => "중력 왼쪽",
        MonsterIntent.GravityShiftRight => "중력 오른쪽",
        MonsterIntent.Pivot             => "판 회전",
        MonsterIntent.SelfCleanse       => "정화",
        MonsterIntent.Dispel            => "디스펠",
        MonsterIntent.Freeze            => "얼림",
        MonsterIntent.TimeBomb          => "시한폭탄",
        MonsterIntent.Devour            => "삼키기",
        MonsterIntent.Mirror            => "거울",
        _ => "?"
    };

    public static string IntentDesc(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack         => "바닥에 회색 줄을 추가한다.",
        MonsterIntent.ConvertBlocks     => $"판 {Tuning.ConvertSpotCount}군데를 오염시켜 주변 블록을 회색으로 만든다.",
        MonsterIntent.Blind             => "몇 턴간 쌓인 블록이 보이지 않는다.",
        MonsterIntent.GravityShift      => "몇 턴간 중력이 왼쪽으로 작용한다.",
        MonsterIntent.GravityShiftRight => "몇 턴간 중력이 오른쪽으로 작용한다.",
        MonsterIntent.Pivot             => CoopSession.Active
            ? "판을 90도 회전시킨다."
            : $"판을 눕히고 {Monster.PivotTrialDuration}턴 동안 대기한다. 가로줄 {Monster.PivotTrialGoal}개를 지우면 그로기에 빠지고, 시간이 지나면 판이 선 뒤 광폭화한다.",
        MonsterIntent.SelfCleanse       => "자신의 독·화상을 모두 제거한다.",
        MonsterIntent.Dispel            => "플레이어의 버프(방패·공격 버프)를 모두 제거한다.",
        MonsterIntent.Freeze            => $"블록 {Tuning.FreezeCount}개를 얼린다. 언 블록은 색깔 매칭이 안 되고, 줄 클리어로만 지울 수 있다. {Tuning.FreezeTurns}턴 뒤 녹는다.",
        MonsterIntent.TimeBomb          => $"판에 시한폭탄을 설치한다. {Tuning.TimeBombTurns}턴 안에 줄 클리어 등으로 없애지 못하면 터져서 주변이 회색이 된다.",
        MonsterIntent.Devour            => "쌓인 블록을 원형으로 삼켜 소화해버린다. 삼켜진 자리는 구멍이 되어 줄 완성이 어려워진다.",
        MonsterIntent.Mirror            => "오른쪽에 왼쪽의 반사를 표시합니다. 왼쪽 끝의 금빛 표시를 보고 실제 가로줄을 지워 거울을 깨세요.",
        _ => ""
    };
}
