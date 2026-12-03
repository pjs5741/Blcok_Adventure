using UnityEngine;

// 카메라 배치는 판이 결정하고, 흔들림은 그 위치에 일시적인 변위만 더한다.
public class CameraShake : MonoBehaviour
{
    public static CameraShake Instance;

    Vector3 _offset;
    float _remaining;
    float _magnitude;

    public Vector3 Position => transform.position - _offset;

    void Awake() => Instance = this;

    public void SetPosition(Vector3 position)
    {
        transform.position = position;
        _offset = Vector3.zero;
    }

    void LateUpdate()
    {
        RemoveOffset();
        if (_remaining <= 0f) return;
        if (!GameSettingsUI.ScreenShake) { _remaining = 0f; return; }

        _offset = Random.insideUnitSphere * _magnitude;
        transform.position += _offset;
        // 튜토리얼 일시정지 중에도 흔들림은 끝나야 한다.
        _remaining = Mathf.Max(0f, _remaining - Time.unscaledDeltaTime);
    }

    public void TriggerShake(float duration, float magnitude)
    {
        if (!GameSettingsUI.ScreenShake) return;
        _remaining = Mathf.Max(0f, duration);
        _magnitude = Mathf.Max(0f, magnitude);
    }

    void RemoveOffset()
    {
        if (_offset == Vector3.zero) return;
        transform.position -= _offset;
        _offset = Vector3.zero;
    }

    void OnDisable()
    {
        RemoveOffset();
        _remaining = 0f;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
