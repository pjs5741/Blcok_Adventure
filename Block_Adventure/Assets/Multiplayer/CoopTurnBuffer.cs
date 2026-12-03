using System.Collections.Generic;

public sealed class CoopTurnBuffer
{
    readonly Dictionary<int, CoopClient.ResolveData> _pending = new Dictionary<int, CoopClient.ResolveData>();

    public int TurnId { get; private set; }
    public CoopClient.ResolveData Current => _pending.TryGetValue(TurnId, out var resolve) ? resolve : null;

    public CoopTurnBuffer(int firstTurnId)
    {
        TurnId = System.Math.Max(1, firstTurnId);
    }

    public bool Receive(CoopClient.ResolveData resolve)
    {
        if (resolve == null) return false;
        // 구 서버는 턴 번호를 보내지 않는다.
        if (resolve.turnId <= 0) resolve.turnId = TurnId;
        if (resolve.turnId < TurnId) return false;

        _pending[resolve.turnId] = resolve;
        return resolve.turnId == TurnId;
    }

    public void Advance()
    {
        _pending.Remove(TurnId);
        TurnId++;
    }
}
