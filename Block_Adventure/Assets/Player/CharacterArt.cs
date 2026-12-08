using UnityEngine;

public static class CharacterArt
{
    public static string Folder(PlayerCharacter character) => character switch
    {
        PlayerCharacter.Smith => "PlayerArt/smith",
        PlayerCharacter.Alchemist => "PlayerArt/alchemist",
        _ => "PlayerArt/adventurer"
    };

    public static Sprite Portrait(PlayerCharacter character)
    {
        foreach (var sprite in Resources.LoadAll<Sprite>(Folder(character) + "/poses"))
            if (sprite.name.EndsWith("_00", System.StringComparison.Ordinal))
                return sprite;
        return null;
    }

    public static void Apply(Animator animator, PlayerCharacter character)
    {
        if (animator == null) return;
        var controller = Resources.Load<AnimatorOverrideController>(Folder(character) + "/Combat");
        if (controller != null && animator.runtimeAnimatorController != controller)
            animator.runtimeAnimatorController = controller;
    }
}
