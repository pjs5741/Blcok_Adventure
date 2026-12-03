using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public partial class BlockGrid
{
    const int MistWidth = 32;
    const int MistHeight = 108;
    readonly Dictionary<SpriteRenderer, bool> _mirrorHidden = new Dictionary<SpriteRenderer, bool>();
    readonly List<SpriteRenderer> _mirrorSource = new List<SpriteRenderer>();
    readonly List<SpriteRenderer> _mirrorCopies = new List<SpriteRenderer>();
    SpriteRenderer _mirrorMist;
    SpriteRenderer _mirrorSeam;
    Sprite _mirrorMistSprite;
    Texture2D _mirrorMistTexture;
    Color32[] _mirrorMistPixels;
    float _nextMistUpdate;

    public bool IsMirrored { get; private set; }
    int MirrorStart => (data.width + 1) / 2;

    public bool IsReflectionColumn(int x) => IsMirrored && x >= MirrorStart;

    public Transform VisibleCellAt(int x, int y) =>
        data.gridArray[IsReflectionColumn(x) ? data.width - 1 - x : x, y];

    public void SetMirror(bool active)
    {
        if (IsMirrored == active) return;
        IsMirrored = active;
        if (active)
        {
            if (_mirrorMist == null)
            {
                _mirrorMist = CreateMatchPreviewBar(transform, "MirrorMist");
                _mirrorMist.color = new Color(0.48f, 0.64f, 0.77f);
                _mirrorMist.sortingOrder = 0;
                _mirrorMistTexture = new Texture2D(MistWidth, MistHeight, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                _mirrorMistSprite = Sprite.Create(_mirrorMistTexture,
                    new Rect(0, 0, MistWidth, MistHeight), Vector2.one * 0.5f, 1f, 0, SpriteMeshType.FullRect);
                _mirrorMist.sprite = _mirrorMistSprite;
                _mirrorMistPixels = new Color32[MistWidth * MistHeight];

                _mirrorSeam = CreateMatchPreviewBar(transform, "MirrorSeam");
                _mirrorSeam.color = new Color(0.57f, 0.78f, 0.92f, 0.40f);
                _mirrorSeam.sortingOrder = 7;
            }
            _nextMistUpdate = Time.time;
            _mirrorMist.enabled = _mirrorSeam.enabled = true;
            UpdateMirror();
            if (_matchPreviewOwner != null) ShowMatchPreview(_matchPreviewOwner);
            return;
        }

        foreach (var hidden in _mirrorHidden)
            if (hidden.Key != null) hidden.Key.forceRenderingOff = hidden.Value;
        _mirrorHidden.Clear();
        foreach (var copy in _mirrorCopies) copy.enabled = false;
        _mirrorMist.enabled = _mirrorSeam.enabled = false;
        if (_matchPreviewOwner != null) ShowMatchPreview(_matchPreviewOwner);
    }

    public void BreakMirror()
    {
        if (!IsMirrored) return;
        SetMirror(false);
        StartCoroutine(ScatterMirrorFragments());
    }

    IEnumerator ScatterMirrorFragments()
    {
        const float duration = 0.32f;
        var fragments = new SpriteRenderer[14];
        for (int i = 0; i < fragments.Length; i++)
        {
            var shard = fragments[i] = CreateMatchPreviewBar(transform, "Mirror Fragment");
            shard.sortingOrder = 10;
            shard.transform.localScale = new Vector3(0.07f, 0.36f + i % 4 * 0.13f, 1f);
            Destroy(shard.gameObject, duration);
        }

        for (float elapsed = 0; elapsed < duration; elapsed += Time.deltaTime)
        {
            float t = elapsed / duration;
            for (int i = 0; i < fragments.Length; i++)
            {
                var shard = fragments[i];
                if (shard == null) continue;
                float side = i % 3 == 0 ? -1f : 1f;
                float y = data.height * ((i + 0.5f) / fragments.Length) - 0.5f;
                shard.transform.SetPositionAndRotation(
                    new Vector3(MirrorStart - 0.5f + side * t * (0.7f + i % 4), y - t * t * 1.9f, -0.1f),
                    Quaternion.Euler(0f, 0f, side * (20f + t * 140f)));
                shard.color = new Color(0.60f, 0.87f, 1f, (1f - t) * 0.78f);
            }
            yield return null;
        }
    }

    void LateUpdate()
    {
        if (IsMirrored) UpdateMirror();
    }

    void UpdateMirror()
    {
        int columns = data.width - MirrorStart;
        _mirrorMist.transform.SetPositionAndRotation(
            new Vector3(MirrorStart + (columns - 1) * 0.5f, (data.height - 1) * 0.5f, 0.8f), Quaternion.identity);
        _mirrorMist.transform.localScale = new Vector3((float)columns / MistWidth, (float)data.height / MistHeight, 1f);
        _mirrorSeam.transform.SetPositionAndRotation(
            new Vector3(MirrorStart - 0.5f, (data.height - 1) * 0.5f, 0f), Quaternion.identity);
        _mirrorSeam.transform.localScale = new Vector3(0.055f, data.height, 1f);
        UpdateMirrorMist();

        int count = 0;
        for (int x = 0; x < data.width; x++)
        for (int y = 0; y < data.height; y++)
        {
            var cell = data.gridArray[x, y];
            if (cell == null) continue;
            cell.GetComponentsInChildren(false, _mirrorSource);
            foreach (var source in _mirrorSource)
            {
                if (x >= MirrorStart)
                {
                    if (!_mirrorHidden.ContainsKey(source)) _mirrorHidden.Add(source, source.forceRenderingOff);
                    source.forceRenderingOff = true;
                }
                else
                {
                    if (_mirrorHidden.Remove(source, out bool wasHidden)) source.forceRenderingOff = wasHidden;
                    if (x < columns && source.enabled && !source.forceRenderingOff && source.sprite != null)
                        CopyReflection(source, count++);
                }
            }
        }
        for (int i = count; i < _mirrorCopies.Count; i++) _mirrorCopies[i].enabled = false;
    }

    void UpdateMirrorMist()
    {
        if (Time.time < _nextMistUpdate) return;
        _nextMistUpdate = Time.time + 1f / 20f;
        float drift = Time.time * 0.16f;
        for (int y = 0; y < MistHeight; y++)
        for (int x = 0; x < MistWidth; x++)
        {
            float u = x / (MistWidth - 1f);
            float v = y / (MistHeight - 1f);
            float broad = Mathf.PerlinNoise(4.2f + u * 1.7f - drift, 7.5f + v * 7f + drift * 0.48f);
            float wisps = Mathf.PerlinNoise(11.3f + u * 3.1f + drift * 0.65f, 14.8f + v * 14f - drift * 0.35f);
            float cloud = Mathf.SmoothStep(0f, 1f, (broad * 0.73f + wisps * 0.27f - 0.30f) * 2.3f);
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 9f) *
                         Mathf.SmoothStep(0f, 1f, Mathf.Min(v, 1f - v) * 16f);
            byte alpha = (byte)((0.03f + cloud * 0.25f) * edge * 255f);
            _mirrorMistPixels[x + y * MistWidth] = new Color32(255, 255, 255, alpha);
        }
        _mirrorMistTexture.SetPixels32(_mirrorMistPixels);
        _mirrorMistTexture.Apply(false);
    }

    void OnDestroy()
    {
        Destroy(_mirrorMistSprite);
        Destroy(_mirrorMistTexture);
    }

    void CopyReflection(SpriteRenderer source, int index)
    {
        if (index == _mirrorCopies.Count)
            _mirrorCopies.Add(CreateMatchPreviewBar(transform, "Reflected Block"));

        var copy = _mirrorCopies[index];
        var position = source.transform.position;
        position.x = data.width - 1 - position.x;
        position.z = 0.56f - source.sortingOrder * 0.04f;
        copy.transform.SetPositionAndRotation(position,
            Quaternion.AngleAxis(-source.transform.eulerAngles.z, Vector3.forward));
        copy.transform.localScale = source.transform.lossyScale;
        copy.sprite = source.sprite;
        copy.flipX = !source.flipX;
        copy.flipY = source.flipY;
        copy.sharedMaterial = source.sharedMaterial;
        copy.sortingLayerID = source.sortingLayerID;
        copy.sortingOrder = 0;
        Color tint = Color.Lerp(source.color, new Color(0.54f, 0.79f, 1f), 0.33f);
        tint.a = source.color.a * 0.79f;
        copy.color = tint;
        copy.enabled = true;
    }
}
