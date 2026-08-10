using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum GameSound
{
    UiClick, UiConfirm, UiCancel, UiError, PanelOpen, Reward, Gold,
    BlockSpawn, BlockMove, BlockRotate, BlockLand, BlockDrop, BlockBlocked,
    ColorMatch, LineMatch, DoubleMatch, Combo, BlockBreak, Bomb, Freeze, Corrupt,
    Telegraph, Gravity, Pivot, Devour, Cleanse, Dispel,
    PlayerSwing, PlayerHeavy, PlayerHit, PlayerDeath, Heal, Shield,
    MonsterAttack, MonsterCast, MonsterHit, MonsterHeavyHit, MonsterDeath, Enrage,
    Poison, Burn, Victory, Defeat, MapMove, CoopNotice
}

//--- 2026-08-10 런타임 합성 오디오. 외부 저작권 음원 없이 프로젝트 고유 SFX/BGM을 생성하고 전 씬에서 유지한다.
public sealed class AudioManager : MonoBehaviour
{
    static readonly float[] Arpeggio = { 1f, 1.25f, 1.5f, 2f };
    public const string MasterKey = "Audio_Master";
    public const string MusicKey = "Audio_Music";
    public const string SfxKey = "Audio_Sfx";
    public const string UiKey = "Audio_Ui";
    public const string MuteKey = "Audio_Mute";

    public static AudioManager Instance { get; private set; }
    public static float Master { get => PlayerPrefs.GetFloat(MasterKey, 0.85f); set { PlayerPrefs.SetFloat(MasterKey, Mathf.Clamp01(value)); Refresh(); } }
    public static float Music { get => PlayerPrefs.GetFloat(MusicKey, 0.62f); set { PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value)); Refresh(); } }
    public static float Sfx { get => PlayerPrefs.GetFloat(SfxKey, 0.82f); set { PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value)); Refresh(); } }
    public static float Ui { get => PlayerPrefs.GetFloat(UiKey, 0.75f); set { PlayerPrefs.SetFloat(UiKey, Mathf.Clamp01(value)); Refresh(); } }
    public static bool Muted { get => PlayerPrefs.GetInt(MuteKey, 0) != 0; set { PlayerPrefs.SetInt(MuteKey, value ? 1 : 0); Refresh(); } }

    readonly Dictionary<string, AudioClip[]> _clips = new Dictionary<string, AudioClip[]>();
    readonly Dictionary<string, AudioClip> _music = new Dictionary<string, AudioClip>();
    AudioSource _musicA, _musicB;
    AudioSource[] _pool;
    int _poolCursor;
    string _theme;
    Coroutine _fade;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("AudioManager");
        DontDestroyOnLoad(go);
        go.AddComponent<AudioManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        _musicA = NewSource("MusicA", true);
        _musicB = NewSource("MusicB", true);
        _pool = new AudioSource[16];
        for (int i = 0; i < _pool.Length; i++) _pool[i] = NewSource("Sfx" + i, false);
        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplyVolumes();
    }

    AudioSource NewSource(string n, bool loop)
    {
        var s = new GameObject(n).AddComponent<AudioSource>();
        s.transform.SetParent(transform, false); s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
        return s;
    }

    void OnDestroy() { if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded; }
    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => PlayTheme(ThemeForScene(scene.name));

    static string ThemeForScene(string scene)
    {
        if (scene == "TitleScene") return "title";
        if (scene == "GameScene")
        {
            var node = Run.mapState != null ? Run.mapState.GetNode(Run.mapState.currentNodeId) : null;
            return node != null && node.type == NodeType.Boss ? "boss" : "battle";
        }
        if (scene == "ShopScene" || scene == "RestScene") return "rest";
        if (scene == "EndScene") return Run.lastResult == RunResult.Victory ? "victory" : "defeat";
        return "map";
    }

    public static void Play(GameSound id, float volume = 1f, float pitch = 1f)
    {
        if (Instance == null) Bootstrap();
        Instance?.PlayInternal(id.ToString(), id, 0, volume, pitch, IsUi(id));
    }

    public static void PlayMonster(GameSound id, string monsterName, float volume = 1f)
    {
        if (Instance == null) Bootstrap();
        int seed = StableHash(monsterName ?? "monster");
        Instance?.PlayInternal(id + ":" + seed, id, seed, volume, 1f, false);
    }

    void PlayInternal(string key, GameSound id, int seed, float volume, float pitch, bool ui)
    {
        if (Muted) return;
        if (!_clips.TryGetValue(key, out var set))
        {
            int variants = id == GameSound.MonsterHit || id == GameSound.BlockMove || id == GameSound.UiClick ? 4 : 2;
            set = new AudioClip[variants];
            for (int i = 0; i < variants; i++) set[i] = SynthSfx(id, seed + i * 977);
            _clips[key] = set;
        }
        var src = _pool[_poolCursor++ % _pool.Length];
        src.Stop(); src.clip = set[UnityEngine.Random.Range(0, set.Length)];
        src.pitch = pitch * UnityEngine.Random.Range(0.96f, 1.04f);
        src.volume = volume * Master * (ui ? Ui : Sfx);
        src.Play();
    }

    static bool IsUi(GameSound s) => s <= GameSound.Gold || s == GameSound.Reward || s == GameSound.CoopNotice;

    public void PlayTheme(string theme)
    {
        if (_theme == theme && (_musicA.isPlaying || _musicB.isPlaying)) return;
        _theme = theme;
        if (!_music.TryGetValue(theme, out var clip)) _music[theme] = clip = SynthMusic(theme);
        if (_fade != null) StopCoroutine(_fade);
        _fade = StartCoroutine(CrossFade(clip));
    }

    System.Collections.IEnumerator CrossFade(AudioClip next)
    {
        var from = _musicA.isPlaying ? _musicA : _musicB;
        var to = from == _musicA ? _musicB : _musicA;
        to.clip = next; to.volume = 0f; to.Play();
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 1.2f;
            float target = Muted ? 0f : Master * Music;
            to.volume = Mathf.Lerp(0f, target, t); from.volume = Mathf.Lerp(target, 0f, t);
            yield return null;
        }
        from.Stop(); to.volume = Muted ? 0f : Master * Music;
    }

    public static void Refresh() { Instance?.ApplyVolumes(); PlayerPrefs.Save(); }
    void ApplyVolumes()
    {
        float mv = Muted ? 0f : Master * Music;
        if (_musicA != null) _musicA.volume = mv;
        if (_musicB != null) _musicB.volume = mv;
    }

    static AudioClip SynthSfx(GameSound id, int seed)
    {
        const int rate = 44100;
        float dur = Duration(id);
        int count = Mathf.CeilToInt(rate * dur);
        float[] data = new float[count];
        var rng = new System.Random((int)id * 7919 + seed);
        float baseF = BaseFrequency(id) * Mathf.Pow(2f, ((seed % 9) - 4) / 36f);
        bool dark = id == GameSound.MonsterAttack || id == GameSound.MonsterHit || id == GameSound.MonsterDeath || id == GameSound.Enrage;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate, x = t / dur;
            float env = Mathf.Pow(1f - x, id == GameSound.LineMatch || id == GameSound.Reward ? 1.2f : 2.6f);
            float f = baseF * Mathf.Lerp(FreqEnd(id), 1f, x);
            float phase = 2f * Mathf.PI * f * t;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float tonal = Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * (dark ? 0.5f : 2f));
            float mix = NoiseMix(id);
            float v = Mathf.Lerp(tonal * 0.55f, noise, mix);
            if (id == GameSound.Combo || id == GameSound.ColorMatch || id == GameSound.Reward)
            {
                int step = Mathf.Min(3, Mathf.FloorToInt(x * 4f));
                float arp = baseF * Arpeggio[step];
                v += Mathf.Sin(2f * Mathf.PI * arp * t) * 0.5f;
            }
            if (id == GameSound.Bomb || id == GameSound.MonsterDeath || id == GameSound.PlayerDeath)
                v += noise * Mathf.Sin(Mathf.PI * Mathf.Clamp01(x * 4f)) * 0.8f;
            data[i] = Mathf.Clamp(v * env * 0.55f, -1f, 1f);
        }
        var clip = AudioClip.Create("SFX_" + id + "_" + seed, count, 1, rate, false);
        clip.SetData(data, 0); return clip;
    }

    static float Duration(GameSound id)
    {
        if (id == GameSound.MonsterDeath || id == GameSound.PlayerDeath || id == GameSound.Victory || id == GameSound.Defeat) return 1.25f;
        if (id == GameSound.Enrage || id == GameSound.Pivot || id == GameSound.Gravity) return 0.9f;
        if (id == GameSound.LineMatch || id == GameSound.DoubleMatch || id == GameSound.Reward) return 0.65f;
        return 0.16f + ((int)id % 5) * 0.055f;
    }
    static float BaseFrequency(GameSound id)
    {
        switch (id)
        {
            case GameSound.UiClick: return 620f; case GameSound.UiConfirm: return 780f; case GameSound.UiCancel: return 310f;
            case GameSound.BlockMove: return 180f; case GameSound.BlockRotate: return 260f; case GameSound.BlockLand: return 95f;
            case GameSound.ColorMatch: return 520f; case GameSound.LineMatch: return 185f; case GameSound.Combo: return 660f;
            case GameSound.PlayerSwing: return 240f; case GameSound.PlayerHit: return 110f; case GameSound.PlayerDeath: return 90f;
            case GameSound.MonsterAttack: return 105f; case GameSound.MonsterHit: return 82f; case GameSound.MonsterDeath: return 62f;
            case GameSound.Telegraph: return 440f; case GameSound.Freeze: return 920f; case GameSound.Bomb: return 58f;
            default: return 320f + ((int)id % 7) * 45f;
        }
    }
    static float FreqEnd(GameSound id) => id == GameSound.PlayerDeath || id == GameSound.MonsterDeath ? 2.2f : id == GameSound.Reward || id == GameSound.Combo ? 0.65f : 1.25f;
    static float NoiseMix(GameSound id)
    {
        if (id == GameSound.BlockLand || id == GameSound.Bomb || id == GameSound.MonsterHit || id == GameSound.PlayerHit) return 0.65f;
        if (id == GameSound.PlayerSwing || id == GameSound.MonsterAttack) return 0.42f;
        return 0.12f;
    }

    static AudioClip SynthMusic(string theme)
    {
        const int rate = 22050, bars = 8, beats = 4;
        float bpm = theme == "battle" ? 126f : theme == "boss" ? 142f : theme == "rest" ? 76f : 92f;
        float beat = 60f / bpm, duration = bars * beats * beat;
        int count = Mathf.RoundToInt(duration * rate); float[] d = new float[count];
        int root = theme == "boss" ? 38 : theme == "battle" ? 43 : theme == "rest" ? 50 : theme == "victory" ? 55 : 45;
        int[] scale = theme == "victory" ? new[] { 0, 4, 7, 12 } : new[] { 0, 3, 7, 10 };
        int seed = StableHash(theme); var rng = new System.Random(seed);
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate; int bi = Mathf.FloorToInt(t / beat); float bt = (t % beat) / beat;
            int chord = scale[(bi / 4) % scale.Length];
            float bass = Midi(root + chord); float melody = Midi(root + 12 + scale[(bi + (bi / 4)) % scale.Length]);
            float pad = Mathf.Sin(2f * Mathf.PI * bass * t) * 0.16f + Mathf.Sin(2f * Mathf.PI * bass * 1.5f * t) * 0.08f;
            float pluck = Mathf.Sin(2f * Mathf.PI * melody * t) * Mathf.Exp(-bt * 7f) * 0.14f;
            float kick = (theme == "battle" || theme == "boss") && bi % 2 == 0 ? Mathf.Sin(2f * Mathf.PI * (72f - 45f * bt) * t) * Mathf.Exp(-bt * 12f) * 0.22f : 0f;
            float grit = theme == "boss" ? ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-bt * 18f) * 0.035f : 0f;
            d[i] = Mathf.Clamp(pad + pluck + kick + grit, -0.8f, 0.8f);
        }
        var clip = AudioClip.Create("BGM_" + theme, count, 1, rate, false); clip.SetData(d, 0); return clip;
    }
    static float Midi(int n) => 440f * Mathf.Pow(2f, (n - 69) / 12f);
    static int StableHash(string s) { unchecked { int h = 23; foreach (char c in s) h = h * 31 + c; return h; } }
}
