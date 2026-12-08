using UnityEngine;
using UnityEngine.UI;

public sealed class CoopBattleView
{
    GameObject _waitOverlay;
    Animator _buddyAnimator;
    public Animator BuddyAnimator => _buddyAnimator;

    public void Initialize(Canvas canvas, GameObject owner)
    {
        if (canvas != null)
        {
            var partnerView = owner.GetComponent<CoopPartnerView>() ?? owner.AddComponent<CoopPartnerView>();
            partnerView.Ensure(canvas.transform);
        }
        SpawnBuddy();
    }

    public void ShowWait(bool show)
    {
        if (show && _waitOverlay == null)
        {
            var canvas = UIScale.FindSceneCanvas();
            if (canvas == null) return;
            _waitOverlay = UIBuilder.NewUI("CoopWait", canvas.transform, typeof(RectTransform), typeof(Image));
            UIBuilder.Stretch((RectTransform)_waitOverlay.transform);
            _waitOverlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
            var label = UIBuilder.Text(_waitOverlay.transform, "T", "상대 플레이어를 기다리는 중...", 44, Color.white, TextAnchor.MiddleCenter);
            UIBuilder.SetAnchors(label.rectTransform, new Vector2(0.1f, 0.42f), new Vector2(0.9f, 0.58f));
        }
        if (_waitOverlay != null) _waitOverlay.SetActive(show);
    }

    public void PlayBuddyAttack(bool heavy)
    {
        if (_buddyAnimator == null) return;
        if (heavy) AnimHelper.TriggerOrFallback(_buddyAnimator, "heavyAttack", "basicAttack");
        else _buddyAnimator.SetTrigger("basicAttack");
    }

    void SpawnBuddy()
    {
        var player = Object.FindFirstObjectByType<Player>();
        if (player == null) return;
        var playerPivot = player.GetComponent<PivotActor>() ?? player.gameObject.AddComponent<PivotActor>();

        var buddy = Object.Instantiate(player.gameObject);
        buddy.name = "CoopBuddy";
        // 입력·게임 로직은 제거하고 Animator와 SpriteRenderer는 유지한다.
        foreach (var behaviour in buddy.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour is PivotActor) continue;
            behaviour.enabled = false;
            Object.Destroy(behaviour);
        }

        buddy.transform.position = player.transform.position + new Vector3(-3.5f, 0.8f, 0f);
        buddy.transform.rotation = player.transform.rotation;
        buddy.transform.localScale = player.transform.localScale;
        var buddyPivot = buddy.GetComponent<PivotActor>() ?? buddy.AddComponent<PivotActor>();
        buddyPivot.ResetPosition(buddy.transform.position);
        buddy.AddComponent<CoopBuddyMotion>().Follow(playerPivot, buddyPivot);
        foreach (var sprite in buddy.GetComponentsInChildren<SpriteRenderer>())
        {
            sprite.color = new Color(0.8f, 0.85f, 1f);
            sprite.sortingOrder--;
        }
        _buddyAnimator = buddy.GetComponentInChildren<Animator>();
        CharacterArt.Apply(_buddyAnimator, CoopSession.PartnerCharacter);
    }
}
