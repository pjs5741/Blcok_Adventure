using UnityEngine;

// 플레이어의 회피 변위를 같이 적용해 판 회전 중에도 두 아바타의 간격을 유지한다.
[DefaultExecutionOrder(-100)]
public sealed class CoopBuddyMotion : MonoBehaviour
{
    PivotActor _source, _target;
    public void Follow(PivotActor source, PivotActor target) { _source = source; _target = target; }
    void LateUpdate()
    {
        if (_source != null && _target != null) _target.extraOffset = _source.extraOffset;
    }
}
