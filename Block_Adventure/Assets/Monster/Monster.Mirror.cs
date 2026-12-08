using System.Collections;
using UnityEngine;

public partial class Monster
{
    internal const int MirrorDuration = 3;
    internal const int MirrorBreakLines = 2;
    internal const int StaggerDuration = 2;
    internal const float StaggerDamage = 1.5f;

    bool _isMirrorGuardian;
    int _mirrorTurns;
    int _mirrorRows;
    int _staggerTurns;
    BlockGrid _mirrorGrid;
    MirrorBossVisual _mirrorVisual;

    public int MirrorTurns => _mirrorTurns;
    public int MirrorRows => _mirrorRows;
    public int StaggerTurns => _staggerTurns;

    void InitMirrorGuardian()
    {
        ClearMirrorBoard();
        _mirrorRows = _staggerTurns = 0;
        if (_mirrorVisual != null)
        {
            _mirrorVisual.gameObject.SetActive(false);
            Destroy(_mirrorVisual.gameObject);
            _mirrorVisual = null;
            spriteRenderer.forceRenderingOff = false;
        }
        if (!_isMirrorGuardian) return;

        _mirrorVisual = MirrorBossVisual.Create(spriteRenderer);
        spriteRenderer.forceRenderingOff = true;
    }

    public IEnumerator CastMirror(BlockGrid grid)
    {
        if (!_isMirrorGuardian || _mirrorTurns > 0 || _staggerTurns > 0 || grid == null) yield break;
        _mirrorVisual.SetPhase(MirrorBossVisual.Phase.Mirror);
        yield return new WaitForSeconds(MirrorBossVisual.WindupTime);
        _mirrorGrid = grid;
        _mirrorTurns = MirrorDuration;
        _mirrorRows = 0;
        grid.SetMirror(true);
        RefreshIntent();
        ContextTutorial.Show("mirror", new Vector3(grid.data.width * 0.69f, grid.data.height * 0.45f, 0f), 7f,
            "오른쪽은 왼쪽의 반사!",
            "착지는 실제 칸에서 판정합니다. 왼쪽 끝에 금빛 표시가 뜨는 곳에 놓아 보세요.\n3턴 안에 가로줄을 2개 지우면 거울이 깨지고 보스가 그로기에 빠집니다.");
    }

    public void RegisterMirrorLines(int lines)
    {
        if (_mirrorTurns == 0 || lines == 0) return;
        _mirrorRows += lines;
        if (_mirrorRows >= MirrorBreakLines)
        {
            if (_mirrorGrid != null) _mirrorGrid.BreakMirror();
            ClearMirrorBoard();
            _staggerTurns = StaggerDuration;
            _mirrorVisual.SetPhase(MirrorBossVisual.Phase.Staggered);
            AudioManager.Play(GameSound.Freeze, 0.85f, 1.4f);
            if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(0.18f, 0.24f);
        }
        RefreshIntent();
    }

    bool TickMirrorBeforeAttack()
    {
        if (_staggerTurns > 0)
        {
            _staggerTurns--;
            if (_staggerTurns == 0)
            {
                _mirrorVisual?.SetPhase(MirrorBossVisual.Phase.Idle);
                PickIntent();
            }
            RefreshIntent();
            return true;
        }

        if (_mirrorTurns > 0)
        {
            _mirrorTurns--;
            if (_mirrorTurns == 0)
            {
                ClearMirrorBoard();
                _mirrorVisual.SetPhase(MirrorBossVisual.Phase.Idle);
            }
            RefreshIntent();
        }
        return false;
    }

    void ClearMirrorBoard()
    {
        if (_mirrorGrid != null) _mirrorGrid.SetMirror(false);
        _mirrorGrid = null;
        _mirrorTurns = 0;
    }

    void OnDestroy() => ClearMirrorBoard();
}
