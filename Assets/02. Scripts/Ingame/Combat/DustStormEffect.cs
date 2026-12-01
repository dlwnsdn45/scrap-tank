using UnityEngine;

// The 2:00–3:00 yard alarm, independent of the crusher's eruption attack.
[DefaultExecutionOrder(105)]
public sealed class DustStormEffect : MonoBehaviour
{
    internal const float WarningTime = 115f, StartTime = 120f, EndTime = 180f, Transition = 2f;
    internal const int DustOrder = 30, HazardOrder = 31, HudOrder = 40;
    [SerializeField] Sprite sourceCloud, stormCloud;
    [SerializeField] Shader stormShader;
    [SerializeField, Min(.1f), Tooltip("시야 영역이 플레이어를 따라가는 속도입니다. 높을수록 빠르게 따라갑니다.")]
    float followSharpness = 5f;
    static DustStormEffect instance;
    Vector2 sightCenter;
    bool sightCenterReady;
    PlayerController player;
    Camera view;
    MeshRenderer surface;
    Mesh mesh;
    Material material;
    AudioSource siren;
    AudioClip sirenClip;
    bool warned, soundPaused;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetInstance() => instance = null;

    internal static Vector2 VisibilityCenter(Vector2 fallback) =>
        instance && instance.sightCenterReady ? instance.sightCenter : fallback;

    internal static Vector2 FollowCenter(Vector2 current, Vector2 target, float sharpness, float deltaTime) =>
        Vector2.Lerp(current, target, 1f - Mathf.Exp(-Mathf.Max(0f, sharpness) * Mathf.Max(0f, deltaTime)));

    internal static bool IsWarning(float time) => time >= WarningTime && time < StartTime;
    internal static bool IsActive(float time) => time >= StartTime && time < EndTime;
    internal static float StrengthAt(float time)
    {
        if (time < StartTime || time >= EndTime + Transition) return 0f;
        return time < EndTime ? Mathf.SmoothStep(0f, 1f, (time - StartTime) / Transition)
            : 1f - Mathf.SmoothStep(0f, 1f, (time - EndTime) / Transition);
    }
    internal static float ClearRadiusAt(float time)
    {
        if (time < StartTime || time >= EndTime + Transition) return 20f;
        return time < EndTime ? Mathf.Lerp(20f, 6f, Mathf.Clamp01((time - StartTime) / Transition))
            : Mathf.Lerp(6f, 20f, Mathf.Clamp01((time - EndTime) / Transition));
    }
    internal static float OpacityAt(float time, float distance) =>
        0.85f * StrengthAt(time) * Mathf.SmoothStep(0f, 1f, (distance - ClearRadiusAt(time)) / 3f);

    internal static void Attach(GameTimeManager clock)
    {
        var prefab = Resources.Load<DustStormEffect>("DustStorm/DustStorm");
        if (prefab) Instantiate(prefab, clock.transform);
        else Debug.LogWarning("Dust storm alarm prefab is missing.");
    }

    void Awake()
    {
        if (!sourceCloud || !stormCloud || !stormShader) { enabled = false; return; }
        instance = this;
        material = new Material(stormShader) { name = "Dust storm (runtime)" };
        material.SetTexture("_DirtTex", sourceCloud.texture);
        material.SetTexture("_CloudTex", stormCloud.texture);
        mesh = new Mesh { name = "Dust storm viewport" };
        mesh.vertices = new[] { new Vector3(-.5f, -.5f, 0f), new Vector3(.5f, -.5f, 0f),
            new Vector3(.5f, .5f, 0f), new Vector3(-.5f, .5f, 0f) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        surface = gameObject.AddComponent<MeshRenderer>();
        surface.sharedMaterial = material;
        surface.sortingOrder = DustOrder;
        surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        surface.receiveShadows = false;
        surface.enabled = false;
    }

    void LateUpdate()
    {
        if (!surface || !GameTimeManager.Instance) return;
        if (!player) player = FindAnyObjectByType<PlayerController>();
        if (!view) view = Camera.main;
        float time = GameTimeManager.Instance.ElapsedSeconds;
        var encounter = BossEncounterController.Instance;
        bool playing = player && player.isActiveAndEnabled && player.IsAlive && !SaveTutorialSession.Active &&
            (!encounter || encounter.Result == BossEncounterController.EncounterResult.Playing);
        if (playing && time >= WarningTime && !warned)
        {
            warned = true;
            if (time < StartTime) PlaySiren();
        }
        UpdateSiren(playing);
        surface.enabled = playing && view && view.orthographic && StrengthAt(time) > 0f;
        if (!surface.enabled) { sightCenterReady = false; return; }
        if (!sightCenterReady)
        {
            sightCenter = player.transform.position;
            sightCenterReady = true;
        }
        sightCenter = FollowCenter(sightCenter, player.transform.position, followSharpness, Time.deltaTime);
        // The viewport follows the camera; the clear area eases toward the car independently.
        Vector3 center = view.transform.position;
        center.z = player.transform.position.z - .4f;
        transform.SetPositionAndRotation(center, Quaternion.identity);
        transform.localScale = new Vector3(view.orthographicSize * view.aspect * 2.02f,
            view.orthographicSize * 2.02f, 1f);
        material.SetVector("_PlayerPosition", new Vector4(sightCenter.x, sightCenter.y, 0f, 0f));
        material.SetFloat("_ClearRadius", ClearRadiusAt(time));
        material.SetFloat("_Strength", StrengthAt(time));
        material.SetFloat("_StormTime", time - StartTime);
    }

    void PlaySiren()
    {
        const int rate = 22050;
        var samples = new float[rate * 2];
        float phase = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            phase += 2f * Mathf.PI * Mathf.Lerp(480f, 780f, .5f + .5f * Mathf.Sin(t * Mathf.PI * 4f)) / rate;
            samples[i] = Mathf.Sin(phase) * .18f * Mathf.Clamp01(t * 20f) * Mathf.Clamp01((2f - t) * 8f);
        }
        sirenClip = AudioClip.Create("Dust alarm siren", samples.Length, 1, rate, false);
        sirenClip.SetData(samples, 0);
        siren = gameObject.AddComponent<AudioSource>();
        siren.clip = sirenClip;
        siren.playOnAwake = false;
        siren.spatialBlend = 0f;
        siren.volume = IngameAudio.Volume();
        siren.Play();
    }

    void UpdateSiren(bool playing)
    {
        if (!siren) return;
        siren.volume = IngameAudio.Volume();
        bool paused = Time.timeScale <= 0f;
        if (!playing) siren.Stop();
        else if (paused && !soundPaused) siren.Pause();
        else if (!paused && soundPaused) siren.UnPause();
        soundPaused = paused;
    }

    void OnDisable()
    {
        if (surface) surface.enabled = false;
        if (siren) siren.Stop();
    }
    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (mesh) Destroy(mesh);
        if (material) Destroy(material);
        if (sirenClip) Destroy(sirenClip);
    }
}
