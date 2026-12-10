using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

//--- 2026-07-01 타이틀 화면(앱 진입점). 새 게임 / 이어하기(세이브 있을 때만 활성). 자체 Canvas + EventSystem 생성 → 씬엔 이 스크립트 단독 배치면 됨.
public class TitleMenu : MonoBehaviour
{
    void Start()
    {
        EnsureEventSystem();
        Build();
#if UNITY_WEBGL && !UNITY_EDITOR
        StartCoroutine(ReportTitleViewed());
#endif
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    System.Collections.IEnumerator ReportTitleViewed()
    {
        yield return new WaitForEndOfFrame();
        VisitAnalytics.TitleViewed();
    }
#endif

    void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    void Build()
    {
        var canvasGO = new GameObject("TitleCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        UIScale.Configure(scaler);

        var bg = UIBuilder.NewUI("BG", canvasGO.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.Stretch((RectTransform)bg.transform);
        var bgImage = bg.GetComponent<Image>();
        bgImage.sprite = Resources.Load<Sprite>("UI/TitleBackground-v2");
        bgImage.color = bgImage.sprite != null ? Color.white : new Color(0.05f, 0.06f, 0.09f, 1f);
        bgImage.raycastTarget = false;

        // 중앙 UI 가독성 패널. 키아트는 비치되 제목과 버튼 뒤의 명암을 일정하게 유지한다.
        var menuShade = UIBuilder.NewUI("MenuShade", canvasGO.transform, typeof(RectTransform), typeof(Image));
        UIBuilder.SetAnchors((RectTransform)menuShade.transform, new Vector2(0.29f, 0.08f), new Vector2(0.71f, 0.88f));
        var shadeImage = menuShade.GetComponent<Image>();
        shadeImage.color = new Color(0.015f, 0.025f, 0.04f, 0.58f);
        shadeImage.raycastTarget = false;

        var title = UIBuilder.Text(canvasGO.transform, "Title", "BLOCK ADVENTURE", 120, new Color(1f, 0.85f, 0.3f), TextAnchor.MiddleCenter);
        UIBuilder.SetAnchors(title.rectTransform, new Vector2(0.1f, 0.62f), new Vector2(0.9f, 0.85f));
        var titleShadow = title.gameObject.AddComponent<Shadow>();
        titleShadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        titleShadow.effectDistance = new Vector2(5f, -5f);

        bool hasSave = SaveSystem.HasSave();

        var cont = UIBuilder.Button(canvasGO.transform, "Continue", "이어하기", 46, OnContinue,
            hasSave ? new Color(0.25f, 0.45f, 0.35f) : new Color(0.2f, 0.2f, 0.22f));
        UIBuilder.SetAnchors((RectTransform)cont.transform, new Vector2(0.35f, 0.42f), new Vector2(0.65f, 0.52f));
        cont.interactable = hasSave;

        var neu = UIBuilder.Button(canvasGO.transform, "NewGame", "새 게임", 46, OnNewGame, new Color(0.3f, 0.4f, 0.55f));
        UIBuilder.SetAnchors((RectTransform)neu.transform, new Vector2(0.35f, 0.28f), new Vector2(0.65f, 0.38f));

        //--- 2026-07-01 협동(멀티) 진입
        var coop = UIBuilder.Button(canvasGO.transform, "Coop", "협동 (베타)", 46, OnCoop, new Color(0.45f, 0.35f, 0.5f));
        UIBuilder.SetAnchors((RectTransform)coop.transform, new Vector2(0.35f, 0.14f), new Vector2(0.65f, 0.24f));

        var bestiary = UIBuilder.Button(canvasGO.transform, "Bestiary", "몬스터 도감", 32, MonsterBestiaryView.Open,
            new Color(0.28f, 0.20f, 0.13f));
        UIBuilder.SetAnchors((RectTransform)bestiary.transform, new Vector2(0.70f, 0.14f), new Vector2(0.88f, 0.24f));

        var version = UIBuilder.Text(canvasGO.transform, "Version", $"v{Application.version}", 22,
            new Color(0.80f, 0.82f, 0.85f), TextAnchor.LowerRight);
        version.raycastTarget = false;
        UIBuilder.SetAnchors(version.rectTransform, new Vector2(0.80f, 0.02f), new Vector2(0.98f, 0.07f));

        _canvas = canvasGO.transform;
    }

    private Transform _canvas;
    private GameObject _characterSelect;

    void OnContinue()
    {
        if (SaveSystem.Load()) SceneManager.LoadScene("MapScene");
    }

    void OnNewGame() => ChooseCharacter(StartSolo);

    void StartSolo(PlayerCharacter character)
    {
        CoopClient.Instance?.Disconnect();
        CoopSession.Reset();   // 싱글 새 게임은 협동 모드 해제
        SaveSystem.Delete();
        Run.StartNew(character);
        Run.lastResult = RunResult.None;
        SaveSystem.Save();
        SceneManager.LoadSceneAsync("MapScene");
    }

    void OnCoop() => ChooseCharacter(character =>
    {
        CoopSession.Reset();
        new GameObject("CoopLobby").AddComponent<CoopLobby>().Begin(_canvas, character);
        CloseCharacterSelect();
    });

    void ChooseCharacter(System.Action<PlayerCharacter> start)
    {
        if (_characterSelect != null) return;
        _characterSelect = UIBuilder.NewUI("CharacterSelect", _canvas, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        UIBuilder.Stretch((RectTransform)_characterSelect.transform);
        _characterSelect.GetComponent<Image>().color = new Color(0.035f, 0.06f, 0.08f);

        var panel = _characterSelect.transform;
        var selection = _characterSelect.GetComponent<CanvasGroup>();
        UIBuilder.ChildText(panel, "Heading", new Vector2(0.15f, 0.76f), new Vector2(0.85f, 0.90f),
            "캐릭터 선택", 55, new Color(1f, 0.85f, 0.42f));

        var characters = CharacterBuilds.Playable;
        for (int i = 0; i < characters.Length; i++)
        {
            var character = characters[i];
            float left = 0.08f + i * 0.28f;
            var tint = CharacterBuilds.Tint(character);
            var card = UIBuilder.Image(panel, "Character_" + character, new Color(0.12f, 0.19f, 0.23f));
            UIBuilder.SetAnchors(card.rectTransform, new Vector2(left, 0.25f), new Vector2(left + 0.26f, 0.73f));
            UIBuilder.ChildText(card.transform, "Name", new Vector2(0.05f, 0.79f), new Vector2(0.95f, 0.96f),
                CharacterBuilds.Name(character), 38, tint);
            var portrait = UIBuilder.Image(card.transform, "Portrait", Color.white);
            portrait.sprite = CharacterArt.Portrait(character);
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            portrait.enabled = portrait.sprite != null;
            UIBuilder.SetAnchors(portrait.rectTransform, new Vector2(0.19f, 0.46f), new Vector2(0.81f, 0.83f));
            UIBuilder.ChildText(card.transform, "Description", new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.49f),
                CharacterBuilds.Description(character), 25, Color.white);
            var select = UIBuilder.Button(card.transform, "Select", "선택", 32, () =>
            {
                if (!selection.interactable) return;
                selection.interactable = false;
                start(character);
            }, Color.Lerp(new Color(0.20f, 0.32f, 0.36f), tint, 0.16f));
            UIBuilder.SetAnchors((RectTransform)select.transform, new Vector2(0.12f, 0.08f), new Vector2(0.88f, 0.25f));
        }

        var back = UIBuilder.Button(panel, "Back", "뒤로", 32, CloseCharacterSelect, new Color(0.22f, 0.25f, 0.28f));
        UIBuilder.SetAnchors((RectTransform)back.transform, new Vector2(0.42f, 0.10f), new Vector2(0.58f, 0.19f));
    }

    void CloseCharacterSelect()
    {
        _characterSelect.SetActive(false);
        Destroy(_characterSelect);
        _characterSelect = null;
    }
}
