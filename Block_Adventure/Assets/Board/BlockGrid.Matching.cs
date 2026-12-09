using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public partial class BlockGrid
{
    (Transform piece, (bool vertical, int first, int last) target)? _placedLineCut;
    readonly List<Transform> _residueMarks = new();
    bool _residuePrepared;
    int _placementChain, _placementLines;
    float _placementDamage;
    PlacementRelic _placementRelics;

    public void RecordCoopPlacement(float damage)
        => Run.stats?.bestPlacement?.Consider(_placementChain, _placementLines, damage, _placementRelics);

    public void PrepareResidueMarks()
    {
        if (_residuePrepared) return;
        // 보드 오른쪽에 가까운 기존 컬러 칸부터 최대 세 칸을 표시한다.
        for (int y = 0; y < data.height && _residueMarks.Count < 3; y++)
            for (int x = data.width - 1; x >= 0 && _residueMarks.Count < 3; x--)
            {
                var block = data.gridArray[x, y];
                if (block == null || GetColorID(block) is < BlockColors.MinEffect or > BlockColors.MaxEffect) continue;
                _residueMarks.Add(block);
                var marker = new GameObject("ResidueMark", typeof(SpriteRenderer));
                marker.transform.SetParent(block, false);
                marker.transform.localPosition = new Vector3(0, 0, -0.1f);
                marker.transform.localScale = Vector3.one * 0.76f;
                var renderer = marker.GetComponent<SpriteRenderer>();
                renderer.sprite = GetResidueMarkSprite();
                renderer.sortingOrder = 12;
                renderer.color = new Color(1f, 0.76f, 0.26f);
            }
        _residuePrepared = _residueMarks.Count > 0;
    }

    static Sprite _residueMarkSprite;
    static Sprite GetResidueMarkSprite()
    {
        if (_residueMarkSprite != null) return _residueMarkSprite;
        const int size = 16;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x), dy = Mathf.Min(y, size - 1 - y);
                if (Mathf.Min(dx, dy) < 2 && Mathf.Max(dx, dy) < 6)
                    pixels[x + y * size] = new Color32(255, 255, 255, 255);
            }
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        _residueMarkSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, size);
        return _residueMarkSprite;
    }

    public int ResolveDeathResidue()
    {
        if (!_residuePrepared) return -1;
        int left = 0;
        foreach (var mark in _residueMarks)
        {
            if (mark == null) continue;
            var cell = Vector2Int.RoundToInt(mark.position);
            if (!IsValidIndex(cell.x, cell.y) || data.gridArray[cell.x, cell.y] != mark) continue;
            var block = mark.GetComponent<BlockColor>();
            if (block == null) continue;
            block.SetColorInfo(BlockColors.Gray, Color.gray);
            var marker = mark.Find("ResidueMark");
            if (marker != null) Destroy(marker.gameObject);
            left++;
        }

        _residueMarks.Clear();
        _residuePrepared = false;
        return left;
    }

    //--- 2026-06-29 금 블럭(보물): 깨질 때 골드 지급. 회색(99)과 달리 줄 클리어 가능(non-gray 취급), 색매칭 X, 데미지 X.
    public const int GoldBlockID = 98;
    public const int GoldBlockValue = 6;   // 금 블럭 1개당 골드
    //--- 2026-07-09 시한폭탄 블록: 줄 클리어 가능(non-gray 취급), 색매칭 X, 데미지 X. N턴 내 제거 못 하면 폭발(주변 회색화).
    public const int TimeBombID = 97;

    //--- 2026-07-13 오염 개편: "블록 N개" → "작은 원 범위 N군데". 예고(텔레그래프) 칸 우선 사용(미리 지우면 회피),
    // 예고가 없으면(협동 등) 같은 로직으로 즉석 선정.
    // (구) public void ConvertRandomBlocksToGray(int count) — 랜덤 블록 count개 개별 오염 → 범위형으로 대체됨
    public void ApplyCorruption(int spots, float radius)
    {
        if (!(_telegraphCells.Count > 0 && !_hasDevourTelegraph))
            TelegraphConvert(spots, radius);   // 예고 없이 실행된 경우 즉석 선정 (같은 규칙)

        int hit = 0;
        foreach (var cell in _telegraphCells)
        {
            var t = data.gridArray[cell.x, cell.y];
            if (t == null) continue;   // 플레이어가 미리 지움 → 회피
            var tbc = t.GetComponent<BlockColor>();
            if (tbc != null && tbc.colorID != 99 && tbc.colorID != GoldBlockID && tbc.colorID != TimeBombID)
            { tbc.SetColorInfo(99, Color.gray); hit++; }
        }
        ClearTelegraph();
        Debug.Log($"🟪 오염 {hit}칸 (예고 회피분 제외)");
    }

    // 멀티줄 보너스 배율 (블록 수는 줄마다 이미 늘어나므로 배율은 과하지 않게. 1줄도 0.3→1.0로 정상 데미지)
    static float GetLineMultiplier(int lineCount)
    {
        switch (lineCount)
        {
            case 0: return 0f;
            case 1: return 1.0f;
            case 2: return 1.2f;
            case 3: return 1.5f;
            case 4: return 2.0f;
            default: return 2.5f; // 5줄 이상
        }
    }

    public IEnumerator ProcessTurn()
    {
        yield return new WaitForSeconds(0.05f);

        _placementChain = _placementLines = 0;
        _placementDamage = 0f;
        _placementRelics = PlacementRelic.None;
        CoopLastAttackDmg = 0f;   //--- 2026-07-06 협동: 이번 턴 공격 데미지 누적(연출은 resolve에서)

        // 락 직후 폭탄 자동 폭발 (반경1 AoE) — 줄/색매칭 검사 전에 먼저 처리
        yield return StartCoroutine(ExplodeBombs());
        var cut = _placedLineCut;
        _placedLineCut = null;
        yield return ResolveMatches(playerPlacement: true, cut: cut);
        if (!CoopSession.Active && Run.stats != null)
        {
            Run.stats.bestPlacement ??= new PlacementHighlight();
            Run.stats.bestPlacement.Consider(_placementChain, _placementLines, _placementDamage, _placementRelics);
        }
    }

    bool TryGetLineCut(Transform piece, out (bool vertical, int first, int last) target)
    {
        target = default;
        if (piece.childCount != 4 || GetColorID(piece.GetChild(0)) != BlockColors.LineCutter) return false;

        var first = new Vector2Int(int.MaxValue, int.MaxValue);
        var last = new Vector2Int(int.MinValue, int.MinValue);
        foreach (Transform child in piece)
        {
            var cell = Vector2Int.RoundToInt(child.position);
            if (!IsValidIndex(cell.x, cell.y)) return false;
            first = Vector2Int.Min(first, cell);
            last = Vector2Int.Max(last, cell);
        }

        if (first.y == last.y && last.x - first.x == piece.childCount - 1)
            target = (true, first.x, last.x);
        else if (first.x == last.x && last.y - first.y == piece.childCount - 1)
            target = (false, first.y, last.y);
        else
            return false;
        return true;
    }

    void AddLineCutBlocks(HashSet<Transform> targets, Transform piece, (bool vertical, int first, int last) cut)
    {
        int length = cut.vertical ? data.height : data.width;
        for (int lane = cut.first; lane <= cut.last; lane++)
            for (int i = 0; i < length; i++)
            {
                Transform block = cut.vertical ? data.gridArray[lane, i] : data.gridArray[i, lane];
                if (block != null) targets.Add(block);
            }

        // A bomb resolves before line cutting and may drop surviving cutter cells.
        if (piece == null) return;
        foreach (Transform child in piece)
        {
            var cell = Vector2Int.RoundToInt(child.position);
            if (IsValidIndex(cell.x, cell.y) && data.gridArray[cell.x, cell.y] == child)
                targets.Add(child);
        }
    }

    IEnumerator ResolveMatches(bool playerPlacement = false, (Transform piece, (bool vertical, int first, int last) target)? cut = null)
    {
        bool hasEvent;
        bool colorFall = false;
        comboCount = 0;
        currentDamageMultiplier = 1f;
        do
        {
            hasEvent = false;

            HashSet<Transform> lineBlocks = GetLineClearBlocks(allowTimeBomb: playerPlacement);
            HashSet<Transform> matchBlocks = GetColorMatchBlocks(data.gridArray);

            bool isCut = cut.HasValue;
            if (cut is { } placed)
            {
                AddLineCutBlocks(lineBlocks, placed.piece, placed.target);
                cut = null;
            }
            HashSet<Transform> allToDestroy = new HashSet<Transform>(lineBlocks);
            allToDestroy.UnionWith(matchBlocks);

            // 폭탄은 매칭이 아니라 락(내려놓기) 시점에 자동 폭발(ExplodeBombs)한다.

            if (allToDestroy.Count > 0)
            {
                hasEvent = true;
                comboCount++;

                AttackContext ctx = new AttackContext {
                    comboCount = comboCount, playerPlacement = playerPlacement,
                    followsColorFall = playerPlacement && colorFall && matchBlocks.Count > 0 &&
                        (_placementRelics & PlacementRelic.ChainFuse) == 0
                };

                for (int y = 0; y < data.height; ++y)
                    if (IsLineClearable(data.gridArray, y, allowTimeBomb: playerPlacement)) ctx.lineClearCount++;
                if (ctx.lineClearCount > 0)
                {
                    var monster = GameManager.Instance?.battleManager?.currentMonster;
                    if (IsMirrored) monster?.RegisterMirrorLines(ctx.lineClearCount);
                    if (playerPlacement && IsPivoted) monster?.RegisterPivotTrialLines(ctx.lineClearCount);
                }

                ctx.lineMultiplier = GetLineMultiplier(isCut ? Mathf.Max(1, ctx.lineClearCount) : ctx.lineClearCount);
                ctx.isDoubleHit = (lineBlocks.Count > 0 && matchBlocks.Count > 0);
                if (ctx.isDoubleHit) AudioManager.Play(GameSound.DoubleMatch);
                else if (ctx.lineClearCount > 0 || isCut) AudioManager.Play(GameSound.LineMatch);
                else AudioManager.Play(GameSound.ColorMatch);
                if (comboCount > 1) AudioManager.Play(GameSound.Combo, Mathf.Min(1f, 0.45f + comboCount * 0.1f), 1f + (comboCount - 1) * 0.06f);

                float perBlock = playerStats.EffectiveDamage / playerStats.matchThreshold;   //--- 2026-07-01 공격 버프 포함
                float comboMult = 1.0f + comboCount * playerStats.comboMultiplier;

                int shieldFromColor = 0, shieldFromLine = 0;
                int poisonFromColor = 0, poisonFromLine = 0;
                int burnFromColor = 0, burnFromLine = 0;
                int chargeFromColor = 0, chargeFromLine = 0;
                float colorBlockDamage = 0f;
                float lineBlockDamage = 0f;

                //--- 2026-07-09 색매칭/줄클리어에 복붙돼 있던 동일 스위치문 → TallyIcon 헬퍼로 통합 (리팩토링)
                // 금 블럭도 두 경로 모두 데미지 X로 통일 (기존엔 색매칭 경로에서만 default로 데미지가 들어갈 수 있었음)
                // 색깔 매칭 블록 — 풀 효과
                foreach (Transform block in matchBlocks)
                {
                    int icon = GetColorID(block);
                    AddCount(ctx.iconMatchCounts, icon);
                    colorBlockDamage += TallyIcon(icon, perBlock, ref burnFromColor, ref poisonFromColor, ref shieldFromColor, ref chargeFromColor);
                }

                // 줄 클리어 전용 블록 (색깔 매칭 미포함) — 감소 효과
                HashSet<Transform> lineOnly = new HashSet<Transform>(lineBlocks);
                lineOnly.ExceptWith(matchBlocks);

                foreach (Transform block in lineOnly)
                {
                    if (_pivotTrialBlocks.Contains(block)) continue;
                    int icon = GetColorID(block);
                    AddCount(ctx.iconMatchCounts, icon);
                    lineBlockDamage += TallyIcon(icon, perBlock, ref burnFromLine, ref poisonFromLine, ref shieldFromLine, ref chargeFromLine);
                }

                // 줄 데미지에 라인 배율 적용
                lineBlockDamage *= ctx.lineMultiplier;

                // 디버프 스택 — 줄 클리어는 라인 배율 적용 후 반내림
                int totalPoison = poisonFromColor + Mathf.FloorToInt(poisonFromLine * ctx.lineMultiplier);
                int totalBurn = burnFromColor + Mathf.FloorToInt(burnFromLine * ctx.lineMultiplier);
                int totalShield = shieldFromColor + Mathf.FloorToInt(shieldFromLine * ctx.lineMultiplier);

                ctx.chargeEarned = chargeFromColor + Mathf.FloorToInt(chargeFromLine * ctx.lineMultiplier);
                ctx.shieldCleared = totalShield;
                ctx.poisonStacks = totalPoison;
                ctx.burnStacks = totalBurn;

                float totalBaseDamage = (colorBlockDamage + lineBlockDamage) * comboMult;

                //--- 2026-06-23 유물 조건부 배율 (미보유 시 ×1 → 무영향)
                if (comboCount >= 4)
                {
                    if (totalBaseDamage > 0f && playerStats.chainComboBonus > 1f) ctx.relics |= PlacementRelic.StarChain;
                    totalBaseDamage *= playerStats.chainComboBonus;
                }
                if (GetFillRatio() >= Tuning.GlassHeartFillThreshold)
                {
                    if (totalBaseDamage > 0f && playerStats.glassHeartBonus > 1f) ctx.relics |= PlacementRelic.GlassHeart;
                    totalBaseDamage *= playerStats.glassHeartBonus;
                }

                ctx.damageMultiplier = totalBaseDamage / Mathf.Max(playerStats.EffectiveDamage, 1f);
                currentDamageMultiplier = ctx.damageMultiplier;

                Debug.Log($"{comboCount}콤보 | 줄{ctx.lineClearCount}({ctx.lineMultiplier:F1}배) | 색매칭 {matchBlocks.Count}개 | 합 데미지 ~{totalBaseDamage:F0} | 방패 {totalShield} 독 {totalPoison} 화상 {totalBurn}");

                //--- 2026-07-09 컨텍스트 튜토리얼: 첫 색매칭/첫 줄클리어 "터지는 순간" 일시정지 + 해당 위치 스포트라이트
                if (matchBlocks.Count > 0 && !ContextTutorial.WasShown("match"))
                    ContextTutorial.Show("match", Centroid(matchBlocks), 2.2f, "색깔 매칭!",
                        $"같은 색 블록 {playerStats.matchThreshold}개 이상을 붙이면 터집니다.\n남은 모든 블록은 빈칸 없이 아래로 내려옵니다.\n회색 블록만 가득 찬 줄은 사라지지 않습니다.");
                if (ctx.lineClearCount > 0 && !ContextTutorial.WasShown("lineclear"))
                {
                    int clearY = 0;
                    for (int y = 0; y < data.height; y++) if (IsLineClearable(data.gridArray, y, allowTimeBomb: playerPlacement)) { clearY = y; break; }
                    ContextTutorial.Show("lineclear", new Vector3((data.width - 1) / 2f, clearY, 0f), 3.2f, "줄 클리어!",
                        "컬러 블록이 섞인 가로 한 줄을 꽉 채우면\n회색 블록까지 함께 지워집니다.\n회색 블록만 가득 찬 줄은 사라지지 않습니다.");
                }

                for (int y = 0; y < data.height; y++)
                {
                    for (int x = 0; x < data.width; x++)
                    {
                        Transform block = data.gridArray[x, y];
                        if (block == null || !allToDestroy.Contains(block)) continue;

                        int id = GetColorID(block);
                        if (id == GoldBlockID) Run.stats.gold += GoldBlockValue;
                        if (id == TimeBombID) ShowBombDefused(block);
                        data.gridArray[x, y] = null;
                        StartCoroutine(AnimateAndDestroy(block));
                    }
                }

                //--- 2026-07-09 TriggerShake(duration, magnitude) 시그니처인데 (강도, 시간) 순서로 넘기던 버그 수정
                if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(Tuning.BlockDestroyShakeDuration, Tuning.BlockDestroyShakeStrength);
                yield return new WaitForSeconds(destroyDuration + 0.05f);

                //--- 2026-06-30 블록 깨진 뒤 공격. 협동은 공격 연출을 resolve(둘 다 조작 후)로 미룸 → 여기선 데미지만 계산+디버프 적용.
                var battle = GameManager.Instance != null ? GameManager.Instance.battleManager : null;
                if (CoopSession.Active)
                {
                    var mon = battle != null ? battle.currentMonster : null;
                    float chargeDamage = mon != null ? IconEffects.Apply(ctx, mon) : 0f;
                    CoopLastAttackDmg += playerStats.EffectiveDamage * ctx.damageMultiplier + chargeDamage;   // 몹 HP는 안 깎음(resolve에서)
                }
                else if (battle != null) yield return StartCoroutine(battle.AttackRoutine(ctx));

                if (playerPlacement)
                {
                    _placementChain = comboCount;
                    _placementLines += ctx.lineClearCount;
                    _placementDamage += ctx.damageDealt;
                    _placementRelics |= ctx.relics;
                    var newRelics = ctx.relics & (PlacementRelic.WideAnvil | PlacementRelic.ChainFuse);
                    if (newRelics != PlacementRelic.None && battle != null && battle.player != null)
                    {
                        string label = PlacementHighlight.NamesFor(newRelics);
                        FloatingDamage.SpawnLabel(battle.player.transform.position + Vector3.up * 6f,
                            label, new Color(1f, 0.78f, 0.35f), 0.58f);
                    }
                }
                colorFall = matchBlocks.Count > 0;
                if (colorFall)
                    ApplyGravity();
                else
                    ApplyBlockGravity();

                yield return new WaitForSeconds(dropDuration + 0.1f);
            }

        } while (hasEvent);
    }

    // 락 직후 폭탄(id 5) 자동 폭발 — 보드에 폭탄이 있으면 반경1을 파괴하고 중력 적용.
    // 폭탄은 락 시점에만 생기므로 보통 1회, 떨어져 생긴 폭탄까지 연쇄 처리하려고 루프.
    IEnumerator ExplodeBombs()
    {
        while (true)
        {
            var blastCells = GetBombBlastCells(data.gridArray, out int bombCount);
            if (bombCount == 0) yield break;

            Debug.Log($"💣 폭탄 {bombCount}개 자동 폭발 → {blastCells.Count}칸 파괴");
            AudioManager.Play(GameSound.Bomb);
            int before = playerStats.chargeStacks;
            playerStats.AddCharge(bombCount * playerStats.chargePerBomb);
            if (playerStats.chargeStacks > before) _placementRelics |= PlacementRelic.BlastCell;

            foreach (Vector2Int cell in blastCells)
            {
                Transform block = data.gridArray[cell.x, cell.y];
                int id = GetColorID(block);
                if (id == GoldBlockID) Run.stats.gold += GoldBlockValue;
                if (id == TimeBombID) ShowBombDefused(block);
                data.gridArray[cell.x, cell.y] = null;
                StartCoroutine(AnimateAndDestroy(block));
            }

            if (CameraShake.Instance != null) CameraShake.Instance.TriggerShake(Tuning.BlockDestroyShakeDuration, Tuning.BlockDestroyShakeStrength);
            yield return new WaitForSeconds(destroyDuration + 0.05f);

            // 폭탄 폭발은 중력 미적용 — 터진 자리는 빈칸으로 유지 (줄 클리어와 동일 정책)
        }
    }

    HashSet<Vector2Int> GetBombBlastCells(Transform[,] cells, out int bombCount)
    {
        var blast = new HashSet<Vector2Int>();
        bombCount = 0;
        int width = cells.GetLength(0), height = cells.GetLength(1);
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Transform block = cells[x, y];
                if (block == null || GetColorID(block) != 5) continue;
                bombCount++;
                for (int bx = Mathf.Max(0, x - 1); bx <= Mathf.Min(width - 1, x + 1); bx++)
                    for (int by = Mathf.Max(0, y - 1); by <= Mathf.Min(height - 1, y + 1); by++)
                        if (cells[bx, by] != null) blast.Add(new Vector2Int(bx, by));
            }
        }
        return blast;
    }

    static void AddCount(Dictionary<int, int> dict, int key)
    {
        if (key <= 0) return;
        if (!dict.ContainsKey(key)) dict[key] = 0;
        dict[key]++;
    }

    //--- 2026-07-09 아이콘별 효과 집계 단일 소스 (색매칭/줄클리어 공용, 스위치문 중복 제거)
    // 반환 = 데미지 기여분. 디버프(화상/독/방패)는 ref 카운트로 누적. 폭탄=AoE 별도, 금=골드 별도(데미지 X).
    static float TallyIcon(int icon, float perBlock, ref int burn, ref int poison, ref int shield, ref int charge)
    {
        switch (icon)
        {
            case 1: return perBlock;        // 칼
            case 2: burn++; return 0f;      // 화염 (화상 스택)
            case 3: poison++; return 0f;    // 독약
            case 4: shield++; return 0f;    // 방패
            case BlockColors.Charge: charge++; return 0f;
            case BlockColors.LineCutter: return 0f;
            case 5: return 0f;              // 폭탄: AoE는 별도 처리
            case BlockColors.Gray: return 0f;
            case GoldBlockID: return 0f;    // 금 블럭: 데미지 X (골드는 파괴 시 지급)
            case TimeBombID: return 0f;     //--- 2026-07-09 시한폭탄: 제거해도 데미지 X (해체가 목적)
            default: return perBlock;
        }
    }


    HashSet<Transform> GetLineClearBlocks(bool allowTimeBomb)
    {
        HashSet<Transform> targetBlocks = new HashSet<Transform>();

        for (int y = 0; y < data.height; ++y)
        {
            if (IsLineClearable(data.gridArray, y, allowTimeBomb))
            {
                for (int x = 0; x < data.width; ++x)
                {
                    if (data.gridArray[x, y] != null) targetBlocks.Add(data.gridArray[x, y]);
                }
            }
        }
        return targetBlocks;
    }

    static readonly Vector2Int[] MatchDirections = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    HashSet<Transform> GetColorMatchBlocks(Transform[,] cells)
    {
        int width = cells.GetLength(0), height = cells.GetLength(1);
        bool[,] visited = new bool[width, height];
        HashSet<Transform> targetBlocks = new HashSet<Transform>();

        for (int x = 0; x < width; ++x)
        {
            for (int y = 0; y < height; ++y)
            {
                if (cells[x, y] == null || visited[x, y]) continue;

                int startColor = GetColorID(cells[x, y]);
                if (startColor == 0 || startColor == 99 || startColor == GoldBlockID
                    || startColor == TimeBombID || startColor == BlockColors.LineCutter) continue;
                if (IsFrozenBlock(cells[x, y])) continue;   //--- 2026-07-09 빙결 블록은 매칭 시작점 불가

                List<Transform> currentGroup = new List<Transform>();
                Queue<Vector2Int> queue = new Queue<Vector2Int>();

                queue.Enqueue(new Vector2Int(x, y));
                visited[x, y] = true;
                currentGroup.Add(cells[x, y]);

                while (queue.Count > 0)
                {
                    Vector2Int current = queue.Dequeue();
                    foreach (Vector2Int direction in MatchDirections)
                    {
                        int nx = current.x + direction.x;
                        int ny = current.y + direction.y;
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height) continue;
                        if (visited[nx, ny] || cells[nx, ny] == null) continue;
                        if (GetColorID(cells[nx, ny]) != startColor) continue;
                        if (IsFrozenBlock(cells[nx, ny])) continue;   //--- 2026-07-09 빙결 블록은 매칭 연결 불가(줄클리어로만 제거)

                        visited[nx, ny] = true;
                        queue.Enqueue(new Vector2Int(nx, ny));
                        currentGroup.Add(cells[nx, ny]);
                    }
                }

                if (currentGroup.Count >= playerStats.matchThreshold)
                {
                    foreach (Transform t in currentGroup) targetBlocks.Add(t);
                }
            }
        }
        return targetBlocks;
    }

    // 그리드 충전율 (채워진 칸 / 전체 칸) — 유리 심장 유물 조건 판정용
    float GetFillRatio()
    {
        int filled = 0;
        for (int x = 0; x < data.width; x++)
            for (int y = 0; y < data.height; y++)
                if (data.gridArray[x, y] != null) filled++;
        return (float)filled / (data.width * data.height);
    }

    int GetColorID(Transform block)
    {
        BlockColor info = block.GetComponent<BlockColor>();
        if (info != null) return info.colorID;
        return 0;
    }

    //--- 2026-07-09 [얼림] 빙결 여부 — 매칭 플러드필 제외 판정용
    static bool IsFrozenBlock(Transform block)
    {
        var bc = block.GetComponent<BlockColor>();
        return bc != null && bc.IsFrozen;
    }

    //--- 2026-07-09 블록 그룹 중심 좌표 (컨텍스트 튜토리얼 스포트라이트용)
    static Vector3 Centroid(HashSet<Transform> blocks)
    {
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var t in blocks) { if (t == null) continue; sum += t.position; n++; }
        return n > 0 ? sum / n : Vector3.zero;
    }
}
