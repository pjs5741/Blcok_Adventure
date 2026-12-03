using UnityEditor;
using UnityEngine;

public static class MirrorBossPreview
{
    const string Menu = "Block Adventure/Mirror Boss Preview/";
    static MirrorBossVisual _visual;
    static SpriteRenderer _originalBody;

    [MenuItem(Menu + "Idle")]
    static void ShowIdle() => Show(MirrorBossVisual.Phase.Idle);

    [MenuItem(Menu + "Mirror")]
    static void ShowMirror() => Show(MirrorBossVisual.Phase.Mirror);

    [MenuItem(Menu + "Staggered")]
    static void ShowStaggered() => Show(MirrorBossVisual.Phase.Staggered);

    [MenuItem(Menu + "Restore Original")]
    static void RestoreOriginal()
    {
        if (_originalBody != null) _originalBody.forceRenderingOff = false;
        if (_visual != null) Object.Destroy(_visual.gameObject);
        _visual = null;
        _originalBody = null;
    }

    [MenuItem(Menu + "Idle", true)]
    [MenuItem(Menu + "Mirror", true)]
    [MenuItem(Menu + "Staggered", true)]
    static bool CanShow() => EditorApplication.isPlaying && GameObject.FindFirstObjectByType<Monster>() != null;

    [MenuItem(Menu + "Restore Original", true)]
    static bool CanRestore() => _visual != null;

    static void Show(MirrorBossVisual.Phase phase)
    {
        if (_visual == null)
        {
            Monster monster = GameObject.FindFirstObjectByType<Monster>();
            _originalBody = monster.GetComponent<SpriteRenderer>();
            _visual = Create(_originalBody);
            _originalBody.forceRenderingOff = true;
        }
        _visual.SetPhase(phase);
    }

    public static MirrorBossVisual Create(SpriteRenderer body) => MirrorBossVisual.Create(body);
}
