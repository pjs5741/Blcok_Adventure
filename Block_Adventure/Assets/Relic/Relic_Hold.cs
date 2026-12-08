public class Relic_Hold : Relic
{
    public override string Name => "예비 주머니";
    public override string Description => "C로 현재 블록을 보관하거나 보관한 블록과 교체한다. C와 V는 한 턴에 합쳐 한 번만 사용할 수 있다.";
    public override string IconResourcePath => "RelicIcons/Hold-v2";

    // 효과는 BlockSpawner.HoldCurrent()에서 보유 여부로 처리 (stats 변경 없음)
}
