using System;

public static class GameEvents
{
    public static event Action OnTurnStart;
    public static event Action OnTurnEnd;
    public static event Action OnMonsterDeath;

    public static void RaiseTurnStart() => OnTurnStart?.Invoke();
    public static void RaiseTurnEnd() => OnTurnEnd?.Invoke();
    public static void RaiseMonsterDeath() => OnMonsterDeath?.Invoke();

    // 새 런/불러오기 전에 이전 런의 유물·보드 구독이 남지 않도록 정리한다.
    public static void Reset()
    {
        OnTurnStart = null;
        OnTurnEnd = null;
        OnMonsterDeath = null;
    }
}
