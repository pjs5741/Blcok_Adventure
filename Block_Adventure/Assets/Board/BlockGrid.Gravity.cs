using UnityEngine;
using System.Collections;

public partial class BlockGrid
{
    void ApplyGravity()
    {
        for (int x = 0; x < data.width; x++)
        {
            int writeY = 0;
            for (int y = 0; y < data.height; y++)
            {
                if (data.gridArray[x, y] != null)
                {
                    if (y != writeY)
                    {
                        data.gridArray[x, writeY] = data.gridArray[x, y];
                        data.gridArray[x, y] = null;
                        StartCoroutine(SmoothMove(data.gridArray[x, writeY], new Vector3(x, writeY, 0)));
                    }
                    writeY++;
                }
            }
        }
    }

    //--- 2026-06-24 [몬스터 패턴] 중력방향 전환: 각 행을 한쪽 벽으로 압축 (가로 중력). toLeft=true 왼쪽, false 오른쪽
    void ApplyHorizontalGravity(bool toLeft)
    {
        for (int y = 0; y < data.height; y++)
        {
            if (toLeft)
            {
                int writeX = 0;
                for (int x = 0; x < data.width; x++)
                    if (data.gridArray[x, y] != null)
                    {
                        if (x != writeX)
                        {
                            data.gridArray[writeX, y] = data.gridArray[x, y];
                            data.gridArray[x, y] = null;
                            StartCoroutine(SmoothMove(data.gridArray[writeX, y], new Vector3(writeX, y, 0)));
                        }
                        writeX++;
                    }
            }
            else
            {
                int writeX = data.width - 1;
                for (int x = data.width - 1; x >= 0; x--)
                    if (data.gridArray[x, y] != null)
                    {
                        if (x != writeX)
                        {
                            data.gridArray[writeX, y] = data.gridArray[x, y];
                            data.gridArray[x, y] = null;
                            StartCoroutine(SmoothMove(data.gridArray[writeX, y], new Vector3(writeX, y, 0)));
                        }
                        writeX--;
                    }
            }
        }
    }

    void ApplyBlockGravity()
    {
        int writeY = 0;

        for (int y = 0; y < data.height; y++)
        {
            if (!IsLineEmpty(y))
            {
                if (y != writeY)
                {
                    CopyRow(y, writeY);

                    for (int x = 0; x < data.width; x++)
                    {
                        Transform block = data.gridArray[x, writeY];
                        if (block != null)
                            StartCoroutine(SmoothMove(block, new Vector3(x, writeY, 0)));
                    }
                }
                writeY++;
            }
        }

        for (int y = writeY; y < data.height; y++)
        {
            ClearRow(y);
        }
    }

    bool IsLineFull(int y)
    {
        for (int x = 0; x < data.width; ++x) if (data.gridArray[x, y] == null) return false;
        return true;
    }

    //--- 2026-06-23 줄클리어 가능 줄: 꽉 찼고 + 회색(99)이 아닌 블록이 1개 이상.
    // 컬러가 하나라도 섞인 꽉 찬 줄은 회색까지 통째로 제거(테트리스 성립).
    // 회색으로만 꽉 찬 줄은 제외 — 중력으로 우연히 모인 것이므로 공짜로 안 터짐 (폭탄/회복실로만).
    bool IsLineClearable(Transform[,] cells, int y, bool allowTimeBomb = true)
    {
        bool hasNonGray = false;
        for (int x = 0; x < cells.GetLength(0); x++)
        {
            Transform block = cells[x, y];
            if (block == null) return false;
            int id = GetColorID(block);
            if (id == TimeBombID && !allowTimeBomb) return false;
            if (id != BlockColors.Gray && id != TimeBombID) hasNonGray = true;
        }
        return hasNonGray;
    }

    bool IsLineEmpty(int y)
    {
        for (int x = 0; x < data.width; x++)
            if (data.gridArray[x, y] != null) return false;
        return true;
    }

    void CopyRow(int sourceY, int targetY)
    {
        for (int x = 0; x < data.width; x++)
            data.gridArray[x, targetY] = data.gridArray[x, sourceY];
    }

    void ClearRow(int y)
    {
        for (int x = 0; x < data.width; x++) data.gridArray[x, y] = null;
    }
}
