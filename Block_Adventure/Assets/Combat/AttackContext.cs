using System.Collections.Generic;

[System.Flags]
public enum PlacementRelic
{
    None = 0, WideAnvil = 1, ChainFuse = 2, TemperedEdge = 4, Still = 8,
    FilterFlask = 16, StarChain = 32, GlassHeart = 64, BlastCell = 128
}

public class AttackContext
{
    public int comboCount;
    public bool followsColorFall;
    public float damageDealt;
    public PlacementRelic relics;
    public int lineClearCount;
    public Dictionary<int, int> iconMatchCounts = new Dictionary<int, int>();  // iconID → 파괴된 블록 수 (색깔 매칭 + 줄 클리어 합산)
    public int poisonStacks;                                                   // 이 매칭으로 적용할 독 스택
    public int burnStacks;                                                     // 이 매칭으로 적용할 화상 스택
    public bool playerPlacement;
    public int chargeEarned;
    public int shieldCleared;                                                  // 이 매칭으로 깨진 방패 수
    public float lineMultiplier = 1f;                                          // 줄 클리어 멀티줄 배율
    public float damageMultiplier = 1f;                                        // 색깔 효과 배율 (분노 등)
    public bool isDoubleHit;
}
