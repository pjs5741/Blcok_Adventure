using UnityEngine;

//--- 2026-06-29 블록 색(효과 id) 단일 소스. 색/이름/설명/아이콘을 한 곳에서 관리.
// spawner 없는 씬(보상 카드/상점)에서도 정적으로 색·설명을 얻기 위함.
// id: 1=칼 2=화염 3=독약 4=방패 5=폭탄 / 98=금(보물) 99=회색(garbage)
public static class BlockColors
{
    public const int Gold = 98;
    public const int Gray = 99;
    public const int TimeBomb = 97;   //--- 2026-07-09 시한폭탄 (몬스터 패턴)
    public const int Bomb = 5;
    public const int Charge = 6;
    public const int LineCutter = 7;
    public const string LineCutterShape = "Block_I";
    public const int MinEffect = 1, MaxEffect = Charge;   // 카드/스폰에 쓰이는 효과 색 범위

    public static bool IsConsumable(int id) => id is Bomb or LineCutter;

    public static Color Get(int id)
    {
        switch (id)
        {
            case 1: return new Color(0.95f, 0.95f, 0.95f);   // 칼 — 흰색
            case 2: return new Color(0.85f, 0.2f, 0.2f);     // 화염 — 빨강
            case 3: return new Color(0.5f, 0.2f, 0.7f);      // 독약 — 보라
            case 4: return new Color(0.2f, 0.5f, 0.85f);     // 방패 — 파랑
            case 5: return new Color(0.3f, 0.2f, 0.1f);      // 폭탄 — 어두운 갈색
            case Charge: return new Color(0.12f, 0.78f, 0.65f);
            case LineCutter: return new Color(0.98f, 0.38f, 0.68f);
            case Gold: return new Color(1f, 0.84f, 0f);      // 금 블럭 — 노랑
            case Gray: return Color.gray;                     // garbage
            case TimeBomb: return new Color(0.55f, 0.1f, 0.12f);   //--- 2026-07-09 시한폭탄 — 어두운 빨강 (파트너 미니뷰 등)
            default: return Color.white;
        }
    }

    public static string Name(int id) => id switch
    {
        1 => "공격", 2 => "화염", 3 => "독", 4 => "방패", 5 => "폭탄",
        Charge => "충전", LineCutter => "절단", Gold => "보물", Gray => "방해", TimeBomb => "시한폭탄", _ => "?"
    };

    public static string Desc(int id) => id switch
    {
        1 => "줄 제거 또는 색 매칭으로 지워지면 몬스터에게 기본 공격 피해를 준다.",
        //--- 2026-07-01 수치는 Tuning 상수에서 파생(문구-코드 불일치 방지)
        2 => $"블록 1개당 화상 {Tuning.BurnStacksPerBlock}스택. 몬스터 턴 끝에 남은 화상을 전부 소모해 그만큼 피해를 준다.",
        3 => $"블록 1개당 독 {Tuning.PoisonStacksPerBlock}스택. 몬스터 턴 시작에 독 스택만큼 피해를 주고 1스택 줄어든다.",
        4 => $"몬스터가 공격할 때 방패 {Tuning.ShieldPerDelay}스택을 소모할 때마다 공격을 1턴 미룬다.",
        5 => "놓으면 주변 1칸을 파괴한다. 폭발로 지운 일반 블록은 공격이나 상태 효과를 발동하지 않는다.",
        Charge => $"제거 시 충전을 쌓는다(최대 {PlayerStats.MaxCharge}). 가로줄을 채워 지우면 기존 충전을 모두 써서 개당 피해 {PlayerStats.DamagePerCharge}를 준다.",
        LineCutter => "눕혀서 놓으면 세로 4줄, 세워서 놓으면 가로 4줄을 동시에 지운다. 절단 효과 자체는 가로줄 완성으로 세지 않는다.",
        Gold => "줄 클리어/폭탄으로 깨면 골드를 준다.",
        Gray => "색 매칭에 참여하지 않는다. 줄 제거, 폭탄, 절단으로 지울 수 있고, 지워져도 공격 피해를 주지 않는다.",
        TimeBomb => "컬러 블록이 섞인 가로줄을 지우거나 일반 폭탄으로 해체한다. 시간이 지나면 터져 주변 색 블록을 회색으로 바꾼다.",
        _ => ""
    };

    public static string IconName(int id) => id switch
    {
        1 or LineCutter => "Sword", 2 => "Fire", 3 => "Potion", 4 => "Shield", 5 => "Bomb", Charge => "Charge", _ => null
    };

    public static Sprite Icon(int id)
    {
        string n = IconName(id);
        return n == null ? null : Resources.Load<Sprite>($"BlockIcons/{n}");
    }
}
