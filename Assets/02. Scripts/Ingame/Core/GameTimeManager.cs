using UnityEngine;

[DefaultExecutionOrder(-200)]
public class GameTimeManager : MonoBehaviour
{
    public static GameTimeManager Instance { get; private set; }

    [field: SerializeField, Min(0f)]
    public float ElapsedSeconds { get; private set; }
    internal static bool IsHitStopped => Instance && Instance.hitStopped;
    bool hitStopped;
    float hitStopUntil, scaleBeforeHitStop;

    internal void HitStop(float duration)
    {
        if (duration <= 0f || !IngamePreferences.HitStop) return;
        if (hitStopped)
        {
            hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + duration);
            return;
        }
        if (Time.timeScale <= 0f) return;
        scaleBeforeHitStop = Time.timeScale;
        hitStopUntil = Time.unscaledTime + duration;
        hitStopped = true;
        Time.timeScale = 0f;
    }

    internal void CancelHitStop()
    {
        if (!hitStopped) return;
        hitStopped = false;
        Time.timeScale = scaleBeforeHitStop;
    }

    void Awake()
    {
        if (Instance && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DustStormEffect.Attach(this);
    }

    void Update()
    {
        if (hitStopped && Time.unscaledTime >= hitStopUntil) CancelHitStop();
        if (!SaveTutorialSession.Active) ElapsedSeconds += Time.deltaTime;
    }

    void OnDisable() => CancelHitStop();

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
