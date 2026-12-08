using System.Collections;
using UnityEngine;

public partial class Monster
{
    internal const int PivotTrialDuration = 5;
    internal const int PivotTrialGoal = 2;

    public int PivotTrialTurns { get; private set; }
    public int PivotTrialLines { get; private set; }
    public bool UsesPivotTrial => _canEnrage && !CoopSession.Active;

    public IEnumerator StartPivotTrial(BlockGrid grid)
    {
        if (!grid.BeginPivot(addTrialRows: true)) yield break;
        yield return new WaitWhile(() => grid.IsBusy);
        if (IsDead) yield break;

        _intentCooldown[(int)MonsterIntent.Pivot] = Tuning.IntentCooldown;
        PivotTrialTurns = PivotTrialDuration;
        PivotTrialLines = 0;
        RefreshIntent();
        string help = $"판이 누운 동안 보스는 기다립니다. {PivotTrialDuration}턴 안에 가로줄을 {PivotTrialGoal}개 지우면 그로기, 실패하면 광폭화합니다.";
        if (grid.HasPivotTrialRows) help += "\n오른쪽에서 쏟아진 회색 줄은 위쪽 줄부터 채우세요. 도전용 회색 칸은 판이 서면 사라집니다.";
        ContextTutorial.Show("pivot", new Vector3((grid.data.width - 1) / 2f, (grid.data.height - 1) / 2f), 8f, "회전 도전", help);
    }

    public void RegisterPivotTrialLines(int lines)
    {
        if (PivotTrialTurns == 0 || IsDead) return;
        PivotTrialLines = Mathf.Min(PivotTrialGoal, PivotTrialLines + lines);
        RefreshIntent();
    }

    public IEnumerator EndPivotTrialTurn(BlockGrid grid)
    {
        if (PivotTrialTurns == 0 || IsDead) yield break;
        bool passed = PivotTrialLines >= PivotTrialGoal;
        PivotTrialTurns--;
        if (!passed && PivotTrialTurns > 0)
        {
            RefreshIntent();
            yield break;
        }

        PivotTrialTurns = 0;
        yield return grid.RestorePivot();
        if (IsDead) yield break;

        if (passed)
        {
            _staggerTurns = StaggerDuration;
            FloatingDamage.SpawnLabel(transform.position + Vector3.up * 3f, "그로기", new Color(1f, 0.72f, 0.38f));
        }
        else
        {
            ForceNextIntent(MonsterIntent.RowAttack);
            if (!_enraged)
            {
                FloatingDamage.SpawnLabel(transform.position + Vector3.up * 3f, "광폭화", new Color(1f, 0.48f, 0.34f));
                yield return EnrageRoutine();
            }
        }

        RefreshIntent();
    }
}
