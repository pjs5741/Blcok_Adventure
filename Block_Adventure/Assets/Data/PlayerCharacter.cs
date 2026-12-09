using System.Collections.Generic;
using UnityEngine;

public enum PlayerCharacter
{
    Adventurer = 0,
    Smith = 1,
    Alchemist = 2
}

public static class CharacterBuilds
{
    public static readonly PlayerCharacter[] Playable =
        { PlayerCharacter.Adventurer, PlayerCharacter.Smith, PlayerCharacter.Alchemist };

    static readonly string[] Shapes = { "Block_Z", "Block_S", "Block_L", "Block_J" };
    static readonly int[] AdventurerColors = { 1, 4, 1, 4, 1, 4, 1, 4 };
    static readonly int[] SmithColors = { 1, BlockColors.Charge, 4, BlockColors.Charge, 1, 4, 1, 4 };
    static readonly int[] AlchemistColors = { 1, 3, 1, 2, 4, 3, 1, 2 };
    static readonly int[] AdventurerOffers = { 1, 4 };
    static readonly int[] SmithOffers = { 1, 4, BlockColors.Charge };
    static readonly int[] AlchemistOffers = { 1, 2, 3, 4 };

    static int[] OfferColors(PlayerCharacter character) => character switch
    {
        PlayerCharacter.Smith => SmithOffers,
        PlayerCharacter.Alchemist => AlchemistOffers,
        _ => AdventurerOffers
    };

    public static bool CanOfferColor(PlayerCharacter character, int color) =>
        BlockColors.IsConsumable(color) || System.Array.IndexOf(OfferColors(character), color) >= 0;

    public static int RollOfferColor(PlayerCharacter character, string shape)
    {
        if (shape == BlockColors.LineCutterShape && Random.value < 0.35f)
            return BlockColors.LineCutter;
        var pool = OfferColors(character);
        int index = Random.Range(0, pool.Length + 1);
        return index == pool.Length ? BlockColors.Bomb : pool[index];
    }

    public static int RollDeckOfferColor(PlayerCharacter character)
    {
        var pool = OfferColors(character);
        return pool[Random.Range(0, pool.Length)];
    }

    public static string Name(PlayerCharacter character) => character switch
    {
        PlayerCharacter.Smith => "대장장이",
        PlayerCharacter.Alchemist => "연금술사",
        _ => "모험가"
    };

    public static string Description(PlayerCharacter character) => character switch
    {
        PlayerCharacter.Smith => $"공격 · 방패 · 충전\n전투 시작 시 충전 {StartingCharge} 획득. 충전을 모아 가로줄 제거에 쓴다.",
        PlayerCharacter.Alchemist => $"공격 · 방패 · 독 · 화염\n같은 제거에서 독과 화상을 함께 걸면 독 {MixedPoisonBonus} 추가.",
        _ => "공격 · 방패\n공격과 방어를 고르게 시작한다."
    };

    public const int StartingCharge = 5;
    public const int MixedPoisonBonus = 4;

    public static Color Tint(PlayerCharacter character) => character switch
    {
        PlayerCharacter.Smith => new Color(1f, 0.83f, 0.62f),
        PlayerCharacter.Alchemist => new Color(0.88f, 0.72f, 1f),
        _ => Color.white
    };

    public static List<DeckEntry> CreateDeck(PlayerCharacter character)
    {
        var colors = character switch
        {
            PlayerCharacter.Smith => SmithColors,
            PlayerCharacter.Alchemist => AlchemistColors,
            _ => AdventurerColors
        };
        var deck = new List<DeckEntry>(colors.Length);
        for (int i = 0; i < colors.Length; i++)
            deck.Add(new DeckEntry(Shapes[i / 2], colors[i]));
        return deck;
    }
}
