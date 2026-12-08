using UnityEngine;
using UnityEngine.UI;

//--- 2026-07-01 보상 카드 = 유희왕풍. 위: 색 입힌 블록 모양(UI 셀, 천천히 90도 회전) / 아래: 효과 이름.
// (구) 월드 프리팹을 UI에 얹던 방식은 단위 혼용으로 설명칸을 침범 → ShapeMiniView(UI 셀, 앵커 영역 고정)로 교체.
// 카드의 밑줄 키워드를 누르면 효과 설명을 표시한다.
public class RewardCard : MonoBehaviour
{
    public Text blockNameText;

    [Header("연출")]
    public float rotateInterval = Tuning.RewardRotateInterval;  // 90도씩 돌리는 간격(초)

    private GameObject _blockPrefab;
    private int _colorID;
    private RectTransform _artHost;      // 블록 모양(UI 셀)을 담는 영역 — 설명칸 위에 고정
    private BlockCardKeywords _keywords;
    private int _quarter;                // 현재 90도 단계
    private float _rotTimer;

    void OnEnable()
    {
        if (blockNameText == null)
            blockNameText = GetComponentInChildren<Text>();
        GetComponent<Button>().onClick.RemoveListener(OnClick);
        GetComponent<Button>().onClick.AddListener(OnClick);
    }

    public void Setup(GameObject prefab, int colorID)
    {
        _blockPrefab = prefab;
        _colorID = colorID;
        //--- 2026-07-10 프리팹 잔재 텍스트("Block_Z" 흰 글씨)가 카드에 비쳐 보이던 문제.
        // 카드가 비활성일 때 Setup이 돌면 OnEnable이 아직 참조를 못 잡아 text=""가 스킵됨 → 강제 탐색 후 오브젝트 자체를 끔
        // if (blockNameText != null) blockNameText.text = "";
        if (blockNameText == null) blockNameText = GetComponentInChildren<Text>(true);
        if (blockNameText != null) blockNameText.gameObject.SetActive(false);

        BuildUI();

        // 아트: 블록 모양을 UI 셀로 그림 (앵커 영역 안에 고정 → 설명칸 침범 불가, 이미지 미사용)
        foreach (Transform c in _artHost) Destroy(c.gameObject);
        ShapeMiniView.Build(_artHost, prefab.name, colorID);
        _quarter = 0; _rotTimer = 0f;
        _artHost.localRotation = Quaternion.identity;

        _keywords.SetColor(colorID);
    }

    // 아트 영역(상단) + 설명칸(하단) 1회 생성
    void BuildUI()
    {
        if (_keywords != null) return;

        // 블록 모양 영역 (설명칸 위쪽, 겹치지 않게 분리)
        var artGO = UIBuilder.NewUI("Art", transform, typeof(RectTransform));
        _artHost = (RectTransform)artGO.transform;
        _artHost.anchorMin = new Vector2(0.12f, 0.42f);
        _artHost.anchorMax = new Vector2(0.88f, 0.95f);
        _artHost.offsetMin = Vector2.zero; _artHost.offsetMax = Vector2.zero;

        // 설명칸 배경 (하단)
        var box = UIBuilder.NewUI("DescBox", transform, typeof(RectTransform), typeof(Image));
        var boxRt = (RectTransform)box.transform;
        boxRt.anchorMin = new Vector2(0.06f, 0.04f);
        boxRt.anchorMax = new Vector2(0.94f, 0.34f);
        boxRt.offsetMin = Vector2.zero; boxRt.offsetMax = Vector2.zero;
        box.GetComponent<Image>().color = new Color(0.08f, 0.09f, 0.13f, 0.95f);

        _keywords = new BlockCardKeywords((RectTransform)transform, box.transform, Vector2.zero, Vector2.one, 34);
    }

    void Update()
    {
        if (_artHost == null || _artHost.childCount == 0) return;
        _rotTimer += Time.deltaTime;
        if (_rotTimer >= rotateInterval)
        {
            _rotTimer -= rotateInterval;
            _quarter = (_quarter + 1) % 4;
            _artHost.localRotation = Quaternion.Euler(0f, 0f, 90f * _quarter);   // 영역 중심 기준 90도 회전(영역 안 유지)
        }
    }

    void OnClick()
    {
        RewardManager.Instance.OnCardSelected(_blockPrefab, _colorID);
    }
}
