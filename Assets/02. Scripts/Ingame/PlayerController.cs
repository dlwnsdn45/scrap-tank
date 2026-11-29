using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody2D), typeof(PlayerInput))]
public class PlayerController : MonoBehaviour, IDamageable
{
    [SerializeField] float speed = 5f;
    [SerializeField] float turnSpeed = 720f;
    [SerializeField] int maxHp = 100;
    [SerializeField] Rigidbody2D rb;
    [SerializeField, Min(1f)] float boostMultiplier = 3f;
    [SerializeField, Min(0.02f)] float boostDuration = 0.3f;
    [SerializeField, Min(0f)] float boostCooldown = 3f;
    [SerializeField, Min(0f)] float ramRadius = 1f;
    [SerializeField, Min(0)] int ramDamage = 10;
    readonly HashSet<CombatTarget> ramHits = new();
    Vector2 boostDirection, previousBoostPosition;
    float boostRemaining, nextBoostTime;
    bool boostRequested, checkRam;
    bool encounterFinished;
    [SerializeField] WeaponMount[] weapons = { new WeaponMount() };
    [SerializeField] LootPickup scrapPickupPrefab, weaponPickupPrefab;
    [SerializeField] Renderer weaponMountVisualPrefab;
    [SerializeField] bool enableQuickSwap = true;
    [Header("Field repair")]
    [SerializeField, Min(0.1f)] float fieldRepairDuration = 2f;
    [SerializeField, Min(0)] int fieldRepairCost = 8;
    [SerializeField, Range(0.05f, 1f)] float fieldRepairFraction = 0.4f;
    WeaponMount fieldRepairPart;
    int fieldRepairSlot = -1;
    float fieldRepairElapsed, fieldNoticeUntil;
    string fieldNotice;
    uint fieldRepairDamageVersion;
    WeaponLayout weaponLayout;
    Camera cam;
    CameraFollow cameraFollow;
    Collider2D playerCollider;
    Vector2 moveInput;
    bool interactHeld;
    PlayerInput playerInput;
    InputAction interactAction;
    readonly HashSet<LootPickup> parts = new();
    internal const float SwapDuration = 2f;
    float swapUntil, previousTimeScale;
    bool swapSlowedTime;
    LootPickup swapPart;
    int hp;
    public int Hp => hp;
    public int MaxHp => maxHp;
    public bool NeedsRepair => IsAlive && (hp < maxHp || weaponLayout.HasDamagedParts);
    internal uint DamageVersion { get; private set; }
    public int Scrap { get; private set; }
    public int KillCount { get; private set; }
    internal void RecordKill() => KillCount++;
    public bool IsAlive => hp > 0;
    internal float MoveSpeed => speed;
    internal float BoostSpeed => speed * boostMultiplier;
    internal float BaseBoostCooldown => boostCooldown;
    internal uint BoostVersion { get; private set; }
    internal uint InstallVersion { get; private set; }
    internal uint AssemblyMoveVersion { get; private set; }
    internal uint DismantleVersion { get; private set; }
    internal uint FieldRepairVersion { get; private set; }
    internal uint StationRepairVersion { get; private set; }
    internal bool MovementPressed => moveInput.sqrMagnitude > .01f;
    internal float BoostReadyFraction => boostCooldown <= 0f ? 1f : Mathf.Clamp01(1f - (nextBoostTime - Time.time) / boostCooldown);
    internal Collider2D BodyCollider => playerCollider;
    internal WeaponLayout Layout => weaponLayout;
    internal LootPickup HudPart => swapPart ? swapPart : IsAlive ? FindNearbyPart(false, out _) : null;
    internal bool QuickSwapEnabled => enableQuickSwap;
    internal LootPickup AssemblyPart => IsAlive ? FindNearbyPart() : null;
    internal bool AssemblyOpen { get; private set; }
    internal bool PauseOpen { get; private set; }
    float timeScaleBeforePause;
    internal bool IsFieldRepairing => fieldRepairPart != null;
    internal float FieldRepairProgress => IsFieldRepairing ? Mathf.Clamp01(fieldRepairElapsed / fieldRepairDuration) : 0f;
    internal int FieldRepairCost => fieldRepairCost;
    internal string FieldRepairNotice => Time.unscaledTime < fieldNoticeUntil ? fieldNotice : null;
    float timeScaleBeforeAssembly;
    internal int HudSwapSlot => swapPart && cam && Mouse.current != null
        ? weaponLayout.FindSwapSlot(swapPart.Kind, cam, Mouse.current.position.ReadValue()) : -1;
    internal float SwapRemaining => swapPart ? Mathf.Max(0f, swapUntil - Time.unscaledTime) : 0f;
    public bool IsInteractHeld => IsAlive && interactHeld && !wasPartInteraction && !AssemblyOpen && !PauseOpen && !IsFieldRepairing && IngameTutorial.Allows(TutorialAction.StationRepair);
    internal int RepairCost => 12 << Mathf.Min(repairCount, 3);
    int repairCount;
    bool wasPartInteraction;
    public void AddScrap(int amount) => Scrap += Mathf.Max(0, amount);

    readonly AudioSource[] vehicleSounds = new AudioSource[6];
    readonly float[] vehicleSoundAt = new float[6];

    // 이동·피격·파괴 채널을 분리해 사망음이 끊기지 않도록 처리
    void PrepareVehicleSounds()
    {
        if (vehicleSounds[0]) return;
        string[] paths = { "Movement/Tank_Engine_Loop", "Movement/Tank_Tracks_Loop", "Movement/Tank_Boost",
            "Combat/Player_Hit", "Combat/Player_Destroy", "Combat/Part_Break" };
        for (int i = 0; i < paths.Length; i++)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = i < 2;
            source.spatialBlend = 0f;
            source.clip = Resources.Load<AudioClip>(paths[i]);
            vehicleSounds[i] = source;
        }
    }

    internal void PlayVehicleSound(int index)
    {
        PrepareVehicleSounds();
        var source = vehicleSounds[index];
        if (!source.clip || Time.unscaledTime < vehicleSoundAt[index]) return;
        vehicleSoundAt[index] = Time.unscaledTime + 0.1f;
        source.volume = WorkshopVolume();
        source.Play();
    }

    // 실제 속도에 따라 주행음 조절, 정지·메뉴·사망 시 반복음 정지
    void UpdateVehicleSounds()
    {
        PrepareVehicleSounds();
        bool driving = IsAlive && !encounterFinished && !PauseOpen && !AssemblyOpen && !IsFieldRepairing
            && Time.timeScale > 0f && rb && rb.linearVelocity.sqrMagnitude > 0.0001f;
        for (int i = 0; i < vehicleSounds.Length; i++)
        {
            var source = vehicleSounds[i];
            source.volume = WorkshopVolume() * (i < 2 ? 0.35f : 1f);
            if (i >= 2)
            {
                if (i != 4 && (Time.timeScale == 0f || !IsAlive)) source.Stop();
                continue;
            }
            if (!driving) { source.Stop(); continue; }
            source.pitch = Mathf.Lerp(0.85f, 1.25f, Mathf.Clamp01(rb.linearVelocity.magnitude / Mathf.Max(0.1f, speed * boostMultiplier)));
            if (source.clip && !source.isPlaying) source.Play();
        }
    }

    readonly Dictionary<string, AudioClip> workshopClips = new();
    AudioSource workshopSound, pickupSound, repairSound;
    float nextWorkshopSound, nextPickupSound, repairSoundUntil;
    readonly HashSet<int> announcedSlots = new();
    bool slotsObserved;

    // 조립 중에도 재생 가능한 효과음 채널 재사용
    AudioSource WorkshopSource(ref AudioSource source)
    {
        if (source) return source;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    AudioClip WorkshopClip(string name)
    {
        if (!workshopClips.TryGetValue(name, out var clip))
            workshopClips[name] = clip = Resources.Load<AudioClip>(name.StartsWith("UI/") ? name : "Workshop/" + name);
        return clip;
    }

    float WorkshopVolume()
    {
        if (PlayerPrefs.GetInt("Title.Sound.0.Muted", 0) == 1 || PlayerPrefs.GetInt("Title.Sound.2.Muted", 0) == 1) return 0f;
        return Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.0.Volume", 1f))
            * Mathf.Clamp01(PlayerPrefs.GetFloat("Title.Sound.2.Volume", 0.7f)) * 0.45f;
    }

    internal void PlayWorkshopSound(string name)
    {
        if (!isActiveAndEnabled) return;
        bool pickup = name == "ScrapPickup" || name == "PartPickup";
        if (Time.unscaledTime < (pickup ? nextPickupSound : nextWorkshopSound)) return;
        var clip = WorkshopClip(name);
        if (!clip) return;
        var source = pickup ? WorkshopSource(ref pickupSound) : WorkshopSource(ref workshopSound);
        if (pickup) nextPickupSound = Time.unscaledTime + 0.06f;
        else nextWorkshopSound = Time.unscaledTime + 0.06f;
        source.volume = WorkshopVolume();
        source.clip = clip;
        source.Play();
    }

    // 수리하는 동안만 반복음을 유지
    internal void RefreshRepairSound()
    {
        if (!IsAlive || PauseOpen || Time.timeScale == 0f) return;
        repairSoundUntil = Time.unscaledTime + 0.12f;
        var source = WorkshopSource(ref repairSound);
        source.loop = true;
        if (!source.clip) source.clip = WorkshopClip("RepairLoop");
        source.volume = WorkshopVolume() * 0.5f;
        if (source.clip && !source.isPlaying) source.Play();
    }

    internal void StopRepairSound()
    {
        repairSoundUntil = 0f;
        if (repairSound) repairSound.Stop();
    }

    void UpdateWorkshopAudio()
    {
        if (workshopSound) workshopSound.volume = WorkshopVolume();
        if (pickupSound) pickupSound.volume = WorkshopVolume();
        if (repairSound)
        {
            repairSound.volume = WorkshopVolume() * 0.5f;
            if (!IsAlive || PauseOpen || Time.timeScale == 0f || Time.unscaledTime > repairSoundUntil) repairSound.Stop();
        }
        // 처음부터 열린 칸은 알리지 않고 새로 해금된 칸만 알림
        if (weaponLayout == null || SaveTutorialSession.Active) return;
        bool unlocked = false;
        for (int i = 0; i < weaponLayout.SlotCount; i++)
            if (weaponLayout.IsOpenSlot(i) && announcedSlots.Add(i)) unlocked = true;
        if (slotsObserved && unlocked) PlayWorkshopSound("SlotUnlock");
        slotsObserved = true;
    }
    internal bool TryRepair(int cost)
    {
        if (cost < 0 || Scrap < cost || !NeedsRepair) return false;
        Scrap -= cost;
        repairCount++;
        hp = Mathf.Min(maxHp, hp + 35);
        weaponLayout.RepairParts();
        StationRepairVersion++;
        PlayWorkshopSound("RepairComplete");
        return true;
    }

    internal void PrepareTutorialLoadout(bool fill = false)
    {
        if (!SaveTutorialSession.Active) return;
        ClearSwap();
        StopFieldRepair();
        weaponLayout.ClearForTutorial();
        if (fill)
        {
            enableQuickSwap = true;
            for (int i = 0; i < weaponLayout.SlotCount; i++)
                if (weaponLayout.IsOpenSlot(i)) weaponLayout.TryInstall(i, WeaponKind.MachineGun, 1f, out _, out _);
        }
    }

    internal void PrepareTutorialRepair(bool station)
    {
        if (!SaveTutorialSession.Active) return;
        PrepareTutorialLoadout();
        weaponLayout.TryInstall(0, WeaponKind.MachineGun, station ? .4f : 0f, out _, out _);
        Scrap = Mathf.Max(Scrap, station ? RepairCost : fieldRepairCost);
        if (station) hp = Mathf.Max(1, maxHp - 35);
    }
    internal void TrackPart(LootPickup part) => parts.Add(part);
    internal void ForgetPart(LootPickup part) => parts.Remove(part);
    internal LootPickup GetPickupPrefab(bool isWeapon) => isWeapon ? weaponPickupPrefab : scrapPickupPrefab;
    internal bool Overlaps(Collider2D trigger)
    {
        if (!playerCollider || !playerCollider.isActiveAndEnabled || !trigger || !trigger.isActiveAndEnabled)
            return false;
        var contact = trigger.Distance(playerCollider);
        return contact.isValid && contact.distance <= 0f;
    }
    float jammedUntil;
    Vector2 pullVelocity;
    float pulledUntil;
    ParticleSystem movementDust;


    internal void JamWeapons()
    {
        jammedUntil = Time.time + 2f;
        CombatParticles.Jam(transform);
    }

    internal void PullToward(Vector2 origin)
    {
        pullVelocity = (origin - rb.position).normalized * 8f;
        pulledUntil = Time.time + 0.25f;
    }

    void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        cam = Camera.main;
        if (cam) cameraFollow = cam.GetComponent<CameraFollow>();
        if (!rb) rb = GetComponent<Rigidbody2D>();
        playerCollider = GetComponent<Collider2D>();
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        hp = maxHp;
        weaponLayout = new WeaponLayout(transform, weapons, weaponMountVisualPrefab);
        if (!TryGetComponent<IngameUIBinder>(out _)) gameObject.AddComponent<IngameUIBinder>();
        var dustPrefab = CombatParticles.GetPrefab("Dust");
        if (dustPrefab)
        {
            movementDust = Instantiate(dustPrefab, transform);
            movementDust.transform.localPosition = new Vector3(0f, -1f, -0.1f);
            movementDust.Play();
        }
    }
    void Start() => TryInitializeInput();

    bool TryInitializeInput()
    {
        // Scene transitions temporarily disable PlayerInput before this Start runs.
        // Let the transition restore it; retry on Update instead of enabling it here.
        if (!playerInput || !playerInput.isActiveAndEnabled || !playerInput.inputIsActive)
        {
            interactAction = null;
            return false;
        }
        if (playerInput.currentActionMap == null)
        {
            if (playerInput.actions?.FindActionMap("Player") == null) return false;
            playerInput.SwitchCurrentActionMap("Player");
        }
        if (interactAction == null) interactAction = playerInput.actions?.FindAction("Player/Interact");
        return true;
    }

    void OnMove(InputValue v) => moveInput = v.Get<Vector2>();
    void OnJump(InputValue v)
    {
        if (IngameTutorial.Allows(TutorialAction.Boost) && IsAlive && !encounterFinished && !AssemblyOpen && !PauseOpen && !IsFieldRepairing && v.isPressed && Time.time >= nextBoostTime && boostRemaining <= 0f)
            boostRequested = true;
    }
    void Update()
    {
        if (!TryInitializeInput())
        {
            interactHeld = false;
            moveInput = Vector2.zero;
            boostRequested = false;
            ClearSwap();
            StopFieldRepair();
            return;
        }
        interactHeld = (IngameTutorial.Allows(TutorialAction.Swap) || IngameTutorial.Allows(TutorialAction.StationRepair)) && interactAction?.IsPressed() == true;
        bool started = interactAction?.WasPressedThisFrame() == true;
        if (!interactHeld) wasPartInteraction = false;
        bool cancel = Keyboard.current?.escapeKey.wasPressedThisFrame == true;
        if (!IsAlive || encounterFinished || cancel || AssemblyOpen || PauseOpen)
        {
            ClearSwap();
            StopFieldRepair();
            return;
        }

        if (IsFieldRepairing)
        {
            TickFieldRepair();
            return;
        }
        if (IngameTutorial.Allows(TutorialAction.FieldRepair) && Keyboard.current?.rKey.wasPressedThisFrame == true)
        {
            BeginFieldRepair();
            return;
        }

        if (swapSlowedTime)
        {
            if (!swapPart || !swapPart.IsInReach(true) || Time.unscaledTime >= swapUntil)
                ClearSwap();
            else if (!interactHeld)
                FinishSwap();
            return;
        }

        if (IngameTutorial.Allows(TutorialAction.Swap) && started && enableQuickSwap && cam && Mouse.current != null)
        {
            var nearbyPart = FindNearbyPart(false, out _);
            if (nearbyPart)
            {
                wasPartInteraction = true;
                swapPart = nearbyPart;
                swapUntil = Time.unscaledTime + SwapDuration;
                previousTimeScale = Time.timeScale;
                Time.timeScale *= 0.4f;
                swapSlowedTime = true;
                if (cameraFollow) cameraFollow.SetSwapFocus(true);
                if (!interactHeld) FinishSwap();
                return;
            }
        }

        if (IngameTutorial.Allows(TutorialAction.Collect))
        {
            var autoPart = FindNearbyPart(true, out int slot);
            if (autoPart) InstallPart(slot, autoPart);
        }
    }

    void FinishSwap()
    {
        if (cam && Mouse.current != null)
        {
            int slot = weaponLayout.FindSwapSlot(swapPart.Kind, cam, Mouse.current.position.ReadValue());
            if (slot >= 0) InstallPart(slot, swapPart);
        }
        ClearSwap();
    }

    void FieldNotice(string message, bool success = false)
    {
        PlayWorkshopSound(success ? "RepairComplete" : "ActionDenied");
        fieldNotice = message;
        fieldNoticeUntil = Time.unscaledTime + 2f;
    }

    void BeginFieldRepair()
    {
        if (!IsAlive || encounterFinished || AssemblyOpen || PauseOpen) return;
        ClearSwap();
        if (boostRemaining > 0f || boostRequested) { FieldNotice("부스터가 끝난 뒤 수리할 수 있습니다"); return; }
        Vector2 point = cam && Mouse.current != null
            ? (Vector2)cam.ScreenToWorldPoint(Mouse.current.position.ReadValue()) : (Vector2)transform.position;
        int slot = weaponLayout.FindBrokenSlot(point);
        if (slot < 0) { FieldNotice("꺼진 부품이 없습니다"); return; }
        if (Scrap < fieldRepairCost) { FieldNotice($"고철 부족 · 필요 {fieldRepairCost}"); return; }
        fieldRepairSlot = slot;
        fieldRepairPart = weaponLayout.MountAt(slot);
        fieldRepairElapsed = 0f;
        fieldRepairDamageVersion = DamageVersion;
        checkRam = boostRequested = false;
        rb.linearVelocity = Vector2.zero;
        if (cameraFollow) cameraFollow.SetSwapFocus(true);
    }

    void TickFieldRepair()
        => AdvanceFieldRepair(Keyboard.current?.rKey.isPressed == true, Time.deltaTime);

    void AdvanceFieldRepair(bool held, float deltaTime)
    {
        if (!IsFieldRepairing) return;
        if (!held) { StopFieldRepair(); return; }
        if (DamageVersion != fieldRepairDamageVersion)
        {
            StopFieldRepair();
            FieldNotice("피격으로 현장 수리가 취소되었습니다");
            return;
        }
        if (fieldRepairSlot < 0 || weaponLayout.MountAt(fieldRepairSlot) != fieldRepairPart || fieldRepairPart.Hp > 0)
        {
            StopFieldRepair();
            return;
        }
        fieldRepairElapsed += deltaTime;
        RefreshRepairSound();
        if (fieldRepairElapsed < fieldRepairDuration) return;
        bool repaired = Scrap >= fieldRepairCost && weaponLayout.RepairBroken(fieldRepairSlot, fieldRepairFraction);
        if (repaired) { Scrap -= fieldRepairCost; FieldRepairVersion++; }
        StopFieldRepair();
        FieldNotice(repaired ? "현장 수리 완료 · 부품이 다시 켜졌습니다" : "수리할 수 없습니다", repaired);
    }

    void StopFieldRepair()
    {
        if (fieldRepairPart != null) StopRepairSound();
        if (fieldRepairPart != null && cameraFollow) cameraFollow.SetSwapFocus(false);
        fieldRepairPart = null;
        fieldRepairSlot = -1;
        fieldRepairElapsed = 0f;
    }

    LootPickup FindNearbyPart(bool autoEquip, out int slot)
    {
        slot = -1;
        LootPickup nearest = null;
        float best = float.PositiveInfinity;
        foreach (var part in parts)
        {
            if (!part || !part.IsInReach()) continue;
            int empty = weaponLayout.FindEmptySlot(part.Kind);
            if (autoEquip ? !part.CanAutoEquip || empty < 0 : empty >= 0 || !weaponLayout.HasSwapTarget(part.Kind))
                continue;
            float distance = ((Vector2)(part.transform.position - transform.position)).sqrMagnitude;
            if (distance >= best) continue;
            nearest = part;
            slot = empty;
            best = distance;
        }
        return nearest;
    }

    LootPickup FindNearbyPart()
    {
        LootPickup nearest = null;
        float best = float.PositiveInfinity;
        foreach (var part in parts)
        {
            if (!part || !part.IsInReach()) continue;
            float distance = ((Vector2)(part.transform.position - transform.position)).sqrMagnitude;
            if (distance >= best) continue;
            nearest = part;
            best = distance;
        }
        return nearest;
    }

    internal void SetAssemblyOpen(bool open)
    {
        open = open && IsAlive && !encounterFinished && !PauseOpen;
        if (open == AssemblyOpen) return;
        PlayWorkshopSound(open ? "UI/Open" : "UI/Close");
        if (open)
        {
            ClearSwap();
            StopFieldRepair();
            if (cameraFollow) cameraFollow.StopShake();
            timeScaleBeforeAssembly = Time.timeScale;
            Time.timeScale = 0f;
        }
        else
            Time.timeScale = timeScaleBeforeAssembly;
        AssemblyOpen = open;
    }

    internal void SetPauseOpen(bool open)
    {
        open = open && IsAlive && !encounterFinished;
        if (open == PauseOpen) return;
        if (open)
        {
            SetAssemblyOpen(false);
            ClearSwap();
            StopFieldRepair();
            boostRequested = false;
            if (cameraFollow) cameraFollow.StopShake();
            timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
        }
        else Time.timeScale = timeScaleBeforePause;
        PauseOpen = open;
    }

    internal bool InstallFromAssembly(int slot, LootPickup part)
    {
        if (!IngameTutorial.Allows(TutorialAction.AssemblyInstall) || !AssemblyOpen || !IsAlive) return false;
        if (!part || !part.IsInReach()) { PlayWorkshopSound("ActionDenied"); return false; }
        return InstallPart(slot, part);
    }

    internal void DismantleFromAssembly(int slot)
    {
        if (!IngameTutorial.Allows(TutorialAction.AssemblyDismantle) || !AssemblyOpen || !IsAlive) return;
        int value = weaponLayout.Dismantle(slot);
        if (value > 0) { AddScrap(value); DismantleVersion++; PlayWorkshopSound("PartDismantle"); }
    }

    internal bool MoveFromAssembly(int from, int to)
    {
        if (!IngameTutorial.Allows(TutorialAction.AssemblyMove) || !AssemblyOpen || !IsAlive || from == to) return false;
        if (!weaponLayout.TryMove(from, to)) { PlayWorkshopSound("ActionDenied"); return false; }
        AssemblyMoveVersion++;
        PlayWorkshopSound("SlotMove");
        return true;
    }

    void ClearSwap()
    {
        if (swapSlowedTime)
        {
            Time.timeScale = previousTimeScale;
            if (cameraFollow) cameraFollow.SetSwapFocus(false);
        }
        swapSlowedTime = false;
        swapPart = null;
        swapUntil = 0f;
    }

    internal void FinishEncounter()
    {
        SetPauseOpen(false);
        SetAssemblyOpen(false);
        ClearSwap();
        StopFieldRepair();
        encounterFinished = true;
        if (cameraFollow) cameraFollow.StopShake();
        boostRequested = checkRam = false;
        boostRemaining = 0f;
        moveInput = Vector2.zero;
        rb.linearVelocity = Vector2.zero;
    }

    bool InstallPart(int slot, LootPickup part)
    {
        if (!weaponLayout.TryInstall(slot, part.Kind, part.Durability, out var removed, out var second))
        { PlayWorkshopSound("ActionDenied"); return false; }
        Vector2 drop = transform.position - transform.up * 1.8f;
        DropRemoved(removed, drop);
        DropRemoved(second, drop + (Vector2)transform.right * 0.5f);
        part.Collect();
        InstallVersion++;
        PlayWorkshopSound("PartInstall");
        ClearSwap();
        return true;
    }

    void DropRemoved(WeaponMount removed, Vector2 position)
    {
        if (removed?.weapon == null || !removed.equipped) return;
        Vector2 drop = cameraFollow ? cameraFollow.ClampToMap(position, Vector2.one * 0.25f) : position;
        LootPickup.Drop(drop, this, 0,
            removed.weapon.kind, (float)removed.Hp / removed.MaxHp, true);
    }

    void LateUpdate()
    {
        UpdateVehicleSounds();
        UpdateWorkshopAudio();
        if (Time.timeScale == 0f || !IngameTutorial.Allows(TutorialAction.Fire)) return;
        var enemies = EnemyManager.Instance;
        if (hp <= 0 || encounterFinished || Time.time < jammedUntil || !enemies || !enemies.isActiveAndEnabled) return;
        weaponLayout.Tick(enemies);
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) { ClearSwap(); StopFieldRepair(); }
    }

    void OnDisable()
    {
        foreach (var sound in vehicleSounds) if (sound) sound.Stop();
        if (workshopSound) workshopSound.Stop();
        if (pickupSound) pickupSound.Stop();
        if (repairSound) repairSound.Stop();
        SetPauseOpen(false);
        SetAssemblyOpen(false);
        StopFieldRepair();
        CombatParticles.ClearJam(transform);
        if (movementDust)
            movementDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        moveInput = Vector2.zero;
        interactHeld = false;
        wasPartInteraction = false;
        ClearSwap();
        boostRequested = checkRam = false;
        boostRemaining = 0f;
        if (rb) rb.linearVelocity = Vector2.zero;
    }


    public void TakeDamage(int dmg)
        => TakeDamage(dmg, (Vector2)transform.position + (Vector2)transform.up);

    public void TakeDamage(int dmg, Vector2 source)
    {
        if (dmg <= 0 || hp <= 0 || encounterFinished || SaveTutorialSession.Active) return;
        DamageVersion++;
        hp = Mathf.Max(0, hp - weaponLayout.AbsorbDamage(dmg, source));
        PlayVehicleSound(hp <= 0 ? 4 : 3);
        if (cameraFollow) cameraFollow.Shake();
        if (hp <= 0) Debug.Log("Player Dead");
    }

    void FixedUpdate()
    {
        if (!IsAlive || encounterFinished || IsFieldRepairing || PauseOpen || AssemblyOpen ||
            !playerInput || !playerInput.isActiveAndEnabled || !playerInput.inputIsActive)
        {
            rb.linearVelocity = Vector2.zero;
            if (movementDust)
            {
                var emission = movementDust.emission;
                emission.enabled = false;
            }
            return;
        }
        Vector2 position = ClampToMap(rb.position);
        if (position != rb.position) rb.position = position;
        if (checkRam && EnemyManager.Instance)
            EnemyManager.Instance.Ram(previousBoostPosition, position, boostDirection,
                ramRadius, ramDamage, ramHits);
        checkRam = false;

        Vector2 move = IngameTutorial.Allows(TutorialAction.Move) ? Vector2.ClampMagnitude(moveInput, 1f) : Vector2.zero;
        Vector2 aim = Vector2.zero;
        if (cam && Mouse.current != null)
            aim = (Vector2)cam.ScreenToWorldPoint(Mouse.current.position.ReadValue()) - position;
        if (IngameTutorial.Allows(TutorialAction.Aim) && !swapSlowedTime && aim.sqrMagnitude > 0.0001f)
        {
            float angle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg - 90f;
            rb.MoveRotation(Mathf.MoveTowardsAngle(rb.rotation, angle, turnSpeed * Time.fixedDeltaTime));
        }

        if (boostRequested)
        {
            boostRequested = false;
            BoostVersion++;
            PlayVehicleSound(2);
            boostDirection = move.sqrMagnitude > 0.01f ? move.normalized :
                (Vector2)(Quaternion.Euler(0f, 0f, rb.rotation) * Vector3.up);
            boostRemaining = boostDuration;
            CombatParticles.Play("Boost", position - (Vector2)transform.up * 0.8f,
                -boostDirection, transform);
            nextBoostTime = Time.fixedTime + boostCooldown;
            ramHits.Clear();
        }

        if (boostRemaining > 0f)
        {
            float step = Mathf.Min(boostRemaining, Time.fixedDeltaTime);
            rb.linearVelocity = boostDirection * (speed * boostMultiplier * step / Time.fixedDeltaTime);
            boostRemaining = Mathf.Max(0f, boostRemaining - Time.fixedDeltaTime);
            previousBoostPosition = position;
            checkRam = true;
        }
        else
            rb.linearVelocity = move * speed * IngameTutorial.MovementSpeedScale;

        if (Time.fixedTime < pulledUntil)
            rb.linearVelocity += pullVelocity;
        var boss = BossEncounterController.Instance ? BossEncounterController.Instance.Boss : null;
        if (boss) rb.linearVelocity += boss.SuctionVelocity(position);
        ConstrainVelocityToMap(position);
        if (movementDust)
        {
            if (!movementDust.isPlaying) movementDust.Play();
            var emission = movementDust.emission;
            emission.enabled = rb.linearVelocity.sqrMagnitude > 0.05f;
        }
    }

    Vector2 ClampToMap(Vector2 position)
    {
        if (!cameraFollow) return position;
        Vector2 padding = playerCollider ? playerCollider.bounds.extents : Vector2.one * 0.5f;
        return cameraFollow.ClampToMap(position, padding);
    }

    void ConstrainVelocityToMap(Vector2 position)
    {
        if (!cameraFollow) return;
        Vector2 nextPosition = position + rb.linearVelocity * Time.fixedDeltaTime;
        Vector2 clampedPosition = ClampToMap(nextPosition);
        Vector2 velocity = rb.linearVelocity;
        if (!Mathf.Approximately(nextPosition.x, clampedPosition.x)) velocity.x = 0f;
        if (!Mathf.Approximately(nextPosition.y, clampedPosition.y)) velocity.y = 0f;
        rb.linearVelocity = velocity;
    }
}



