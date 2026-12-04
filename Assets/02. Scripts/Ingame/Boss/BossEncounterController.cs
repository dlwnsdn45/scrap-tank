using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-100)]
public sealed class BossEncounterController : MonoBehaviour
{
    public enum EncounterResult { Playing, Victory, Defeat }
    public static BossEncounterController Instance { get; private set; }

    [Header("Scene references")]
    [SerializeField] PlayerController player;
    [SerializeField] CrusherBossController bossPrefab;
    [SerializeField] Transform spawnPoint, exitPoint;
    [SerializeField] BoxCollider2D arenaArea;
    [SerializeField] CircleCollider2D exitTrigger;
    [SerializeField] AudioSource battleMusic, bossMusic, resultMusic;
    [SerializeField] AudioClip victoryClip, defeatClip;
    [Header("클리어 씬 전환")]
    [SerializeField] string creditScene = "Assets/00. Scenes/Credit.unity";
    [SerializeField, Min(0f)] float creditTransitionDuration = 0.4f;
    [SerializeField] ScrapSceneTransition.Assets transitionAssets = new();
    [SerializeField] bool enableTestClear = true;
    int clearInputIndex;
    float lastClearInputTime;
    [Header("Schedule")]
    [SerializeField, Min(1f)] float bossSpawnTime = 390f;
    [SerializeField, Min(1f)] float deadline = 480f;
    [SerializeField, Min(0.1f)] float warningLeadTime = 1f;
    [Header("Fallback arena when no map bounds are available")]
    [SerializeField] Rect fallbackArena = new(-40f, -40f, 80f, 80f);
    public UnityEvent onBossWarning = new();
    public UnityEvent onBossSpawned = new();
    public UnityEvent onExitOpened = new();
    public UnityEvent onVictory = new();
    public UnityEvent onDefeat = new();

    public CrusherBossController Boss { get; private set; }
    public EncounterResult Result { get; private set; }
    internal RunSummary Summary { get; private set; }
    public bool ExitOpen { get; private set; }
    public bool WarningActive => warned && !spawned && Result == EncounterResult.Playing;
    public Vector2 ExitPosition { get; private set; }
    public float ExitRadius => exitTrigger.radius;
    public float Deadline => deadline;
    internal bool IsExitCollider(Collider2D collider) => collider == exitTrigger;
    public Rect Arena { get; private set; }
    bool warned, spawned;
    bool restarting;
    float timeScaleBeforeFinish = 1f;
    float nextTimeWarning;
    float musicBlend, musicFade;

    void Awake()
    {
        if (Instance && Instance != this) { enabled = false; return; }
        Instance = this;
    }

    void Start()
    {
        Arena = ResolveArena();
        if (battleMusic.clip) battleMusic.Play();
    }

    // 보스 등장 시 전환, 결과 화면에서는 페이드아웃
    void LateUpdate()
    {
        float musicVolume = IngameAudio.Volume(1) * .6f;
        if (resultMusic) resultMusic.volume = musicVolume;
        if (!battleMusic || !bossMusic) return;
        bool bossActive = spawned && !ExitOpen;
        if (bossActive && !bossMusic.isPlaying && bossMusic.clip) bossMusic.Play();
        musicBlend = Mathf.MoveTowards(musicBlend, bossActive ? 1f : 0f, Time.unscaledDeltaTime);
        float target = Result != EncounterResult.Playing ? 0f : player && player.PauseOpen ? 0.35f : 1f;
        musicFade = Mathf.MoveTowards(musicFade, target, Time.unscaledDeltaTime);
        float volume = musicVolume * musicFade;
        battleMusic.volume = volume * (1f - musicBlend);
        bossMusic.volume = volume * musicBlend;
    }

    Rect ResolveArena()
    {
        Bounds bounds;
        if (arenaArea) bounds = arenaArea.bounds;
        else
        {
            var camera = Camera.main;
            var map = camera ? camera.GetComponent<CameraFollow>() : null;
            if (!map || !map.TryGetMapBounds(out bounds)) return fallbackArena;
        }
        return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
    }

    void Update()
    {
        CheckTestClear();
        if (SaveTutorialSession.Active || Result != EncounterResult.Playing || !player || !GameTimeManager.Instance) return;
        float elapsed = GameTimeManager.Instance.ElapsedSeconds;
        // 마지막 30초에만 간헐적으로 경고
        float remaining = deadline - elapsed;
        if (remaining > 0f && remaining <= 30f && player.IsAlive && Time.timeScale > 0f && Time.time >= nextTimeWarning)
        {
            nextTimeWarning = Time.time + (remaining <= 10f ? 3f : 10f);
            player.PlayWorkshopSound("UI/TimeWarning");
        }
        // Deadline has priority even after the boss has died or an exit overlap occurs this frame.
        if (!player.IsAlive || elapsed >= deadline)
        {
            Finish(EncounterResult.Defeat);
            return;
        }
        if (!warned && elapsed >= bossSpawnTime - warningLeadTime)
        {
            warned = true;
            onBossWarning.Invoke();
        }
        if (!spawned && elapsed >= bossSpawnTime) SpawnBoss();
        if (ExitOpen && player.Overlaps(exitTrigger)) TryEscape();
    }

    // 두벌식 '클리어' 입력 감지 (한영 상태 무관)
    void CheckTestClear()
    {
        var keyboard = Keyboard.current;
        if (!enableTestClear || !Application.isFocused || keyboard == null || !player ||
            Result != EncounterResult.Playing || SceneFadeController.IsTransitioning)
        {
            clearInputIndex = 0;
            return;
        }
        if (Time.unscaledTime - lastClearInputTime > 5f || keyboard.escapeKey.wasPressedThisFrame ||
            keyboard.backspaceKey.wasPressedThisFrame) clearInputIndex = 0;
        const string command = "zmffldj";
        foreach (var key in keyboard.allKeys)
        {
            if (!key.wasPressedThisFrame) continue;
            string name = key.keyCode.ToString();
            if (name.Length != 1 || !char.IsLetter(name[0])) continue;
            char input = char.ToLowerInvariant(name[0]);
            lastClearInputTime = Time.unscaledTime;
            clearInputIndex = input == command[clearInputIndex] ? clearInputIndex + 1 : input == command[0] ? 1 : 0;
            if (clearInputIndex != command.Length) continue;
            clearInputIndex = 0;
            Finish(EncounterResult.Victory);
            return;
        }
    }

    [ContextMenu("Spawn Boss Now")]
    public void SpawnBoss()
    {
        if (!Application.isPlaying || spawned || Result != EncounterResult.Playing) return;
        if (!player || !bossPrefab || !spawnPoint) return;
        Arena = ResolveArena();
        spawned = true;
        Boss = Instantiate(bossPrefab, spawnPoint.position, Quaternion.identity);
        Boss.DestructionFinished += OpenExit;
        Boss.Initialize(player, Arena);
        if (EnemyManager.Instance) EnemyManager.Instance.StopSpawning();
        onBossSpawned.Invoke();
    }

    void OpenExit(CrusherBossController source)
    {
        if (ExitOpen || Result != EncounterResult.Playing) return;
        ExitOpen = true;
        Vector2 desired = exitPoint ? (Vector2)exitPoint.position :
            new Vector2(Arena.xMax - ExitRadius - 1f, Arena.center.y);
        float padX = Mathf.Min(ExitRadius, Arena.width * 0.5f);
        float padY = Mathf.Min(ExitRadius, Arena.height * 0.5f);
        ExitPosition = new Vector2(Mathf.Clamp(desired.x, Arena.xMin + padX, Arena.xMax - padX),
            Mathf.Clamp(desired.y, Arena.yMin + padY, Arena.yMax - padY));
        exitTrigger.transform.position = ExitPosition;
        exitTrigger.gameObject.SetActive(true);
        onExitOpened.Invoke();
        if (player) player.PlayWorkshopSound("UI/ExitOpen");
    }

    public void TryEscape()
    {
        if (Result != EncounterResult.Playing || !ExitOpen || !player || !player.Overlaps(exitTrigger)) return;
        if (!player.IsAlive || (GameTimeManager.Instance && GameTimeManager.Instance.ElapsedSeconds >= deadline))
            Finish(EncounterResult.Defeat);
        else Finish(EncounterResult.Victory);
    }

    void Finish(EncounterResult result)
    {
        if (Result != EncounterResult.Playing) return;
        Result = result;
        // Close assembly/swap slow motion before freezing, so their cleanup cannot resume gameplay.
        player.FinishEncounter();
        Summary = new RunSummary(result, GameTimeManager.Instance ? GameTimeManager.Instance.ElapsedSeconds : 0f, player);
        timeScaleBeforeFinish = Time.timeScale;
        Time.timeScale = 0f;
        // 결과 음악은 시간이 멈춘 상태에서도 한 번 재생
        resultMusic.clip = result == EncounterResult.Victory ? victoryClip : defeatClip;
        if (resultMusic.clip) resultMusic.Play();
        if (result == EncounterResult.Victory)
        {
            onVictory.Invoke();
        }
        else onDefeat.Invoke();
    }

    // 타이틀과 같은 철판 연출로 크레딧 이동
    public bool MoveToCredits()
    {
        if (Result != EncounterResult.Victory || restarting || SceneFadeController.IsTransitioning) return false;
        if (!Application.CanStreamedLevelBeLoaded(creditScene))
        {
            Debug.LogError($"크레딧 씬을 불러올 수 없습니다: {creditScene}", this);
            return false;
        }
        timeScaleBeforeFinish = 1f;
        Time.timeScale = 1f;
        ScrapSceneTransition.LoadScene(creditScene, transitionAssets, creditTransitionDuration);
        if (!SceneFadeController.IsTransitioning) Time.timeScale = 0f;
        return SceneFadeController.IsTransitioning;
    }

    public bool RestartRun()
    {
        if (restarting || Result == EncounterResult.Playing || SceneFadeController.IsTransitioning) return false;
        string scenePath = gameObject.scene.path;
        if (!Application.CanStreamedLevelBeLoaded(scenePath))
        {
            Debug.LogError($"Cannot restart scene '{scenePath}'. Add it to the build scene list.", this);
            return false;
        }
        restarting = true;
        // The outgoing encounter's OnDestroy must also restore normal speed.
        timeScaleBeforeFinish = 1f;
        Time.timeScale = 1f;
        SceneManager.LoadScene(scenePath, LoadSceneMode.Single);
        return true;
    }

    void OnDestroy()
    {
        if (Boss) Boss.DestructionFinished -= OpenExit;
        if (Instance != this) return;
        Instance = null;
        if (Result != EncounterResult.Playing) Time.timeScale = timeScaleBeforeFinish;
    }
}
