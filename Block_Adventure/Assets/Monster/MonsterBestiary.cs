using System.Collections.Generic;
using UnityEngine;

public static class MonsterBestiary
{
    const string Prefix = "BlockAdventure.Bestiary.";

    public static bool HasEncountered(string id) =>
        !string.IsNullOrEmpty(id) && PlayerPrefs.HasKey(Prefix + id);

    public static bool HasObserved(string id, MonsterIntent intent) =>
        HasEncountered(id) && PlayerPrefs.HasKey(Prefix + id + "." + intent);

    public static void Observe(string id, MonsterIntent? intent = null)
    {
        if (string.IsNullOrEmpty(id)) return;
        string entry = Prefix + id;
        bool changed = Mark(entry);
        if (intent.HasValue)
            changed |= Mark(entry + "." + intent.Value);
        if (changed) PlayerPrefs.Save();
    }

    static bool Mark(string key)
    {
        if (PlayerPrefs.HasKey(key)) return false;
        PlayerPrefs.SetInt(key, 1);
        return true;
    }

    public static List<MonsterIntent> PatternsFor(MonsterProfile profile)
    {
        var patterns = new List<MonsterIntent>();
        if (profile.mirrorGuardian) patterns.Add(MonsterIntent.Mirror);
        foreach (MonsterIntent intent in profile.intentPool)
            if (!patterns.Contains(intent)) patterns.Add(intent);
        return patterns;
    }

    public static string Counterplay(MonsterIntent intent) => intent switch
    {
        MonsterIntent.RowAttack => "위에 여유를 남겨 두고, 컬러 블록을 섞어 회색 줄을 한 줄씩 지우자.",
        MonsterIntent.ConvertBlocks => "오염 예고가 뜬 구역은 미리 지우거나, 중요한 색 조각을 다른 곳에 놓자.",
        MonsterIntent.Blind => "가림이 오기 전에 빈칸 위치를 봐 두고, 조각이 걸리는 높이로 실제 착지점을 확인하자.",
        MonsterIntent.GravityShift => "왼쪽으로 밀려도 조각을 놓을 공간이 남도록 오른쪽에 여유를 두자.",
        MonsterIntent.GravityShiftRight => "오른쪽으로 밀려도 조각을 놓을 공간이 남도록 왼쪽에 여유를 두자.",
        MonsterIntent.Pivot => "회전 뒤 블록이 옆으로 쏠린다. 판 가장자리에 긴 돌출부를 남기지 말자.",
        MonsterIntent.SelfCleanse => "정화가 지나간 뒤 독과 화상을 다시 쌓거나, 바로 피해가 들어가는 매칭을 노리자.",
        MonsterIntent.Dispel => "공격력 버프는 디스펠 전에 활용하자. 당장 쓸 버프가 없으면 공격 매칭을 우선하자.",
        MonsterIntent.Freeze => "언 블록을 포함해 가로줄을 채우면 해동을 기다리지 않고 지울 수 있다.",
        MonsterIntent.TimeBomb => "폭발 범위를 키우기 전에 폭탄이 들어 있는 가로줄을 완성하자.",
        MonsterIntent.Devour => "삼키기 예고 원 밖에 다음 매칭을 준비하자. 먹을 블록을 줄이면 몬스터가 덜 커진다.",
        MonsterIntent.Mirror => $"왼쪽 금빛 표시를 보고 실제 가로줄을 {Monster.MirrorBreakLines}개 지우자. 거울이 깨지면 보스는 {Monster.StaggerDuration}번 행동을 건너뛰고 받는 피해가 {Monster.StaggerDamage:0.0}배가 된다.",
        _ => ""
    };
}
