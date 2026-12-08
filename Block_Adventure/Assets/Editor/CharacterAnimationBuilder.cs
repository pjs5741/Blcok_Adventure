using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

public static class CharacterAnimationBuilder
{
    const int BaseCellSize = 96;
    const int PoseCount = 16;
    const string BaseControllerPath = "Assets/Art/Player/PlayerController.controller";
    const int SampleRate = 60;

    // Each sequence holds the anticipation, impact, and recovery drawings for different lengths.
    static readonly (string original, bool loop, int[] frames, int[] holds)[] Motions =
    {
        ("player_idle", true, new[] { 0, 15, 0 }, new[] { 34, 31, 1 }),
        ("player_attack", false, new[] { 0, 1, 2, 3, 15, 0 }, new[] { 4, 8, 4, 9, 7, 4 }),
        ("player_heavy", false, new[] { 0, 4, 5, 6, 7, 15, 0 }, new[] { 4, 10, 5, 8, 10, 5, 5 }),
        ("player_guard", false, new[] { 0, 8, 9, 8, 0 }, new[] { 3, 7, 16, 8, 4 }),
        ("player_hit", false, new[] { 10, 11, 15, 0 }, new[] { 10, 12, 9, 5 }),
        ("player_jump", false, new[] { 12, 13, 14, 15, 0 }, new[] { 5, 12, 8, 7, 4 }),
    };

    [MenuItem("Build/직업별 전투 애니메이션 생성")]
    public static void Build()
    {
        var baseController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BaseControllerPath);
        if (baseController == null) throw new InvalidOperationException("플레이어 컨트롤러를 찾을 수 없습니다.");
        AssetDatabase.Refresh();
        foreach (var character in CharacterBuilds.Playable)
            BuildCharacter(baseController, "Assets/Resources/" + CharacterArt.Folder(character));
        AssetDatabase.SaveAssets();
    }

    static void BuildCharacter(RuntimeAnimatorController baseController, string folder)
    {
        string texturePath = folder + "/poses.png";
        var importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("스프라이트 시트가 없습니다: " + texturePath);
        importer.GetSourceTextureWidthAndHeight(out int width, out int cellSize);
        if (cellSize <= 0 || width != cellSize * PoseCount)
            throw new InvalidOperationException("같은 크기의 16칸 가로 스트립이 필요합니다: " + texturePath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 16f * cellSize / BaseCellSize;
        importer.maxTextureSize = Mathf.NextPowerOfTwo(width);
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        var factory = new SpriteDataProviderFactories();
        factory.Init();
        var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        var existingRects = provider.GetSpriteRects().ToDictionary(rect => rect.name);
        string name = System.IO.Path.GetFileName(folder);
        var rects = new SpriteRect[PoseCount];
        for (int i = 0; i < rects.Length; i++)
        {
            string pose = $"{name}_pose_{i:00}";
            rects[i] = new SpriteRect
            {
                name = pose,
                rect = new Rect(i * cellSize, 0, cellSize, cellSize),
                alignment = SpriteAlignment.Center,
                pivot = new Vector2(0.5f, 0.5f),
                spriteID = existingRects.TryGetValue(pose, out var existing) ? existing.spriteID : GUID.Generate()
            };
        }
        provider.SetSpriteRects(rects);
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(
            rects.Select(rect => new SpriteNameFileIdPair(rect.name, rect.spriteID)).ToArray());
        provider.Apply();
        importer.SaveAndReimport();

        var sprites = AssetDatabase.LoadAllAssetsAtPath(texturePath).OfType<Sprite>().OrderBy(sprite => sprite.name).ToArray();
        if (sprites.Length != rects.Length) throw new InvalidOperationException("스프라이트 수가 일치하지 않습니다: " + texturePath);

        string controllerPath = folder + "/Combat.overrideController";
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(controllerPath);
        if (controller == null)
        {
            controller = new AnimatorOverrideController(baseController);
            AssetDatabase.CreateAsset(controller, controllerPath);
        }
        controller.runtimeAnimatorController = baseController;
        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        foreach (var motion in Motions)
        {
            var original = baseController.animationClips.First(clip => clip.name == motion.original);
            string clipName = name + motion.original.Substring("player".Length);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{folder}/{clipName}.anim");
            if (clip == null)
            {
                clip = new AnimationClip { name = clipName };
                AssetDatabase.CreateAsset(clip, $"{folder}/{clipName}.anim");
            }

            clip.frameRate = SampleRate;
            var keys = new ObjectReferenceKeyframe[motion.frames.Length + 1];
            int tick = 0;
            for (int i = 0; i < motion.frames.Length; i++)
            {
                keys[i] = new ObjectReferenceKeyframe { time = tick / (float)SampleRate, value = sprites[motion.frames[i]] };
                tick += motion.holds[i];
            }
            keys[keys.Length - 1] = new ObjectReferenceKeyframe { time = tick / (float)SampleRate, value = keys[keys.Length - 2].value };
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = motion.loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            overrides.Add(new KeyValuePair<AnimationClip, AnimationClip>(original, clip));
        }
        controller.ApplyOverrides(overrides);
        EditorUtility.SetDirty(controller);
        Debug.Log("직업 애니메이션 생성 완료: " + name);
    }
}
