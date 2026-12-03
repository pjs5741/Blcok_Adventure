using UnityEngine;

public sealed class MirrorBossVisual : MonoBehaviour
{
    public enum Phase { Idle, Mirror, Staggered }

    enum Frame { Rest, Windup, Cast, Recoil, Stagger, Recover, Idle0, Idle1, Idle2, Idle3, Idle4, Idle5 }

    const int Columns = 3;
    const int Rows = 2;
    const float VeiledAlpha = 0.3f;
    public const float WindupTime = 0.19f;
    const float RecoilTime = 0.13f;
    const float RecoveryTime = 0.24f;
    static readonly Color MirrorTint = new Color(0.65f, 0.91f, 1f, VeiledAlpha);
    static readonly Color VeiledTint = new Color(1f, 1f, 1f, VeiledAlpha);

    const float IdleCelTime = 0.21f;
    readonly Sprite[] _leftFrames = new Sprite[Columns * Rows * 2];
    readonly Sprite[] _rightFrames = new Sprite[Columns * Rows * 2];
    SpriteRenderer _body;
    SpriteRenderer _solidHalf;
    SpriteRenderer _veiledHalf;
    Color _previousTint;
    Color _veilTint;
    float _phaseTime;
    Frame _frame;
    Phase _phase;

    public static MirrorBossVisual Create(SpriteRenderer body)
    {
        var visual = new GameObject("Mirror Guardian").AddComponent<MirrorBossVisual>();
        visual.Initialize(body, Resources.Load<Texture2D>("MonsterAnim/mirror_guardian_poses"),
            Resources.Load<Texture2D>("MonsterAnim/mirror_guardian_idle"), 10.4f);
        return visual;
    }

    void Initialize(SpriteRenderer body, Texture2D atlas, Texture2D idle, float width)
    {
        _body = body;
        _solidHalf = CreateHalf(body, "Solid half", -width * 0.25f);
        _veiledHalf = CreateHalf(body, "Veiled half", width * 0.25f);
        SliceAtlas(atlas, width, 0);
        SliceAtlas(idle, width, (int)Frame.Idle0);
        transform.position = body.transform.position;
        _veiledHalf.color = _veilTint = _previousTint = VeiledTint;
        _phaseTime = RecoveryTime;
        ShowFrame(Frame.Idle0);
    }

    void SliceAtlas(Texture2D atlas, float width, int offset)
    {
        int frameWidth = atlas.width / Columns;
        int frameHeight = atlas.height / Rows;
        int half = frameWidth / 2;
        float pixelsPerUnit = frameWidth / width;
        for (int i = 0; i < Columns * Rows; i++)
        {
            // Sprite coordinates start at the bottom. The atlas reads from the top left.
            int x = i % Columns * frameWidth;
            int y = (Rows - 1 - i / Columns) * frameHeight;
            var frame = (Frame)(i + offset);
            _leftFrames[i + offset] = CreateSprite(atlas, x, y, half, frameHeight, pixelsPerUnit, frame + " left");
            _rightFrames[i + offset] = CreateSprite(atlas, x + half, y, half, frameHeight, pixelsPerUnit, frame + " right");
        }
    }

    public void SetPhase(Phase phase)
    {
        if (_phase == phase) return;
        _phase = phase;
        _phaseTime = 0f;
        _previousTint = _veilTint;
        RenderFrame();
    }

    void LateUpdate()
    {
        if (_body == null) { Destroy(gameObject); return; }
        _solidHalf.enabled = _veiledHalf.enabled = _body.gameObject.activeInHierarchy && _body.enabled;
        transform.position = _body.transform.position;
        _phaseTime += Time.deltaTime;
        RenderFrame();
    }

    void RenderFrame()
    {
        switch (_phase)
        {
            case Phase.Mirror:
                ShowFrame(_phaseTime < WindupTime ? Frame.Windup : Frame.Cast);
                FadeVeil(MirrorTint, _phaseTime / WindupTime);
                break;
            case Phase.Staggered:
                ShowFrame(_phaseTime < RecoilTime ? Frame.Recoil : Frame.Stagger);
                FadeVeil(Color.white, _phaseTime / RecoilTime);
                break;
            default:
                ShowFrame(_phaseTime < RecoveryTime ? Frame.Recover : IdleFrame());
                FadeVeil(VeiledTint, _phaseTime / RecoveryTime);
                break;
        }
    }

    void FadeVeil(Color target, float fraction)
    {
        _veilTint = Color.Lerp(_previousTint, target, Mathf.SmoothStep(0f, 1f, fraction));
        if (_body.forceRenderingOff)
        {
            _solidHalf.color = _body.color;
            _veiledHalf.color = _veilTint * _body.color;
        }
        else
        {
            _solidHalf.color = Color.white;
            _veiledHalf.color = _veilTint;
        }
    }

    Frame IdleFrame()
    {
        int index = (int)((_phaseTime - RecoveryTime) / IdleCelTime) % (Columns * Rows);
        return Frame.Idle0 + index;
    }

    void ShowFrame(Frame frame)
    {
        if (_frame == frame && _solidHalf.sprite != null) return;
        _frame = frame;
        _solidHalf.sprite = _leftFrames[(int)frame];
        _veiledHalf.sprite = _rightFrames[(int)frame];
    }

    SpriteRenderer CreateHalf(SpriteRenderer body, string label, float offset)
    {
        var half = new GameObject(label).AddComponent<SpriteRenderer>();
        half.gameObject.layer = body.gameObject.layer;
        half.transform.SetParent(transform, false);
        half.transform.localPosition = Vector3.right * offset;
        half.sharedMaterial = body.sharedMaterial;
        half.sortingLayerID = body.sortingLayerID;
        half.sortingOrder = body.sortingOrder;
        return half;
    }

    static Sprite CreateSprite(Texture2D atlas, int x, int y, int width, int height, float pixelsPerUnit, string label)
    {
        Sprite sprite = Sprite.Create(atlas, new Rect(x, y, width, height), new Vector2(0.5f, 0.5f),
            pixelsPerUnit, 0, SpriteMeshType.FullRect);
        sprite.name = label;
        return sprite;
    }

    void OnDestroy()
    {
        foreach (Sprite frame in _leftFrames) if (frame != null) Destroy(frame);
        foreach (Sprite frame in _rightFrames) if (frame != null) Destroy(frame);
    }
}
