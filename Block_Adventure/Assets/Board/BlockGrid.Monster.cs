using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Random = UnityEngine.Random;

public partial class BlockGrid
{
    System.Random _patternRandom;
    public void SetPatternSeed(int seed) => _patternRandom = new System.Random(seed);
    int PatternRange(int min, int max) => CoopSession.Active && _patternRandom != null
        ? _patternRandom.Next(min, max) : Random.Range(min, max);
    float PatternValue => CoopSession.Active && _patternRandom != null
        ? (float)_patternRandom.NextDouble() : Random.value;

    public void ShiftAllRowsUp()
    {
        for (int x = 0; x < data.width; x++)
        {
            var top = data.gridArray[x, data.height - 1];
            if (top == null) continue;
            _overflowed = true;
            Destroy(top.gameObject);
            data.gridArray[x, data.height - 1] = null;
        }

        for (int y = data.height - 2; y >= 0; y--)
        {
            for (int x = 0; x < data.width; x++)
            {
                Transform block = data.gridArray[x, y];
                if (block != null)
                {
                    data.gridArray[x, y + 1] = block;
                    data.gridArray[x, y] = null;
                    block.position += new Vector3(0, 1, 0);
                }
            }
        }
    }

    public void ShiftAndCreateRow(int grayColorID, Color grayColor)
    {
        ShiftAllRowsUp();

        int holeIndex = PatternRange(0, data.width);

        for (int x = 0; x < data.width; x++)
        {
            if (x == holeIndex) continue;

            GameObject newBlockObj = spawner.SpawnStaticBlock(x, 0, grayColorID, grayColor);
            newBlockObj.transform.SetParent(this.transform);
            data.gridArray[x, 0] = newBlockObj.transform;
        }

        if (IsBlind) SetGridVisible(false);   // 은폐 중이면 새로 추가된 줄도 가림

        //--- 2026-07-09 컨텍스트 튜토리얼: 첫 회색 줄 생성 순간
        ContextTutorial.Show("gray", new Vector3((data.width - 1) / 2f, 0f, 0f), 3.2f, "회색 블록",
            "회색 블록은 색깔 매칭으로 지울 수 없습니다.\n컬러 블록과 함께 한 줄을 채우면 지워지지만,\n회색 블록만 가득 찬 줄은 남습니다.");
    }

    //--- 2026-06-24 [몬스터 패턴] 은폐: N턴 동안 쌓인 블록을 안 보이게. 안경 유물로 무효.
    private int _blindTurns = 0;
    public bool IsBlind => _blindTurns > 0;
    public int BlindTurnsRemaining => _blindTurns;

    void OnEnable()
    {
        GameEvents.OnTurnStart += TickBlind; GameEvents.OnTurnStart += TickPivot;
        GameEvents.OnTurnStart += TickCoopBlockEffects;
    }
    void OnDisable()
    {
        SetMirror(false);
        GameEvents.OnTurnStart -= TickBlind; GameEvents.OnTurnStart -= TickPivot;
        GameEvents.OnTurnStart -= TickCoopBlockEffects;
    }

    public void ApplyBlind(int turns)
    {
        if (Run.ownedRelics != null && Run.ownedRelics.Any(r => r is Relic_Glasses))
        {
            Debug.Log("🔍 안경 유물 — 은폐 무효");
            return;
        }
        _blindTurns = turns;
        SetGridVisible(false);
        Debug.Log($"🌑 블록 은폐 {turns}턴");
    }

    void TickBlind()
    {
        if (_blindTurns <= 0) return;
        _blindTurns--;
        if (_blindTurns <= 0)
        {
            SetGridVisible(true);
            Debug.Log("🌑 은폐 해제");
        }
    }

    //--- 은폐(Blind)는 sr.enabled 토글이 "확 사라짐"으로 오해받아 → 알파 페이드 보간(FadeGridAlpha)으로 처리.
    Coroutine _gridFadeCo;

    void SetGridVisible(bool visible)
    {
        if (_gridFadeCo != null) StopCoroutine(_gridFadeCo);
        _gridFadeCo = StartCoroutine(FadeGridAlpha(visible ? 1f : 0f));
    }

    // 그리드에 놓인 모든 블록(아이콘 오버레이 포함)의 알파를 부드럽게 목표치로 (rgb는 안 건드림 — 얼음 틴트 등과 공존)
    IEnumerator FadeGridAlpha(float targetA)
    {
        var srs = new List<SpriteRenderer>();
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                Transform cell = data.gridArray[x, y];
                if (cell == null) continue;
                cell.GetComponentsInChildren(true, _srBuf);
                foreach (var sr in _srBuf) { sr.enabled = true; srs.Add(sr); }   // 구버전 enabled=false 잔재 복구
            }

        var startA = new float[srs.Count];
        for (int i = 0; i < srs.Count; i++) startA[i] = srs[i] != null ? srs[i].color.a : targetA;

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(FxTuning.I.blindFadeDuration, 0.01f);
            float lin = Mathf.Clamp01(t);
            for (int i = 0; i < srs.Count; i++)
            {
                if (srs[i] == null) continue;   // 페이드 중 파괴된 블록
                var c = srs[i].color;
                c.a = Mathf.Lerp(startA[i], targetA, lin);
                srs[i].color = c;
            }
            yield return null;
        }
        _gridFadeCo = null;
    }
    static readonly List<SpriteRenderer> _srBuf = new List<SpriteRenderer>();

    //--- 2026-07-13 [인텐트 예고] 다음 공격에 영향받을 칸을 인텐트 선택 시점에 확정 + 마커 표시.
    // 카운트다운 동안 보이므로 플레이어가 대비 가능. 예고 칸의 블록을 미리 지우면 그만큼 회피(카운터플레이).
    readonly List<Vector2Int> _telegraphCells = new List<Vector2Int>();
    readonly List<GameObject> _telegraphMarks = new List<GameObject>();
    Vector2Int _devourCenter;
    bool _hasDevourTelegraph;

    public void ClearTelegraph()
    {
        _telegraphCells.Clear();
        _hasDevourTelegraph = false;
        foreach (var m in _telegraphMarks) if (m != null) Destroy(m);
        _telegraphMarks.Clear();
    }

    // 삼키기 예고: 중심 확정 + 원 범위 전체(빈칸 포함 — "이 영역이 먹힌다")에 점액 마커
    public void TelegraphDevour(float radius)
    {
        ClearTelegraph();
        var filled = new List<Vector2Int>();
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
                if (data.gridArray[x, y] != null) filled.Add(new Vector2Int(x, y));
        _devourCenter = filled.Count > 0
            ? filled[PatternRange(0, filled.Count)]
            : new Vector2Int(data.width / 2, 0);
        _hasDevourTelegraph = true;
        float r2 = radius * radius;
        for (int dx = -Mathf.CeilToInt(radius); dx <= Mathf.CeilToInt(radius); dx++)
            for (int dy = -Mathf.CeilToInt(radius); dy <= Mathf.CeilToInt(radius); dy++)
            {
                if (dx * dx + dy * dy > r2) continue;
                int nx = _devourCenter.x + dx, ny = _devourCenter.y + dy;
                if (!IsValidIndex(nx, ny)) continue;
                AddTelegraphCell(new Vector2Int(nx, ny), FxTuning.I.devourMarkColor);
            }

    }

    //--- 2026-07-13 오염 예고: "작은 원 범위 spots군데" — 오염 가능한 블록 칸을 중심으로 각각 원 범위에 보라 마커.
    // 실행 시 마커 칸에 남아있는 색깔 블록만 오염됨(미리 지우면 회피). 겹치는 칸은 중복 마커 방지.
    public void TelegraphConvert(int spots, float radius)
    {
        ClearTelegraph();
        var candidates = new List<Vector2Int>();
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
                if (data.gridArray[x, y] != null)
                {
                    var bc = data.gridArray[x, y].GetComponent<BlockColor>();
                    if (bc != null && bc.colorID != 99 && bc.colorID != GoldBlockID && bc.colorID != TimeBombID)
                        candidates.Add(new Vector2Int(x, y));
                }
        if (candidates.Count == 0) return;   // 오염할 게 없으면 예고 없음 (실행 시 폴백)

        // 중심 spots개 랜덤 선정 (셔플 후 앞에서부터)
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = PatternRange(0, i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }
        int n = Mathf.Min(spots, candidates.Count);
        var seen = new HashSet<Vector2Int>();
        float r2 = radius * radius;
        for (int s = 0; s < n; s++)
        {
            Vector2Int c = candidates[s];
            for (int dx = -Mathf.CeilToInt(radius); dx <= Mathf.CeilToInt(radius); dx++)
                for (int dy = -Mathf.CeilToInt(radius); dy <= Mathf.CeilToInt(radius); dy++)
                {
                    if (dx * dx + dy * dy > r2) continue;
                    var cell = new Vector2Int(c.x + dx, c.y + dy);
                    if (!IsValidIndex(cell.x, cell.y) || !seen.Add(cell)) continue;
                    AddTelegraphCell(cell, FxTuning.I.corruptMarkColor);
                }
        }
        Debug.Log($"[Telegraph] 오염 예고 마커 {_telegraphMarks.Count}개 ({n}군데)");   //--- 2026-07-23 [진단] 확인 후 삭제
    }

    void AddTelegraphCell(Vector2Int cell, Color color)
    {
        _telegraphCells.Add(cell);
        _telegraphMarks.Add(TelegraphMark.Create(this.transform, cell, color));
    }

    //--- 2026-07-13 [몬스터 패턴] 삼키기(Devour): 원 범위(정수 래스터) 블록을 나선으로 빨아들여 소화(영구 제거).
    // 점액/타이머 없음 — 스택에 구멍이 남는 것 자체가 페널티(자동 중력 없어 줄 완성이 꼬임). 회색 오염(추가형)과 결 분리.
    private bool _devouring = false;
    private int _suckRemaining = 0;

    public IEnumerator ApplyDevour(float radius, System.Action onSwallowed)
    {
        AudioManager.Play(GameSound.Devour);
        //--- 2026-07-13 예고된 중심이 있으면 그 자리(플레이어가 비웠으면 헛삼킴 — 회피 성공), 없으면 랜덤 폴백(협동 등)
        Vector2Int c;
        if (_hasDevourTelegraph)
        {
            c = _devourCenter;
        }
        else
        {
            var filled = new List<Vector2Int>();
            for (int x = 0; x < data.width; x++)
                for (int y = 0; y < data.height; y++)
                    if (data.gridArray[x, y] != null) filled.Add(new Vector2Int(x, y));
            if (filled.Count == 0) { Debug.Log("😋 삼키기 — 먹을 블록 없음"); yield break; }
            c = filled[PatternRange(0, filled.Count)];
        }
        ClearTelegraph();

        _devouring = true;
        var fx = FxTuning.I;

        // 입 위치: 현재 몬스터 기준
        var mon = GameManager.Instance != null && GameManager.Instance.battleManager != null
            ? GameManager.Instance.battleManager.currentMonster : null;
        Vector3 mouth = mon != null
            ? mon.transform.TransformPoint(fx.devourMouthOffset)
            : new Vector3(data.width + 3f, data.height / 2f, 0f);

        // 원 범위 래스터 → 그리드에서 즉시 제거(로직상 사라짐) 후 연출만 진행
        int eaten = 0;
        float r2 = radius * radius;
        for (int dx = -Mathf.CeilToInt(radius); dx <= Mathf.CeilToInt(radius); dx++)
            for (int dy = -Mathf.CeilToInt(radius); dy <= Mathf.CeilToInt(radius); dy++)
            {
                if (dx * dx + dy * dy > r2) continue;
                int nx = c.x + dx, ny = c.y + dy;
                if (!IsValidIndex(nx, ny) || data.gridArray[nx, ny] == null) continue;
                Transform t = data.gridArray[nx, ny];
                data.gridArray[nx, ny] = null;
                _suckRemaining++;
                StartCoroutine(SuckOne(t, mouth, eaten * fx.devourStagger));
                eaten++;
            }
        Debug.Log($"😋 삼키기 — 블록 {eaten}개 소화 (중심 {c.x},{c.y})");

        yield return new WaitUntil(() => _suckRemaining <= 0);   // 전부 입에 들어갈 때까지
        onSwallowed();

        // 꿀꺽 — 몸 부풀었다 복귀
        if (mon != null)
        {
            Vector3 s0 = mon.transform.localScale;
            float t2 = 0f;
            while (t2 < 1f)
            {
                t2 += Time.deltaTime / Mathf.Max(fx.devourGulpDuration, 0.01f);
                float pulse = Mathf.Sin(Mathf.Clamp01(t2) * Mathf.PI);   // 0→1→0
                mon.transform.localScale = s0 * (1f + (fx.devourGulpScale - 1f) * pulse);
                yield return null;
            }
            mon.transform.localScale = s0;
        }
        _devouring = false;

        //--- 2026-07-15 삼킨 만큼 슬라임 성장/강화 (실제 삼킨 개수 전달, 0개면 성장 없음)
        if (mon != null) mon.OnDevoured(eaten);
    }

    // 블록 하나가 나선을 그리며 입으로 빨려 들어감 (자전 + 축소)
    IEnumerator SuckOne(Transform block, Vector3 mouth, float delay)
    {
        var fx = FxTuning.I;
        if (delay > 0f) yield return new WaitForSeconds(delay);
        if (block == null) { _suckRemaining--; yield break; }

        Vector3 start = block.position;
        Vector3 towardMouth = mouth - start;
        float angleToMouth = Mathf.Atan2(towardMouth.y, towardMouth.x);
        float swirlRadius = Mathf.Min(towardMouth.magnitude * 0.15f, 1.6f);
        Vector3 baseScale = block.localScale;

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(fx.devourSuckDuration, 0.01f);
            float lin = Mathf.Clamp01(t);
            if (block == null) break;
            float e = Mathf.SmoothStep(0f, 1f, lin);
            float angle = angleToMouth + e * fx.devourSwirlTurns * Mathf.PI * 2f;
            float radius = Mathf.Sin(e * Mathf.PI) * swirlRadius;
            Vector3 curl = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
            block.position = Vector3.LerpUnclamped(start, mouth, e) + curl;
            block.rotation = Quaternion.Euler(0f, 0f, lin * fx.devourSelfSpin);  // 자전
            block.localScale = baseScale * (1f - lin);                           // 축소(소화)
            yield return null;
        }
        if (block != null) Destroy(block.gameObject);
        _suckRemaining--;
    }

    //--- 2026-07-09 [몬스터 패턴] 얼림: 임의 색깔 블록 N개 빙결 — 색은 보이되 매칭 불가(줄클리어로만), turns턴 후 해동
    public void ApplyFreeze(int count, int turns)
    {
        AudioManager.Play(GameSound.Freeze);
        var cands = new List<BlockColor>();
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                var cell = data.gridArray[x, y];
                if (cell == null) continue;
                var bc = cell.GetComponent<BlockColor>();
                if (bc != null && bc.colorID >= BlockColors.MinEffect && bc.colorID <= BlockColors.MaxEffect && !bc.IsFrozen) cands.Add(bc);
            }
        int n = Mathf.Min(count, cands.Count);
        Vector3 firstPos = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            int pick = PatternRange(0, cands.Count);
            if (i == 0) firstPos = cands[pick].transform.position;
            cands[pick].Freeze(turns);
            cands.RemoveAt(pick);
        }
        Debug.Log($"🧊 블록 {n}개 빙결 ({turns}턴)");

        //--- 2026-07-09 컨텍스트 튜토리얼: 첫 빙결
        if (n == 0) return;
        FloatingDamage.SpawnLabel(firstPos + Vector3.up * 0.5f,
            $"빙결 {turns}턴", new Color(0.7f, 0.94f, 1f), 0.28f);
        ContextTutorial.Show("freeze", firstPos, 2.2f, "얼림!",
            $"얼음 테두리가 있는 블록은 {turns}턴 동안 같은 색끼리 연결되지 않습니다.\n가로줄을 채우면 얼어 있는 동안에도 지울 수 있습니다.");
    }

    void TickCoopBlockEffects()
    {
        if (CoopSession.Active) TickBlockEffects();
    }

    public void TickBlockEffects(bool pauseBombs = false)
    {
        TickFreeze();
        if (!pauseBombs) TickTimeBombs();
    }

    void TickFreeze()
    {
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                var cell = data.gridArray[x, y];
                if (cell == null) continue;
                var bc = cell.GetComponent<BlockColor>();
                if (bc != null && bc.TickFrozen()) Debug.Log("🧊 해동");
            }
    }

    //--- 2026-07-09 [몬스터 패턴] 시한폭탄: 랜덤 열 스택 맨 위에 설치. N턴 내 제거(줄클리어/폭탄) 못 하면 폭발 → 주변 회색화.
    // 플레이어 체력이 없는 게임이라 "그리드 압박"형 페널티. 은폐 중에도 폭탄은 보임(카운터플레이 보장).
    public void ApplyTimeBomb(int turns)
    {
        // 랜덤 순서로 열을 훑어 첫 번째로 자리가 있는 열에 설치 (전부 꽉 찼으면 스킵)
        var cols = Enumerable.Range(0, data.width).OrderBy(_ => PatternValue).ToList();
        foreach (int x in cols)
        {
            int y = data.height - 1;
            while (y >= 0 && data.gridArray[x, y] == null) y--;
            if (++y >= data.height) continue;

            GameObject go = spawner.SpawnStaticBlock(x, y, TimeBombID, FxTuning.I.bombColor);
            go.transform.SetParent(this.transform);
            data.gridArray[x, y] = go.transform;
            go.AddComponent<TimeBombBlock>().Init(turns);
            Debug.Log($"💣 시한폭탄 설치 ({x},{y}) — {turns}턴 내 제거!");

            //--- 2026-07-09 컨텍스트 튜토리얼: 첫 시한폭탄
            ContextTutorial.Show("timebomb", new Vector3(x, y, 0f), 2.2f, "시한폭탄!",
                $"블록을 놓아 가로줄을 지우거나 일반 폭탄으로 맞히면 해체됩니다.\n{turns}턴 안에 해체하지 못하면 주변 색 블록이 회색이 됩니다.");
            return;
        }
        Debug.Log("💣 시한폭탄 설치 실패 — 빈 칸 없음");
    }

    void ShowBombDefused(Transform bomb)
    {
        FloatingDamage.SpawnLabel(bomb.position + Vector3.up * 0.45f,
            "해체", new Color(0.67f, 1f, 0.75f), 0.3f);
    }

    void TickTimeBombs()
    {
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                var cell = data.gridArray[x, y];
                if (cell == null) continue;
                var tb = cell.GetComponent<TimeBombBlock>();
                if (tb != null && tb.Tick()) ExplodeBomb(x, y);
            }
    }

    // 폭발: 반경 내 색깔 블록 회색화(금은 남김) + 폭탄 소멸 + 셰이크
    void ExplodeBomb(int bx, int by)
    {
        AudioManager.Play(GameSound.Bomb);
        var fx = FxTuning.I;
        int r = Tuning.TimeBombRadius;
        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                int nx = bx + dx, ny = by + dy;
                if ((dx == 0 && dy == 0) || !IsValidIndex(nx, ny)) continue;
                var cell = data.gridArray[nx, ny];
                if (cell == null) continue;
                var bc = cell.GetComponent<BlockColor>();
                if (bc == null || bc.colorID == GoldBlockID || bc.colorID == TimeBombID || bc.colorID == 99) continue;
                bc.SetColorInfo(99, Color.gray);   // 회색화
            }

        var bombT = data.gridArray[bx, by];
        data.gridArray[bx, by] = null;
        if (bombT != null) Destroy(bombT.gameObject);
        if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(fx.bombExplodeShakeDuration, fx.bombExplodeShakeStrength);
        Debug.Log($"💥 시한폭탄 폭발 ({bx},{by}) — 주변 회색화");
    }

    //--- 2026-06-24 [몬스터 패턴] 중력방향 전환: 한쪽으로 한 번 밀고 끝 (지속 없음). toLeft=true 왼쪽, false 오른쪽
    public void ApplyGravityShift(bool toLeft) => StartCoroutine(GravityShiftRoutine(toLeft));

    IEnumerator GravityShiftRoutine(bool toLeft)
    {
        AudioManager.Play(GameSound.Gravity);
        _gravityShifting = true;
        ApplyHorizontalGravity(toLeft);
        Debug.Log(toLeft ? "⬅ 중력 왼쪽으로 밀기" : "➡ 중력 오른쪽으로 밀기");
        yield return new WaitForSeconds(dropDuration + 0.1f);   // 보간 이동 끝까지 대기
        _gravityShifting = false;
    }

    //--- 2026-06-24 [몬스터 패턴] 피벗: 판 90도 회전, N턴 후 원복
    private int _pivotTurns = 0;
    private bool _pivotAnimating = false;
    private bool _gravityShifting = false;
    public bool IsPivotAnimating => _pivotAnimating;
    //--- 2026-07-13 삼키기 연출도 대기 대상에 포함
    public bool IsBusy => _pivotAnimating || _gravityShifting || _devouring;   // 그리드 변형 연출 중 다음 단계(스폰) 침범 금지용

    public void ApplyPivot(int turns)
    {
        if (turns > 0) BeginPivot(turns);
    }

    public bool IsPivoted => data.width == BoardHeight && data.height == BoardWidth;

    public bool BeginPivot(int autoReturnTurns = 0, bool addTrialRows = false)
    {
        if (IsPivoted || IsBusy) return false;
        _pivotTurns = autoReturnTurns;
        AudioManager.Play(GameSound.Pivot);
        StartCoroutine(PivotRoutine(ccw: true, addTrialRows: addTrialRows));
        return true;
    }

    readonly HashSet<Transform> _pivotTrialBlocks = new HashSet<Transform>();

    public bool HasPivotTrialRows => _pivotTrialBlocks.Count > 0;

    bool TryFindPivotTrialOpenings(out int bottom, out int lowerGap, out int upperGap)
    {
        var columnHeights = new int[data.width];
        for (int x = 0; x < data.width; x++)
            for (int y = data.height - 1; y >= 0; y--)
                if (data.gridArray[x, y] != null)
                {
                    columnHeights[x] = y + 1;
                    break;
                }

        const int gapSpacing = 4;
        int center = data.width / 2;
        for (bottom = 0; bottom <= data.height - 4; bottom++)
        {
            lowerGap = upperGap = -1;
            int bestDistance = int.MaxValue;
            for (int x = 0; x < data.width; x++)
            {
                if (columnHeights[x] > bottom) continue;
                for (int other = 0; other < data.width; other++)
                {
                    if (Mathf.Abs(x - other) < gapSpacing || columnHeights[other] > bottom + 1) continue;
                    int distance = Mathf.Abs(x - center) + Mathf.Abs(other - center);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    lowerGap = x;
                    upperGap = other;
                }
            }
            if (lowerGap >= 0) return true;
        }
        lowerGap = upperGap = -1;
        return false;
    }

    IEnumerator BuildPivotTrialRows(Transform[,] rows)
    {
        const float revealDuration = 0.22f;
        for (int row = 0; row < rows.GetLength(1); row++)
        {
            for (int x = 0; x < rows.GetLength(0); x++)
            {
                int y = data.height - 1 - x;
                var block = spawner.SpawnStaticBlock(data.width, y, BlockColors.Gray, new Color(0.62f, 0.67f, 0.71f)).transform;
                block.name = "PivotTrialBlock";
                block.SetParent(transform);
                block.position = new Vector3(data.width + 0.15f + row, y, 0f);
                rows[x, row] = block;
            }
        }

        // Give the two rows a clearly visible beat before the board starts to tip.
        yield return new WaitForSeconds(revealDuration);
    }

    IEnumerator PourPivotTrialRows(Transform[,] rows)
    {
        bool hasOpenings = TryFindPivotTrialOpenings(out int bottom, out int lowerGap, out int upperGap);
        var tiles = new List<(Transform block, Vector3 source, Vector3 destination, Vector3 scale, bool lands, float delay)>();
        float end = 0f;
        for (int row = 0; row < rows.GetLength(1); row++)
        {
            int y = bottom + row;
            int gap = row == 0 ? lowerGap : upperGap;
            for (int x = data.width - 1; x >= 0; x--)
            {
                var block = rows[x, row];
                bool lands = hasOpenings && x != gap && data.gridArray[x, y] == null;
                int landingY = y;
                if (!lands)
                {
                    landingY = data.height - 1;
                    while (landingY >= 0 && data.gridArray[x, landingY] == null) landingY--;
                    landingY++;
                }

                float delay = row * 0.12f + (data.width - 1 - x) * 0.009f;
                tiles.Add((block, block.position, new Vector3(x, landingY, 0f), block.localScale, lands, delay));
                end = Mathf.Max(end, delay);
            }
        }

        const float fallDuration = 0.46f;
        end += fallDuration;
        for (float elapsed = 0f; elapsed < end; elapsed += Time.deltaTime)
        {
            foreach (var tile in tiles)
            {
                if (elapsed < tile.delay) continue;
                float t = Mathf.Clamp01((elapsed - tile.delay) / fallDuration);
                tile.block.position = Vector3.Lerp(tile.source, tile.destination, t * t);
                if (!tile.lands) tile.block.localScale = tile.scale * (1f - Mathf.InverseLerp(0.65f, 1f, t));
            }
            yield return null;
        }

        foreach (var tile in tiles)
        {
            if (!tile.lands)
            {
                Destroy(tile.block.gameObject);
                continue;
            }

            tile.block.position = tile.destination;
            data.gridArray[(int)tile.destination.x, (int)tile.destination.y] = tile.block;
            _pivotTrialBlocks.Add(tile.block);
        }
    }

    void ClearPivotTrialRows()
    {
        if (_pivotTrialBlocks.Count == 0) return;
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                var block = data.gridArray[x, y];
                if (block == null || !_pivotTrialBlocks.Contains(block)) continue;
                data.gridArray[x, y] = null;
                Destroy(block.gameObject);
            }
        _pivotTrialBlocks.Clear();
    }

    public IEnumerator RestorePivot()
    {
        while (IsBusy) yield return null;
        if (!IsPivoted) yield break;
        ClearPivotTrialRows();
        _pivotTurns = 0;
        yield return PivotRoutine(ccw: false);
    }

    void TickPivot()
    {
        if (_pivotTurns > 0 && --_pivotTurns == 0 && IsPivoted)
            StartCoroutine(PivotRoutine(ccw: false));
    }

    //--- 2026-07-01 씬 직렬화 값(0.4)이 Tuning 기본값(0.6)을 덮어쓰던 문제 → 파생 프로퍼티로 고정(직렬화 무시)
    //--- 2026-07-09 연출 값 FxTuning 에셋으로 이동 (실시간 튜닝)
    private float pivotDuration => FxTuning.I.pivotDuration;   // 판 90도 회전 시간

    //--- 2026-07-09 A안 연출로 개편: ① 예고 삐걱 흔들림 → ② 가속(EaseIn) 넘어짐 → ③ 착지 쿵(셰이크+스쿼시).
    // 전투 배경은 고정하고 보드 바탕과 프레임만 블록과 함께 회전시킨다.
    // 시작 전 CancelBlockMoves()로 진행 중 낙하 보간 강제 완료(회전 중 블록 튀는 프레임 방지).
    // 전체 블록을 임시 부모(모서리축)에 묶어 90도 회전 보간 + 카메라가 판을 따라감. 끝나면 데이터 회전 확정 후 새 중심으로 재정렬.
    IEnumerator PivotRoutine(bool ccw, bool addTrialRows = false)
    {
        _pivotAnimating = true;

        CancelBlockMoves();   //--- 2026-07-09 낙하 보간과 회전 충돌 방지

        Transform[,] trialRows = null;
        if (addTrialRows && spawner != null)
        {
            trialRows = new Transform[data.height, 2];
            yield return BuildPivotTrialRows(trialRows);
        }

        //--- 2026-06-26 고정점 회전(미끄러짐/재정렬 +20 없이 제자리서 90도 돌아 원점 안착)
        float pc = (ccw ? data.height - 1 : data.width - 1) / 2f;   // 고정점: 슬라이드 없이 새 격자에 정확히 안착
        Vector3 pivot = new Vector3(pc, pc, 0);

        //--- [회피] 판 회전 동안 플레이어 뒤로 물러남 / 복귀
        var player = FindFirstObjectByType<Player>();
        if (player != null) { if (ccw) player.Dodge(); else player.DodgeReturn(); }

        //--- 2026-06-29 액터 간격 이동을 회전과 동시에 (회전 후가 아니라) → "판에 합쳐졌다 물러남" 2단계 제거.
        // 회전 후 보드 폭 = 현재 data.height(스왑됨). 왼쪽(플레이어)은 안 움직이고, 가로판서 오른쪽(몬스터)만 비켜남.
        int newWidth = data.height;
        float actorDur = pivotDuration + (ccw ? FxTuning.I.pivotShakeDuration : 0f);   // 흔들림 포함 총 시간에 맞춤
        foreach (var a in FindObjectsByType<PivotActor>(FindObjectsSortMode.None)) a.MoveToGap(actorDur, newWidth);

        GameObject root = new GameObject("PivotRoot");
        root.transform.position = pivot;
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
                if (data.gridArray[x, y] != null) data.gridArray[x, y].SetParent(root.transform);

        if (trialRows != null)
            foreach (var block in trialRows)
                block.SetParent(root.transform);

        var bgComp = FindFirstObjectByType<Background>();

        float eAng = ccw ? 90f : -90f;

        // 카메라: 현재 → 회전 후 그리드 중심(width/height 스왑)으로 부드럽게 보간
        Camera cam = Camera.main;
        var cameraShake = cam != null ? cam.GetComponent<CameraShake>() : null;
        Vector3 camStart = cameraShake != null ? cameraShake.Position
            : cam != null ? cam.transform.position : Vector3.zero;
        float cameraSizeStart = cam != null ? cam.orthographicSize : 0f;
        var fallbackCenter = new Vector3((data.height - 1) * 0.5f, (data.width - 1) * 0.5f, camStart.z);
        var cameraEnd = cam != null && bgComp != null
            ? bgComp.CameraFrameForBoard(data.height, data.width, cam) : (position: fallbackCenter, size: cameraSizeStart);
        if (bgComp != null) bgComp.BeginFramePivot(root.transform);

        // ① 예고: 삐걱 흔들림 (넘어질 때만 — 원복은 예고 없이 부드럽게 일어남)
        var fx = FxTuning.I;
        if (ccw)
        {
            float st = 0f;
            while (st < fx.pivotShakeDuration)
            {
                st += Time.deltaTime;
                float grow = st / fx.pivotShakeDuration;   // 점점 크게 삐걱
                float ang = Mathf.Sin(st * fx.pivotShakeFreq) * fx.pivotShakeAngle * grow;
                root.transform.rotation = Quaternion.Euler(0, 0, ang);
                yield return null;
            }
        }

        // ② 회전: 넘어짐은 가속 커브(무게감), 일어서기는 감속 커브. 커브는 FxTuning 에셋에서 조정. 카메라는 균일하게 SmoothStep.
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(pivotDuration, 0.01f);
            float lin = Mathf.Clamp01(t);
            float e = Mathf.Clamp01((ccw ? fx.pivotFallCurve : fx.pivotRiseCurve).Evaluate(lin));
            root.transform.rotation = Quaternion.Euler(0, 0, Mathf.Lerp(0f, eAng, e));
            Vector3 cameraPosition = Vector3.Lerp(camStart, cameraEnd.position, Mathf.SmoothStep(0f, 1f, lin));
            if (cameraShake != null) cameraShake.SetPosition(cameraPosition);
            else if (cam != null) cam.transform.position = cameraPosition;
            if (cam != null) cam.orthographicSize = Mathf.Lerp(cameraSizeStart, cameraEnd.size, Mathf.SmoothStep(0f, 1f, lin));
            yield return null;
        }

        // 데이터 회전 확정 + 블록 정수좌표 snap (고정점 회전이라 이미 데이터 위치)
        RotateGridData(ccw);
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
            {
                var c = data.gridArray[x, y];
                if (c == null) continue;
                c.SetParent(this.transform);
                c.position = new Vector3(x, y, 0);
                c.rotation = Quaternion.identity;
            }

        if (trialRows != null)
            foreach (var block in trialRows)
            {
                block.SetParent(transform);
                block.rotation = Quaternion.identity;
            }

        if (bgComp != null) bgComp.EndFramePivot();
        Destroy(root);

        // 배경/카메라 최종 정렬 (camEnd와 동일 위치라 점프 없음)
        if (bgComp != null) bgComp.ResizeAndReposition();

        // 미리보기/홀드 갱신
        if (spawner != null) spawner.RefreshVisuals();

        // ③ 쿵: 착지 카메라 셰이크 + 판 스쿼시(바닥 기준 살짝 눌렸다 복원) — 넘어질 때만
        if (ccw)
        {
            if (CameraShake.Instance != null)
                CameraShake.Instance.TriggerShake(fx.pivotLandShakeDuration, fx.pivotLandShakeStrength);
            yield return LandBounce();
        }
        yield return FlowAfterPivot();
        yield return ResolveMatches();
        if (trialRows != null)
        {
            var monster = GameManager.Instance?.battleManager?.currentMonster;
            if (monster != null && !monster.IsDead)
                yield return PourPivotTrialRows(trialRows);
            else
                foreach (var block in trialRows)
                    Destroy(block.gameObject);
        }

        if (ccw && _pivotTurns > 0)
        {
            //--- 2026-07-09 컨텍스트 튜토리얼: 첫 판 회전 (연출 다 끝난 뒤 — 회전 중 멈추면 이상함)
            ContextTutorial.Show("pivot", new Vector3((data.width - 1) / 2f, (data.height - 1) / 2f, 0f),
                Mathf.Max(data.width, data.height) * 0.45f, "판 회전!",
                "판이 넘어질 때와 다시 설 때 블록이 굴러떨어집니다.\n낙하가 끝나면 완성된 줄과 색 매칭이 터집니다.");
        }

        _pivotAnimating = false;
    }

    IEnumerator FlowAfterPivot()
    {
        var moves = new List<(Transform block, Vector3 from, Vector3 to)>();
        for (int step = 0; ; step++)
        {
            moves.Clear();
            // Visit the lower rows first so each block moves at most once per step.
            for (int y = 1; y < data.height; y++)
            {
                for (int x = 0; x < data.width; x++)
                {
                    Transform block = data.gridArray[x, y];
                    if (block == null) continue;

                    var from = new Vector2Int(x, y);
                    Vector2Int to = PivotSandStep(from);
                    if (to == from) continue;

                    data.gridArray[x, y] = null;
                    data.gridArray[to.x, to.y] = block;
                    moves.Add((block, new Vector3(x, y, 0), new Vector3(to.x, to.y, 0)));
                }
            }

            if (moves.Count == 0) yield break;
            float duration = Mathf.Max(0.085f, 0.16f - step * 0.015f);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float progress = elapsed / duration;
                foreach (var move in moves)
                    move.block.position = Vector3.Lerp(move.from, move.to, progress);
                yield return null;
            }
            foreach (var move in moves) move.block.position = move.to;
        }
    }

    Vector2Int PivotSandStep(Vector2Int cell)
    {
        int below = cell.y - 1;
        if (data.gridArray[cell.x, below] == null) return new Vector2Int(cell.x, below);

        for (int direction = -1; direction <= 1; direction += 2)
        {
            int side = cell.x + direction;
            if (IsValidIndex(side, cell.y) && data.gridArray[side, cell.y] == null && data.gridArray[side, below] == null)
                return new Vector2Int(side, below);
        }
        return cell;
    }

    //--- 2026-07-09 착지 스쿼시: 그리드 전체(원점=바닥 기준)를 세로로 살짝 눌렀다 복원 — "쿵" 무게감
    IEnumerator LandBounce()
    {
        var fx = FxTuning.I;
        Vector3 baseScale = transform.localScale;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / Mathf.Max(fx.pivotBounceDuration, 0.01f);
            float lin = Mathf.Clamp01(t);
            // 눌림(squash)에서 출발해 1로 복원
            float y = Mathf.Lerp(fx.pivotBounceSquash, 1f, Mathf.SmoothStep(0f, 1f, lin));
            transform.localScale = new Vector3(baseScale.x, baseScale.y * y, baseScale.z);
            yield return null;
        }
        transform.localScale = baseScale;
    }

    void RotateGridData(bool ccw)
    {
        int oldW = data.width, oldH = data.height;
        Transform[,] old = data.gridArray;
        int newW = oldH, newH = oldW;
        Transform[,] rot = new Transform[newW, newH];

        for (int x = 0; x < oldW; x++)
            for (int y = 0; y < oldH; y++)
            {
                if (old[x, y] == null) continue;
                int nx, ny;
                if (ccw) { nx = oldH - 1 - y; ny = x; }       // 반시계
                else     { nx = y; ny = oldW - 1 - x; }       // 시계(원복)
                rot[nx, ny] = old[x, y];
            }

        data.gridArray = rot;
        data.width = newW;
        data.height = newH;

        //--- 2026-07-13 인텐트 예고 칸도 같은 공식으로 리매핑 + 마커 위치 갱신 (원복 중 예고가 어긋나지 않게)
        for (int i = 0; i < _telegraphCells.Count; i++)
        {
            var p = _telegraphCells[i];
            _telegraphCells[i] = ccw ? new Vector2Int(oldH - 1 - p.y, p.x) : new Vector2Int(p.y, oldW - 1 - p.x);
            if (i < _telegraphMarks.Count && _telegraphMarks[i] != null)
                _telegraphMarks[i].transform.position = new Vector3(_telegraphCells[i].x, _telegraphCells[i].y, -0.05f);
        }
        if (_hasDevourTelegraph)
            _devourCenter = ccw ? new Vector2Int(oldH - 1 - _devourCenter.y, _devourCenter.x)
                                : new Vector2Int(_devourCenter.y, oldW - 1 - _devourCenter.x);
    }
}
