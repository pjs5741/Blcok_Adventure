using System.Collections.Generic;

public enum RunResult { None, Victory, GameOver }

//--- 2026-06-29 덱 엔트리: 모양(프리팹 이름) + 색(효과 id). 색은 카드 획득 시 고정(색 덱빌딩).
[System.Serializable]   //--- 2026-07-01 세이브(JsonUtility) 직렬화용
public class DeckEntry
{
    public string blockName;   // Resources의 프리팹 이름 (모양)
    public int colorID;        // 효과 색 ID (고정)
    public DeckEntry() { }     // JsonUtility 역직렬화용
    public DeckEntry(string blockName, int colorID) { this.blockName = blockName; this.colorID = colorID; }
}

// 한 라운드(런) 동안 씬 전환 사이에 살아남아야 하는 상태
public static class Run
{
    public static PlayerStats stats;
    public static List<Relic> ownedRelics;
    //--- 2026-06-29 deckBlockNames(모양만) → deck(모양+색)으로 변경. 색이 덱에 고정됨.
    public static List<DeckEntry> deck;
    public static List<DeckEntry> pocket = new List<DeckEntry>();
    public static MapState mapState;
    public static int[,] gridSnapshot;  // [x, y] = colorID (0 = 빈칸). 씬 전환 사이 그리드 유지용
    public static RunResult lastResult = RunResult.None;

    public static bool IsInitialized => stats != null;

    public static void AddBlock(DeckEntry entry)
    {
        var destination = BlockColors.IsConsumable(entry.colorID) ? pocket : deck;
        destination.Add(entry);
    }

    public static void RestoreBlocks(List<DeckEntry> savedDeck, List<DeckEntry> savedPocket)
    {
        deck = new List<DeckEntry>();
        pocket = savedPocket ?? new List<DeckEntry>();
        foreach (var entry in savedDeck) AddBlock(entry);
        if (deck.Count == 0) deck = CharacterBuilds.CreateDeck(stats.character);
    }

    public static void StartNew(PlayerCharacter character = PlayerCharacter.Adventurer)
    {
        GameEvents.Reset();
        stats = new PlayerStats { character = character };
        ownedRelics = new List<Relic>();
        deck = CharacterBuilds.CreateDeck(character);
        pocket = new List<DeckEntry>();
        mapState = MapState.GenerateRandom();
        gridSnapshot = null;
        ContextTutorial.ResetForNewRun();   //--- 2026-07-23 컨텍스트 튜토리얼: 새 런마다 다시 보이게(한 판 1회)
    }
}
